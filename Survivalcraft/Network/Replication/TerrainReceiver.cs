using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using Engine;

namespace Game;

public sealed class TerrainReceiver : IDisposable {
    private sealed class Assembly {
        public Point2 Coords;

        public int Stamp;

        public int PartsCount;

        public int TotalBytes;

        public byte[][] Parts;

        public int ReceivedParts;

        public int ReceivedBytes;

        public double LastPartTime;
    }

    private sealed class DecodeJob {
        public Point2 Coords;

        public int Stamp;

        public byte[] Payload;

        public bool[] KnownContents;

        public ConcurrentBag<byte[]> RawBuffers;

        public long Bytes;

        public int[] Cells;

        public int[] Shafts;

        public List<CellDataEntry> CellData;

        public int UnknownContents;

        public Exception Error;

        public void Run() {
            Cells = TerrainChunk.RentCells(clearArray: false);
            Shafts = TerrainChunk.RentShafts(clearArray: false);
            if (!RawBuffers.TryTake(out var result)) {
                result = new byte[262401];
            }
            try {
                List<CellDataEntry> cellData = CellData;
                byte[] payload = Payload;
                if (payload != null && (uint)payload.Length > 6144000u) {
                    throw new InvalidDataException("Chunk payload exceeds 6144000 bytes.");
                }
                cellData.AddRange(ChunkPayload.Decode(payload, Coords, result, Cells, Shafts, KnownContents, out UnknownContents));
            }
            catch (Exception error) {
                Error = error;
            }
            finally {
                RawBuffers.Add(result);
                Payload = null;
            }
        }

        public void ReturnArrays() {
            TerrainChunk.ReturnCells(Cells);
            TerrainChunk.ReturnShafts(Shafts);
            Cells = null;
            Shafts = null;
        }
    }

    private struct BufferedChange {
        public int Stamp;

        public int X;

        public int Y;

        public int Z;

        public int Value;

        public bool IsCellData;

        public CellDataEntry CellData;
    }

    private struct QueuedPayload {
        public byte[] Payload;

        public int Stamp;

        public Point2 Coords;
    }

    private const int DefaultMaxConcurrentDecodes = 4;

    private const int MaxIncompleteAssemblies = 8;

    private const int MaxIncompleteBytes = 12582912;

    private const double AssemblyTimeoutSeconds = 30.0;

    private const double UnloadRecordExpirySeconds = 60.0;

    private const double CapShrinkDelaySeconds = 10.0;

    private const int MaxBufferedPerChunk = 4096;

    private const int MaxBufferedTotal = 262144;

    private const int MaxBufferedCellData = 8192;

    private const int MaxStoredCellData = 16384;

    private const int MaxJobsInFlight = 32;

    private const long MaxJobBytesInFlight = 16777216L;

    private const long MaxQueuedPayloadBytes = 20971520L;

    private const int MaxFarChunks = 16;

    private readonly ITerrainSink m_sink;

    private readonly bool[] m_knownContents;

    private readonly Action<string> m_protocolViolation;

    private bool m_failed;

    private bool m_disposed;

    private double m_time = double.NaN;

    private readonly Dictionary<Point2, int> m_appliedStamps = new Dictionary<Point2, int>();

    private readonly Dictionary<Point2, (int Stamp, double Time)> m_unloadRecords = new Dictionary<Point2, (int, double)>();

    private readonly Dictionary<Point2, List<BufferedChange>> m_buffered = new Dictionary<Point2, List<BufferedChange>>();

    private int m_bufferedTotal;

    private readonly Dictionary<(Point2 Coords, int Stamp), Assembly> m_assemblies = new Dictionary<(Point2, int), Assembly>();

    private int m_incompleteBytes;

    private readonly LinkedList<QueuedPayload> m_payloads = new LinkedList<QueuedPayload>();

    private readonly Dictionary<Point2, LinkedListNode<QueuedPayload>> m_payloadIndex = new Dictionary<Point2, LinkedListNode<QueuedPayload>>();

    private long m_payloadBytes;

    private int m_jobsInFlight;

    private long m_jobBytesInFlight;

    private readonly Dictionary<Point2, (int MaxStamp, int Count)> m_fedStamps = new Dictionary<Point2, (int, int)>();

    private readonly BoundedWorkers<DecodeJob> m_workers;

    private readonly Queue<DecodeJob> m_results = new Queue<DecodeJob>();

    private readonly object m_resultsLock = new object();

    private int m_bufferedCellData;

    private readonly ConcurrentBag<byte[]> m_rawBuffers = new ConcurrentBag<byte[]>();

    private readonly Dictionary<Point2, HashSet<(int Type, Point3 Point)>> m_storedCellData = new Dictionary<Point2, HashSet<(int, Point3)>>();

    private int m_storedCellDataCount;

    private bool m_hasViewer;

    private Vector2 m_viewer;

    private int m_keepRadius;

    private int m_cap = GetChunksCap(272);

    private int m_oldCap;

    private double m_capShrinkTime = double.NaN;

    private readonly List<Point2> m_coordsList = new List<Point2>();

    private readonly List<(Point2 Coords, int Stamp)> m_keysList = new List<(Point2, int)>();

    public int ChunksCount => m_appliedStamps.Count;

    public int UnknownContentsCount { get; set; }

    public bool HasFailed => m_failed;

    public string FailureDetail { get; set; }

    public int IncompleteChunksCount => m_assemblies.Count;

    public int IncompleteChunkBytes => m_incompleteBytes;

    public int PendingDecodesCount => m_jobsInFlight + m_payloads.Count;

    public int RunningDecodesCount => m_jobsInFlight;

    public int QueuedPayloadsCount => m_payloads.Count;

    public long QueuedPayloadBytes => m_payloadBytes;

    public int MaxConcurrentDecodes {
        get {
            return m_workers.MaxWorkers;
        }
        set {
            m_workers.MaxWorkers = Math.Max(1, value);
        }
    }

    public long PayloadsSuperseded { get; set; }

    public int BufferedCellDataCount => m_bufferedCellData;

    public int StoredCellDataCount => m_storedCellDataCount;

    public int BufferedCount => m_bufferedTotal;

    public int UnloadRecordsCount => m_unloadRecords.Count;

    public int ChunksCap => Math.Max(m_cap, m_oldCap);

    public int FarChunksCount { get; set; }

    public long ChunksApplied { get; set; }

    public long ChunksDiscarded { get; set; }

    public long PartsIgnored { get; set; }

    public long CellsApplied { get; set; }

    public long ChangesDropped { get; set; }

    public Dictionary<Point2, int>.KeyCollection PresentChunks => m_appliedStamps.Keys;

    public TerrainReceiver(ITerrainSink sink, bool[] knownContents, Action<string> protocolViolation) {
        if (sink == null) {
            throw new ArgumentNullException("sink");
        }
        if (protocolViolation == null) {
            throw new ArgumentNullException("protocolViolation");
        }
        m_sink = sink;
        m_knownContents = knownContents;
        m_protocolViolation = protocolViolation;
        m_workers = new BoundedWorkers<DecodeJob>(NetworkTuning.MaxConcurrentCompressions, RunJobs);
    }

    public static int GetChunksCap(int keepRadius) {
        return (int)Math.Ceiling(Math.PI * (double)(keepRadius + 16) * (double)(keepRadius + 16) / 256.0 * 1.25);
    }

    public static int GetKeepRadius(int requestedRadius) {
        return ((requestedRadius < 64) ? 64 : ((requestedRadius > 256) ? 256 : requestedRadius)) + 16;
    }

    public void OnChunkData(ChunkDataMessage msg) {
        if (msg == null) {
            throw new ArgumentNullException("message");
        }
        if (m_failed || m_disposed) {
            return;
        }
        Point2 coords = msg.Coords;
        if ((m_unloadRecords.TryGetValue(coords, out (int, double) value) && msg.Stamp < value.Item1) || (m_appliedStamps.TryGetValue(coords, out var value2) && msg.Stamp <= value2)) {
            PartsIgnored++;
            return;
        }
        byte[] array = msg.Data;
        if (array == null || msg.DataOffset != 0 || array.Length != msg.DataCount) {
            array = new byte[msg.DataCount];
            if (msg.Data != null) {
                Array.Copy(msg.Data, msg.DataOffset, array, 0, msg.DataCount);
            }
        }
        if (msg.PartsCount == 1) {
            QueuePayload(coords, msg.Stamp, array);
            return;
        }
        (Point2, int) key = (coords, msg.Stamp);
        if (!m_assemblies.TryGetValue(key, out var value3)) {
            if (m_assemblies.Count >= 8) {
                Violation($"More than {8} incomplete chunks (chunk {coords})");
                return;
            }
            value3 = new Assembly {
                Coords = coords,
                Stamp = msg.Stamp,
                PartsCount = msg.PartsCount,
                TotalBytes = msg.TotalPayloadBytes,
                Parts = new byte[msg.PartsCount][]
            };
            m_assemblies.Add(key, value3);
        }
        else if (value3.PartsCount != msg.PartsCount || value3.TotalBytes != msg.TotalPayloadBytes) {
            Violation($"Chunk {coords} stamp {msg.Stamp}: part {msg.PartIndex} disagrees with earlier parts ({msg.PartsCount} parts, {msg.TotalPayloadBytes} bytes)");
            return;
        }
        if (value3.Parts[msg.PartIndex] != null) {
            Violation($"Chunk {coords} stamp {msg.Stamp}: part {msg.PartIndex} received twice");
            return;
        }
        m_incompleteBytes += array.Length;
        if (m_incompleteBytes > 12582912) {
            Violation($"Incomplete chunks above {12582912} bytes (chunk {coords})");
            return;
        }
        value3.Parts[msg.PartIndex] = array;
        value3.ReceivedParts++;
        value3.ReceivedBytes += array.Length;
        value3.LastPartTime = m_time;
        if (value3.ReceivedParts == value3.PartsCount) {
            m_assemblies.Remove(key);
            m_incompleteBytes -= value3.ReceivedBytes;
            byte[] array2 = new byte[value3.TotalBytes];
            int num = 0;
            for (int i = 0; i < value3.Parts.Length; i++) {
                byte[] array3 = value3.Parts[i];
                Array.Copy(array3, 0, array2, num, array3.Length);
                num += array3.Length;
            }
            QueuePayload(coords, msg.Stamp, array2);
        }
    }

    public void OnCellChanges(CellChangesMessage msg, int stamp) {
        if (msg == null) {
            throw new ArgumentNullException("message");
        }
        if (m_failed || m_disposed) {
            return;
        }
        if (msg.DesignUpdates.Count > 0) {
            List<CellChangesMessage.DesignUpdate>.Enumerator enumerator = msg.DesignUpdates.GetEnumerator();
            while (enumerator.MoveNext()) {
                CellChangesMessage.DesignUpdate current = enumerator.Current;
                if (!current.Present) {
                    m_sink.RemoveDesign(current.Index);
                    continue;
                }
                FurnitureDesignRecord record = current.Record;
                if (record.Values != null) {
                    for (int i = 0; i < record.Values.Length; i++) {
                        record.Values[i] = MapContents(record.Values[i]);
                    }
                }
                m_sink.SetDesign(record);
            }
            m_sink.ResolveDesignLinks();
        }
        bool flag = false;
        List<CellChangeGroup>.Enumerator enumerator2 = msg.Groups.GetEnumerator();
        while (enumerator2.MoveNext()) {
            CellChangeGroup current2 = enumerator2.Current;
            int changeState = GetChangeState(current2.Chunk, stamp);
            if (changeState < 0) {
                ChangesDropped += current2.Count;
                continue;
            }
            int num = current2.Chunk.X << 4;
            int num2 = current2.Chunk.Y << 4;
            int num3 = current2.StartIndex + current2.Count;
            for (int j = current2.StartIndex; j < num3; j++) {
                CellChangesMessage.CellChange cellChange = msg.Cells[j];
                int x = num + ((cellChange.Index >> 12) & 0xF);
                int y = cellChange.Index & 0xFF;
                int z = num2 + ((cellChange.Index >> 8) & 0xF);
                int value = MapContents(cellChange.Value);
                if (changeState < 1) {
                    if (!Buffer(current2.Chunk, new BufferedChange {
                        Stamp = stamp,
                        X = x,
                        Y = y,
                        Z = z,
                        Value = value
                    })) {
                        return;
                    }
                }
                else {
                    m_sink.ApplyCell(current2.Chunk, x, y, z, value);
                    CellsApplied++;
                    flag = true;
                }
            }
        }
        if (flag) {
            m_sink.EndCellBatch();
        }
        List<CellDataEntry>.Enumerator enumerator3 = msg.CellData.GetEnumerator();
        while (enumerator3.MoveNext()) {
            CellDataEntry current3 = enumerator3.Current;
            Point2 coords = new Point2(current3.Point.X >> 4, current3.Point.Z >> 4);
            int changeState2 = GetChangeState(coords, stamp);
            if (changeState2 > 0) {
                if (!StoreCellData(current3)) {
                    return;
                }
                m_sink.ApplyCellData(current3);
            }
            else if (changeState2 < 0) {
                ChangesDropped++;
            }
            else if (!Buffer(coords, new BufferedChange {
                Stamp = stamp,
                IsCellData = true,
                CellData = current3
            })) {
                return;
            }
        }
        List<Point2>.Enumerator enumerator4 = msg.Unloads.GetEnumerator();
        while (enumerator4.MoveNext()) {
            Unload(enumerator4.Current, stamp);
        }
    }

    private int GetChangeState(Point2 coords, int stamp) {
        if (m_appliedStamps.TryGetValue(coords, out var value) && m_sink.HasChunk(coords)) {
            if (stamp <= value) {
                return -1;
            }
            return 1;
        }
        return 0;
    }

    private bool Buffer(Point2 coords, BufferedChange change) {
        if (!m_buffered.TryGetValue(coords, out var value)) {
            value = new List<BufferedChange>();
            m_buffered.Add(coords, value);
        }
        if (value.Count >= 4096) {
            Violation($"More than {4096} changes buffered for chunk {coords}");
            return false;
        }
        if (m_bufferedTotal >= 262144) {
            Violation($"More than {262144} changes buffered");
            return false;
        }
        if (change.IsCellData && m_bufferedCellData >= 8192) {
            Violation($"More than {8192} cell data entries buffered");
            return false;
        }
        value.Add(change);
        m_bufferedTotal++;
        if (change.IsCellData) {
            m_bufferedCellData++;
        }
        return true;
    }

    private void Unload(Point2 coords, int stamp) {
        m_sink.QueueUnload(coords);
        m_unloadRecords[coords] = (stamp, m_time);
        m_appliedStamps.Remove(coords);
        int num = (m_storedCellData.TryGetValue(coords, out HashSet<(int, Point3)> value) ? value.Count : 0);
        m_storedCellDataCount -= num;
        m_storedCellData.Remove(coords);
        DropBuffered(coords);
        m_keysList.Clear();
        foreach (KeyValuePair<(Point2, int), Assembly> assembly in m_assemblies) {
            if (assembly.Key.Item1 == coords && assembly.Key.Item2 < stamp) {
                m_keysList.Add(assembly.Key);
            }
        }
        for (int i = 0; i < m_keysList.Count; i++) {
            (Point2, int) key = m_keysList[i];
            if (m_assemblies.TryGetValue(key, out var value2)) {
                m_incompleteBytes -= value2.ReceivedBytes;
                m_assemblies.Remove(key);
                ChunksDiscarded++;
            }
        }
    }

    private void DropBuffered(Point2 coords) {
        if (m_buffered.TryGetValue(coords, out var value)) {
            m_bufferedTotal -= value.Count;
            m_bufferedCellData -= CountCellData(value);
            m_buffered.Remove(coords);
        }
    }

    private bool StoreCellData(CellDataEntry entry) {
        Point2 key = new Point2(entry.Point.X >> 4, entry.Point.Z >> 4);
        m_storedCellData.TryGetValue(key, out HashSet<(int, Point3)> value);
        (int, Point3) item = (entry.Type, entry.Point);
        if (!entry.Present) {
            if (value != null && value.Remove(item)) {
                m_storedCellDataCount--;
                if (value.Count == 0) {
                    m_storedCellData.Remove(key);
                }
            }
        }
        else {
            if (value != null && value.Contains(item)) {
                return true;
            }
            if (m_storedCellDataCount >= 16384) {
                Violation($"More than {16384} cell data entries stored (at {entry.Point})");
                return false;
            }
            if (value == null) {
                value = new HashSet<(int, Point3)>();
                m_storedCellData.Add(key, value);
            }
            value.Add(item);
            m_storedCellDataCount++;
        }
        return true;
    }

    private static HashSet<(int Type, Point3 Point)> GetCellDataPoints(List<CellDataEntry> entries) {
        if (entries == null || entries.Count == 0) {
            return null;
        }
        HashSet<(int, Point3)> hashSet = null;
        for (int i = 0; i < entries.Count; i++) {
            CellDataEntry cellDataEntry = entries[i];
            (int, Point3) item = (cellDataEntry.Type, cellDataEntry.Point);
            if (cellDataEntry.Present) {
                if (hashSet == null) {
                    hashSet = new HashSet<(int, Point3)>();
                }
                hashSet.Add(item);
            }
            else {
                hashSet?.Remove(item);
            }
        }
        if (hashSet == null || hashSet.Count <= 0) {
            return null;
        }
        return hashSet;
    }

    private int GetStoredCellDataCount(Point2 coords) {
        if (!m_storedCellData.TryGetValue(coords, out HashSet<(int, Point3)> value)) {
            return 0;
        }
        return value.Count;
    }

    private void SetStoredCellData(Point2 coords, HashSet<(int Type, Point3 Point)> set) {
        int num = (m_storedCellData.TryGetValue(coords, out HashSet<(int, Point3)> value) ? value.Count : 0);
        m_storedCellDataCount -= num;
        if (set == null) {
            m_storedCellData.Remove(coords);
            return;
        }
        m_storedCellData[coords] = set;
        m_storedCellDataCount += set.Count;
    }

    private static int CountCellData(List<BufferedChange> list) {
        int num = 0;
        foreach (BufferedChange item in list) {
            if (item.IsCellData) {
                num++;
            }
        }
        return num;
    }

    private int MapContents(int value) {
        if (m_knownContents == null) {
            return value;
        }
        int num = Terrain.ExtractContents(value);
        if (num < m_knownContents.Length && m_knownContents[num]) {
            return value;
        }
        UnknownContentsCount++;
        return 0;
    }

    public void Update(double time) {
        if (m_disposed) {
            return;
        }
        m_time = time;
        DecodeJob decodeJob;
        while ((decodeJob = TakeResult()) != null) {
            ReleaseJob(decodeJob);
            if (!m_failed) {
                Apply(decodeJob);
            }
            else {
                decodeJob.ReturnArrays();
            }
        }
        if (m_failed) {
            return;
        }
        FeedDecodes();
        foreach (Assembly value in m_assemblies.Values) {
            if (double.IsNaN(value.LastPartTime)) {
                value.LastPartTime = time;
            }
            else if (time - value.LastPartTime > 30.0) {
                Violation($"Chunk {value.Coords} stamp {value.Stamp}: no part for {30.0} s ({value.ReceivedParts} of {value.PartsCount} parts)");
                return;
            }
        }
        if (m_unloadRecords.Count > 0) {
            m_coordsList.Clear();
            foreach (KeyValuePair<Point2, (int, double)> unloadRecord in m_unloadRecords) {
                if (double.IsNaN(unloadRecord.Value.Item2) || time - unloadRecord.Value.Item2 > 60.0) {
                    m_coordsList.Add(unloadRecord.Key);
                }
            }
            for (int i = 0; i < m_coordsList.Count; i++) {
                Point2 key = m_coordsList[i];
                (int, double) tuple = m_unloadRecords[key];
                if (double.IsNaN(tuple.Item2)) {
                    m_unloadRecords[key] = (tuple.Item1, time);
                }
                else {
                    m_unloadRecords.Remove(key);
                }
            }
        }
        UpdateCap();
    }

    public void RestartAssemblyTimers(double time) {
        m_time = time;
        foreach (Assembly value in m_assemblies.Values) {
            value.LastPartTime = time;
        }
        m_coordsList.Clear();
        m_coordsList.AddRange(m_unloadRecords.Keys);
        for (int i = 0; i < m_coordsList.Count; i++) {
            Point2 key = m_coordsList[i];
            (int, double) tuple = m_unloadRecords[key];
            m_unloadRecords[key] = (tuple.Item1, double.NaN);
        }
    }

    public void SetViewer(Vector2 viewer, int keepRadius) {
        m_hasViewer = true;
        m_viewer = viewer;
        if (keepRadius != m_keepRadius) {
            int chunksCap = GetChunksCap(keepRadius);
            if (m_keepRadius > 0 && chunksCap < m_cap) {
                m_oldCap = Math.Max(m_oldCap, m_cap);
                m_capShrinkTime = m_time;
            }
            m_keepRadius = keepRadius;
            m_cap = chunksCap;
            UpdateCap();
        }
    }

    private void UpdateCap() {
        if (m_oldCap > m_cap) {
            if (double.IsNaN(m_capShrinkTime)) {
                m_capShrinkTime = m_time;
            }
            if (m_appliedStamps.Count >= m_cap && (double.IsNaN(m_time) || !(m_time - m_capShrinkTime >= 60.0))) {
                return;
            }
        }
        m_oldCap = 0;
    }

    public bool IsAreaReady(Vector2 center, float radius) {
        int num = (int)Math.Floor((center.X - radius) / 16f);
        int num2 = (int)Math.Floor((center.X + radius) / 16f);
        int num3 = (int)Math.Floor((center.Y - radius) / 16f);
        int num4 = (int)Math.Floor((center.Y + radius) / 16f);
        for (int i = num; i <= num2; i++) {
            for (int j = num3; j <= num4; j++) {
                if (!m_sink.IsChunkAllocated(new Point2(i, j))) {
                    return false;
                }
            }
        }
        return true;
    }

    public int GetAppliedStamp(Point2 coords) {
        if (!m_appliedStamps.TryGetValue(coords, out var value)) {
            return -1;
        }
        return value;
    }

    public bool FillCheck(TerrainCheckMessage msg, int seq) {
        if (msg == null) {
            throw new ArgumentNullException("message");
        }
        msg.AppliedSeq = seq;
        msg.Entries.Clear();
        m_coordsList.Clear();
        m_coordsList.AddRange(m_appliedStamps.Keys);
        Vector2 viewer = m_viewer;
        m_coordsList.Sort((Point2 a, Point2 b) => {
            Vector2 chunkCenter = TerrainReplicator.GetChunkCenter(a);
            Vector2 chunkCenter2 = TerrainReplicator.GetChunkCenter(b);
            float num = (chunkCenter - viewer).Length();
            float value = (chunkCenter2 - viewer).Length();
            return num.CompareTo(value);
        });
        List<Point2>.Enumerator enumerator = m_coordsList.GetEnumerator();
        while (enumerator.MoveNext() && msg.Entries.Count < 64) {
            Point2 current = enumerator.Current;
            if (m_sink.HasChunk(current)) {
                List<TerrainCheckMessage.Entry> entries = msg.Entries;
                int appliedStamp = m_appliedStamps[current];
                ulong chunkHash = m_sink.GetChunkHash(current);
                entries.Add(new TerrainCheckMessage.Entry {
                    Coords = current,
                    AppliedStamp = appliedStamp,
                    Hash = chunkHash
                });
            }
        }
        return msg.Entries.Count > 0;
    }

    private void Apply(DecodeJob job) {
        if (job.Error != null) {
            job.ReturnArrays();
            Violation($"Chunk {job.Coords} stamp {job.Stamp} does not decode: {job.Error.Message}");
            return;
        }
        Point2 coords = job.Coords;
        if ((m_appliedStamps.TryGetValue(coords, out var value) && job.Stamp <= value) || (m_unloadRecords.TryGetValue(coords, out (int, double) value2) && job.Stamp < value2.Item1)) {
            job.ReturnArrays();
            ChunksDiscarded++;
            return;
        }
        bool flag = !m_appliedStamps.ContainsKey(coords);
        bool flag2 = m_hasViewer && m_keepRadius > 0 && (TerrainReplicator.GetChunkCenter(coords) - m_viewer).Length() > (float)(m_keepRadius + 128);
        UpdateCap();
        if (flag2 || (flag && m_appliedStamps.Count >= ChunksCap)) {
            job.ReturnArrays();
            DropBuffered(coords);
            ChunksDiscarded++;
            FarChunksCount++;
            string arg = (flag2 ? "too far" : ("over the chunk cap " + ChunksCap));
            Log.Warning($"Chunk {coords} not applied: {arg} (Net/Terrain)");
            if (FarChunksCount >= 16) {
                Violation($"{FarChunksCount} chunks too far or over the cap (last {coords})");
            }
            return;
        }
        HashSet<(int, Point3)> cellDataPoints = GetCellDataPoints(job.CellData);
        int storedCellDataCount = GetStoredCellDataCount(coords);
        int num = cellDataPoints?.Count ?? 0;
        if (m_storedCellDataCount - storedCellDataCount + num > 16384) {
            job.ReturnArrays();
            Violation($"Chunk {coords} stamp {job.Stamp}: more than {16384} cell data entries stored");
            return;
        }
        UnknownContentsCount += job.UnknownContents;
        m_sink.QueueChunk(coords, job.Cells, job.Shafts, job.CellData);
        SetStoredCellData(coords, cellDataPoints);
        job.Cells = null;
        job.Shafts = null;
        m_appliedStamps[coords] = job.Stamp;
        m_unloadRecords.Remove(coords);
        ChunksApplied++;
        if (!m_buffered.TryGetValue(coords, out var value3)) {
            return;
        }
        m_buffered.Remove(coords);
        m_bufferedTotal -= value3.Count;
        m_bufferedCellData -= CountCellData(value3);
        bool flag3 = false;
        for (int i = 0; i < value3.Count; i++) {
            BufferedChange bufferedChange = value3[i];
            if (bufferedChange.Stamp <= job.Stamp) {
                ChangesDropped++;
            }
            else if (bufferedChange.IsCellData) {
                if (!StoreCellData(bufferedChange.CellData)) {
                    return;
                }
                m_sink.ApplyCellData(bufferedChange.CellData);
            }
            else {
                m_sink.ApplyCell(coords, bufferedChange.X, bufferedChange.Y, bufferedChange.Z, bufferedChange.Value);
                CellsApplied++;
                flag3 = true;
            }
        }
        if (flag3) {
            m_sink.EndCellBatch();
        }
    }

    private void QueuePayload(Point2 coords, int stamp, byte[] payload) {
        if (m_payloadIndex.TryGetValue(coords, out var value)) {
            PayloadsSuperseded++;
            if (stamp <= value.Value.Stamp) {
                return;
            }
            m_payloadBytes -= value.Value.Payload.Length;
            m_payloads.Remove(value);
            m_payloadIndex.Remove(coords);
        }
        LinkedListNode<QueuedPayload> value2 = m_payloads.AddLast(new QueuedPayload {
            Payload = payload,
            Stamp = stamp,
            Coords = coords
        });
        m_payloadIndex.Add(coords, value2);
        m_payloadBytes += payload.Length;
        int count = m_payloads.Count;
        int chunksCap = ChunksCap;
        if (count > chunksCap * 2 || m_payloadBytes > 20971520) {
            Violation($"Decode backlog of {count} chunks, {m_payloadBytes} bytes (chunk {coords})");
        }
        else {
            FeedDecodes();
        }
    }

    private void FeedDecodes() {
        while (m_payloads.Count > 0 && !m_failed && !m_disposed) {
            QueuedPayload value = m_payloads.First.Value;
            if (m_fedStamps.ContainsKey(value.Coords)) {
                break;
            }
            long num = (long)value.Payload.Length + 263168L;
            if (m_jobsInFlight > 0 && (m_jobsInFlight >= 32 || m_jobBytesInFlight + num > 16777216)) {
                break;
            }
            m_payloads.RemoveFirst();
            m_payloadIndex.Remove(value.Coords);
            m_payloadBytes -= value.Payload.Length;
            if (IsSuperseded(value.Coords, value.Stamp)) {
                PayloadsSuperseded++;
                continue;
            }
            DecodeJob decodeJob = new DecodeJob {
                Coords = value.Coords,
                Stamp = value.Stamp,
                Payload = value.Payload,
                KnownContents = m_knownContents,
                RawBuffers = m_rawBuffers,
                Bytes = num,
                CellData = new List<CellDataEntry>()
            };
            m_jobsInFlight++;
            m_jobBytesInFlight += num;
            m_fedStamps.TryGetValue(decodeJob.Coords, out (int, int) value2);
            int num2;
            if (value2.Item2 > 0) {
                (num2, _) = value2;
            }
            else {
                num2 = int.MinValue;
            }
            int num3 = num2;
            if (decodeJob.Stamp > num3) {
                num3 = decodeJob.Stamp;
            }
            m_fedStamps[decodeJob.Coords] = (num3, value2.Item2 + 1);
            m_workers.Enqueue(decodeJob);
        }
    }

    private bool IsSuperseded(Point2 coords, int stamp) {
        if (m_appliedStamps.TryGetValue(coords, out var value) && stamp <= value) {
            return true;
        }
        if (m_unloadRecords.TryGetValue(coords, out (int, double) value2) && stamp < value2.Item1) {
            return true;
        }
        if (m_fedStamps.TryGetValue(coords, out (int, int) value3) && stamp <= value3.Item1) {
            return true;
        }
        return false;
    }

    private void ReleaseJob(DecodeJob job) {
        m_jobsInFlight--;
        m_jobBytesInFlight -= job.Bytes;
        if (m_fedStamps.TryGetValue(job.Coords, out (int, int) value)) {
            if (value.Item2 <= 1) {
                m_fedStamps.Remove(job.Coords);
            }
            else {
                m_fedStamps[job.Coords] = (value.Item1, value.Item2 - 1);
            }
        }
    }

    private DecodeJob TakeResult() {
        lock (m_resultsLock) {
            return (m_results.Count > 0) ? m_results.Dequeue() : null;
        }
    }

    private void RunJobs() {
        DecodeJob job;
        while (m_workers.TryDequeue(out job)) {
            try {
                job.Run();
            }
            catch (Exception ex) {
                job.Error = new InvalidOperationException(ex.GetType().Name + ": " + ex.Message);
            }
            lock (m_resultsLock) {
                if (!m_disposed) {
                    m_results.Enqueue(job);
                }
                else {
                    job.ReturnArrays();
                }
            }
        }
    }

    private void Violation(string detail) {
        if (!m_failed) {
            m_failed = true;
            FailureDetail = detail;
            Log.Warning($"Terrain violation from the server: {detail} (Net/Security)");
            m_protocolViolation(detail);
        }
    }

    public void Dispose() {
        if (m_disposed) {
            return;
        }
        lock (m_resultsLock) {
            m_disposed = true;
            while (m_results.Count > 0) {
                m_results.Dequeue().ReturnArrays();
            }
        }
        DecodeJob job;
        while (m_workers.TryDequeue(out job)) {
        }
        m_payloads.Clear();
        m_payloadIndex.Clear();
        m_payloadBytes = 0L;
        m_fedStamps.Clear();
        m_jobsInFlight = 0;
        m_jobBytesInFlight = 0L;
        m_assemblies.Clear();
        m_buffered.Clear();
        m_bufferedTotal = 0;
        m_bufferedCellData = 0;
        m_incompleteBytes = 0;
    }
}
