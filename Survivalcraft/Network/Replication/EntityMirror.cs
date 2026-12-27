using System;
using System.Collections.Generic;
using Comms;
using Engine;

namespace Game;

public class EntityMirror {
    private sealed class MirroredEntity {
        public EntityInterpolator Interpolator;

        public double LastStamp;

        public int NetId;

        public int ParentNetId;

        public bool IsOwn;

        public bool IsBlockEntity;

        public bool IsPlayer;
    }

    private const int BodyLimit = 512;

    private readonly GameEntitySink m_sink;

    private readonly Action<string> m_protocolViolation;

    private readonly Dictionary<int, MirroredEntity> m_entities = new Dictionary<int, MirroredEntity>();

    private readonly List<MirroredEntity> m_mirrored = new List<MirroredEntity>();

    private int m_bodyCount;

    private bool m_failed;

    public int IgnoredStates;

    public int IgnoredRecords;

    public int ParentsApplied;

    public int IgnoredDespawns;

    public int OwnNetId { get; private set; }

    public int Count => m_entities.Count;

    public bool HasFailed => m_failed;

    public string FailureDetail { get; private set; }

    public EntityMirror(GameEntitySink sink, Action<string> protocolViolation) {
        if (sink == null) {
            throw new ArgumentNullException("sink");
        }
        if (protocolViolation == null) {
            throw new ArgumentNullException("protocolViolation");
        }
        m_sink = sink;
        m_protocolViolation = protocolViolation;
    }

    public bool Contains(int netId) {
        return m_entities.ContainsKey(netId);
    }

    public bool IsBlockEntity(int netId) {
        if (m_entities.TryGetValue(netId, out var value)) {
            return value.IsBlockEntity;
        }
        return false;
    }

    public EntityInterpolator GetInterpolator(int netId) {
        if (!m_entities.TryGetValue(netId, out var value)) {
            return null;
        }
        return value.Interpolator;
    }

    public static void ApplyComponentState(INetworkComponent component, in ComponentStateEntry state) {
        if (component == null) {
            throw new ArgumentNullException("component");
        }
        int count = state.Count;
        if ((uint)count > 256u || (count > 0 && (state.Bytes == null || state.Offset < 0 || state.Bytes.Length - count < state.Offset))) {
            throw new InvalidOperationException($"{state.Kind} state of {state.Count} bytes outside its array.");
        }
        byte[] array;
        if (count == 0) {
            array = new byte[0];
        }
        else if (state.Offset == 0 && state.Bytes.Length == count) {
            array = state.Bytes;
        }
        else {
            array = new byte[count];
            Array.Copy(state.Bytes, state.Offset, array, 0, count);
        }
        Reader reader = new Reader(array);
        component.ReadNetworkState(reader, includePublic: true, includePrivileged: false);
        if (reader.Position != array.Length) {
            throw new InvalidOperationException($"{state.Kind} state consumed {reader.Position} of {array.Length} bytes.");
        }
    }

    public void OnSpawn(EntitySpawnMessage msg) {
        if (m_failed || msg == null) {
            return;
        }
        int count = msg.Entries.Count;
        if ((uint)(count - 1) >= 16u) {
            Violation("Invalid entity spawn count " + count);
            return;
        }
        for (int i = 0; i < msg.Entries.Count; i++) {
            EntitySpawnEntry entry = msg.Entries[i];
            string reason = CheckSpawn(in entry);
            if (reason == null && !m_sink.CanSpawn(ref entry, out reason)) {
                reason = "Spawn of NetId " + entry.NetId + " refused: " + (reason ?? "no reason");
            }
            if (reason != null) {
                Violation(reason);
                break;
            }
            try {
                m_sink.Spawn(ref entry);
            }
            catch (Exception ex) {
                Violation($"Spawn of NetId {entry.NetId} failed: {ex.Message}");
                break;
            }
            MirroredEntity mirroredEntity = new MirroredEntity {
                NetId = entry.NetId,
                ParentNetId = entry.ParentNetId,
                IsOwn = entry.IsYours,
                IsBlockEntity = entry.IsBlockEntity,
                IsPlayer = IsPlayerSpawn(in entry),
                LastStamp = msg.ServerGameTime
            };
            if (!entry.IsBlockEntity) {
                m_bodyCount++;
            }
            if (entry.IsYours) {
                OwnNetId = entry.NetId;
            }
            else if (!entry.IsBlockEntity) {
                mirroredEntity.Interpolator = new EntityInterpolator();
                EntityPose state = new EntityPose {
                    Position = entry.Position,
                    Yaw = entry.Yaw
                };
                mirroredEntity.Interpolator.Add(msg.ServerGameTime, in state);
                m_mirrored.Add(mirroredEntity);
            }
            m_entities.Add(entry.NetId, mirroredEntity);
        }
    }

    public void OnDespawn(EntityDespawnMessage msg) {
        if (m_failed || msg == null) {
            return;
        }
        foreach (var entry in msg.Entries) {
            int item = entry.NetId;
            if (!m_entities.TryGetValue(item, out var value)) {
                IgnoredDespawns++;
                continue;
            }
            m_entities.Remove(item);
            if (!value.IsBlockEntity) {
                m_bodyCount--;
                foreach (MirroredEntity value2 in m_entities.Values) {
                    if (value2.ParentNetId == value.NetId) {
                        value2.ParentNetId = 0;
                    }
                }
            }
            if (value.IsOwn) {
                OwnNetId = 0;
            }
            else if (!value.IsBlockEntity) {
                m_mirrored.Remove(value);
            }
            try {
                m_sink.Despawn(item);
            }
            catch (Exception ex) {
                Violation($"Despawn of NetId {item} failed: {ex.Message}");
                break;
            }
        }
    }

    public void OnState(EntityStateMessage msg) {
        if (m_failed || msg == null) {
            return;
        }
        foreach (var (num, list) in msg.Entries) {
            if (!m_entities.TryGetValue(num, out var value)) {
                IgnoredStates++;
                continue;
            }
            string text = EntityStateMessage.CheckStates(list, 1);
            if (text == null) {
                text = CheckPrivileged(list, value.IsOwn || value.IsBlockEntity);
            }
            if (text == null) {
                text = CheckPlayerStates(list, value.IsPlayer);
            }
            if (text != null) {
                Violation($"States of NetId {num}: {text}");
                break;
            }
            for (int i = 0; i < list.Count; i++) {
                ComponentStateEntry state = list[i];
                if (state.Kind == NetComponentKind.Body) {
                    if (!ApplyParent(num, value, in state)) {
                        return;
                    }
                    continue;
                }
                try {
                    m_sink.ApplyState(num, ref state);
                }
                catch (Exception ex) {
                    Violation($"{state.Kind} state of NetId {num}: {ex.Message}");
                    return;
                }
            }
        }
    }

    public void OnSnapshot(EntitySnapshotMessage msg) {
        if (m_failed || msg == null) {
            return;
        }
        double serverGameTime = msg.ServerGameTime;
        for (int i = 0; i < msg.Records.Count; i++) {
            var (key, state) = msg.Records[i];
            if (!m_entities.TryGetValue(key, out var value) || value.IsOwn || value.IsBlockEntity || !(serverGameTime > value.LastStamp)) {
                IgnoredRecords++;
                continue;
            }
            value.LastStamp = serverGameTime;
            value.Interpolator.Add(serverGameTime, in state);
        }
    }

    public void Update(double renderTime) {
        if (m_failed) {
            return;
        }
        for (int i = 0; i < m_mirrored.Count; i++) {
            MirroredEntity mirroredEntity = m_mirrored[i];
            if (mirroredEntity.Interpolator.Sample(renderTime, out var state)) {
                state.Position = NetSerialization.ClampPosition(state.Position);
                m_sink.SetPose(mirroredEntity.NetId, ref state);
            }
        }
    }

    private string CheckSpawn(in EntitySpawnEntry entry) {
        int netId = entry.NetId;
        if ((uint)(netId - 1) >= 268435455u) {
            return $"Spawn NetId {netId} outside 1..{268435455}";
        }
        if (m_entities.ContainsKey(netId)) {
            return $"Spawn of NetId {netId}, already present";
        }
        if (!entry.IsBlockEntity) {
            if (m_bodyCount >= BodyLimit) {
                return $"More than {BodyLimit} bodies (spawn of NetId {netId})";
            }
        }
        else if (Count - m_bodyCount >= 512) {
            return $"More than {512} open containers (spawn of NetId {netId})";
        }
        if (entry.PlayIntro && !entry.IsYours) {
            return $"Spawn of NetId {netId} plays the intro but is not the own entity";
        }
        if (entry.IsYours && OwnNetId != 0) {
            return $"Second own entity {netId} while {OwnNetId} exists";
        }
        if (entry.IsBlockEntity && (entry.IsYours || entry.PlayIntro)) {
            return $"Block entity {netId} with IsYours or PlayIntro";
        }
        if (entry.IsBlockEntity && !EntitySpawnMessage.IsValidCoordinates(entry.Coordinates)) {
            return $"Block entity {netId} at {entry.Coordinates}, out of range";
        }
        if (entry.TemplateIndex < 0 || (!entry.IsBlockEntity && entry.PlayerIndex < 0)) {
            return $"Spawn of NetId {netId} with template {entry.TemplateIndex}, player index {entry.PlayerIndex}";
        }
        string text = EntitySpawnMessage.CheckExtensions(in entry);
        if (text == null) {
            text = CheckParent(netId, entry.ParentNetId);
        }
        if (text != null) {
            return $"Spawn of NetId {netId}: {text}";
        }
        text = EntityStateMessage.CheckStates(entry.States, 0);
        if (text == null) {
            text = CheckPrivileged(entry.States, entry.IsYours || entry.IsBlockEntity);
        }
        if (text == null) {
            text = CheckNoBodyState(entry.States);
        }
        if (text == null) {
            text = CheckPlayerStates(entry.States, IsPlayerSpawn(in entry));
        }
        if (text != null) {
            return $"Spawn of NetId {netId}: {text}";
        }
        return null;
    }

    private static string CheckSpawnExtensions(in EntitySpawnEntry entry) {
        if (entry.IsBlockEntity && (entry.ParentNetId != 0 || entry.SpawnValues != null)) {
            return "BlockEntity cannot have ParentNetId or SpawnValues.";
        }
        if (entry.SpawnValues != null && (entry.IsYours || entry.PlayIntro)) {
            return "SpawnValues not allowed on player spawn.";
        }
        if ((uint)entry.ParentNetId > 268435455u || entry.ParentNetId == entry.NetId) {
            return $"Invalid ParentNetId {entry.ParentNetId}.";
        }
        if (entry.SpawnValues == null) {
            return null;
        }
        if (entry.SpawnValues.Count > 14) {
            return $"EntitySpawnValues count {entry.SpawnValues.Count} > {14}.";
        }
        uint num = 0u;
        for (int i = 0; i < entry.SpawnValues.Count; i++) {
            byte id = (byte)entry.SpawnValues[i].Id;
            if (id == 0 || id > 14 || (num & (uint)(1 << (int)id)) != 0) {
                return $"Invalid or duplicate EntitySpawnValues key {id}.";
            }
            num |= (uint)(1 << (int)id);
        }
        return null;
    }

    public static int GetBodyLimit() {
        return BodyLimit;
    }

    private bool ApplyParent(int netId, MirroredEntity mirrored, in ComponentStateEntry state) {
        string text = null;
        int num = 0;
        if (mirrored.IsBlockEntity) {
            text = "Body state of a block entity";
        }
        else {
            try {
                int count = state.Count;
                byte[] array = new byte[count];
                Array.Copy(state.Bytes, state.Offset, array, 0, count);
                Reader reader = new Reader(array);
                num = reader.ReadPackedInt32(0, 268435455);
                if (reader.Position != count) {
                    text = "Body state longer than its parent NetId";
                }
            }
            catch (Exception ex) {
                text = "Body state: " + ex.Message;
                goto IL_00e0;
            }
            if (text == null) {
                text = CheckParent(netId, num);
            }
            if (text == null) {
                mirrored.ParentNetId = num;
                ParentsApplied++;
                try {
                    m_sink.SetParent(netId, num);
                }
                catch (Exception ex) {
                    text = "Parent not applied: " + ex.Message;
                    goto IL_00e0;
                }
                return true;
            }
        }
        goto IL_00e0;
        IL_00e0:
        Violation($"States of NetId {netId}: {text}");
        return false;
    }

    private static string CheckNoBodyState(IList<ComponentStateEntry> states) {
        if (states != null) {
            for (int i = 0; i < states.Count; i++) {
                if (states[i].Kind == NetComponentKind.Body) {
                    return "Body state in a spawn";
                }
            }
        }
        return null;
    }

    private string CheckParent(int netId, int parentNetId) {
        int num = 0;
        while (parentNetId != 0) {
            if (parentNetId == netId || num == 2) {
                return "Invalid spawn parent chain";
            }
            if (!m_entities.TryGetValue(parentNetId, out var value) || value.IsBlockEntity) {
                return "Unspawned body parent " + parentNetId;
            }
            parentNetId = value.ParentNetId;
            num++;
        }
        return null;
    }

    private static bool IsPlayerSpawn(in EntitySpawnEntry entry) {
        if (!entry.IsBlockEntity) {
            return entry.SpawnValues == null;
        }
        return false;
    }

    private static string CheckPlayerStates(IList<ComponentStateEntry> states, bool isPlayer) {
        if (!isPlayer || states == null) {
            return null;
        }
        for (int i = 0; i < states.Count; i++) {
            byte kind = (byte)states[i].Kind;
            if (kind == 18 || states[i].Kind == NetComponentKind.Spawn) {
                return $"{states[i].Kind} state for a player";
            }
        }
        return null;
    }

    private static string CheckPrivileged(IList<ComponentStateEntry> states, bool allowPrivileged) {
        if (allowPrivileged || states == null) {
            return null;
        }
        for (int i = 0; i < states.Count; i++) {
            byte kind = (byte)states[i].Kind;
            if ((uint)(kind - 5) < 6u) {
                return $"Privileged {(NetComponentKind)kind} state for an entity that is neither the own one nor an open block entity";
            }
        }
        return null;
    }

    private void Violation(string detail) {
        if (!m_failed) {
            m_failed = true;
            FailureDetail = detail;
            Log.Warning($"Entity violation from the server: {detail} (Net/Security)");
            m_protocolViolation(detail);
        }
    }
}
