using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Engine;

namespace Game;

public sealed class ChunkSnapshotCache {
    public sealed class Entry {
        public readonly Point2 Coords;

        public readonly long Version;

        public readonly TerrainChunk Chunk;

        internal int[] Cells;

        internal int[] Shafts;

        internal IReadOnlyList<CellDataEntry> CellData;

        internal LinkedListNode<Entry> Node;

        private volatile bool m_isBuilt;

        private volatile bool m_isFailed;

        private byte[] m_payload;

        public bool IsBuilt => m_isBuilt;

        public bool IsFailed => m_isFailed;

        public Exception Error { get; private set; }

        public byte[] Payload {
            get {
                if (!m_isBuilt) {
                    return null;
                }
                return m_payload;
            }
        }

        internal Entry(Point2 coords, long version, TerrainChunk chunk) {
            Coords = coords;
            Version = version;
            Chunk = chunk;
        }

        internal void SetBuilt(byte[] payload) {
            m_payload = payload;
            m_isBuilt = true;
        }

        internal void SetFailed(Exception error) {
            Error = error;
            m_isFailed = true;
        }

        public static Entry CreateBuilt(Point2 coords, long version, byte[] payload) {
            Entry entry = new Entry(coords, version, null);
            entry.SetBuilt(payload);
            return entry;
        }
    }

    private const int CompressedBufferSize = 296224;

    private static readonly int DefaultMaxWorkers = NetworkTuning.MaxConcurrentCompressions;

    private readonly Dictionary<Point2, Entry> m_entries = new Dictionary<Point2, Entry>();

    private readonly LinkedList<Entry> m_lru = new LinkedList<Entry>();

    private readonly BoundedWorkers<Entry> m_workers;

    private readonly ConcurrentBag<byte[][]> m_buffers = new ConcurrentBag<byte[][]>();

    private int m_unbuilt;

    private Func<Entry, bool> m_buildFault;

    public int Capacity { get; set; }

    public int Count => m_entries.Count;

    public int PendingBuilds => Interlocked.CompareExchange(ref m_unbuilt, 0, 0);

    public int RunningWorkers => m_workers.RunningCount;

    public Func<Entry, bool> BuildFault {
        get {
            return Volatile.Read(in m_buildFault);
        }
        set {
            m_buildFault = value;
        }
    }

    public long Hits { get; set; }

    public long Misses { get; set; }

    public ChunkSnapshotCache()
        : this(64, DefaultMaxWorkers) {
    }

    public ChunkSnapshotCache(int capacity, int maxWorkers) {
        if (capacity <= 0) {
            throw new ArgumentOutOfRangeException("capacity");
        }
        if (maxWorkers <= 0) {
            throw new ArgumentOutOfRangeException("maxWorkers");
        }
        Capacity = capacity;
        m_workers = new BoundedWorkers<Entry>(maxWorkers, RunJobs);
    }

    public Entry TryGet(TerrainChunk chunk) {
        if (chunk == null) {
            throw new ArgumentNullException("chunk");
        }
        if (!m_entries.TryGetValue(chunk.Coords, out var value) || value.Chunk != chunk || value.Version != chunk.Version || value.IsFailed) {
            Misses++;
            return null;
        }
        m_lru.Remove(value.Node);
        m_lru.AddLast(value.Node);
        Hits++;
        return value;
    }

    public Entry TryGet(Point2 coords, long version) {
        if (!m_entries.TryGetValue(coords, out var value) || value.Version != version || value.IsFailed) {
            Misses++;
            return null;
        }
        m_lru.Remove(value.Node);
        m_lru.AddLast(value.Node);
        Hits++;
        return value;
    }

    public Entry Capture(TerrainChunk chunk, IReadOnlyList<CellDataEntry> cellData = null) {
        if (chunk == null) {
            throw new ArgumentNullException("chunk");
        }
        Entry entry = new Entry(chunk.Coords, chunk.Version, chunk) {
            Cells = TerrainChunk.RentCells(clearArray: false),
            Shafts = TerrainChunk.RentShafts(clearArray: false)
        };
        Array.Copy(chunk.CellsArray, entry.Cells, 65536);
        Array.Copy(chunk.ShaftsArray, entry.Shafts, 256);
        entry.CellData = cellData ?? Array.Empty<CellDataEntry>();
        Add(entry);
        Interlocked.Increment(ref m_unbuilt);
        m_workers.Enqueue(entry);
        return entry;
    }

    public void Remove(Point2 coords) {
        if (m_entries.TryGetValue(coords, out var value)) {
            m_entries.Remove(coords);
            m_lru.Remove(value.Node);
        }
    }

    public void Clear() {
        m_entries.Clear();
        m_lru.Clear();
    }

    private void Add(Entry entry) {
        Remove(entry.Coords);
        entry.Node = m_lru.AddLast(entry);
        m_entries.Add(entry.Coords, entry);
        while (m_entries.Count > Capacity) {
            Entry value = m_lru.First.Value;
            m_lru.RemoveFirst();
            m_entries.Remove(value.Coords);
        }
    }

    private void RunJobs() {
        if (!m_buffers.TryTake(out var result)) {
            result = new byte[2][] {
                new byte[262400],
                new byte[296224]
            };
        }
        Entry job;
        while (m_workers.TryDequeue(out job)) {
            try {
                Func<Entry, bool> buildFault = BuildFault;
                if (buildFault != null && buildFault(job)) {
                    throw new InvalidOperationException("Test fault.");
                }
                byte[] built = ChunkPayload.Build(job.Cells, job.Shafts, job.CellData, result[0], result[1]);
                job.SetBuilt(built);
            }
            catch (Exception failed) {
                job.SetFailed(failed);
            }
            finally {
                if (job.Cells != null && job.Cells.Length == 65536) {
                    TerrainChunk.ReturnCells(job.Cells);
                }
                if (job.Shafts != null && job.Shafts.Length == 256) {
                    TerrainChunk.ReturnShafts(job.Shafts);
                }
                job.Cells = null;
                job.Shafts = null;
                job.CellData = null;
                Interlocked.Decrement(ref m_unbuilt);
            }
        }
        m_buffers.Add(result);
    }
}
