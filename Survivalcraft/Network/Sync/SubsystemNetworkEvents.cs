using System;
using System.Collections.Generic;
using Comms;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game;

public sealed class SubsystemNetworkEvents : Subsystem {
    public readonly struct Scope : IDisposable {
        private readonly SubsystemNetworkEvents m_owner;

        private readonly int m_serial;

        internal Scope(SubsystemNetworkEvents owner, bool localOnly, NetworkClient excluded) {
            m_owner = owner;
            m_serial = owner.Push(localOnly, excluded);
        }

        public void Dispose() {
            m_owner?.Pop(m_serial);
        }
    }

    private sealed class Connections {
        public IReadOnlyList<NetworkClient> Clients;

        public Func<NetworkClient, Vector3?> Viewer;

        public SubsystemSky Sky;

        public SubsystemFireworksBlockBehavior Fireworks;
    }

    private readonly Dictionary<NetworkClient, EffectsBatcher> m_batches = new Dictionary<NetworkClient, EffectsBatcher>();

    private readonly List<NetworkClient> m_excluded = new List<NetworkClient>();

    private readonly List<(int Serial, bool LocalOnly)> m_scopes = new List<(int, bool)>();

    private readonly List<NetworkClient> m_staleBatches = new List<NetworkClient>();

    private readonly Dictionary<NetworkClient, int> m_explosionsThisTick = new Dictionary<NetworkClient, int>();

    private readonly Writer m_sizeWriter = new Writer();

    private int m_nextSerial;

    private SubsystemNetwork m_network;

    private readonly Connections m_connections = new Connections();

    private SubsystemTime m_time;

    private SubsystemAudio m_audio;

    private SubsystemTerrain m_terrain;

    private SubsystemParticles m_particles;

    private readonly Dictionary<long, NetworkEmitter> m_emitters = new Dictionary<long, NetworkEmitter>();

    private readonly ReceiveBudget m_receiveBudget = ReceiveBudget.PerTick(320, 5);

    private int m_localOnly;

    private SubsystemPlayers distancePlayers;

    private HashSet<NetworkClient> cleanupClients;

    public ComponentPlayer ActingPlayer { get; set; }

    public int ExplosionsCapped { get; private set; }

    public long EffectsDropped { get; private set; }

    public NetworkClient ActionOwner { get; set; }

    internal Func<Entity, int> NetIdProvider { get; set; }

    internal Func<int, Entity> EntityProvider { get; set; }

    internal ServerSession Server => m_network?.Session as ServerSession;

    public bool IsCapturing {
        get {
            return m_localOnly == 0 && (Server != null ? m_network.HasRemoteClients : m_connections.Clients?.Count > 0);
        }
    }

    public bool AllowActionCapture {
        get {
            if (m_localOnly == 0) {
                return !m_excluded.Contains(ActionOwner);
            }
            return false;
        }
    }

    public event Action<EffectEvent, float> PlayEffect;

    public int NetIdOf(Entity entity) {
        return NetIdProvider?.Invoke(entity) ?? m_network?.GetEntityNetId(entity) ?? 0;
    }

    private Entity GetNetworkEntity(int netId) {
        if (EntityProvider == null) {
            return m_network?.GetNetworkEntity(netId);
        }
        return EntityProvider(netId);
    }

    public override void Load(ValuesDictionary valuesDictionary) {
        Bind(Project);
    }

    internal void Bind(Project project, bool playback = false) {
        m_network = project.FindSubsystem<SubsystemNetwork>(throwOnError: false);
        distancePlayers = project.FindSubsystem<SubsystemPlayers>(throwOnError: false);
        m_time = project.FindSubsystem<SubsystemTime>(throwOnError: true);
        m_audio = project.FindSubsystem<SubsystemAudio>(throwOnError: true);
        m_terrain = project.FindSubsystem<SubsystemTerrain>(throwOnError: false);
        m_particles = project.FindSubsystem<SubsystemParticles>(throwOnError: false);
        m_audio.NetworkEvents = this;
        if (playback) {
            m_connections.Sky = project.FindSubsystem<SubsystemSky>(throwOnError: false);
            m_connections.Fireworks = project.FindSubsystem<SubsystemFireworksBlockBehavior>(throwOnError: false);
            if (m_connections.Sky != null) {
                PlayEffect += m_connections.Sky.OnPlayEffect;
            }
            if (m_connections.Fireworks != null) {
                PlayEffect += m_connections.Fireworks.OnPlayEffect;
            }
        }
    }

    public void Capture(IReadOnlyList<NetworkClient> clients, Func<NetworkClient, Vector3?> viewer) {
        ArgumentNullException.ThrowIfNull(clients, "clients");
        ArgumentNullException.ThrowIfNull(viewer, "viewer");
        m_connections.Clients = clients;
        m_connections.Viewer = viewer;
    }

    public Scope LocalOnly() {
        return new Scope(this, localOnly: true, null);
    }

    public void CaptureSound(ActionSound sound, float delay, bool autoDelay, EffectPriority priority) {
        if (IsCapturing && SoundNames.IsValid(sound.Name)) {
            float num = EffectRanges.Audible(sound.Volume, sound.MinDistance);
            if (num > 0f) {
                Send(new EffectEvent {
                    Type = EffectType.Sound,
                    Sound = sound,
                    AutoDelay = autoDelay,
                    Priority = (byte)priority,
                    Delay = (byte)Math.Round(NetSerialization.ClampFinite(delay / 0.01f, 0f, 255f))
                }, sound.Position, num, ActionOwner);
            }
        }
    }

    public bool IsNearClient(Vector3 position, float range) {
        if (IsCapturing) {
            foreach (NetworkClient client in Server?.Clients ?? m_connections.Clients) {
                if (client.State == ServerJoinState.Playing && !client.IsSuspended && DistanceSquared(client, position) <= range * range) {
                    return true;
                }
            }
        }
        return false;
    }

    private static NetworkClient OwnerOf(ComponentPlayer player) {
        return player?.PlayerData.Owner;
    }

    public Scope PredictedBy(ComponentPlayer player) {
        return Excluding(OwnerOf(player));
    }

    public Scope ExcludeOwner(Entity entity) {
        return Excluding(OwnerOf(entity?.FindComponent<ComponentPlayer>()));
    }

    public Scope Excluding(NetworkClient owner) {
        return new Scope(this, localOnly: false, owner);
    }

    private int Push(bool localOnly, NetworkClient excluded) {
        if (++m_nextSerial < 1) {
            m_nextSerial = 1;
        }
        m_scopes.Add((m_nextSerial, localOnly));
        if (localOnly) {
            m_localOnly++;
        }
        else {
            m_excluded.Add(excluded);
        }
        return m_nextSerial;
    }

    private void Pop(int serial) {
        int num = m_scopes.Count - 1;
        while (num >= 0 && m_scopes[num].Serial != serial) {
            num--;
        }
        if (num < 0) {
            return;
        }
        if (num != m_scopes.Count - 1) {
            Log.Warning("Network effect scopes disposed out of order.");
        }
        while (m_scopes.Count > num) {
            List<(int Serial, bool LocalOnly)> scopes = m_scopes;
            if (scopes[scopes.Count - 1].LocalOnly) {
                m_localOnly--;
            }
            else {
                m_excluded.RemoveAt(m_excluded.Count - 1);
            }
            m_scopes.RemoveAt(m_scopes.Count - 1);
        }
    }

    public static EffectPriority PriorityOf(EffectEvent ev) {
        return ev.Type switch {
            EffectType.Leaves => EffectPriority.Leaves,
            EffectType.CreatureOrder => EffectPriority.IdleVoice,
            EffectType.Sound => (EffectPriority)((ev.Priority == 0) ? 3 : ev.Priority),
            _ => EffectPriority.Normal,
        };
    }

    public static bool IsPresentable(EffectEvent ev) {
        switch (ev.Type) {
        case EffectType.Fireworks:
            return (uint)ev.Value <= 262143u;
        case EffectType.Lightning:
            if (ev.Value == 0) {
                return true;
            }
            goto case EffectType.BlockDebris;
        case EffectType.BlockDebris:
        case EffectType.Leaves:
            return ComponentInventoryBase.IsValidNetworkValue(ev.Value);
        default:
            return true;
        }
    }

    private static bool IsNaN(Vector3 value) {
        if (!float.IsNaN(value.X) && !float.IsNaN(value.Y)) {
            return float.IsNaN(value.Z);
        }
        return true;
    }

    private bool Prepare(ref EffectEvent ev, out int byteSize) {
        byteSize = 0;
        if (!IsNaN(ev.Position) && !IsNaN(ev.Sound.Position)) {
            ev.Position = NetSerialization.ClampPosition(ev.Position);
            ev.Sound.Position = NetSerialization.ClampPosition(ev.Sound.Position);
            float limit = ((ev.Type == EffectType.HitValue) ? 256f : 2f);
            ev.Direction = new Vector3(ClampDirection(ev.Direction.X, limit), ClampDirection(ev.Direction.Y, limit), ClampDirection(ev.Direction.Z, limit));
            m_sizeWriter.Length = 0;
            try {
                ev.Write(m_sizeWriter);
                byteSize = Math.Max(m_sizeWriter.Length, m_sizeWriter.Position);
            }
            catch (ArgumentException ex) {
                Log.Warning($"Network effect {ev.Type} dropped: {ex.Message}");
                byteSize = 0;
                goto IL_0028;
            }
            return true;
        }
        goto IL_0028;
        IL_0028:
        return false;
    }

    private static float ClampDirection(float value, float limit) {
        if (!float.IsNaN(value)) {
            return MathUtils.Clamp(value, 0f - limit, limit);
        }
        return 0f;
    }

    private static bool IsRecipient(NetworkClient client) {
        if (client.State == ServerJoinState.Playing) {
            return !client.IsSuspended;
        }
        return false;
    }

    private float DistanceSquared(NetworkClient client, Vector3 position) {
        if (m_connections?.Viewer?.Invoke(client) is Vector3 viewer) {
            return Vector3.DistanceSquared(viewer, position);
        }
        if (distancePlayers != null) {
            ReadOnlyList<PlayerData> playersData = distancePlayers.PlayersData;
            float num = float.PositiveInfinity;
            for (int i = 0; i < playersData.Count; i++) {
                PlayerData playerData = playersData[i];
                if (playerData.Owner == client) {
                    ComponentPlayer componentPlayer = playerData.ComponentPlayer;
                    if (componentPlayer != null) {
                        num = MathF.Min(num, Vector3.DistanceSquared(componentPlayer.ComponentBody.Position, position));
                    }
                }
            }
            return num;
        }
        return float.PositiveInfinity;
    }

    private bool CanSend(NetworkClient client, NetworkClient excluded, float distanceSquared, float range) {
        if (m_localOnly == 0 && client != excluded && !m_excluded.Contains(client)) {
            if (range != float.PositiveInfinity) {
                return distanceSquared <= range * range;
            }
            return true;
        }
        return false;
    }

    public void Send(EffectEvent ev, Vector3 position, float range) {
        if (IsCapturing) {
            Send(ev, position, range, null);
        }
    }

    public void Send(EffectEvent ev, Vector3 position, float range, NetworkClient excluded) {
        if (!IsCapturing) {
            return;
        }
        ev.Priority = (byte)PriorityOf(ev);
        if (!(range > 0f) || IsNaN(position) || !Prepare(ref ev, out var byteSize)) {
            return;
        }
        position = NetSerialization.ClampPosition(position);
        foreach (NetworkClient client in Server?.Clients ?? m_connections.Clients) {
            if (IsRecipient(client)) {
                float num = DistanceSquared(client, position);
                if (CanSend(client, excluded, num, range)) {
                    Enqueue(client, ev, byteSize, num);
                }
            }
        }
    }

    private void Enqueue(NetworkClient client, EffectEvent ev, int byteSize, float distance) {
        if (!m_batches.TryGetValue(client, out var value)) {
            value = (m_batches[client] = new EffectsBatcher());
        }
        value.Add(m_time?.GameTime ?? 0.0, distance, ev, byteSize);
    }

    public void SendExplosion(ExplosionMessage message, Vector3 position, float range, List<NetworkClient> recipients) {
        recipients.Clear();
        if (!IsCapturing || Server == null || IsNaN(position)) {
            return;
        }
        message.GameTime = m_time.GameTime;
        m_sizeWriter.Length = 0;
        try {
            message.Write(m_sizeWriter);
        }
        catch (ArgumentException ex) {
            Log.Warning($"Network explosion dropped: {ex.Message}");
            return;
        }
        position = NetSerialization.ClampPosition(position);
        MessageInfo messageInfo = MessageRegistry.Get(typeof(ExplosionMessage));
        foreach (NetworkClient client in Server.Clients) {
            if (IsRecipient(client) && CanSend(client, null, DistanceSquared(client, position), range)) {
                m_explosionsThisTick.TryGetValue(client, out var value);
                if (value >= 2) {
                    ExplosionsCapped++;
                    continue;
                }
                m_explosionsThisTick[client] = value + 1;
                ExplosionMessage explosionMessage = (ExplosionMessage)messageInfo.Rent();
                explosionMessage.CopyFrom(message);
                ExplosionMessage message2 = explosionMessage;
                Server.Transport.Send(client, message2);
                recipients.Add(client);
            }
        }
    }

    public void FlushCellChanges() {
        if (IsCapturing) {
            m_network?.ServerLink?.Replicator?.FlushChanges();
        }
    }

    public void Flush(ServerSession server) {
        Flush((NetworkClient client, EffectsMessage message) => {
            server.Transport.Send(client, message);
        });
    }

    public void Flush(Action<NetworkClient, EffectsMessage> send) {
        ArgumentNullException.ThrowIfNull(send, "send");
        ServerSession server = Server;
        IReadOnlyList<NetworkClient> readOnlyList = server?.Clients ?? m_connections.Clients ?? Array.Empty<NetworkClient>();
        try {
            IEnumerator<NetworkClient> enumerator = readOnlyList.GetEnumerator();
            try {
                while (enumerator.MoveNext()) {
                    NetworkClient current = enumerator.Current;
                    if (IsRecipient(current) && m_batches.TryGetValue(current, out var value)) {
                        KeyValuePair<NetworkClient, EffectsBatcher> pair = new KeyValuePair<NetworkClient, EffectsBatcher>(current, value);
                        value.Flush((EffectsMessage message) => {
                            send(pair.Key, message);
                        });
                    }
                }
            }
            finally {
                enumerator.Dispose();
            }
        }
        finally {
            m_explosionsThisTick.Clear();
            m_staleBatches.Clear();
            HashSet<NetworkClient> hashSet = SimulationSync.IndexClients(readOnlyList, m_batches.Count, cleanupClients);
            if (hashSet != null) {
                cleanupClients = hashSet;
            }
            Dictionary<NetworkClient, EffectsBatcher>.Enumerator enumerator2 = m_batches.GetEnumerator();
            try {
                while (enumerator2.MoveNext()) {
                    KeyValuePair<NetworkClient, EffectsBatcher> pair2 = enumerator2.Current;
                    pair2.Value.Clear();
                    if (!SimulationSync.CleanupContains(readOnlyList, pair2.Key, hashSet)) {
                        m_staleBatches.Add(pair2.Key);
                    }
                }
            }
            finally {
                hashSet?.Clear();
                ((IDisposable)enumerator2/*cast due to constrained. prefix*/).Dispose();
            }
            foreach (NetworkClient staleBatch in m_staleBatches) {
                m_batches.Remove(staleBatch);
            }
            m_staleBatches.Clear();
        }
    }

    private static bool Contains(IReadOnlyList<NetworkClient> clients, NetworkClient client) {
        for (int i = 0; i < clients.Count; i++) {
            if (clients[i] == client) {
                return true;
            }
        }
        return false;
    }

    public void Receive(EffectsMessage message, double gameTime, double now) {
        ArgumentNullException.ThrowIfNull(message);
        if (message.IsStale(gameTime)) {
            EffectsDropped += message.Events.Count;
            return;
        }
        // Playback can call particle and audio hooks. Never capture a replay as a new local effect.
        using Scope scope = LocalOnly();
        foreach (EffectEvent ev in message.Events) {
            if (!m_receiveBudget.TryTake(now) || !IsPresentable(ev)) {
                EffectsDropped++;
                continue;
            }
            double eventTime = message.BaseGameTime + ev.TimeOffset * EffectsMessage.OffsetUnit;
            double delay = eventTime - gameTime;
            if (ev.Type == EffectType.Sound) {
                delay += ev.AutoDelay && m_audio != null
                    ? m_audio.CalculateDelay(ev.Sound.Position)
                    : ev.Delay * EffectsMessage.OffsetUnit;
            }
            float remaining = (float)Math.Clamp(delay, 0.0, 3.0);
            if (m_audio != null && ev.Type is EffectType.Sound or EffectType.UiSound) {
                ActionSound sound = ev.Sound;
                if (ev.Type == EffectType.UiSound) {
                    m_audio.PlaySound(sound.Name, sound.Volume, sound.Pitch, 0f, remaining);
                }
                else if (sound.IsRandom) {
                    m_audio.PlayRandomSound(sound.Name, sound.Volume, sound.Pitch, sound.Position, sound.MinDistance, remaining);
                }
                else {
                    m_audio.PlaySound(sound.Name, sound.Volume, sound.Pitch, sound.Position, sound.MinDistance, remaining);
                }
            }
            else {
                Present(ev);
            }
            PlayEffect?.Invoke(ev, remaining);
        }
    }

    private void Present(EffectEvent ev) {
        if (ev.Type == EffectType.CreatureOrder) {
            GetNetworkEntity(ev.NetId)?.FindComponent<ComponentCreatureModel>()?.SetMirroredOrders(ev.Orders);
        }
        else if (ev.Type == EffectType.EntityEmitter) {
            NetworkEmitter.Apply(m_emitters, ev, GetNetworkEntity(ev.NetId), m_terrain, m_particles);
        }
        else {
            EffectSites.Show(ev, m_terrain, m_particles);
        }
    }

    public void Clear() {
        if (m_connections.Sky != null) {
            PlayEffect -= m_connections.Sky.OnPlayEffect;
        }
        if (m_connections.Fireworks != null) {
            PlayEffect -= m_connections.Fireworks.OnPlayEffect;
        }
        m_connections.Sky = null;
        m_connections.Fireworks = null;
        if (m_audio?.NetworkEvents == this) {
            m_audio.NetworkEvents = null;
        }
        m_audio = null;
        ActingPlayer = null;
        ActionOwner = null;
        NetworkEmitter.StopAll(m_emitters);
        EntityProvider = null;
        NetIdProvider = null;
        m_batches.Clear();
        m_scopes.Clear();
        m_excluded.Clear();
        m_staleBatches.Clear();
        m_explosionsThisTick.Clear();
        m_network = null;
        m_receiveBudget.Reset();
        m_localOnly = 0;
        m_connections.Clients = null;
        m_connections.Viewer = null;
    }

    internal void ClearTransient(object sender) {
        NetworkEmitter.StopAll(m_emitters);
        m_batches.Clear();
        m_explosionsThisTick.Clear();
        m_receiveBudget.Reset();
    }
}
