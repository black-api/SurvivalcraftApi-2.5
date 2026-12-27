using System.Collections.Generic;
using Engine;

namespace Game;

public sealed class ClientTerrainState {
    public sealed class ReadyChunk {
        public Point2 Coords;

        public int Stamp;

        public ChunkSnapshotCache.Entry Entry;

        public int NextPart;
    }

    public sealed class PendingChanges {
        public readonly List<TerrainReplicator.FlushChunk> Chunks = new List<TerrainReplicator.FlushChunk>();

        public readonly List<Point2> Unloads = new List<Point2>();

        public readonly HashSet<Point2> UnloadsSet = new HashSet<Point2>();

        public bool IsEmpty {
            get {
                if (Chunks.Count == 0) {
                    return Unloads.Count == 0;
                }
                return false;
            }
        }

        public void AddUnload(Point2 coords) {
            if (UnloadsSet.Add(coords)) {
                Unloads.Add(coords);
            }
        }

        public void DropChunk(Point2 coords) {
            Chunks.RemoveAll((TerrainReplicator.FlushChunk chunk) => chunk.Coords == coords);
            AddUnload(coords);
        }

        public void Clear() {
            Chunks.Clear();
            Unloads.Clear();
            UnloadsSet.Clear();
        }
    }

    public readonly HashSet<Point2> Held = new HashSet<Point2>();

    public readonly List<Point2> Queue = new List<Point2>();

    public readonly Dictionary<Point2, int> LastChangeSeq = new Dictionary<Point2, int>();

    public readonly Dictionary<Point2, int> CaptureStamp = new Dictionary<Point2, int>();

    public readonly Dictionary<Point2, int> ChangesSinceCapture = new Dictionary<Point2, int>();

    public readonly Dictionary<Point2, double> InFlightUntil = new Dictionary<Point2, double>();

    public readonly PendingChanges Pending = new PendingChanges();

    public readonly List<ReadyChunk> Ready = new List<ReadyChunk>();

    public int Slot;

    public int InFlightChangesTotal;

    public Vector2 Center;

    public Vector2 LookXZ;

    public Vector2 SortCenter;

    public Vector2 SortLook;

    public float SendRadius;

    public float KeepRadius;

    public float AppliedRadius;

    public Vector2 LocationCenter;

    public Vector2 TickedCenter;

    public int ChunksCaptured;

    public int ChunksSent;

    public int PartsSent;

    public int ChunksUnloaded;

    public int ResendDrops;

    public int InFlightDrops;

    public int ReadyDropped;

    public int ReadyDroppedBeyondKeep;

    public int ChunksFreedWhileHeld;

    public int FreedWhileHeldUnlogged;

    public int CellsSent;

    public int CellDataSent;

    public int MessagesSent;

    public bool HasTicked;

    public bool HasLocation;

    public bool QueueDirty = true;

    internal int AppliedSendRadius;

    internal long statsChunksCaptured;

    internal long statsChunksSent;

    internal long statsPartsSent;

    internal long statsChunksUnloaded;

    internal long statsResendDrops;

    internal long statsInFlightDrops;

    internal long statsReadyDropped;

    internal long statsReadyDroppedBeyondKeep;

    internal long statsChunksFreedWhileHeld;

    internal long statsCellsSent;

    internal long statsCellDataSent;

    internal long statsMessagesSent;
}
