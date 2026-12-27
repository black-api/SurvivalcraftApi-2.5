using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public sealed class PickableReplicator {
    public sealed class ClientRecord {
        public NetBundler Client;

        public readonly Dictionary<PickableRecord, int> Held = new Dictionary<PickableRecord, int>();

        public bool HasViewer;

        public Vector3 Viewer;
    }

    public sealed class PickableRecord {
        public Pickable Pickable;

        public double PollTime = double.NaN;

        public double SlowSince = double.NaN;

        public int NetId;

        public int CollectorNetId;

        public int Count;

        public bool IsRemoved;

        public byte Reason;

        public bool IsNew;

        public bool IsStuck;

        public bool SettleSent;

        public byte Changes;

        public Vector3 Position;

        public Vector3 Velocity;

        public Vector3? FlyToPosition;
    }

    private readonly GamePickableHost m_host;

    private readonly NetTransport m_transport;

    private readonly List<PickableRecord> m_records = new List<PickableRecord>();

    private readonly Dictionary<Pickable, PickableRecord> m_byPickable = new Dictionary<Pickable, PickableRecord>();

    private readonly List<ClientRecord> m_clients = new List<ClientRecord>();

    private readonly Dictionary<NetBundler, ClientRecord> m_byClient = new Dictionary<NetBundler, ClientRecord>();

    private readonly List<(PickableRecord Record, float Distance)> m_candidates = new List<(PickableRecord, float)>();

    private readonly List<PickableRecord> m_list = new List<PickableRecord>();

    private readonly List<PickableRemoveEntry> m_removes = new List<PickableRemoveEntry>();

    private readonly Comparison<(PickableRecord Record, float Distance)> m_candidateComparison;

    private readonly Comparison<PickableRecord> m_netIdComparison;

    private readonly Predicate<PickableRecord> m_isRemoved;

    public long AddsSent;

    public long UpdatesSent;

    public long RemovesSent;

    public long MessagesSent;

    private int m_lastNetId;

    private int m_flushIndex;

    private bool m_netIdsExhaustedLogged;

    private bool m_disposed;

    public int Count => m_byPickable.Count;

    public int ClientsCount => m_clients.Count;

    public int LastNetId {
        get {
            return m_lastNetId;
        }
        set {
            m_lastNetId = value;
        }
    }

    public PickableReplicator(GamePickableHost host, NetTransport transport) {
        m_candidateComparison = CompareCandidates;
        m_netIdComparison = (PickableRecord a, PickableRecord b) => (a.NetId >= b.NetId) ? ((b.NetId < a.NetId) ? 1 : 0) : (-1);
        m_isRemoved = (PickableRecord r) => r.IsRemoved;
        if (host == null) {
            throw new ArgumentNullException("host");
        }
        if (transport == null) {
            throw new ArgumentNullException("transport");
        }
        m_host = host;
        m_transport = transport;
        m_host.Added += OnAdded;
        try {
            m_host.Removed += OnRemoved;
            foreach (Pickable pickable in m_host.Pickables) {
                if (pickable != null && !pickable.ToRemove) {
                    Register(pickable);
                }
            }
        }
        catch {
            Dispose();
            throw;
        }
    }

    public int GetNetId(Pickable pickable) {
        if (pickable == null || !m_byPickable.TryGetValue(pickable, out var value)) {
            return 0;
        }
        return value.NetId;
    }

    public bool IsSentTo(Pickable pickable, NetBundler client) {
        if (pickable != null && client != null && m_byPickable.TryGetValue(pickable, out var value) && m_byClient.TryGetValue(client, out var value2)) {
            return value2.Held.ContainsKey(value);
        }
        return false;
    }

    public int GetSentCount(NetBundler client) {
        if (client == null || !m_byClient.TryGetValue(client, out var value)) {
            return 0;
        }
        return value.Held.Count;
    }

    public void AddClient(NetBundler client) {
        if (client == null) {
            throw new ArgumentNullException("client");
        }
        if (m_byClient.ContainsKey(client)) {
            throw new InvalidOperationException("Client " + client?.ToString() + " is already added to the pickable replicator.");
        }
        ClientRecord clientRecord = new ClientRecord {
            Client = client
        };
        m_clients.Add(clientRecord);
        m_byClient.Add(client, clientRecord);
    }

    public void RemoveClient(NetBundler client) {
        if (client != null && m_byClient.TryGetValue(client, out var value)) {
            m_clients.Remove(value);
            m_byClient.Remove(client);
        }
    }

    public void SetViewer(NetBundler client, Vector3 position) {
        if (client != null && m_byClient.TryGetValue(client, out var value)) {
            value.HasViewer = true;
            value.Viewer = NetSerialization.ClampPosition(position);
        }
    }

    public void Flush(double time) {
        if (m_disposed) {
            return;
        }
        m_flushIndex++;
        foreach (PickableRecord record in m_records) {
            if (!record.IsRemoved && !record.Pickable.ToRemove) {
                Poll(record, time);
            }
            else {
                record.Changes = 0;
            }
        }
        foreach (ClientRecord client in m_clients) {
            WriteRemoves(client);
            WriteAdds(client);
            WriteUpdates(client);
        }
        m_records.RemoveAll(m_isRemoved);
        foreach (PickableRecord record2 in m_records) {
            record2.IsNew = false;
        }
    }

    public void Dispose() {
        if (!m_disposed) {
            m_disposed = true;
            m_host.Added -= OnAdded;
            m_host.Removed -= OnRemoved;
        }
    }

    private void OnAdded(Pickable pickable) {
        if (pickable != null) {
            Register(pickable);
            if (pickable.FadeStartTime != double.MinValue && m_byPickable.TryGetValue(pickable, out var value)) {
                value.IsNew = true;
            }
        }
    }

    private void OnRemoved(Pickable pickable) {
        if (pickable != null && m_byPickable.TryGetValue(pickable, out var value)) {
            m_byPickable.Remove(pickable);
            value.IsRemoved = true;
            value.Reason = ((pickable.RemovalReason == PickableRemoveReason.Collected) ? ((byte)1) : ((byte)0));
            if (value.Reason == 1) {
                int collectorNetId = m_host.GetCollectorNetId(pickable);
                value.CollectorNetId = (((uint)(collectorNetId - 1) <= 268435454u) ? collectorNetId : 0);
            }
        }
    }

    private void Register(Pickable pickable) {
        if (m_byPickable.ContainsKey(pickable)) {
            return;
        }
        if (m_lastNetId >= 268435455) {
            if (!m_netIdsExhaustedLogged) {
                m_netIdsExhaustedLogged = true;
                Log.Error($"Pickable NetIds exhausted ({268435455}): pickables are no longer replicated (Net/Entities)");
            }
        }
        else {
            PickableRecord pickableRecord = new PickableRecord {
                Pickable = pickable,
                NetId = ++m_lastNetId
            };
            SetBaseline(pickableRecord);
            m_records.Add(pickableRecord);
            m_byPickable.Add(pickable, pickableRecord);
        }
    }

    private static void SetBaseline(PickableRecord record) {
        Pickable pickable = record.Pickable;
        record.Count = pickable.Count;
        record.Position = pickable.Position;
        record.Velocity = pickable.Velocity;
        record.FlyToPosition = pickable.FlyToPosition;
        record.IsStuck = pickable.StuckMatrix.HasValue;
    }

    private static void Poll(PickableRecord record, double time) {
        Pickable pickable = record.Pickable;
        byte b = 0;
        if (pickable.Count != record.Count) {
            b |= 4;
        }
        if (record.IsStuck && !pickable.StuckMatrix.HasValue) {
            b |= 0x23;
        }
        bool flag = false;
        if (!pickable.FlyToPosition.HasValue) {
            if (record.FlyToPosition.HasValue) {
                b |= 0x10;
            }
            if (!record.FlyToPosition.HasValue && !pickable.StuckMatrix.HasValue && !record.IsStuck && !double.IsNaN(record.PollTime)) {
                if (pickable.Velocity.Length() - record.Velocity.Length() > 1f) {
                    b |= 2;
                }
                double num = time - record.PollTime;
                if ((!(num > 0.0)) ? (!double.IsNaN(record.SlowSince)) : ((double)Vector3.Distance(pickable.Position, record.Position) < num * 0.10000000149011612)) {
                    if (double.IsNaN(record.SlowSince)) {
                        record.SlowSince = record.PollTime;
                    }
                    if (!record.SettleSent && time - record.SlowSince >= 0.249999) {
                        b |= 3;
                        record.SettleSent = true;
                    }
                    flag = true;
                }
            }
        }
        else if (!record.FlyToPosition.HasValue || record.FlyToPosition.Value != pickable.FlyToPosition.Value) {
            b |= 8;
        }
        if (!flag) {
            record.SlowSince = double.NaN;
            record.SettleSent = false;
        }
        SetBaseline(record);
        record.PollTime = time;
        record.Changes = b;
    }

    private void WriteRemoves(ClientRecord client) {
        if (client.Held.Count == 0) {
            return;
        }
        m_list.Clear();
        m_removes.Clear();
        for (int i = 0; i < 2; i++) {
            m_list.Clear();
            foreach (KeyValuePair<PickableRecord, int> item in client.Held) {
                PickableRecord key = item.Key;
                if (i == 0) {
                    if (key.IsRemoved) {
                        m_list.Add(key);
                    }
                }
                else if (!key.IsRemoved && (!client.HasViewer || !(Vector3.Distance(key.Pickable.Position, client.Viewer) <= 64f))) {
                    m_list.Add(key);
                }
            }
            m_list.Sort(m_netIdComparison);
            foreach (PickableRecord item2 in m_list) {
                client.Held.Remove(item2);
                if (i == 0) {
                    m_removes.Add(new PickableRemoveEntry {
                        NetId = item2.NetId,
                        Reason = item2.Reason,
                        PickerNetId = item2.CollectorNetId
                    });
                }
                else {
                    m_removes.Add(new PickableRemoveEntry {
                        NetId = item2.NetId,
                        Reason = 2,
                        PickerNetId = 0
                    });
                }
            }
        }
        for (int j = 0; j < m_removes.Count; j += 64) {
            PickableRemoveMessage pickableRemoveMessage = (PickableRemoveMessage)(MessageRegistry.Get(typeof(PickableRemoveMessage))?.Rent());
            int num = Math.Min(j + 64, m_removes.Count);
            for (int k = j; k < num; k++) {
                pickableRemoveMessage.Entries.Add(m_removes[k]);
            }
            Send(client, pickableRemoveMessage);
            RemovesSent += num - j;
        }
    }

    private void WriteAdds(ClientRecord client) {
        int num = 1024 - client.Held.Count;
        if (!client.HasViewer || num <= 0) {
            return;
        }
        m_candidates.Clear();
        foreach (PickableRecord record in m_records) {
            if (!record.IsRemoved && !record.Pickable.ToRemove && !client.Held.ContainsKey(record)) {
                float num2 = Vector3.Distance(record.Pickable.Position, client.Viewer);
                if (num2 <= 48f) {
                    m_candidates.Add((record, num2));
                }
            }
        }
        if (m_candidates.Count == 0) {
            return;
        }
        m_candidates.Sort(m_candidateComparison);
        PickableAddMessage pickableAddMessage = null;
        int num3 = 0;
        int num4 = Math.Min(num, m_candidates.Count);
        for (int i = 0; i < num4; i++) {
            PickableRecord item = m_candidates[i].Record;
            Pickable pickable = item.Pickable;
            PickableAddEntry entry = new PickableAddEntry {
                NetId = item.NetId,
                Value = pickable.Value,
                Count = Math.Clamp(pickable.Count, 1, 9999),
                Position = pickable.Position,
                Velocity = pickable.Velocity,
                CreationTime = pickable.CreationTime,
                StuckMatrix = pickable.StuckMatrix,
                FlyToPosition = pickable.FlyToPosition,
                FadeIn = item.IsNew
            };
            int entrySize = PickableAddMessage.GetEntrySize(in entry);
            if (pickableAddMessage == null) {
                pickableAddMessage = (PickableAddMessage)(MessageRegistry.Get(typeof(PickableAddMessage))?.Rent());
                num3 = 1;
            }
            else if (pickableAddMessage.Entries.Count >= 64 || num3 + entrySize > 8192) {
                m_transport.SendBundle(client.Client, pickableAddMessage);
                MessagesSent++;
                pickableAddMessage = (PickableAddMessage)(MessageRegistry.Get(typeof(PickableAddMessage))?.Rent());
                num3 = 1;
            }
            pickableAddMessage.Entries.Add(entry);
            num3 += entrySize;
            client.Held.Add(item, m_flushIndex);
            AddsSent++;
        }
        Send(client, pickableAddMessage);
    }

    private void WriteUpdates(ClientRecord client) {
        m_list.Clear();
        foreach (KeyValuePair<PickableRecord, int> item in client.Held) {
            if (item.Key.Changes != 0 && item.Value != m_flushIndex) {
                m_list.Add(item.Key);
            }
        }
        if (m_list.Count == 0) {
            return;
        }
        m_list.Sort(m_netIdComparison);
        PickableUpdateMessage pickableUpdateMessage = null;
        int num = 0;
        foreach (PickableRecord item2 in m_list) {
            Pickable pickable = item2.Pickable;
            PickableUpdateEntry entry = new PickableUpdateEntry {
                NetId = item2.NetId,
                Mask = item2.Changes,
                Position = pickable.Position,
                Velocity = pickable.Velocity,
                Count = Math.Clamp(pickable.Count, 1, 9999),
                FlyTarget = (pickable.FlyToPosition ?? Vector3.Zero)
            };
            int entrySize = PickableUpdateMessage.GetEntrySize(in entry);
            if (pickableUpdateMessage == null) {
                pickableUpdateMessage = (PickableUpdateMessage)(MessageRegistry.Get(typeof(PickableUpdateMessage))?.Rent());
                num = 1;
            }
            else if (pickableUpdateMessage.Entries.Count >= 64 || num + entrySize > 8192) {
                m_transport.SendBundle(client.Client, pickableUpdateMessage);
                MessagesSent++;
                pickableUpdateMessage = (PickableUpdateMessage)(MessageRegistry.Get(typeof(PickableUpdateMessage))?.Rent());
                num = 1;
            }
            pickableUpdateMessage.Entries.Add(entry);
            num += entrySize;
            UpdatesSent++;
        }
        Send(client, pickableUpdateMessage);
    }

    private void Send(ClientRecord client, Message message) {
        m_transport.SendBundle(client.Client, message);
        MessagesSent++;
    }

    private static bool IsWithin(ClientRecord client, PickableRecord record, float radius) {
        if (client.HasViewer) {
            return Vector3.Distance(record.Pickable.Position, client.Viewer) <= radius;
        }
        return false;
    }

    private static int CompareCandidates((PickableRecord Record, float Distance) a, (PickableRecord Record, float Distance) b) {
        int num = a.Distance.CompareTo(b.Distance);
        if (num != 0) {
            return num;
        }
        if (a.Record.NetId >= b.Record.NetId) {
            return (b.Record.NetId < a.Record.NetId) ? 1 : 0;
        }
        return -1;
    }
}
