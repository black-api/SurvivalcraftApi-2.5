using System;
using System.Collections.Generic;
using System.Threading;
using Comms;
using Engine;

namespace Game;

public sealed class TerrainReplicator : IBulkSource, ITerrainListener, ITerrainChangeListener {
    public sealed class FlushChunk {
        public Point2 Coords;

        public readonly List<CellChangesMessage.CellChange> Cells = new List<CellChangesMessage.CellChange>();

        public readonly List<CellDataEntry> CellData = new List<CellDataEntry>();

        public readonly List<int> CellDataSizes = new List<int>();

        public int EntriesCount => Cells.Count + CellData.Count;
    }

    private sealed class ChangesBuilder {
        private const int SectionsHeaderBytes = 8;

        private readonly NetTransport m_transport;

        private NetworkClient m_client;

        private CellChangesMessage m_message;

        private int m_bodyBytes;

        private int m_groupIndex = -1;

        public int MessagesSent { get; private set; }

        public ChangesBuilder(NetTransport transport) {
            m_transport = transport;
        }

        public void Begin(NetworkClient client) {
            m_client = client;
            m_message = null;
            MessagesSent = 0;
        }

        public void AddDesign(CellChangesMessage.DesignUpdate update, int size) {
            bool forceSplit = m_message != null && m_message.DesignUpdates.Count >= 64;
            Prepare(size, forceSplit);
            m_message.DesignUpdates.Add(update);
            m_bodyBytes += size;
        }

        public void AddCell(Point2 chunk, CellChangesMessage.CellChange entry) {
            int value = entry.Value;
            int num = 2 + NetBundler.GetPackedSize((value & 0x3FF) | (value >>> 14 << 10));
            bool flag;
            if (m_message == null || m_groupIndex < 0) {
                flag = true;
            }
            else {
                CellChangeGroup cellChangeGroup = m_message.Groups[m_groupIndex];
                flag = cellChangeGroup.Chunk != chunk || cellChangeGroup.Count >= 4096;
            }
            int num2 = 2 + GetZigZagSize(chunk.X) + GetZigZagSize(chunk.Y);
            if (m_message != null && !m_message.IsEmpty) {
                int num3 = (flag ? num2 : 0);
                if (m_bodyBytes + num + num3 > 49152 || (flag && m_message.Groups.Count >= 1024)) {
                    Send();
                    flag = true;
                }
            }
            Prepare(0, forceSplit: false);
            if (flag) {
                m_message.Groups.Add(new CellChangeGroup {
                    Chunk = chunk,
                    StartIndex = m_message.Cells.Count,
                    Count = 0
                });
                m_groupIndex = m_message.Groups.Count - 1;
                m_bodyBytes += num2;
            }
            m_message.Cells.Add(entry);
            CellChangeGroup value2 = m_message.Groups[m_groupIndex];
            value2.Count++;
            m_message.Groups[m_groupIndex] = value2;
            m_bodyBytes += num;
        }

        public void AddCellData(CellDataEntry entry, int size) {
            bool forceSplit = m_message != null && m_message.CellData.Count >= 1024;
            Prepare(size, forceSplit);
            m_message.CellData.Add(entry);
            m_bodyBytes += size;
        }

        public void AddUnload(Point2 chunk) {
            int num = GetZigZagSize(chunk.X) + GetZigZagSize(chunk.Y);
            bool forceSplit = m_message != null && m_message.Unloads.Count >= 1024;
            Prepare(num, forceSplit);
            m_message.Unloads.Add(chunk);
            m_bodyBytes += num;
        }

        public void End() {
            if (m_message != null) {
                if (!m_message.IsEmpty) {
                    Send();
                }
                else {
                    MessageRegistry.Get(typeof(CellChangesMessage)).Return(m_message);
                }
            }
            m_client = null;
            m_message = null;
        }

        private void Prepare(int nextSize, bool forceSplit) {
            if (m_message != null && !m_message.IsEmpty && (forceSplit || m_bodyBytes + nextSize > 49152)) {
                Send();
            }
            if (m_message == null) {
                m_message = (CellChangesMessage)MessageRegistry.Get(typeof(CellChangesMessage)).Rent();
                m_bodyBytes = 8;
                m_groupIndex = -1;
            }
        }

        private void Send() {
            CellChangesMessage message = m_message;
            m_message = null;
            m_groupIndex = -1;
            m_transport.Send(m_client, message);
            MessagesSent++;
        }
    }

    private struct HashEntry {
        public TerrainChunk Chunk;

        public long Version;

        public ulong Hash;
    }

    private struct QueueItem {
        public Point2 Coords;

        public float Priority;
    }

    public const int BulkPriority = 50;

    private const int MaxBodyBytes = 49152;

    private const int MaxCellsPerFlushChunk = 1500;

    private const int MaxHeldPerChunk = 2560;

    private const int MaxHeldTotal = 196608;

    private const int MaxHashesCount = 4096;

    private const double CaptureRetryDelaySeconds = 5.0;

    private const float ResortDistanceThreshold = 8f;

    private const float ResortAngleDegrees = 45f;

    private static long m_versionCounter;

    private readonly ITerrainHost m_host;

    private readonly NetTransport m_transport;

    private int m_maxTerrainRadius;

    private readonly ChunkSnapshotCache m_cache;

    private readonly List<NetworkClient> m_clients = new List<NetworkClient>();

    private readonly NetworkClient[] m_slots = new NetworkClient[64];

    private readonly List<Point3> m_recordedCells = new List<Point3>();

    private readonly HashSet<Point3> m_recordedCellsSet = new HashSet<Point3>();

    private readonly List<(INetworkCellData Owner, Point3 Point)> m_recordedCellData = new List<(INetworkCellData, Point3)>();

    private readonly HashSet<(INetworkCellData Owner, Point3 Point)> m_recordedCellDataSet = new HashSet<(INetworkCellData, Point3)>();

    private readonly List<int> m_recordedDesigns = new List<int>();

    private readonly HashSet<int> m_recordedDesignsSet = new HashSet<int>();

    private readonly HashSet<Point2> m_unflushedChunks = new HashSet<Point2>();

    private readonly Dictionary<Point2, HashEntry> m_hashes = new Dictionary<Point2, HashEntry>();

    private readonly Dictionary<Point2, double> m_captureRetryTimes = new Dictionary<Point2, double>();

    private double m_lastCaptureFailureLog = double.NaN;

    private readonly Dictionary<Point2, FlushChunk> m_flushChunks = new Dictionary<Point2, FlushChunk>();

    private readonly List<FlushChunk> m_flushOrder = new List<FlushChunk>();

    private readonly List<CellChangesMessage.DesignUpdate> m_flushDesigns = new List<CellChangesMessage.DesignUpdate>();

    private readonly List<int> m_flushDesignSizes = new List<int>();

    private readonly ChangesBuilder m_builder;

    private readonly Writer m_scratch = new Writer();

    private readonly List<Point3> m_points = new List<Point3>();

    private readonly List<QueueItem> m_queueItems = new List<QueueItem>();

    private readonly List<Point2> m_coordsList = new List<Point2>();

    private readonly List<NetworkClient> m_peerClients = new List<NetworkClient>();

    private readonly List<NetworkClient> m_failedClients = new List<NetworkClient>();

    private int m_captureStart;

    private double m_time = double.NaN;

    public ITerrainHost Host => m_host;

    public int MaxTerrainRadius {
        get {
            return m_maxTerrainRadius;
        }
        set {
            if (value < 64 || value > 256) {
                throw new ArgumentOutOfRangeException("value");
            }
            if (value == m_maxTerrainRadius) {
                return;
            }
            m_maxTerrainRadius = value;
            foreach (NetworkClient client in m_clients) {
                if (client?.TerrainState is ClientTerrainState state) {
                    UpdateRadiiAndLocation(client, state, force: false);
                }
            }
        }
    }

    public ChunkSnapshotCache Cache => m_cache;

    public IReadOnlyList<NetworkClient> Clients => m_clients;

    public static long LastVersion => Interlocked.Read(in m_versionCounter);

    public long CaptureFailures { get; set; }

    public Func<NetworkClient, bool> SendFault { get; set; }

    public int RecordedCount => m_recordedCells.Count + m_recordedCellData.Count;

    public int Priority => 50;

    public string LastCheckSkipReasons { get; set; }

    public event Action<NetworkClient> SendFailed;

    public TerrainReplicator(ITerrainHost host, NetTransport transport, int maxTerrainRadius)
        : this(host, transport, maxTerrainRadius, new ChunkSnapshotCache()) {
    }

    public TerrainReplicator(ITerrainHost host, NetTransport transport, int maxTerrainRadius, ChunkSnapshotCache cache) {
        if (host == null) {
            throw new ArgumentNullException("host");
        }
        if (transport == null) {
            throw new ArgumentNullException("transport");
        }
        if (cache == null) {
            throw new ArgumentNullException("cache");
        }
        if (maxTerrainRadius < 64 || maxTerrainRadius > 256) {
            throw new ArgumentOutOfRangeException("maxTerrainRadius");
        }
        m_host = host;
        m_transport = transport;
        m_maxTerrainRadius = maxTerrainRadius;
        m_cache = cache;
        m_builder = new ChangesBuilder(transport);
    }

    private static ClientTerrainState GetState(NetworkClient client) {
        if (client == null) {
            return null;
        }
        return client.TerrainState as ClientTerrainState;
    }

    public static int ClampRequestedRadius(int radius) {
        return MathUtils.Clamp(radius, 64, 256);
    }

    public static int GetSendRadius(int requestedRadius, int maxRadius) {
        return Math.Min(ClampRequestedRadius(requestedRadius), maxRadius);
    }

    public static int GetKeepRadius(int requestedRadius, int maxRadius) {
        return GetSendRadius(requestedRadius, maxRadius) + 16;
    }

    public static float GetChunkDistance(Point2 coords, Vector2 center) {
        return (GetChunkCenter(coords) - center).Length();
    }

    public static Vector2 GetChunkCenter(Point2 coords) {
        return new Vector2(coords.X * 16 + 8, coords.Y * 16 + 8);
    }

    public static float GetPriority(Point2 coords, Vector2 center, Vector2 lookDir) {
        Vector2 v = GetChunkCenter(coords) - center;
        float num = v.Length();
        if (num <= 32f) {
            return num;
        }
        float val = Vector2.Dot(v, lookDir) / num;
        return num - Math.Max(val, 0f) * 24f;
    }

    public static Vector2 GetLookDirection(float yaw) {
        return new Vector2(0f - (float)Math.Sin(yaw), 0f - (float)Math.Cos(yaw));
    }

    public void AddClient(NetworkClient client, Vector3 position) {
        if (client == null) {
            throw new ArgumentNullException("client");
        }
        if (client.TerrainState != null) {
            throw new InvalidOperationException("Client " + client?.ToString() + " already has a terrain state.");
        }
        int num = Array.IndexOf(m_slots, null);
        if (num < 0) {
            throw new InvalidOperationException("No free terrain slot (" + 64 + ").");
        }
        if (client.RequestedRadius < 1) {
            client.RequestedRadius = ClampRequestedRadius(client.ViewDistance);
        }
        Vector3 vector = NetSerialization.ClampPosition(position);
        ClientTerrainState state = (ClientTerrainState)(client.TerrainState = new ClientTerrainState {
            Slot = num,
            Center = new Vector2(vector.X, vector.Z),
            LookXZ = GetLookDirection(0f),
            SortLook = GetLookDirection(0f)
        });
        m_slots[num] = client;
        m_clients.Add(client);
        UpdateRadiiAndLocation(client, state, force: false);
    }

    public void RemoveClient(NetworkClient client) {
        ClientTerrainState state = GetState(client);
        if (state != null) {
            if (state.HasLocation) {
                m_host.RemoveRemoteLocation(state.Slot + 1000);
            }
            int slot = state.Slot;
            if (slot >= 0 && slot < m_slots.Length && m_slots[slot] == client) {
                m_slots[slot] = null;
            }
            m_clients.Remove(client);
            client.TerrainState = null;
        }
    }

    public void RemoveAllClients() {
        NetworkClient[] array = m_clients.ToArray();
        for (int i = 0; i < array.Length; i++) {
            RemoveClient(array[i]);
        }
    }

    public void SetCenter(NetworkClient client, Vector3 position, float yaw, bool updateNow) {
        ClientTerrainState state = GetState(client);
        if (state != null && !float.IsNaN(position.X) && !float.IsInfinity(position.X) && !float.IsNaN(position.Z) && !float.IsInfinity(position.Z)) {
            Vector3 vector = NetSerialization.ClampPosition(position);
            state.Center = new Vector2(vector.X, vector.Z);
            if (!float.IsNaN(yaw) && !float.IsInfinity(yaw)) {
                state.LookXZ = GetLookDirection(yaw);
            }
            if (updateNow) {
                UpdateRadiiAndLocation(client, state, force: true);
            }
        }
    }

    public bool IsChunkSent(NetworkClient client, Point2 coords) {
        ClientTerrainState state = GetState(client);
        if (state == null || !state.Held.Contains(coords)) {
            return false;
        }
        return !IsWaitingInReady(state, coords);
    }

    public float GetSentFraction(NetworkClient client, Vector3 position, float radius) {
        ClientTerrainState state = GetState(client);
        if (state == null) {
            return 0f;
        }
        int num = (int)Math.Floor((position.X - radius) / 16f);
        int num2 = (int)Math.Floor((position.X + radius) / 16f);
        int num3 = (int)Math.Floor((position.Z - radius) / 16f);
        int num4 = (int)Math.Floor((position.Z + radius) / 16f);
        int num5 = 0;
        int num6 = 0;
        for (int i = num; i <= num2; i++) {
            for (int j = num3; j <= num4; j++) {
                num5++;
                Point2 point = new Point2(i, j);
                if (state.Held.Contains(point) && !IsWaitingInReady(state, point)) {
                    num6++;
                }
            }
        }
        if (num5 <= 0) {
            return 1f;
        }
        return (float)num6 / (float)num5;
    }

    public float GetServerFraction(Vector3 position, float radius) {
        Terrain terrain = m_host.Terrain;
        if (terrain == null) {
            return 0f;
        }
        int num = (int)Math.Floor((position.X - radius) / 16f);
        int num2 = (int)Math.Floor((position.X + radius) / 16f);
        int num3 = (int)Math.Floor((position.Z - radius) / 16f);
        int num4 = (int)Math.Floor((position.Z + radius) / 16f);
        int num5 = 0;
        int num6 = 0;
        for (int i = num; i <= num2; i++) {
            for (int j = num3; j <= num4; j++) {
                if ((GetChunkCenter(new Point2(i, j)) - new Vector2(position.X, position.Z)).Length() <= radius) {
                    num5++;
                    TerrainChunk chunkAtCoords = terrain.GetChunkAtCoords(i, j);
                    if (chunkAtCoords != null && chunkAtCoords.State >= TerrainChunkState.InvalidLight) {
                        num6++;
                    }
                }
            }
        }
        if (num5 <= 0) {
            return 1f;
        }
        return (float)num6 / (float)num5;
    }

    public static float GetLocationDistance(float keepRadius) {
        return MathF.Max(keepRadius + 8f, 80f);
    }

    private static bool IsWaitingInReady(ClientTerrainState state, Point2 coords) {
        foreach (ClientTerrainState.ReadyChunk item in state.Ready) {
            if (item.Coords == coords) {
                return true;
            }
        }
        return false;
    }

    public void SetRequestedRadius(NetworkClient client, int radius) {
        if (client == null) {
            throw new ArgumentNullException("client");
        }
        client.RequestedRadius = ClampRequestedRadius(radius);
    }

    public void Tick(double time) {
        m_time = time;
        RemoveLeftClients();
        List<NetworkClient>.Enumerator enumerator = m_clients.GetEnumerator();
        while (enumerator.MoveNext()) {
            NetworkClient current = enumerator.Current;
            ClientTerrainState state = GetState(current);
            if (state.FreedWhileHeldUnlogged > 0) {
                state.FreedWhileHeldUnlogged = 0;
            }
            ExpireInFlight(state, time);
            DropFailedCaptures(state);
            if (current.RateLimits is ClientRateLimits clientRateLimits && clientRateLimits.TryTakePendingTerrainSettings(time, out var requestedRadius)) {
                SetRequestedRadius(current, requestedRadius);
            }
            if (IsStreaming(current)) {
                UpdateRadiiAndLocation(current, state, force: false);
                if (NeedsResort(state)) {
                    RebuildQueue(state);
                }
                UnloadBeyondKeepRadius(state);
                state.TickedCenter = state.Center;
                state.HasTicked = true;
            }
        }
        Flush();
        Capture();
        if (m_failedClients.Count <= 0) {
            return;
        }
        NetworkClient[] array = m_failedClients.ToArray();
        m_failedClients.Clear();
        Action<NetworkClient> action;
        if ((action = SendFailed) != null) {
            for (int i = 0; i < array.Length; i++) {
                action(array[i]);
            }
        }
    }

    private static bool IsStreaming(NetworkClient client) {
        if (client.State != ServerJoinState.Spawning) {
            return client.State == ServerJoinState.Playing;
        }
        return true;
    }

    private void UpdateRadiiAndLocation(NetworkClient client, ClientTerrainState state, bool force) {
        int sendRadius = GetSendRadius(client.RequestedRadius, m_maxTerrainRadius);
        bool flag = sendRadius != state.AppliedSendRadius;
        if (flag) {
            state.AppliedSendRadius = sendRadius;
            state.SendRadius = sendRadius;
            state.KeepRadius = (float)sendRadius + 16f;
            state.QueueDirty = true;
        }
        if ((force | flag) || !state.HasLocation || (state.Center - state.LocationCenter).Length() > 8f) {
            if (IsStreaming(client)) {
                UnloadBeyondKeepRadius(state);
            }
            float locationDistance = GetLocationDistance(state.KeepRadius);
            m_host.SetRemoteLocation(state.Slot + 1000, new Vector2(state.Center.X, state.Center.Y), locationDistance);
            state.LocationCenter = state.Center;
            state.HasLocation = true;
        }
    }

    private static bool NeedsResort(ClientTerrainState state) {
        if (state.QueueDirty || (state.Center - state.SortCenter).Length() > 8f) {
            return true;
        }
        return Vector2.Dot(state.LookXZ, state.SortLook) < (float)Math.Cos(MathUtils.DegToRad(45f));
    }

    private void RebuildQueue(ClientTerrainState state) {
        Vector2 center = state.Center;
        float sendRadius = state.SendRadius;
        int num = (int)Math.Floor((center.X - sendRadius) / 16f);
        int num2 = (int)Math.Floor((center.X + sendRadius) / 16f);
        int num3 = (int)Math.Floor((center.Y - sendRadius) / 16f);
        int num4 = (int)Math.Floor((center.Y + sendRadius) / 16f);
        m_queueItems.Clear();
        for (int i = num; i <= num2; i++) {
            for (int j = num3; j <= num4; j++) {
                Point2 point = new Point2(i, j);
                if ((GetChunkCenter(point) - center).Length() <= sendRadius && !state.Held.Contains(point)) {
                    float priority = GetPriority(point, center, state.LookXZ);
                    m_queueItems.Add(new QueueItem {
                        Coords = point,
                        Priority = priority
                    });
                }
            }
        }
        m_queueItems.Sort((QueueItem a, QueueItem b) => {
            int num6 = a.Priority.CompareTo(b.Priority);
            if (num6 == 0) {
                num6 = a.Coords.X.CompareTo(b.Coords.X);
            }
            if (num6 == 0) {
                num6 = a.Coords.Y.CompareTo(b.Coords.Y);
            }
            return num6;
        });
        state.Queue.Clear();
        for (int num5 = 0; num5 < m_queueItems.Count; num5++) {
            state.Queue.Add(m_queueItems[num5].Coords);
        }
        state.SortCenter = center;
        state.SortLook = state.LookXZ;
        state.QueueDirty = false;
    }

    private void UnloadBeyondKeepRadius(ClientTerrainState state) {
        m_coordsList.Clear();
        foreach (Point2 item in state.Held) {
            if ((GetChunkCenter(item) - state.Center).Length() > state.KeepRadius) {
                m_coordsList.Add(item);
            }
        }
        List<Point2>.Enumerator enumerator2 = m_coordsList.GetEnumerator();
        while (enumerator2.MoveNext()) {
            Point2 current2 = enumerator2.Current;
            state.ReadyDroppedBeyondKeep = (int)(state.statsReadyDroppedBeyondKeep += DropHeld(state, current2, addUnload: false));
            state.ChunksUnloaded = (int)(++state.statsChunksUnloaded);
        }
    }

    private void ExpireInFlight(ClientTerrainState state, double time) {
        if (state.InFlightUntil.Count == 0) {
            return;
        }
        m_coordsList.Clear();
        foreach (KeyValuePair<Point2, double> item in state.InFlightUntil) {
            if (item.Value <= time) {
                m_coordsList.Add(item.Key);
            }
        }
        for (int i = 0; i < m_coordsList.Count; i++) {
            Point2 key = m_coordsList[i];
            state.InFlightUntil.Remove(key);
            if (state.ChangesSinceCapture.TryGetValue(key, out var value)) {
                state.InFlightChangesTotal -= value;
                state.ChangesSinceCapture.Remove(key);
            }
        }
    }

    private void DropFailedCaptures(ClientTerrainState state) {
        for (int num = state.Ready.Count - 1; num >= 0; num--) {
            ClientTerrainState.ReadyChunk readyChunk = state.Ready[num];
            if (readyChunk.Entry.IsFailed) {
                m_captureRetryTimes[readyChunk.Coords] = m_time + 5.0;
                CaptureFailures++;
                if (double.IsNaN(m_lastCaptureFailureLog) || m_time - m_lastCaptureFailureLog >= 5.0) {
                    Log.Error($"Chunk {readyChunk.Coords} capture failed: {readyChunk.Entry.Error} ({CaptureFailures} failures so far) (Net/Terrain)");
                    m_lastCaptureFailureLog = m_time;
                }
                m_cache.Remove(readyChunk.Coords);
                DropHeld(state, readyChunk.Coords, addUnload: false);
                if (state.Queue.Count == 0 || !state.Queue.Contains(readyChunk.Coords)) {
                    state.Queue.Add(readyChunk.Coords);
                }
                if (state.Ready.Count < num) {
                    num = state.Ready.Count;
                }
            }
        }
    }

    private static int DropHeld(ClientTerrainState state, Point2 coords, bool addUnload) {
        int num = 0;
        for (int num2 = state.Ready.Count - 1; num2 >= 0; num2--) {
            if (state.Ready[num2].Coords == coords) {
                state.Ready.RemoveAt(num2);
                num++;
            }
        }
        state.ReadyDropped = (int)(state.statsReadyDropped += num);
        state.Held.Remove(coords);
        state.LastChangeSeq.Remove(coords);
        state.CaptureStamp.Remove(coords);
        if (state.ChangesSinceCapture.TryGetValue(coords, out var value)) {
            state.InFlightChangesTotal -= value;
            state.ChangesSinceCapture.Remove(coords);
        }
        state.InFlightUntil.Remove(coords);
        state.Pending.DropChunk(coords);
        if (addUnload) {
            state.Queue.Remove(coords);
            state.Queue.Insert(0, coords);
        }
        return num;
    }

    public void FlushChanges() {
        RemoveLeftClients();
        Flush();
    }

    private void RemoveLeftClients() {
        for (int num = m_clients.Count - 1; num >= 0; num--) {
            NetworkClient networkClient = m_clients[num];
            if (networkClient.State == ServerJoinState.Leaving || networkClient.Bundler.IsForgotten) {
                RemoveClient(networkClient);
            }
        }
    }

    private void Flush() {
        BuildFlushChunks();
        BuildFlushDesigns();
        m_recordedCells.Clear();
        m_recordedCellsSet.Clear();
        m_recordedCellData.Clear();
        m_recordedCellDataSet.Clear();
        m_recordedDesigns.Clear();
        m_recordedDesignsSet.Clear();
        m_unflushedChunks.Clear();
        List<FlushChunk>.Enumerator enumerator = m_flushOrder.GetEnumerator();
        while (enumerator.MoveNext()) {
            FlushChunk current = enumerator.Current;
            int entriesCount = current.EntriesCount;
            List<NetworkClient>.Enumerator enumerator2 = m_clients.GetEnumerator();
            while (enumerator2.MoveNext()) {
                ClientTerrainState state = GetState(enumerator2.Current);
                if (!state.Held.Contains(current.Coords)) {
                    continue;
                }
                if (entriesCount <= 1500) {
                    if (state.ChangesSinceCapture.TryGetValue(current.Coords, out var value)) {
                        if (value + entriesCount > 2560 || state.InFlightChangesTotal + entriesCount > 196608) {
                            DropHeld(state, current.Coords, addUnload: true);
                            state.InFlightDrops = (int)(++state.statsInFlightDrops);
                            continue;
                        }
                        state.ChangesSinceCapture[current.Coords] = value + entriesCount;
                        state.InFlightChangesTotal += entriesCount;
                    }
                    state.Pending.Chunks.Add(current);
                }
                else {
                    DropHeld(state, current.Coords, addUnload: true);
                    state.ResendDrops = (int)(++state.statsResendDrops);
                }
            }
        }
        bool flag = m_flushDesigns.Count > 0;
        List<NetworkClient>.Enumerator enumerator3 = m_clients.GetEnumerator();
        while (enumerator3.MoveNext()) {
            NetworkClient current2 = enumerator3.Current;
            ClientTerrainState state2 = GetState(current2);
            bool flag2 = flag && ReceivesDesigns(current2);
            if (flag2 || !state2.Pending.IsEmpty) {
                SendChanges(current2, state2, flag2);
            }
            state2.Pending.Clear();
        }
        if (flag) {
            List<NetworkClient> serverClients = GetServerClients();
            List<NetworkClient>.Enumerator enumerator4 = serverClients.GetEnumerator();
            while (enumerator4.MoveNext()) {
                NetworkClient current3 = enumerator4.Current;
                if (current3.TerrainState == null && ReceivesDesigns(current3)) {
                    SendChanges(current3, null, sendDesigns: true);
                }
            }
        }
        m_flushChunks.Clear();
        m_flushOrder.Clear();
        m_flushDesigns.Clear();
        m_flushDesignSizes.Clear();
    }

    private static bool ReceivesDesigns(NetworkClient client) {
        ServerJoinState state = client.State;
        if (state < ServerJoinState.SendingSnapshot) {
            return false;
        }
        if (state == ServerJoinState.Leaving) {
            return false;
        }
        return !client.Bundler.IsForgotten;
    }

    private void BuildFlushChunks() {
        if (m_clients.Count == 0) {
            return;
        }
        Terrain terrain = m_host.Terrain;
        for (int i = 0; i < m_recordedCells.Count; i++) {
            Point3 point = m_recordedCells[i];
            TerrainChunk chunkAtCell = terrain.GetChunkAtCell(point.X, point.Z);
            if (chunkAtCell != null) {
                int value = chunkAtCell.GetCellValueFast(point.X & 0xF, point.Y, point.Z & 0xF) & -15361;
                GetFlushChunk(chunkAtCell.Coords).Cells.Add(new CellChangesMessage.CellChange {
                    Index = CellChangesMessage.PackIndex(point.X, point.Y, point.Z),
                    Value = value
                });
            }
        }
        for (int j = 0; j < m_recordedCellData.Count; j++) {
            (INetworkCellData, Point3) tuple = m_recordedCellData[j];
            TerrainChunk chunkAtCell2 = terrain.GetChunkAtCell(tuple.Item2.X, tuple.Item2.Z);
            if (chunkAtCell2 != null && TryGetCellDataEntry(tuple.Item1, tuple.Item2, allowRemoval: true, out var entry, out var size)) {
                FlushChunk flushChunk = GetFlushChunk(chunkAtCell2.Coords);
                flushChunk.CellData.Add(entry);
                flushChunk.CellDataSizes.Add(size);
            }
        }
    }

    private FlushChunk GetFlushChunk(Point2 coords) {
        if (!m_flushChunks.TryGetValue(coords, out var value)) {
            value = new FlushChunk {
                Coords = coords
            };
            m_flushChunks.Add(coords, value);
            m_flushOrder.Add(value);
        }
        return value;
    }

    private void BuildFlushDesigns() {
        for (int i = 0; i < m_recordedDesigns.Count; i++) {
            int num = m_recordedDesigns[i];
            try {
                CellChangesMessage.DesignUpdate item = new CellChangesMessage.DesignUpdate {
                    Index = num
                };
                if (m_host.TryGetDesignRecord(num, out var record)) {
                    item.Present = true;
                    item.Record = record;
                }
                m_scratch.Length = 0;
                m_scratch.WritePackedInt32(item.Index);
                m_scratch.WriteByte(item.Present ? ((byte)1) : ((byte)0));
                if (item.Present) {
                    item.Record.Write(m_scratch);
                }
                m_flushDesigns.Add(item);
                m_flushDesignSizes.Add(m_scratch.Length);
            }
            catch (Exception ex) {
                Log.Error($"Furniture design {num} not sent: {ex.Message} (Net/Terrain)");
            }
        }
    }

    private bool TryGetCellDataEntry(INetworkCellData owner, Point3 point, bool allowRemoval, out CellDataEntry entry, out int size) {
        try {
            entry = owner.GetEntry(point);
            size = 0;
            if (entry.Present || allowRemoval) {
                m_scratch.Length = 0;
                entry.Write(m_scratch);
                size = m_scratch.Length;
                goto IL_0088;
            }
        }
        catch (Exception ex) {
            Log.Error($"Cell data at {point} not sent: {ex.Message} (Net/Terrain)");
            entry = default;
            size = 0;
        }
        return false;
        IL_0088:
        return true;
    }

    private void SendChanges(NetworkClient client, ClientTerrainState state, bool sendDesigns) {
        try {
            Func<NetworkClient, bool> sendFault;
            if ((sendFault = SendFault) != null && sendFault(client)) {
                throw new InvalidOperationException("Test send fault.");
            }
            m_builder.Begin(client);
            if (sendDesigns) {
                for (int i = 0; i < m_flushDesigns.Count; i++) {
                    m_builder.AddDesign(m_flushDesigns[i], m_flushDesignSizes[i]);
                }
            }
            if (state != null) {
                List<FlushChunk>.Enumerator enumerator = state.Pending.Chunks.GetEnumerator();
                while (enumerator.MoveNext()) {
                    FlushChunk current = enumerator.Current;
                    List<CellChangesMessage.CellChange>.Enumerator enumerator2 = current.Cells.GetEnumerator();
                    while (enumerator2.MoveNext()) {
                        m_builder.AddCell(current.Coords, enumerator2.Current);
                    }
                    state.CellsSent = (int)(state.statsCellsSent += current.Cells.Count);
                }
                List<FlushChunk>.Enumerator enumerator3 = state.Pending.Chunks.GetEnumerator();
                while (enumerator3.MoveNext()) {
                    FlushChunk current2 = enumerator3.Current;
                    for (int j = 0; j < current2.CellData.Count; j++) {
                        m_builder.AddCellData(current2.CellData[j], current2.CellDataSizes[j]);
                    }
                    state.CellDataSent = (int)(state.statsCellDataSent += current2.CellData.Count);
                }
                List<Point2>.Enumerator enumerator4 = state.Pending.Unloads.GetEnumerator();
                while (enumerator4.MoveNext()) {
                    m_builder.AddUnload(enumerator4.Current);
                }
            }
            m_builder.End();
            if (state != null) {
                state.MessagesSent = (int)(state.statsMessagesSent += m_builder.MessagesSent);
                int orderedSeqSent = client.Bundler.OrderedSeqSent;
                List<FlushChunk>.Enumerator enumerator5 = state.Pending.Chunks.GetEnumerator();
                while (enumerator5.MoveNext()) {
                    state.LastChangeSeq[enumerator5.Current.Coords] = orderedSeqSent;
                }
            }
        }
        catch (Exception arg) {
            Log.Error($"Changes for {client} not sent, ending its session: {arg} (Net/Terrain)");
            if (!m_failedClients.Contains(client)) {
                m_failedClients.Add(client);
            }
        }
    }

    private List<NetworkClient> GetServerClients() {
        m_peerClients.Clear();
        try {
            foreach (PeerData peer in m_transport.Peer.Peers) {
                if (peer.Tag is NetworkClient item) {
                    m_peerClients.Add(item);
                }
            }
        }
        catch (Exception) {
        }
        return m_peerClients;
    }

    private void Capture() {
        int count = m_clients.Count;
        if (count == 0) {
            return;
        }
        int num = m_captureStart % count;
        m_captureStart = (num + 1) % count;
        int num2 = 0;
        bool flag;
        do {
            flag = false;
            for (int i = 0; i < count; i++) {
                if (num2 >= 16) {
                    break;
                }
                NetworkClient networkClient = m_clients[(num + i) % count];
                ClientTerrainState state = GetState(networkClient);
                if (IsStreaming(networkClient) && !networkClient.Bundler.HasProtocolError) {
                    int window = m_transport.GetBudget(networkClient).GetWindow(networkClient.PeerData.Ping);
                    if (state.Ready.Count < window && TryCapture(networkClient, state)) {
                        num2++;
                        flag = true;
                    }
                }
            }
        }
        while (flag && num2 < 16);
    }

    private bool TryCapture(NetworkClient client, ClientTerrainState state) {
        for (int i = 0; i < state.Queue.Count; i++) {
            Point2 point = state.Queue[i];
            if (state.Held.Contains(point) || (GetChunkCenter(point) - state.Center).Length() > state.KeepRadius) {
                state.Queue.RemoveAt(i);
                i--;
                continue;
            }
            TerrainChunk chunkAtCoords = m_host.Terrain.GetChunkAtCoords(point.X, point.Y);
            if (chunkAtCoords == null || !m_host.IsSendable(chunkAtCoords)) {
                continue;
            }
            if (m_captureRetryTimes.TryGetValue(point, out var value)) {
                if (m_time < value) {
                    continue;
                }
                m_captureRetryTimes.Remove(point);
            }
            ChunkSnapshotCache.Entry entry = m_cache.TryGet(chunkAtCoords);
            if (entry == null) {
                if (m_cache.PendingBuilds >= 16) {
                    return false;
                }
                List<CellDataEntry> chunkCellData = GetChunkCellData(chunkAtCoords);
                entry = m_cache.Capture(chunkAtCoords, chunkCellData);
            }
            state.Queue.RemoveAt(i);
            int num = client.Bundler.CloseOrderedBundle();
            state.Ready.Add(new ClientTerrainState.ReadyChunk {
                Coords = point,
                Stamp = num,
                Entry = entry
            });
            state.CaptureStamp[point] = num;
            state.ChangesSinceCapture[point] = 0;
            state.InFlightUntil.Remove(point);
            state.Held.Add(point);
            state.ChunksCaptured = (int)(++state.statsChunksCaptured);
            return true;
        }
        return false;
    }

    private List<CellDataEntry> GetChunkCellData(TerrainChunk chunk) {
        List<CellDataEntry> list = new List<CellDataEntry>();
        int num = 0;
        foreach (INetworkCellData cellDataOwner in m_host.CellDataOwners) {
            m_points.Clear();
            cellDataOwner.GetPointsInChunk(chunk.Coords, m_points);
            for (int i = 0; i < m_points.Count; i++) {
                if (TryGetCellDataEntry(cellDataOwner, m_points[i], allowRemoval: false, out var entry, out var _)) {
                    if (list.Count < 4096) {
                        list.Add(entry);
                    }
                    else {
                        num++;
                    }
                }
            }
        }
        if (num > 0) {
            Log.Warning($"Chunk {chunk.Coords}: {num} cell data entries beyond {4096} not sent (Net/Terrain)");
        }
        return list;
    }

    public bool HasData(NetworkClient client) {
        ClientTerrainState state = GetState(client);
        if (state == null || state.Ready.Count == 0) {
            return false;
        }
        return state.Ready[0].Entry.IsBuilt;
    }

    public bool TryTakeBulk(NetBundler bundler, int budgetBytes, out MessageInfo info, out byte[] payload, out int length) {
        Message message = TakeNext(bundler.Remote?.Tag as NetworkClient, budgetBytes);
        if (message == null) {
            info = null;
            payload = null;
            length = 0;
            return false;
        }
        info = MessageRegistry.Get(typeof(ChunkDataMessage));
        m_scratch.Length = 0;
        message.Write(m_scratch);
        payload = m_scratch.GetBytes();
        length = payload.Length;
        info.Return(message);
        return true;
    }

    public Message TakeNext(NetworkClient client, int budgetBytes) {
        ClientTerrainState state = GetState(client);
        if (state == null || state.Ready.Count == 0) {
            return null;
        }
        ClientTerrainState.ReadyChunk readyChunk = state.Ready[0];
        if (!readyChunk.Entry.IsBuilt) {
            return null;
        }
        readyChunk = state.Ready[0];
        byte[] array = (readyChunk.Entry.IsBuilt ? readyChunk.Entry.Payload : null);
        int num = array.Length;
        int num2 = (num + 61440 - 1) / 61440;
        ChunkDataMessage chunkDataMessage = (ChunkDataMessage)MessageRegistry.Get(typeof(ChunkDataMessage)).Rent();
        chunkDataMessage.Coords = readyChunk.Coords;
        chunkDataMessage.Stamp = readyChunk.Stamp;
        chunkDataMessage.PartIndex = readyChunk.NextPart;
        chunkDataMessage.PartsCount = num2;
        chunkDataMessage.TotalPayloadBytes = num;
        chunkDataMessage.Data = array;
        chunkDataMessage.DataOffset = readyChunk.NextPart * 61440;
        chunkDataMessage.DataCount = ChunkDataMessage.GetPartSize(num, readyChunk.NextPart);
        readyChunk.NextPart++;
        state.PartsSent = (int)(++state.statsPartsSent);
        if (readyChunk.NextPart >= num2) {
            state.Ready.RemoveAt(0);
            state.ChunksSent = (int)(++state.statsChunksSent);
            if (state.ChangesSinceCapture.ContainsKey(readyChunk.Coords)) {
                double num3 = m_time;
                if (double.IsNaN(num3)) {
                    num3 = m_transport.Clock();
                }
                state.InFlightUntil[readyChunk.Coords] = num3 + 2.0 + (double)client.PeerData.Ping * 2.0;
            }
        }
        return chunkDataMessage;
    }

    private static long NextVersion() {
        return Interlocked.Increment(ref m_versionCounter);
    }

    public void OnCellWritten(TerrainChunk chunk, int x, int y, int z) {
        chunk.Version = NextVersion();
        if (m_clients.Count != 0) {
            Point3 item = new Point3(x, y, z);
            if (m_recordedCellsSet.Add(item)) {
                m_recordedCells.Add(item);
            }
            m_unflushedChunks.Add(chunk.Coords);
        }
    }

    public void OnCellDataChanged(INetworkCellData owner, Point3 point) {
        if (owner == null) {
            return;
        }
        TerrainChunk chunkAtCell = m_host.Terrain.GetChunkAtCell(point.X, point.Z);
        if (chunkAtCell == null) {
            return;
        }
        chunkAtCell.Version = NextVersion();
        if (m_clients.Count != 0) {
            (INetworkCellData, Point3) item = (owner, point);
            if (m_recordedCellDataSet.Add(item)) {
                m_recordedCellData.Add(item);
            }
            m_unflushedChunks.Add(chunkAtCell.Coords);
        }
    }

    public void OnDesignChanged(int index) {
        if ((uint)index <= 1023u && m_recordedDesignsSet.Add(index)) {
            m_recordedDesigns.Add(index);
        }
    }

    public void OnChunkFreeing(TerrainChunk chunk) {
        m_cache.Remove(chunk.Coords);
        m_hashes.Remove(chunk.Coords);
        m_captureRetryTimes.Remove(chunk.Coords);
        for (int i = 0; i < m_clients.Count; i++) {
            ClientTerrainState state = GetState(m_clients[i]);
            if (state.Held.Contains(chunk.Coords)) {
                state.ChunksFreedWhileHeld = (int)(++state.statsChunksFreedWhileHeld);
                state.FreedWhileHeldUnlogged++;
                bool addUnload = (GetChunkCenter(chunk.Coords) - state.Center).Length() <= state.KeepRadius;
                DropHeld(state, chunk.Coords, addUnload);
                state.ChunksUnloaded = (int)(++state.statsChunksUnloaded);
            }
        }
    }

    public TerrainCheckResultMessage Check(NetworkClient client, TerrainCheckMessage msg) {
        if (msg == null) {
            throw new ArgumentNullException("request");
        }
        TerrainCheckResultMessage terrainCheckResultMessage = (TerrainCheckResultMessage)MessageRegistry.Get(typeof(TerrainCheckResultMessage)).Rent();
        ClientTerrainState state = GetState(client);
        List<string> list = new List<string>();
        List<TerrainCheckMessage.Entry>.Enumerator enumerator = msg.Entries.GetEnumerator();
        while (enumerator.MoveNext()) {
            TerrainCheckMessage.Entry current = enumerator.Current;
            string checkSkipReason = GetCheckSkipReason(state, current, msg.AppliedSeq);
            if (checkSkipReason != null) {
                terrainCheckResultMessage.Skipped++;
                if (list.Count < 4) {
                    list.Add(current.Coords.ToString() + " " + checkSkipReason);
                }
                continue;
            }
            TerrainChunk chunkAtCoords = m_host.Terrain.GetChunkAtCoords(current.Coords.X, current.Coords.Y);
            if (chunkAtCoords == null) {
                terrainCheckResultMessage.Skipped++;
                if (list.Count < 4) {
                    list.Add(current.Coords.ToString() + " not on the server");
                }
            }
            else {
                terrainCheckResultMessage.Checked++;
                if (GetChunkHash(chunkAtCoords) == current.Hash) {
                    terrainCheckResultMessage.Equal++;
                }
                else {
                    terrainCheckResultMessage.Differing.Add(current.Coords);
                }
            }
        }
        LastCheckSkipReasons = ((list.Count > 0) ? (string.Join("; ", list) + ((terrainCheckResultMessage.Skipped > list.Count) ? "; ..." : "")) : null);
        if (terrainCheckResultMessage.Differing.Count == 0) {
            string text = ((list.Count > 0) ? (": " + string.Join("; ", list)) : "");
            Log.Information($"Terrain check of {client}: {terrainCheckResultMessage.Equal} equal, {terrainCheckResultMessage.Skipped} skipped{text} (Net/Desync)");
        }
        else {
            Log.Warning($"Terrain check of {client}: {terrainCheckResultMessage.Differing.Count} of {terrainCheckResultMessage.Checked} chunks differ: {string.Join(" ", terrainCheckResultMessage.Differing)} (Net/Desync)");
        }
        return terrainCheckResultMessage;
    }

    private string GetCheckSkipReason(ClientTerrainState state, TerrainCheckMessage.Entry entry, int seq) {
        if (state == null) {
            return "not streaming";
        }
        if (!state.Held.Contains(entry.Coords)) {
            return "not held";
        }
        if (!state.CaptureStamp.TryGetValue(entry.Coords, out var value)) {
            return "no capture";
        }
        if (value != entry.AppliedStamp) {
            return $"stamp {value}, the client applied {entry.AppliedStamp}";
        }
        if (state.LastChangeSeq.TryGetValue(entry.Coords, out var value2) && value2 > seq) {
            return $"change {value2} after the client's applied {seq}";
        }
        if (m_unflushedChunks.Contains(entry.Coords)) {
            return "changes waiting for the flush";
        }
        return null;
    }

    private ulong GetChunkHash(TerrainChunk chunk) {
        if (m_hashes.TryGetValue(chunk.Coords, out var value) && value.Chunk == chunk && value.Version == chunk.Version) {
            return value.Hash;
        }
        ulong num = TerrainCheckMessage.CalculateChunkHash(chunk.CellsArray);
        if (m_hashes.Count >= 4096) {
            m_hashes.Clear();
        }
        m_hashes[chunk.Coords] = new HashEntry {
            Chunk = chunk,
            Version = chunk.Version,
            Hash = num
        };
        return num;
    }

    private static int GetZigZagSize(int value) {
        return NetBundler.GetPackedSize((value << 1) ^ (value >> 31));
    }
}
