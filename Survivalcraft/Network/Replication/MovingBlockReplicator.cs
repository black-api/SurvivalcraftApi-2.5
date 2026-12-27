using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public sealed class MovingBlockReplicator : IDisposable {
    private sealed class Record {
        public readonly IMovingBlockSet Set;

        public readonly long Order;

        public object BlockRevision = new object();

        public int NetId;

        public bool Removed;

        public Record(IMovingBlockSet set, long order) {
            Order = order;
            Set = set;
        }
    }

    private sealed class HeldSet {
        public object BlockRevision;

        public MovingBlock[] Blocks;
    }

    private sealed class ClientState {
        public Func<Point2, bool> IsResident;

        public Action<Message> Send;

        public readonly Dictionary<Record, HeldSet> Held = new Dictionary<Record, HeldSet>();
    }

    private readonly IMovingBlockHost m_host;

    private readonly Func<int> m_allocateNetId;

    private readonly Dictionary<IMovingBlockSet, Record> m_live = new Dictionary<IMovingBlockSet, Record>();

    private readonly Dictionary<NetworkClient, ClientState> m_clients = new Dictionary<NetworkClient, ClientState>();

    private readonly List<Record> m_candidates = new List<Record>();

    private readonly List<Record> m_toRemove = new List<Record>();

    private readonly IComparer<Record> m_byOrder;

    private long m_nextOrder;

    private bool m_disposed;

    public int ClientsCount => m_clients.Count;

    public MovingBlockReplicator(IMovingBlockHost host, Func<int> allocateNetId) {
        m_byOrder = Comparer<Record>.Create((Record a, Record b) => a.Order.CompareTo(b.Order));
        m_host = host;
        m_allocateNetId = allocateNetId;
        try {
            m_host.Added += OnAdded;
            m_host.Removed += OnRemoved;
            m_host.BlockChanged += OnBlockChanged;
            foreach (IMovingBlockSet set in m_host.Sets) {
                OnAdded(set);
            }
        }
        catch {
            Dispose();
            throw;
        }
    }

    public void AddClient(NetworkClient client, Func<Point2, bool> isResident, Action<Message> send) {
        m_clients.Add(client, new ClientState {
            IsResident = isResident,
            Send = send
        });
    }

    public void RemoveClient(NetworkClient client) {
        m_clients.Remove(client);
    }

    public void Flush() {
        m_candidates.Clear();
        m_candidates.AddRange(m_live.Values);
        m_candidates.Sort(m_byOrder);
        foreach (ClientState value2 in m_clients.Values) {
            m_toRemove.Clear();
            foreach (Record key in value2.Held.Keys) {
                if (key.Removed || !IsResident(value2, key)) {
                    m_toRemove.Add(key);
                }
            }
            m_toRemove.Sort(m_byOrder);
            foreach (Record item in m_toRemove) {
                value2.Send(new MovingBlockSetRemoveMessage {
                    NetId = item.NetId,
                    Position = item.Set.Position
                });
                value2.Held.Remove(item);
            }
            m_toRemove.Clear();
            foreach (Record candidate in m_candidates) {
                if (!IsResident(value2, candidate)) {
                    continue;
                }
                bool flag = value2.Held.TryGetValue(candidate, out var value);
                if (flag) {
                    if (value.BlockRevision == candidate.BlockRevision) {
                        continue;
                    }
                }
                else if (value2.Held.Count >= 64) {
                    continue;
                }
                MovingBlockSetAddMessage movingBlockSetAddMessage = m_host.Capture(candidate.Set, candidate.NetId);
                if (!movingBlockSetAddMessage.IsValidSet()) {
                    if (flag) {
                        value2.Send(new MovingBlockSetRemoveMessage {
                            NetId = candidate.NetId,
                            Position = candidate.Set.Position
                        });
                        value2.Held.Remove(candidate);
                    }
                    continue;
                }
                if (candidate.NetId == 0) {
                    int num = m_allocateNetId();
                    if (num <= 0) {
                        continue;
                    }
                    movingBlockSetAddMessage.NetId = num;
                    candidate.NetId = num;
                }
                if (flag) {
                    SendChanges(value2, candidate.NetId, value.Blocks, movingBlockSetAddMessage.Blocks);
                }
                else {
                    value2.Send(movingBlockSetAddMessage);
                }
                value2.Held[candidate] = new HeldSet {
                    BlockRevision = candidate.BlockRevision,
                    Blocks = movingBlockSetAddMessage.Blocks
                };
            }
        }
        m_candidates.Clear();
    }

    private static bool IsResident(ClientState client, Record record) {
        BoundingBox boundingBox = record.Set.BoundingBox(extendToFillCells: false);
        if (record.Set.Blocks.Count == 0) {
            boundingBox.Min.X = record.Set.Position.X;
            boundingBox.Min.Z = record.Set.Position.Z;
            boundingBox.Max.X = boundingBox.Min.X;
            boundingBox.Max.Z = boundingBox.Min.Z;
        }
        int num = (int)MathUtils.Floor(boundingBox.Min.X) >> 4;
        int num2 = ((!(boundingBox.Max.X > boundingBox.Min.X)) ? num : ((int)MathUtils.Ceiling(boundingBox.Max.X) - 1 >> 4));
        int num3 = (int)MathUtils.Floor(boundingBox.Min.Z) >> 4;
        int num4 = ((boundingBox.Min.Z < boundingBox.Max.Z) ? ((int)MathUtils.Ceiling(boundingBox.Max.Z) - 1 >> 4) : num3);
        for (int i = num; i <= num2; i++) {
            for (int j = num3; j <= num4; j++) {
                if (client.IsResident(new Point2(i, j))) {
                    return true;
                }
            }
        }
        return false;
    }

    private static void SendChanges(ClientState client, int netId, MovingBlock[] oldBlocks, MovingBlock[] newBlocks) {
        Dictionary<Point3, int> dictionary = new Dictionary<Point3, int>();
        Dictionary<Point3, int> dictionary2 = new Dictionary<Point3, int>();
        for (int i = 0; i < oldBlocks.Length; i++) {
            dictionary.Add(oldBlocks[i].Offset, oldBlocks[i].Value);
        }
        for (int j = 0; j < newBlocks.Length; j++) {
            dictionary2.Add(newBlocks[j].Offset, newBlocks[j].Value);
        }
        for (int k = 0; k < oldBlocks.Length; k++) {
            if (!dictionary2.ContainsKey(oldBlocks[k].Offset)) {
                client.Send(new MovingBlockSetChangeMessage {
                    NetId = netId,
                    Offset = oldBlocks[k].Offset,
                    Value = 0
                });
            }
        }
        for (int l = 0; l < newBlocks.Length; l++) {
            if (!dictionary.TryGetValue(newBlocks[l].Offset, out var value) || value != newBlocks[l].Value) {
                client.Send(new MovingBlockSetChangeMessage {
                    NetId = netId,
                    Offset = newBlocks[l].Offset,
                    Value = newBlocks[l].Value
                });
            }
        }
    }

    private void OnAdded(IMovingBlockSet set) {
        m_live.Add(set, new Record(set, ++m_nextOrder));
    }

    private void OnRemoved(IMovingBlockSet set) {
        if (m_live.TryGetValue(set, out var value)) {
            value.Removed = true;
            m_live.Remove(set);
        }
    }

    private void OnBlockChanged(IMovingBlockSet set, Point3 offset, int value) {
        if (m_live.TryGetValue(set, out var value2)) {
            value2.BlockRevision = new object();
        }
    }

    public void Dispose() {
        if (!m_disposed) {
            m_disposed = true;
            m_host.Added -= OnAdded;
            m_host.Removed -= OnRemoved;
            m_host.BlockChanged -= OnBlockChanged;
            m_clients.Clear();
            m_live.Clear();
            m_candidates.Clear();
            m_toRemove.Clear();
        }
    }
}
