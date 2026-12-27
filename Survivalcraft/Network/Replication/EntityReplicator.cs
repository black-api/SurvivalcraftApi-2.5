using System;
using System.Collections.Generic;
using Comms;
using Engine;

namespace Game;

public sealed class EntityReplicator {
    private sealed class EntityRecord {
        public IReplicatedEntity Entity;

        public int NetId;

        public INetworkComponent[] Components;

        public bool IsNew = true;

        public bool IsRemoved;

        public int Holders;

        public bool InvalidLogged;

        public bool IsBlockEntity;

        public bool HasPrivileged;

        public int PoseTick = -1;

        public EntityPose Pose;

        public QuantizedPose Quantized;

        public bool PoseTeleport;

        public PoseHistory History;

        public bool PoseFinite;

        public bool HistoryGap;

        public List<ComponentStateEntry> SpawnStates = new List<ComponentStateEntry>();

        public int SpawnStatesFlush = -1;

        public List<EntitySpawnValue> SpawnValues;

        public int SpawnValuesFlush = -1;

        public List<ComponentStateEntry> PrivilegedSpawnStates = new List<ComponentStateEntry>();

        public int PrivilegedSpawnStatesFlush = -1;

        public List<ComponentStateEntry> ChangedStates = new List<ComponentStateEntry>();

        public List<ComponentStateEntry> ChangedPrivilegedStates = new List<ComponentStateEntry>();

        public bool HasChangedPrivileged;

        public EntityRecord ParentRecord;
    }

    private sealed class HeldEntity {
        public EntityRecord Record;

        public bool IsLeaving;

        public int SpawnFlush;

        public double SpawnTime;

        public bool HasSent;

        public QuantizedPose LastSent;

        public double LastSentTime;

        public Vector3 LastSentPosition;

        public bool TeleportPending;

        public bool StateMissed;

        public HeldEntity SentParent;
    }

    private sealed class ClientRecord {
        public NetworkClient Client;

        public EntityInterest Interest;

        public bool Refill;

        public Dictionary<EntityRecord, HeldEntity> Held = new Dictionary<EntityRecord, HeldEntity>();
    }

    private readonly IEntityHost m_host;

    private readonly NetTransport m_transport;

    private readonly List<EntityRecord> m_records = new List<EntityRecord>();

    private readonly Dictionary<IReplicatedEntity, EntityRecord> m_byEntity = new Dictionary<IReplicatedEntity, EntityRecord>();

    private readonly Dictionary<int, EntityRecord> m_byNetId = new Dictionary<int, EntityRecord>();

    private readonly Dictionary<NetworkClient, EntityRecord> m_byOwner = new Dictionary<NetworkClient, EntityRecord>();

    private readonly List<ClientRecord> m_clients = new List<ClientRecord>();

    private readonly Dictionary<NetworkClient, ClientRecord> m_byClient = new Dictionary<NetworkClient, ClientRecord>();

    private int m_lastNetId;

    private int m_clientOrder;

    private int m_flushIndex;

    private int m_poseTick;

    private bool m_netIdsExhaustedLogged;

    private bool m_netIdsWarningLogged;

    private readonly HashSet<byte> m_loggedKinds = new HashSet<byte>();

    private readonly Writer m_scratch = new Writer();

    private readonly List<(EntityRecord Record, HeldEntity Held, float Distance)> m_interested = new List<(EntityRecord, HeldEntity, float)>();

    private readonly HashSet<EntityRecord> m_selected = new HashSet<EntityRecord>();

    private readonly List<EntityRecord> m_spawnList = new List<EntityRecord>();

    private readonly List<(EntityRecord Record, float Distance, bool IsOwn)> m_candidates = new List<(EntityRecord, float, bool)>();

    private readonly List<(int NetId, byte Reason)> m_despawns = new List<(int, byte)>();

    private readonly Comparison<(EntityRecord Record, HeldEntity Held, float Distance)> m_interestComparison;

    private readonly Comparison<(EntityRecord Record, float Distance, bool IsOwn)> m_candidateComparison;

    private readonly Predicate<EntityRecord> m_isGone = (EntityRecord r) => r.IsRemoved && r.Holders <= 0;

    public long SpawnsSent;

    public long DespawnsSent;

    public long StateEntriesSent;

    public long RecordsSent;

    public long SnapshotMessagesSent;

    public long SnapshotBytesSent;

    public long ParentStatesSent;

    public readonly long[] StatesSentByKind = new long[KindCount];

    public readonly long[] StateBytesSentByKind = new long[KindCount];

    private static readonly int KindCount = CountKinds();

    public long StatesDropped;

    public static readonly int NetIdWarningThreshold = 241591909;

    public int Count => m_byEntity.Count;

    public int ClientsCount => m_clients.Count;

    public int LastNetId {
        get {
            return m_lastNetId;
        }
        set {
            m_lastNetId = value;
        }
    }

    public EntityReplicator(IEntityHost host, NetTransport transport) {
        if (host == null) {
            throw new ArgumentNullException("host");
        }
        if (transport == null) {
            throw new ArgumentNullException("transport");
        }
        m_host = host;
        m_transport = transport;
        m_candidateComparison = CompareInterest;
        m_interestComparison = CompareCandidates;
    }

    internal int AllocateNetId() {
        if (m_lastNetId >= 268435455) {
            if (!m_netIdsExhaustedLogged) {
                m_netIdsExhaustedLogged = true;
                Log.Error($"NetIds exhausted ({268435455}): no new entity, projectile or moving block set reaches the clients until the server restarts (Net/Entities)");
            }
            return 0;
        }
        int num = ++m_lastNetId;
        if (num >= NetIdWarningThreshold && !m_netIdsWarningLogged) {
            m_netIdsWarningLogged = true;
            Log.Warning($"NetIds: {num} of {268435455} used; they are never reused, so the server needs a restart before they run out (Net/Entities)");
        }
        return m_lastNetId;
    }

    public int Add(IReplicatedEntity entity) {
        if (entity == null) {
            throw new ArgumentNullException("entity");
        }
        if (!m_byEntity.TryGetValue(entity, out var value)) {
            int num = AllocateNetId();
            if (num == 0) {
                return 0;
            }
            value = new EntityRecord();
            value.Entity = entity;
            value.NetId = num;
            value.Components = SelectComponents(entity);
            value.IsBlockEntity = entity.ComponentBlockEntity != null;
            if (!value.IsBlockEntity) {
                value.History = new PoseHistory();
            }
            for (int i = 0; i < value.Components.Length; i++) {
                value.HasPrivileged |= NetComponentKinds.IsPrivileged((byte)value.Components[i].NetworkKind);
            }
            m_records.Add(value);
            m_byEntity.Add(entity, value);
            m_byNetId.Add(num, value);
            if (!value.IsBlockEntity && entity.Owner != null) {
                m_byOwner[entity.Owner] = value;
            }
        }
        return value.NetId;
    }

    public void Remove(IReplicatedEntity entity) {
        if (entity != null && m_byEntity.TryGetValue(entity, out var value)) {
            m_byEntity.Remove(entity);
            m_byNetId.Remove(value.NetId);
            value.IsRemoved = true;
            if (entity.Owner != null && m_byOwner.TryGetValue(entity.Owner, out var value2) && value2 == value) {
                ReindexOwner(entity.Owner);
            }
            if (value.Holders == 0) {
                m_records.Remove(value);
            }
        }
    }

    public void Recheck(IReplicatedEntity entity) {
        if (entity != null && m_byEntity.TryGetValue(entity, out var value)) {
            value.IsNew = true;
        }
    }

    public int GetNetId(IReplicatedEntity entity) {
        if (entity == null || !m_byEntity.TryGetValue(entity, out var value)) {
            return 0;
        }
        return value.NetId;
    }

    public IReplicatedEntity GetEntity(int netId) {
        if (!m_byNetId.TryGetValue(netId, out var value)) {
            return null;
        }
        return value.Entity;
    }

    public PoseHistory GetPoseHistory(int netId) {
        if (!m_byNetId.TryGetValue(netId, out var value)) {
            return null;
        }
        return value.History;
    }

    private void ReindexOwner(NetworkClient owner) {
        EntityRecord entityRecord = null;
        foreach (EntityRecord record in m_records) {
            if (!record.IsRemoved && !record.IsBlockEntity && record.Entity.Owner == owner && (entityRecord == null || entityRecord.NetId < record.NetId)) {
                entityRecord = record;
            }
        }
        if (entityRecord != null) {
            m_byOwner[owner] = entityRecord;
        }
        else {
            m_byOwner.Remove(owner);
        }
    }

    public int GetOwnNetId(NetworkClient owner) {
        if (owner != null && m_byOwner.TryGetValue(owner, out var value)) {
            if (!value.IsRemoved && value.Entity.Owner == owner) {
                return value.NetId;
            }
            m_byOwner.Remove(owner);
        }
        return 0;
    }

    public bool IsSpawnedOn(IReplicatedEntity entity, NetworkClient client) {
        if (entity == null || client == null || !m_byEntity.TryGetValue(entity, out var value) || !m_byClient.TryGetValue(client, out var value2)) {
            return false;
        }
        return value2.Held.ContainsKey(value);
    }

    public int GetSpawnedCount(NetworkClient client) {
        if (client == null || !m_byClient.TryGetValue(client, out var value)) {
            return 0;
        }
        int num = 0;
        foreach (EntityRecord key in value.Held.Keys) {
            if (!key.IsRemoved) {
                num++;
            }
        }
        return num;
    }

    public void AddClient(NetworkClient client) {
        if (client == null) {
            throw new ArgumentNullException("client");
        }
        if (m_byClient.ContainsKey(client)) {
            throw new InvalidOperationException("Client " + client?.ToString() + " is already added to the entity replicator.");
        }
        ClientRecord clientRecord = new ClientRecord();
        clientRecord.Client = client;
        clientRecord.Interest = new EntityInterest(client, m_clientOrder++);
        m_clients.Add(clientRecord);
        m_byClient.Add(client, clientRecord);
    }

    public void RemoveClient(NetworkClient client) {
        if (client == null) {
            return;
        }
        m_byOwner.Remove(client);
        if (!m_byClient.TryGetValue(client, out var value)) {
            return;
        }
        foreach (EntityRecord key in value.Held.Keys) {
            key.Holders--;
            if (key.IsRemoved && key.Holders == 0) {
                m_records.Remove(key);
            }
        }
        value.Held.Clear();
        m_clients.Remove(value);
        m_byClient.Remove(client);
    }

    public void SetViewer(NetworkClient client, Vector3 position, float sendRadius) {
        if (client != null && m_byClient.TryGetValue(client, out var value)) {
            value.Interest.SetViewer(position, sendRadius);
        }
    }

    public EntityInterest GetInterest(NetworkClient client) {
        if (client == null || !m_byClient.TryGetValue(client, out var value)) {
            return null;
        }
        return value.Interest;
    }

    public void FlushRemovals() {
        m_poseTick++;
        foreach (ClientRecord client in m_clients) {
            if (client.Held.Count == 0) {
                continue;
            }
            m_despawns.Clear();
            for (int i = 0; i < 2; i++) {
                foreach (EntityRecord record in m_records) {
                    if (client.Held.TryGetValue(record, out var value) && ((i != 0) ? (!record.IsRemoved && (value.IsLeaving || (record.IsNew && record.IsBlockEntity && !record.Entity.IsOpenFor(client.Client)))) : record.IsRemoved)) {
                        m_despawns.Add((record.NetId, (i != 0) ? ((byte)1) : ((byte)0)));
                        client.Held.Remove(record);
                        record.Holders--;
                    }
                }
            }
            for (int j = 0; j < m_despawns.Count; j += 64) {
                EntityDespawnMessage entityDespawnMessage = (EntityDespawnMessage)(MessageRegistry.Get(typeof(EntityDespawnMessage))?.Rent());
                int num = Math.Min(j + 64, m_despawns.Count);
                for (int k = j; k < num; k++) {
                    entityDespawnMessage.Entries.Add(m_despawns[k]);
                }
                m_transport.Send(client.Client, entityDespawnMessage);
                DespawnsSent += num - j;
            }
        }
        m_records.RemoveAll(m_isGone);
    }

    public void FlushAdds(double realTime) {
        m_flushIndex++;
        double serverTime = NetSerialization.ClampTime(m_host.ServerTime);
        bool flag = m_records.FindIndex((EntityRecord r) => r.IsNew && !r.IsRemoved) != -1;
        foreach (ClientRecord client in m_clients) {
            bool flag2 = client.Interest.TakePass(realTime) || client.Refill;
            if (flag2 | flag) {
                client.Refill = false;
                SelectSpawns(client, flag2);
                if (m_spawnList.Count > 0) {
                    WriteSpawns(client, realTime, serverTime);
                }
            }
        }
        foreach (EntityRecord record in m_records) {
            record.IsNew = false;
        }
        WriteStates(serverTime);
    }

    public void FlushSnapshots(double realTime) {
        double serverTime = NetSerialization.ClampTime(m_host.ServerTime);
        foreach (EntityRecord record in m_records) {
            if (!record.IsRemoved && !record.IsBlockEntity) {
                EnsurePose(record);
                RecordHistory(record, realTime);
            }
        }
        foreach (ClientRecord client in m_clients) {
            m_interested.Clear();
            Vector3 centre = client.Interest.Centre;
            foreach (KeyValuePair<EntityRecord, HeldEntity> item in client.Held) {
                EntityRecord key = item.Key;
                HeldEntity value = item.Value;
                if (key.IsRemoved || key.IsBlockEntity || value.IsLeaving || key.PoseTick != m_poseTick) {
                    continue;
                }
                if (key.PoseTeleport) {
                    value.TeleportPending = true;
                }
                if (key.Entity.Owner != client.Client && realTime > value.SpawnTime && (!value.HasSent || value.TeleportPending || !value.LastSent.Equals(key.Quantized) || realTime - value.LastSentTime >= 0.499999)) {
                    float num = key.Pose.Position.X - centre.X;
                    float num2 = key.Pose.Position.Z - centre.Z;
                    float num3 = MathF.Sqrt(num * num + num2 * num2);
                    if (!value.HasSent || value.TeleportPending || key.Entity.InterestKind == EntityInterestKind.Player || realTime - value.LastSentTime >= CreatureInterest.GetSnapshotInterval(num3) - 1E-06) {
                        m_interested.Add((key, value, num3));
                    }
                }
            }
            if (!client.Client.IsSuspended && m_interested.Count != 0) {
                m_interested.Sort(m_interestComparison);
                WriteSnapshots(client, realTime, serverTime);
            }
        }
    }

    private void SelectSpawns(ClientRecord client, bool fullPass) {
        m_candidates.Clear();
        m_selected.Clear();
        m_spawnList.Clear();
        foreach (EntityRecord record in m_records) {
            if (record.IsRemoved) {
                continue;
            }
            bool flag = client.Held.TryGetValue(record, out var value) && !value.IsLeaving;
            if (!fullPass && !record.IsNew && !flag) {
                continue;
            }
            IReplicatedEntity entity = record.Entity;
            IReplicatedEntity root = entity;
            bool flag2;
            if (record.IsBlockEntity) {
                flag2 = ((entity.ComponentBlockEntity == null) ? (CreatureInterest.TryGetRoot(entity, out var root2) && client.Interest.IsRelevant(entity, root2, flag)) : entity.IsOpenFor(client.Client));
            }
            else {
                if (!CreatureInterest.TryGetRoot(entity, out root) || !m_byEntity.TryGetValue(root, out var value2)) {
                    continue;
                }
                bool leaving = client.Held.TryGetValue(value2, out var value3) && !value3.IsLeaving;
                flag2 = (!fullPass && !record.IsNew) || client.Interest.IsRelevant(entity, root, leaving);
            }
            if (flag2) {
                bool item = !record.IsBlockEntity && entity.Owner == client.Client;
                Vector3 position = root.Position;
                float num = position.X - client.Interest.Centre.X;
                float num2 = position.Z - client.Interest.Centre.Z;
                float item2 = MathF.Sqrt(num * num + num2 * num2);
                m_candidates.Add((record, item2, item));
            }
        }
        m_candidates.Sort(m_candidateComparison);
        int num3 = (client.Client.UsesMobileEntityLimit ? 128 : 512);
        foreach (var candidate in m_candidates) {
            EntityRecord item3 = candidate.Record;
            if (!item3.IsBlockEntity) {
                int num4 = CountNeeded(client, item3, 0);
                if (num4 >= 0 && num4 <= num3) {
                    num3 -= num4;
                    SelectChain(client, item3);
                }
            }
            else {
                SelectRecord(client, item3);
            }
        }
        foreach (KeyValuePair<EntityRecord, HeldEntity> item4 in client.Held) {
            if (!m_selected.Contains(item4.Key)) {
                item4.Value.IsLeaving = true;
                if (!item4.Key.IsBlockEntity && m_spawnList.Count != 0) {
                    client.Refill = true;
                }
            }
        }
    }

    private int CountNeeded(ClientRecord client, EntityRecord record, int depth) {
        if (m_selected.Contains(record)) {
            return 0;
        }
        if (depth >= 3 || record.IsRemoved) {
            return -1;
        }
        if (record.Entity.Owner != client.Client && !record.Entity.IsVisibleToOthers) {
            return -1;
        }
        IReplicatedEntity parent = record.Entity.Parent;
        if (parent == null) {
            return 1;
        }
        if (!m_byEntity.TryGetValue(parent, out var value) || value.IsBlockEntity) {
            return -1;
        }
        int num = CountNeeded(client, value, depth + 1);
        if (num < 0) {
            return -1;
        }
        return num + 1;
    }

    private void SelectChain(ClientRecord client, EntityRecord record) {
        if (!m_selected.Contains(record)) {
            IReplicatedEntity parent = record.Entity.Parent;
            if (parent != null) {
                SelectChain(client, m_byEntity[parent]);
            }
            SelectRecord(client, record);
        }
    }

    private void SelectRecord(ClientRecord client, EntityRecord record) {
        if (m_selected.Add(record)) {
            if (!client.Held.TryGetValue(record, out var value)) {
                m_spawnList.Add(record);
            }
            else if (!value.StateMissed) {
                value.IsLeaving = false;
            }
        }
    }

    private static int GetBodyLimit(ClientRecord client) {
        if (!client.Client.UsesMobileEntityLimit) {
            return 512;
        }
        return 128;
    }

    private void WriteSpawns(ClientRecord client, double realTime, double serverTime) {
        int num = (client.Client.UsesMobileEntityLimit ? 128 : 512);
        foreach (EntityRecord key in client.Held.Keys) {
            if (!key.IsBlockEntity) {
                num--;
            }
        }
        EntitySpawnMessage entitySpawnMessage = null;
        int num2 = 0;
        foreach (EntityRecord spawn in m_spawnList) {
            int parentNetId = 0;
            HeldEntity value = null;
            if (!spawn.IsBlockEntity) {
                if (num <= 0) {
                    continue;
                }
                IReplicatedEntity parent = spawn.Entity.Parent;
                if (parent != null) {
                    if (!client.Held.TryGetValue(m_byEntity[parent], out value) || value.IsLeaving) {
                        continue;
                    }
                    parentNetId = value.Record.NetId;
                }
            }
            EnsurePose(spawn);
            EntitySpawnEntry entry = (spawn.IsBlockEntity ? new EntitySpawnEntry {
                NetId = spawn.NetId,
                TemplateIndex = spawn.Entity.TemplateIndex,
                PlayerIndex = -1,
                IsBlockEntity = true,
                Coordinates = spawn.Entity.Coordinates,
                States = GetSpawnStates(spawn, IsPrivilegedHolder(spawn, client.Client))
            } : new EntitySpawnEntry {
                NetId = spawn.NetId,
                TemplateIndex = spawn.Entity.TemplateIndex,
                PlayerIndex = spawn.Entity.PlayerIndex,
                IsYours = (spawn.Entity.Owner != null && spawn.Entity.Owner == client.Client),
                PlayIntro = (spawn.Entity.Owner != null && spawn.Entity.Owner == client.Client && spawn.Entity.PlaysIntro),
                Position = spawn.Pose.Position,
                Yaw = spawn.Pose.Yaw,
                ParentNetId = parentNetId,
                States = GetSpawnStates(spawn, IsPrivilegedHolder(spawn, client.Client))
            });
            if (entry.TemplateIndex < 0 || (spawn.IsBlockEntity ? (!EntitySpawnMessage.IsValidCoordinates(entry.Coordinates)) : (entry.PlayerIndex < 0))) {
                if (!spawn.InvalidLogged) {
                    spawn.InvalidLogged = true;
                    if (spawn.IsBlockEntity) {
                        Log.Error($"Block entity {spawn.NetId} not spawned: template {entry.TemplateIndex}, coordinates {entry.Coordinates} (Net/Entities)");
                    }
                    else {
                        Log.Error($"Entity {spawn.NetId} not spawned: template {entry.TemplateIndex}, player index {entry.PlayerIndex} (Net/Entities)");
                    }
                }
                continue;
            }
            if (!spawn.IsBlockEntity && spawn.Entity.InterestKind != EntityInterestKind.Player) {
                entry.SpawnValues = GetSpawnValues(spawn);
                if (entry.SpawnValues == null) {
                    continue;
                }
            }
            int entrySize = EntitySpawnMessage.GetEntrySize(in entry);
            if (entitySpawnMessage != null && (entitySpawnMessage.Entries.Count >= 16 || num2 + entrySize > 4096)) {
                m_transport.Send(client.Client, entitySpawnMessage);
                entitySpawnMessage = null;
            }
            if (entitySpawnMessage == null) {
                entitySpawnMessage = (EntitySpawnMessage)(MessageRegistry.Get(typeof(EntitySpawnMessage))?.Rent());
                entitySpawnMessage.ServerGameTime = serverTime;
                num2 = 9;
            }
            entitySpawnMessage.Entries.Add(entry);
            num2 += entrySize;
            SpawnsSent++;
            HeldEntity value2 = new HeldEntity {
                Record = spawn,
                SpawnFlush = m_flushIndex,
                SpawnTime = realTime,
                LastSentTime = realTime,
                LastSentPosition = spawn.Pose.Position,
                SentParent = value
            };
            client.Held.Add(spawn, value2);
            spawn.Holders++;
            if (!spawn.IsBlockEntity) {
                num--;
            }
        }
        if (entitySpawnMessage != null) {
            m_transport.Send(client.Client, entitySpawnMessage);
        }
    }

    private void WriteStates(double serverTime) {
        bool flag = false;
        foreach (EntityRecord record in m_records) {
            record.ChangedStates.Clear();
            record.ChangedPrivilegedStates.Clear();
            record.HasChangedPrivileged = false;
            record.ParentRecord = null;
            if (record.IsRemoved || record.Holders <= 0) {
                continue;
            }
            if (!record.IsBlockEntity) {
                record.ParentRecord = FindParentRecord(record);
            }
            bool flag2 = record.HasPrivileged && HasPrivilegedHolder(record);
            for (int i = 0; i < record.Components.Length; i++) {
                INetworkComponent networkComponent = record.Components[i];
                bool flag3 = NetComponentKinds.IsPrivileged((byte)networkComponent.NetworkKind);
                if (!(!flag3 | flag2)) {
                    continue;
                }
                try {
                    if (networkComponent.GetNetworkChanges() == NetworkChanges.None) {
                        continue;
                    }
                }
                catch (Exception ex) {
                    DropState((byte)networkComponent.NetworkKind, "GetNetworkChanges threw: " + ex.Message);
                    continue;
                }
                if (TryWriteState(networkComponent, out var state)) {
                    if (!flag3) {
                        record.ChangedStates.Add(state);
                    }
                    if (record.HasPrivileged) {
                        record.ChangedPrivilegedStates.Add(state);
                    }
                    record.HasChangedPrivileged |= flag3;
                    flag = true;
                    networkComponent.CommitNetworkState();
                }
            }
        }
        foreach (ClientRecord client in m_clients) {
            EntityStateMessage msg = null;
            int msgSize = 0;
            WriteParents(client, serverTime, ref msg, ref msgSize);
            if (flag) {
                foreach (EntityRecord record2 in m_records) {
                    if ((record2.ChangedPrivilegedStates.Count == 0 && record2.ChangedStates.Count == 0) || !client.Held.TryGetValue(record2, out var value) || value.SpawnFlush == m_flushIndex) {
                        continue;
                    }
                    List<ComponentStateEntry> list = record2.ChangedStates;
                    if (record2.HasChangedPrivileged) {
                        if (!value.IsLeaving && IsPrivilegedHolder(record2, client.Client)) {
                            list = record2.ChangedPrivilegedStates;
                        }
                        else if (record2.IsBlockEntity && !value.StateMissed) {
                            value.StateMissed = true;
                            value.IsLeaving = true;
                            record2.IsNew = true;
                        }
                    }
                    if (list.Count != 0) {
                        AddStateEntry(client, serverTime, record2.NetId, list, ref msg, ref msgSize);
                    }
                }
            }
            if (msg != null) {
                m_transport.Send(client.Client, msg);
            }
        }
    }

    private void AddStateEntry(ClientRecord client, double serverTime, int netId, List<ComponentStateEntry> states, ref EntityStateMessage msg, ref int msgSize) {
        int entrySize = EntityStateMessage.GetEntrySize(netId, states);
        if (msg != null && (msg.Entries.Count >= 64 || msgSize + entrySize > 4096)) {
            m_transport.Send(client.Client, msg);
            msg = null;
        }
        if (msg == null) {
            msg = (EntityStateMessage)(MessageRegistry.Get(typeof(EntityStateMessage))?.Rent());
            msg.ServerGameTime = serverTime;
            msgSize = 9;
        }
        msg.Entries.Add((netId, states));
        msgSize += entrySize;
        StateEntriesSent++;
        for (int i = 0; i < states.Count; i++) {
            ComponentStateEntry componentStateEntry = states[i];
            byte kind = (byte)componentStateEntry.Kind;
            if (kind < KindCount) {
                StatesSentByKind[kind]++;
                StateBytesSentByKind[kind] += componentStateEntry.Count;
            }
        }
    }

    private static int CountKinds() {
        int num = 0;
        foreach (int enumValue in EnumUtils.GetEnumValues<NetComponentKind>()) {
            NetComponentKind netComponentKind = (NetComponentKind)enumValue;
            if ((int)netComponentKind > num) {
                num = (int)netComponentKind;
            }
        }
        return num + 1;
    }

    private EntityRecord FindParentRecord(EntityRecord record) {
        IReplicatedEntity parent = record.Entity.Parent;
        if (parent == null || !m_byEntity.TryGetValue(parent, out var value) || value.IsBlockEntity || value.IsRemoved) {
            return null;
        }
        return value;
    }

    private void WriteParents(ClientRecord client, double serverTime, ref EntityStateMessage msg, ref int msgSize) {
        foreach (KeyValuePair<EntityRecord, HeldEntity> item in client.Held) {
            EntityRecord key = item.Key;
            HeldEntity value = item.Value;
            if (key.IsBlockEntity || key.IsRemoved || value.IsLeaving || value.SpawnFlush == m_flushIndex) {
                continue;
            }
            HeldEntity heldEntity = null;
            if (key.ParentRecord != null && client.Held.TryGetValue(key.ParentRecord, out var value2) && !value2.IsLeaving && FitsChain(client, key, value2)) {
                heldEntity = value2;
            }
            HeldEntity sentParent = value.SentParent;
            if (heldEntity != sentParent) {
                if (heldEntity == null && sentParent != null && (!client.Held.TryGetValue(sentParent.Record, out var value3) || value3 != sentParent)) {
                    value.SentParent = null;
                    continue;
                }
                value.SentParent = heldEntity;
                m_scratch.Length = 0;
                m_scratch.WritePackedInt32(heldEntity?.Record.NetId ?? 0);
                byte[] bytes = m_scratch.GetBytes();
                List<ComponentStateEntry> states = new List<ComponentStateEntry>(1) {
                    new ComponentStateEntry(NetComponentKind.Body, bytes, 0, bytes.Length)
                };
                AddStateEntry(client, serverTime, key.NetId, states, ref msg, ref msgSize);
                ParentStatesSent++;
            }
        }
    }

    private static bool IsCurrent(ClientRecord client, HeldEntity held) {
        if (client.Held.TryGetValue(held.Record, out var value)) {
            return value == held;
        }
        return false;
    }

    private static bool FitsChain(ClientRecord client, EntityRecord record, HeldEntity parentHeld) {
        int num = 0;
        while (parentHeld != null) {
            if (num == 2 || parentHeld.Record == record) {
                return false;
            }
            HeldEntity sentParent = parentHeld.SentParent;
            parentHeld = ((sentParent != null && client.Held.TryGetValue(sentParent.Record, out var value) && value == sentParent) ? sentParent : null);
            num++;
        }
        return true;
    }

    private void WriteSnapshots(ClientRecord client, double realTime, double serverTime) {
        Point2 anchor = SnapshotCodec.GetAnchor(client.Interest.Centre);
        int headerSize = SnapshotCodec.GetHeaderSize(anchor, 32);
        EntitySnapshotMessage entitySnapshotMessage = null;
        int num = 0;
        int num2 = 0;
        foreach (var item3 in m_interested) {
            EntityRecord item = item3.Record;
            HeldEntity item2 = item3.Held;
            EntityPose state = item.Pose;
            state.Flags &= 223;
            if (item2.TeleportPending || Vector3.Distance(state.Position, item2.LastSentPosition) > 4f) {
                state.Flags |= 32;
            }
            int recordSize = SnapshotCodec.GetRecordSize(item.NetId, SnapshotCodec.GetWireFlags(in state));
            bool flag = entitySnapshotMessage == null || entitySnapshotMessage.Records.Count >= 32 || num + recordSize > 959;
            num2 += recordSize + (flag ? headerSize : 0);
            if (num2 > 1024) {
                break;
            }
            if (flag) {
                if (entitySnapshotMessage != null) {
                    SendSnapshot(client, entitySnapshotMessage, num);
                }
                entitySnapshotMessage = (EntitySnapshotMessage)(MessageRegistry.Get(typeof(EntitySnapshotMessage))?.Rent());
                entitySnapshotMessage.ServerGameTime = serverTime;
                entitySnapshotMessage.Anchor = anchor;
                num = headerSize;
            }
            entitySnapshotMessage.Records.Add((item.NetId, state));
            num += recordSize;
            item2.HasSent = true;
            item2.LastSent = item.Quantized;
            item2.LastSentTime = realTime;
            item2.LastSentPosition = state.Position;
            item2.TeleportPending = false;
            RecordsSent++;
        }
        if (entitySnapshotMessage != null) {
            SendSnapshot(client, entitySnapshotMessage, num);
        }
    }

    private void SendSnapshot(ClientRecord client, EntitySnapshotMessage msg, int bytes) {
        m_transport.Send(client.Client, msg);
        SnapshotMessagesSent++;
        SnapshotBytesSent += bytes;
    }

    private void EnsurePose(EntityRecord record) {
        if (record.PoseTick != m_poseTick) {
            EntityPose pose;
            if (!record.IsBlockEntity) {
                record.Entity.GetPose(out pose);
            }
            else {
                Point3 coordinates = record.Entity.Coordinates;
                pose = new EntityPose {
                    Position = new Vector3((float)coordinates.X + 0.5f, (float)coordinates.Y + 0.5f, (float)coordinates.Z + 0.5f)
                };
            }
            record.PoseTeleport = (pose.Flags & 0x20) != 0;
            record.PoseFinite = IsFinite(pose.Position);
            pose.Position = NetSerialization.ClampPosition(pose.Position);
            record.Pose = pose;
            record.Quantized = SnapshotCodec.Quantize(in pose);
            record.PoseTick = m_poseTick;
        }
    }

    private static void RecordHistory(EntityRecord record, double realTime) {
        if (!record.PoseFinite) {
            record.HistoryGap = true;
            return;
        }
        record.History.Add(realTime, record.Pose.Position, record.PoseTeleport || record.HistoryGap);
        record.HistoryGap = false;
    }

    private static bool IsFinite(Vector3 v) {
        if (!float.IsNaN(v.X) && !float.IsInfinity(v.X) && !float.IsNaN(v.Y) && !float.IsInfinity(v.Y) && !float.IsNaN(v.Z)) {
            return !float.IsInfinity(v.Z);
        }
        return false;
    }

    private List<ComponentStateEntry> GetSpawnStates(EntityRecord record, bool includePrivileged) {
        if (record.SpawnStatesFlush != m_flushIndex) {
            record.SpawnStatesFlush = m_flushIndex;
            record.SpawnStates.Clear();
            for (int i = 0; i < record.Components.Length; i++) {
                INetworkComponent networkComponent = record.Components[i];
                if (!NetComponentKinds.IsPrivileged((byte)networkComponent.NetworkKind) && TryWriteState(networkComponent, out var state)) {
                    record.SpawnStates.Add(state);
                }
            }
        }
        if (!includePrivileged || !record.HasPrivileged) {
            return record.SpawnStates;
        }
        if (record.PrivilegedSpawnStatesFlush != m_flushIndex) {
            record.PrivilegedSpawnStatesFlush = m_flushIndex;
            record.PrivilegedSpawnStates.Clear();
            int num = 0;
            for (int j = 0; j < record.Components.Length; j++) {
                INetworkComponent networkComponent2 = record.Components[j];
                if (NetComponentKinds.IsPrivileged((byte)networkComponent2.NetworkKind)) {
                    if (TryWriteState(networkComponent2, out var state2)) {
                        record.PrivilegedSpawnStates.Add(state2);
                    }
                }
                else if (num < record.SpawnStates.Count && record.SpawnStates[num].Kind == networkComponent2.NetworkKind) {
                    record.PrivilegedSpawnStates.Add(record.SpawnStates[num++]);
                }
            }
        }
        return record.PrivilegedSpawnStates;
    }

    private static bool IsPrivilegedHolder(EntityRecord record, NetworkClient client) {
        if (!record.IsBlockEntity) {
            if (record.Entity.Owner != null) {
                return record.Entity.Owner == client;
            }
            return false;
        }
        if (client != null) {
            return record.Entity.IsOpenFor(client);
        }
        return false;
    }

    private bool HasPrivilegedHolder(EntityRecord record) {
        foreach (ClientRecord client in m_clients) {
            if (client.Held.TryGetValue(record, out var value) && !value.IsLeaving && IsPrivilegedHolder(record, client.Client)) {
                return true;
            }
        }
        return false;
    }

    private bool TryWriteState(INetworkComponent component, out ComponentStateEntry state) {
        state = default;
        m_scratch.Length = 0;
        try {
            component.WriteNetworkState(m_scratch, includePublic: true, NetComponentKinds.IsPrivileged((byte)component.NetworkKind));
        }
        catch (Exception ex) {
            DropState((byte)component.NetworkKind, "WriteNetworkState threw: " + ex.Message);
            goto IL_00e3;
        }
        int num = Math.Max(m_scratch.Length, m_scratch.Position);
        if (num <= 256) {
            byte[] bytes = m_scratch.GetBytes();
            state = new ComponentStateEntry(component.NetworkKind, bytes, 0, bytes.Length);
            return true;
        }
        DropState((byte)component.NetworkKind, $"state of {Math.Max(m_scratch.Length, m_scratch.Position)} bytes, more than {256}");
        goto IL_00e3;
        IL_00e3:
        return false;
    }

    private void DropState(byte kind, string reason) {
        StatesDropped++;
        if (m_loggedKinds.Add(kind)) {
            Log.Error($"{(NetComponentKind)kind} component state not sent: {reason} (Net/Entities)");
        }
    }

    private INetworkComponent[] SelectComponents(IReplicatedEntity entity) {
        List<INetworkComponent> list = new List<INetworkComponent>();
        IList<INetworkComponent> components = entity.Components;
        if (components != null) {
            foreach (INetworkComponent item in components) {
                if (item == null) {
                    continue;
                }
                byte networkKind = (byte)item.NetworkKind;
                bool flag = false;
                for (int i = 0; i < list.Count; i++) {
                    if ((uint)list[i].NetworkKind == networkKind) {
                        flag = true;
                    }
                }
                if ((!EntityStateMessage.IsDefinedKind(networkKind) | flag) || list.Count >= 8) {
                    DropState(networkKind, flag ? "kind twice in one entity" : "undefined kind or too many components");
                }
                else {
                    list.Add(item);
                }
            }
        }
        return list.ToArray();
    }

    private static int CompareInterest((EntityRecord Record, float Distance, bool IsOwn) a, (EntityRecord Record, float Distance, bool IsOwn) b) {
        if (a.IsOwn != b.IsOwn) {
            if (!a.IsOwn) {
                return 1;
            }
            return -1;
        }
        int num = a.Distance.CompareTo(b.Distance);
        if (num != 0) {
            return num;
        }
        return a.Record.NetId.CompareTo(b.Record.NetId);
    }

    private List<EntitySpawnValue> GetSpawnValues(EntityRecord record) {
        if (record.SpawnValuesFlush != m_flushIndex) {
            record.SpawnValuesFlush = m_flushIndex;
            try {
                List<EntitySpawnValue> list = new List<EntitySpawnValue>();
                record.Entity.CaptureSpawnValues(list);
                string text = EntitySpawnValues.Check(list);
                if (text != null) {
                    throw new InvalidOperationException(text);
                }
                record.SpawnValues = list;
            }
            catch (Exception ex) {
                record.SpawnValues = null;
                if (!record.InvalidLogged) {
                    record.InvalidLogged = true;
                    Log.Error($"Entity {record.NetId} spawn values not sent: {ex.Message} (Net/Entities)");
                }
            }
        }
        return record.SpawnValues;
    }

    private static int CompareCandidates((EntityRecord Record, HeldEntity Held, float Distance) a, (EntityRecord Record, HeldEntity Held, float Distance) b) {
        int num = a.Distance.CompareTo(b.Distance);
        if (num != 0) {
            return num;
        }
        return a.Record.NetId.CompareTo(b.Record.NetId);
    }
}
