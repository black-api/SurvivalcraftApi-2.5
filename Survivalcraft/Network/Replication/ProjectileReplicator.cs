using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public sealed class ProjectileReplicator {
    private sealed class Record {
        public Projectile Projectile;

        public long Order;

        public int Id;

        public int OwnerNetId;

        public int Revision;

        public bool Changed;

        public bool Dead;

        public Vector3 VelocityOffset;
    }

    private sealed class Viewer {
        public Vector3[] Positions = new Vector3[0];

        public int[] OwnNetIds = new int[0];

        public readonly HashSet<Record> Held = new HashSet<Record>();
    }

    private readonly GameProjectileHost m_host;

    private readonly Func<int> m_allocateNetId;

    private readonly Action<NetworkClient, Message> m_send;

    private readonly Dictionary<NetworkClient, Viewer> m_viewers = new Dictionary<NetworkClient, Viewer>();

    private readonly Dictionary<Projectile, Record> m_records = new Dictionary<Projectile, Record>();

    private readonly List<Projectile> m_dead = new List<Projectile>();

    private readonly List<Record> m_left = new List<Record>();

    private readonly List<(Record Record, float DistanceSquared)> m_candidates = new List<(Record, float)>();

    private long m_nextOrder;

    public int ClientsCount => m_viewers.Count;

    public ProjectileReplicator(GameProjectileHost host, Func<int> allocateNetId, Action<NetworkClient, Message> send) {
        if (host == null) {
            throw new ArgumentNullException("host");
        }
        if (allocateNetId == null) {
            throw new ArgumentNullException("allocateNetId");
        }
        if (send == null) {
            throw new ArgumentNullException("send");
        }
        m_host = host;
        m_allocateNetId = allocateNetId;
        m_send = send;
    }

    public void AddClient(NetworkClient client) {
        m_viewers.Add(client, new Viewer());
    }

    public void RemoveClient(NetworkClient client) {
        m_viewers.Remove(client);
    }

    public void SetViewers(NetworkClient client, Vector3[] positions, int[] ownNetIds) {
        if (client != null && m_viewers.TryGetValue(client, out var value)) {
            value.Positions = positions;
            value.OwnNetIds = ownNetIds;
        }
    }

    /// <summary>Query the replicated NetId of a host projectile once it has been allocated.</summary>
    public bool TryGetNetId(Projectile projectile, out int netId) {
        if (projectile != null && m_records.TryGetValue(projectile, out Record record) && record.Id != 0) {
            netId = record.Id;
            return true;
        }
        netId = 0;
        return false;
    }

    public void Flush() {
        foreach (Record value2 in m_records.Values) {
            value2.Dead = true;
        }
        foreach (Projectile projectile in m_host.Projectiles) {
            if (!projectile.ToRemove) {
                if (!m_records.TryGetValue(projectile, out var value)) {
                    value = new Record {
                        Projectile = projectile,
                        Order = ++m_nextOrder,
                        Revision = projectile.NetworkMotionRevision,
                        VelocityOffset = projectile.NetworkVelocityOffset
                    };
                    m_records.Add(projectile, value);
                }
                Vector3 networkVelocityOffset = projectile.NetworkVelocityOffset;
                value.Dead = false;
                value.OwnerNetId = m_host.GetOwnerNetId(projectile);
                int networkMotionRevision = projectile.NetworkMotionRevision;
                if (value.Changed = value.Revision != networkMotionRevision || (networkVelocityOffset - value.VelocityOffset).LengthSquared() > 1f) {
                    value.Revision = networkMotionRevision;
                    value.VelocityOffset = networkVelocityOffset;
                }
            }
        }
        foreach (KeyValuePair<NetworkClient, Viewer> viewer in m_viewers) {
            FlushViewer(viewer.Key, viewer.Value);
        }
        foreach (Record value3 in m_records.Values) {
            if (value3.Dead) {
                m_dead.Add(value3.Projectile);
            }
        }
        foreach (Projectile item in m_dead) {
            m_records.Remove(item);
        }
        m_dead.Clear();
    }

    private void FlushViewer(NetworkClient client, Viewer viewer) {
        ProjectileRemoveMessage message = null;
        ProjectileUpdateMessage message2 = null;
        foreach (Record item3 in viewer.Held) {
            if (item3.Dead || DistanceSquared(viewer, item3) > 6400f) {
                if (message == null) {
                    message = Rent<ProjectileRemoveMessage>();
                }
                message.Entries.Add(new ProjectileRemoveEntry {
                    NetId = item3.Id,
                    Reason = (byte)(item3.Dead ? item3.Projectile.NetworkRemovalReason : 2)
                });
                SendFull<ProjectileRemoveMessage>(ref message, message.Entries.Count);
                m_left.Add(item3);
            }
            else if (item3.Changed) {
                Projectile projectile = item3.Projectile;
                if (message2 == null) {
                    message2 = Rent<ProjectileUpdateMessage>();
                }
                message2.Entries.Add(new ProjectileUpdateEntry {
                    NetId = item3.Id,
                    Mask = 15,
                    Position = projectile.Position,
                    Velocity = projectile.Velocity,
                    AngularVelocity = projectile.AngularVelocity,
                    InWater = projectile.IsInFluid
                });
                SendFull<ProjectileUpdateMessage>(ref message2, message2.Entries.Count);
            }
        }
        foreach (Record item4 in m_left) {
            viewer.Held.Remove(item4);
        }
        m_left.Clear();
        if (message != null) {
            m_send(client, message);
        }
        if (message2 != null) {
            m_send(client, message2);
        }
        int num = 256 - viewer.Held.Count;
        if (num == 0) {
            return;
        }
        foreach (Record value in m_records.Values) {
            if (!value.Dead && !viewer.Held.Contains(value)) {
                float num2 = DistanceSquared(viewer, value);
                if (num2 <= 4096f) {
                    m_candidates.Add((value, num2));
                }
            }
        }
        m_candidates.Sort(CompareCandidates);
        ProjectileAddMessage message3 = null;
        for (int i = 0; i < m_candidates.Count && i < num; i++) {
            Record item = m_candidates[i].Record;
            if (item.Id == 0) {
                item.Id = m_allocateNetId();
                if (item.Id == 0) {
                    break;
                }
            }
            Projectile projectile2 = item.Projectile;
            if (message3 == null) {
                message3 = Rent<ProjectileAddMessage>();
            }
            float num3 = projectile2.Rotation.Length();
            List<ProjectileAddEntry> entries = message3.Entries;
            ProjectileAddEntry item2 = new ProjectileAddEntry {
                NetId = item.Id,
                Value = projectile2.Value,
                Position = projectile2.Position,
                Velocity = projectile2.Velocity,
                Rotation = ((!(num3 > 0f)) ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(projectile2.Rotation * (1f / num3), num3)),
                AngularVelocity = projectile2.AngularVelocity,
                CreationTime = projectile2.CreationTime,
                OwnerNetId = item.OwnerNetId,
                Incendiary = projectile2.IsIncendiary,
                InWater = projectile2.IsInFluid
            };
            ProjectileTrail trail = m_host.GetTrail(projectile2);
            item2.TrailMode = trail.Mode;
            item2.TrailOffset = trail.Offset;
            item2.TrailCount = trail.Count;
            item2.TrailSize = trail.Size;
            item2.TrailDuration = trail.Duration;
            item2.TrailColor = trail.Color;
            entries.Add(item2);
            viewer.Held.Add(item);
            SendFull<ProjectileAddMessage>(ref message3, message3.Entries.Count);
        }
        m_candidates.Clear();
        if (message3 != null) {
            m_send(client, message3);
        }
        void SendFull<T>(ref T reference, int count) where T : Message {
            if (count == 64) {
                m_send(client, reference);
                reference = null;
            }
        }
    }

    private static float DistanceSquared(Viewer viewer, Record record) {
        if (record.OwnerNetId != 0 && Array.IndexOf(viewer.OwnNetIds, record.OwnerNetId) >= 0) {
            return 0f;
        }
        float num = float.PositiveInfinity;
        for (int i = 0; i < viewer.Positions.Length; i++) {
            float y = Vector3.DistanceSquared(viewer.Positions[i], record.Projectile.Position);
            num = MathF.Min(num, y);
        }
        return num;
    }

    private static int CompareCandidates((Record Record, float DistanceSquared) a, (Record Record, float DistanceSquared) b) {
        int num = a.DistanceSquared.CompareTo(b.DistanceSquared);
        if (num == 0) {
            return a.Record.Order.CompareTo(b.Record.Order);
        }
        return num;
    }

    private static T Rent<T>() where T : Message, new() {
        return (T)MessageRegistry.Get(typeof(T)).Rent();
    }
}
