using System;
using System.Collections.Generic;
using System.Threading;
using Engine;

namespace Game;

public class ClientWorldLink : IDisposable {
    private readonly ClientSession m_client;

    private readonly IClientObserver m_observer;

    private readonly IClientPlayerHost m_players;

    private readonly IClientActionHost m_actionHost;

    private readonly ISimulationClock m_clock;

    private readonly IExplosionSink m_explosions;

    private readonly ReceiveBudget m_explosionBudget = new ReceiveBudget(2.0, 5.0);

    private bool m_isDisposed;

    private bool m_rosterSet;

    private bool m_hasReadyPosition;

    private Vector3 m_readyPosition;

    private bool m_isHeld;

    private bool m_wasReleased;

    private int m_sentRadius;

    private double m_settingsTime = double.NaN;

    private int m_receivedCap;

    private bool m_checkRequested;

    private double m_checkTime = double.NaN;

    private bool m_hasPendingSpawnState;

    private PlayerSpawnState m_pendingSpawnState;

    private double m_lastFrameTime = double.NaN;

    private int m_ownNetId;

    private bool m_hasViewerFallback;

    private Vector3 m_viewerFallback;

    private double m_nextStatsTime = double.NaN;

    private long[] m_lastStats = new long[8];

    internal SubsystemNetwork effectsOwner;

    internal ClientSession effectsClient;

    public ITerrainSink Sink { get; private set; }

    public TerrainReceiver Receiver { get; private set; }

    public SimulationSync Sync { get; private set; }

    public EntityMirror Mirror { get; private set; }

    public ClientRoster Roster { get; private set; }

    public LocalPlayerPredictor Predictor { get; private set; }

    public EntityRenderClock RenderClock { get; private set; }

    public PlayerHudLink Hud { get; private set; }

    public ClientActions Actions { get; private set; }

    public PickableMirror Pickables { get; private set; }

    public FurnitureSetsReceiver FurnitureSets { get; private set; }

    public ProjectileMirror Projectiles { get; private set; }

    public MovingBlockMirror MovingBlocks { get; private set; }

    public IDisplayStateSink DisplayStates { get; private set; }

    public long BodyStatesSent { get; private set; }

    public long RespawnRequestsSent { get; private set; }

    public long SignTextsDropped { get; private set; }

    public long TextsShown { get; private set; }

    public long ExplosionsShown { get; private set; }

    public long ExplosionsDropped { get; private set; }

    public Func<int> ViewRangeProvider { get; set; }

    public int RequestedRadius => m_sentRadius;

    public int HostMaxTerrainRadius {
        get {
            int receivedCap = m_receivedCap;
            if (receivedCap <= 0) {
                return m_client.Accept?.MaxTerrainRadius ?? 0;
            }
            return receivedCap;
        }
    }

    public bool IsBodyHeld => m_isHeld;

    public bool WasBodyReleased => m_wasReleased;

    public long BodyHoldFrames { get; private set; }

    public long TerrainSettingsSent { get; private set; }

    public long TerrainChecksSent { get; private set; }

    public TerrainCheckResultMessage LastCheckResult { get; private set; }

    public Vector3 ViewerFallback {
        get {
            if (!m_hasViewerFallback) {
                return m_observer.SpawnPosition;
            }
            return m_viewerFallback;
        }
    }

    public ClientWorldLink(ClientSession client, ITerrainSink terrainSink, bool[] knownContents, ISimulationClock clock, IClientObserver observer)
        : this(client, terrainSink, knownContents, clock, observer, null, null, null) {
    }

    public ClientWorldLink(ClientSession client, ITerrainSink terrainSink, bool[] knownContents, ISimulationClock clock, IClientObserver observer, IClientPlayerHost players)
        : this(client, terrainSink, knownContents, clock, observer, players, null, null) {
    }

    public ClientWorldLink(ClientSession client, ITerrainSink terrainSink, bool[] knownContents, ISimulationClock clock, IClientObserver observer, IClientPlayerHost players, IClientActionHost actionHost)
        : this(client, terrainSink, knownContents, clock, observer, players, actionHost, null) {
    }

    public ClientWorldLink(ClientSession client, ITerrainSink terrainSink, bool[] knownContents, ISimulationClock clock, IClientObserver observer, IClientPlayerHost players, IClientActionHost actionHost, IClientLivingHost environmentPlayers) {
        ClientWorldLink clientWorldLink = this;
        if (client == null) {
            throw new ArgumentNullException("client");
        }
        if (terrainSink == null) {
            throw new ArgumentNullException("terrainSink");
        }
        if (clock == null) {
            throw new ArgumentNullException("clock");
        }
        if (observer == null) {
            throw new ArgumentNullException("observer");
        }
        if (client.Transport == null) {
            throw new InvalidOperationException("The client session has no transport.");
        }
        ArgumentNullException.ThrowIfNull(knownContents, "knownContents");
        GameEntitySink gameEntitySink = players?.EntitySink;
        if (actionHost != null && players == null) {
            throw new ArgumentException("Actions need players.", "actionHost");
        }
        if (players != null && gameEntitySink == null) {
            throw new ArgumentException("Players require an entity sink.", "players");
        }
        if (environmentPlayers != null && actionHost == null) {
            throw new ArgumentException("The living world needs actions.", "living");
        }
        m_client = client;
        m_observer = observer;
        m_players = players;
        m_actionHost = actionHost;
        m_clock = clock;
        ViewRangeProvider = () => client.Request.ViewDistance;
        Sink = terrainSink;
        ITerrainSink sink = terrainSink;
        if (actionHost != null) {
            Actions = new ClientActions(actionHost.Actor, SendActionRequest, () => clientWorldLink.m_client.Clock());
            Pickables = new PickableMirror(actionHost.PickableSink, knownContents, (string reason) => {
                clientWorldLink.m_client.OnProtocolError(null, "Pickables: " + reason);
            });
            SubsystemFurnitureBlockBehavior furniture = actionHost.FurnitureSets;
            if (furniture != null) {
                FurnitureSets = new FurnitureSetsReceiver((List<FurnitureSetRecord> sets) => {
                    furniture.SetFurnitureSetsFromNetwork(sets);
                }, (string reason) => {
                    clientWorldLink.m_client.OnProtocolError(null, reason);
                });
            }
            sink = new PredictingTerrainSink(terrainSink, Actions);
        }
        Receiver = new TerrainReceiver(sink, knownContents, OnViolation);
        IWeatherSync weather = null;
        ISimulationRateSync rate = null;
        if (environmentPlayers != null) {
            IWeatherHost weatherHost = environmentPlayers.CreateWeatherHost();
            if (weatherHost != null) {
                weather = new WeatherSync(weatherHost);
            }
            ISimulationRate simulationRate = environmentPlayers.CreateSimulationRate();
            if (simulationRate != null) {
                rate = new SimulationRateSync(simulationRate);
            }
        }
        Sync = new SimulationSync(clock, weather, rate, () => clientWorldLink.m_client.Clock());
        if (environmentPlayers != null) {
            GameProjectileSink gameProjectileSink = environmentPlayers.CreateProjectileSink();
            if (gameProjectileSink != null) {
                Projectiles = new ProjectileMirror(gameProjectileSink, knownContents, (string reason) => {
                    clientWorldLink.m_client.OnProtocolError(null, "Projectiles: " + reason);
                });
            }
            GameMovingBlockSink gameMovingBlockSink = environmentPlayers.CreateMovingBlockSink();
            if (gameMovingBlockSink != null) {
                MovingBlocks = new MovingBlockMirror(gameMovingBlockSink);
            }
            m_explosions = environmentPlayers.CreateExplosionSink();
            DisplayStates = environmentPlayers.CreateDisplayStateSink();
        }
        RenderClock = new EntityRenderClock();
        Hud = new PlayerHudLink();
        if (gameEntitySink != null) {
            Mirror = new EntityMirror(gameEntitySink, (string reason) => {
                clientWorldLink.m_client.OnProtocolError(null, "Entities: " + reason);
            });
        }
        if (players != null) {
            Roster = new ClientRoster((string reason) => {
                clientWorldLink.m_client.OnProtocolError(null, "Roster: " + reason);
            }) {
                IsEntityPresent = players.HasEntity
            };
            Roster.Added += HandleRosterAdded;
            Roster.Changed += HandleRosterChanged;
            Roster.Removed += HandleRosterRemoved;
            Roster.ListReceived += HandleListReceived;
            Predictor = new LocalPlayerPredictor(players.LocalBody);
        }
        int num = (m_sentRadius = Math.Clamp(ViewRangeProvider(), 64, 256));
        MessageDispatcher dispatcher = client.Transport.Dispatcher;
        dispatcher.SetHandler<TimeSyncMessage>(HandleTimeSync);
        dispatcher.SetHandler<ChunkDataMessage>(HandleChunkData);
        dispatcher.SetHandler<CellChangesMessage>(HandleCellChanges);
        dispatcher.SetHandler<EnvironmentMessage>(HandleEnvironment);
        dispatcher.SetHandler<WeatherMessage>(HandleWeather);
        dispatcher.SetHandler<SimulationRateMessage>(HandleRate);
        dispatcher.SetHandler<ViewDistanceCapMessage>(HandleViewDistanceCap);
        if (gameEntitySink != null) {
            dispatcher.SetHandler<EntitySpawnMessage>(HandleEntitySpawn);
            dispatcher.SetHandler<EntityDespawnMessage>(HandleEntityDespawn);
            dispatcher.SetHandler<EntityStateMessage>(HandleEntityState);
            dispatcher.SetHandler<EntitySnapshotMessage>(HandleEntitySnapshot);
        }
        if (players != null) {
            dispatcher.SetHandler<PlayerInfoMessage>(HandlePlayerInfo);
            dispatcher.SetHandler<PlayerLeftMessage>(HandlePlayerLeft);
            dispatcher.SetHandler<PlayerListMessage>(HandlePlayerList);
            dispatcher.SetHandler<PlayerCorrectionMessage>(HandleCorrection);
            dispatcher.SetHandler<PlayerImpulseMessage>(HandleImpulse);
            dispatcher.SetHandler<PlayerHudStateMessage>(HandleHudState);
            dispatcher.SetHandler<PlayerSpawnStateMessage>(HandleSpawnState);
            dispatcher.SetHandler<PlayerTextMessage>(HandleText);
            m_rosterSet = true;
            client.Roster = Roster;
        }
        if (actionHost != null) {
            dispatcher.SetHandler<ActionResultMessage>(HandleActionResult);
            dispatcher.SetHandler<AimStoppedMessage>(HandleAimStopped);
            dispatcher.SetHandler<OpenUiMessage>(HandleOpenUi);
            dispatcher.SetHandler<OpenFurnitureBuildMessage>(HandleOpenFurnitureBuild);
            dispatcher.SetHandler<PickableAddMessage>(HandlePickableAdd);
            dispatcher.SetHandler<PickableUpdateMessage>(HandlePickableUpdate);
            dispatcher.SetHandler<PickableRemoveMessage>(HandlePickableRemove);
            if (FurnitureSets != null) {
                dispatcher.SetHandler<FurnitureSetsMessage>(HandleFurnitureSets);
            }
            actionHost.SetActions(Actions);
        }
        if (Projectiles != null) {
            dispatcher.SetHandler<ProjectileAddMessage>(HandleProjectileAdd);
            dispatcher.SetHandler<ProjectileUpdateMessage>(HandleProjectileUpdate);
            dispatcher.SetHandler<ProjectileRemoveMessage>(HandleProjectileRemove);
        }
        if (MovingBlocks != null) {
            dispatcher.SetHandler<MovingBlockSetAddMessage>(HandleMovingBlockSetAdd);
            dispatcher.SetHandler<MovingBlockSetChangeMessage>(HandleMovingBlockSetChange);
            dispatcher.SetHandler<MovingBlockSetRemoveMessage>(HandleMovingBlockSetRemove);
        }
        if (DisplayStates != null) {
            dispatcher.SetHandler<DisplayStatesMessage>(HandleDisplayStates);
        }
        if (m_explosions != null) {
            dispatcher.SetHandler<ExplosionMessage>(HandleExplosion);
        }
        dispatcher.SetHandler<TerrainCheckResultMessage>(HandleTerrainCheckResult);
        client.ResumedFromBackground += HandleResumed;
        Vector3 spawnPosition = observer.SpawnPosition;
        Receiver.SetViewer(spawnPosition.XZ, num + 16);
        if (Actions != null) {
            InventorySlotHook.ServerSlotFilter = Actions.FilterServerSlot;
        }
    }

    public static int GetVisibilityRange(int requested, int cap) {
        if (cap < 1) {
            cap = 128;
        }
        return Math.Min(requested, cap);
    }

    public void RequestTerrainCheck() {
        m_checkRequested = true;
    }

    public void AfterDrain() {
        if (m_isDisposed) {
            return;
        }
        double num = m_client.Clock();
        Receiver.Update(num);
        if (m_players != null) {
            ClientActions actions;
            if ((actions = Actions) != null) {
                actions.Update(num);
            }
            float num2 = (double.IsNaN(m_lastFrameTime) ? 0f : ((float)Math.Clamp(num - m_lastFrameTime, 0.0, 1.0)));
            m_lastFrameTime = num;
            CheckOwnEntity();
            // GameEntityHost timestamps poses with world time, which survives reloads.
            double renderTime = RenderClock.Update(m_clock.TotalElapsedGameTime, m_client.InterpolationDelay, num2);
            Mirror.Update(renderTime);
            if (Hud.HasState) {
                m_players.ApplyHud(Hud);
            }
            Predictor.Update(num2);
        }
    }

    public void FrameEnd() {
        if (m_isDisposed || m_client.End != null || m_client.Transport == null || m_client.Transport.ServerBundler == null) {
            return;
        }
        double num = m_client.Clock();
        int num2 = Math.Clamp(ViewRangeProvider(), 64, 256);
        if (num2 != m_sentRadius && num - m_settingsTime >= 1.0) {
            TerrainSettingsMessage terrainSettingsMessage = (TerrainSettingsMessage)MessageRegistry.Get(typeof(TerrainSettingsMessage)).Rent();
            terrainSettingsMessage.RequestedRadius = num2;
            m_client.Transport.Send(null, terrainSettingsMessage);
            m_sentRadius = num2;
            m_settingsTime = num;
            TerrainSettingsSent++;
        }
        int num3 = Math.Clamp(m_sentRadius, 64, 256);
        if (m_observer.TryGetBody(out var position, out var yaw)) {
            if (!Receiver.IsAreaReady(position.XZ, 16f)) {
                if (!m_hasReadyPosition) {
                    m_hasReadyPosition = true;
                    m_readyPosition = position;
                }
                m_isHeld = true;
                m_observer.HoldBody(m_readyPosition);
                position = m_readyPosition;
                BodyHoldFrames++;
            }
            else {
                m_hasReadyPosition = true;
                m_readyPosition = position;
                if (m_isHeld || !m_wasReleased) {
                    Release(num, position);
                }
            }
            Receiver.SetViewer(position.XZ, num3 + 16);
        }
        if (!m_observer.TryGetBody(out var position2, out yaw)) {
            Vector3 vector = (m_hasViewerFallback ? m_viewerFallback : m_observer.SpawnPosition);
            Receiver.SetViewer(vector.XZ, num3 + 16);
        }
        else {
            m_hasViewerFallback = true;
            m_viewerFallback = position2;
        }
        if (Predictor != null && !m_client.IsPaused && Predictor.TryTakeState(num, out var state)) {
            PlayerBodyStateMessage playerBodyStateMessage = (PlayerBodyStateMessage)MessageRegistry.Get(typeof(PlayerBodyStateMessage)).Rent();
            playerBodyStateMessage.State = state;
            m_client.Transport.Send(null, playerBodyStateMessage);
            BodyStatesSent++;
        }
        if (m_checkRequested && num - m_checkTime >= 5.5) {
            m_checkRequested = false;
            TerrainCheckMessage terrainCheckMessage = (TerrainCheckMessage)MessageRegistry.Get(typeof(TerrainCheckMessage)).Rent();
            if (!Receiver.FillCheck(terrainCheckMessage, m_client.Transport.ServerBundler?.AppliedSeq ?? 0)) {
                MessageRegistry.Get(typeof(TerrainCheckMessage)).Return(terrainCheckMessage);
                m_observer.ShowMessage("Terrain check: no chunks yet");
            }
            else {
                m_checkTime = num;
                m_client.Transport.Send(null, terrainCheckMessage);
                TerrainChecksSent++;
            }
        }
    }

    public void Dispose() {
        if (m_isDisposed) {
            return;
        }
        m_isDisposed = true;
        m_client.ResumedFromBackground -= HandleResumed;
        if (m_actionHost != null) {
            if (Actions != null && InventorySlotHook.ServerSlotFilter == new Func<IInventory, int, int, int, bool>(Actions.FilterServerSlot)) {
                InventorySlotHook.ServerSlotFilter = null;
            }
            try {
                m_actionHost?.SetActions(null);
            }
            catch (Exception ex) {
                Log.Warning($"Disconnecting the own player's actions failed: {ex.Message} (Net/Actions)");
            }
        }
        if (m_rosterSet && m_client.Roster == Roster) {
            m_client.Roster = null;
        }
        if (Roster != null) {
            Roster.Added -= HandleRosterAdded;
            Roster.Changed -= HandleRosterChanged;
            Roster.Removed -= HandleRosterRemoved;
            Roster.ListReceived -= HandleListReceived;
        }
        if (m_client.Transport != null) {
            MessageDispatcher dispatcher = m_client.Transport.Dispatcher;
            dispatcher.ClearHandler<TimeSyncMessage>();
            dispatcher.ClearHandler<ChunkDataMessage>();
            dispatcher.ClearHandler<CellChangesMessage>();
            dispatcher.ClearHandler<EnvironmentMessage>();
            dispatcher.ClearHandler<WeatherMessage>();
            dispatcher.ClearHandler<SimulationRateMessage>();
            dispatcher.ClearHandler<ViewDistanceCapMessage>();
            if (Mirror != null) {
                dispatcher.ClearHandler<EntitySpawnMessage>();
                dispatcher.ClearHandler<EntityDespawnMessage>();
                dispatcher.ClearHandler<EntityStateMessage>();
                dispatcher.ClearHandler<EntitySnapshotMessage>();
            }
            if (m_players != null) {
                dispatcher.ClearHandler<PlayerInfoMessage>();
                dispatcher.ClearHandler<PlayerLeftMessage>();
                dispatcher.ClearHandler<PlayerListMessage>();
                dispatcher.ClearHandler<PlayerCorrectionMessage>();
                dispatcher.ClearHandler<PlayerImpulseMessage>();
                dispatcher.ClearHandler<PlayerHudStateMessage>();
                dispatcher.ClearHandler<PlayerSpawnStateMessage>();
                dispatcher.ClearHandler<PlayerTextMessage>();
            }
            if (m_actionHost != null) {
                dispatcher.ClearHandler<ActionResultMessage>();
                dispatcher.ClearHandler<AimStoppedMessage>();
                dispatcher.ClearHandler<OpenUiMessage>();
                dispatcher.ClearHandler<OpenFurnitureBuildMessage>();
                dispatcher.ClearHandler<PickableAddMessage>();
                dispatcher.ClearHandler<PickableUpdateMessage>();
                dispatcher.ClearHandler<PickableRemoveMessage>();
                if (FurnitureSets != null) {
                    dispatcher.ClearHandler<FurnitureSetsMessage>();
                }
            }
            if (Projectiles != null) {
                dispatcher.ClearHandler<ProjectileAddMessage>();
                dispatcher.ClearHandler<ProjectileUpdateMessage>();
                dispatcher.ClearHandler<ProjectileRemoveMessage>();
            }
            if (MovingBlocks != null) {
                dispatcher.ClearHandler<MovingBlockSetAddMessage>();
                dispatcher.ClearHandler<MovingBlockSetChangeMessage>();
                dispatcher.ClearHandler<MovingBlockSetRemoveMessage>();
            }
            if (DisplayStates != null) {
                dispatcher.ClearHandler<DisplayStatesMessage>();
            }
            if (m_explosions != null) {
                dispatcher.ClearHandler<ExplosionMessage>();
            }
            dispatcher.ClearHandler<TerrainCheckResultMessage>();
        }
        try {
            Projectiles?.Dispose();
        }
        catch (Exception ex) {
            Log.Warning($"Clearing the projectiles failed: {ex.Message} (Net/Entities)");
        }
        try {
            MovingBlocks?.Dispose();
        }
        catch (Exception ex) {
            Log.Warning($"Clearing the moving block sets failed: {ex.Message} (Net/Entities)");
        }
        try {
            DisplayStates?.Clear();
        }
        catch (Exception ex) {
            Log.Warning($"Clearing the display levels failed: {ex.Message} (Net/Entities)");
        }
        Receiver.Dispose();
    }

    private void CheckOwnEntity() {
        int ownNetId = Mirror.OwnNetId;
        if (ownNetId != m_ownNetId) {
            m_ownNetId = ownNetId;
            m_hasReadyPosition = false;
            m_isHeld = false;
            if (ownNetId != 0) {
                Predictor.Reset();
                Hud.OnNewEntity();
                m_actionHost?.OnOwnEntity();
            }
        }
    }

    private void Release(double now, Vector3 pos) {
        if (!m_wasReleased) {
            m_wasReleased = true;
            double acceptTime = m_client.AcceptTime;
            if (double.IsNaN(acceptTime)) {
                Log.Information($"Join complete: own body released at {pos}, {Receiver.ChunksCount} chunks present (Net/Session)");
            }
            else {
                Log.Information($"Join complete: own body released {now - acceptTime:0.00} s after the accept at {pos}, {Receiver.ChunksCount} chunks present (Net/Session)");
            }
        }
        m_isHeld = false;
    }

    private void HandleCellChanges(CellChangesMessage message, NetworkClient sender) {
        Receiver.OnCellChanges(message, m_client.Transport.ServerBundler.AppliedSeq);
    }

    private void HandleChunkData(ChunkDataMessage message, NetworkClient sender) {
        Receiver.OnChunkData(message);
    }

    private void HandleTimeSync(TimeSyncMessage message, NetworkClient sender) {
        if (Sync.OnTimeSync(message, m_client.InterpolationDelay)) {
            Log.Information($"Clocks jumped to the server's game time {Sync.EstimatedServerGameTime:0.00} (Net/Session)");
        }
    }

    private void HandleEnvironment(EnvironmentMessage message, NetworkClient sender) {
        Sync.OnEnvironment(message);
    }

    internal void HandleEffects(EffectsMessage message, NetworkClient sender) {
        effectsOwner.LinkedEffects().Receive(message, effectsOwner.ClientLink.Sync.EstimateServerGameTimeNow(), effectsClient.Clock());
    }

    private void HandleWeather(WeatherMessage message, NetworkClient sender) {
        Sync.OnWeather(message);
    }

    private void HandleRate(SimulationRateMessage message, NetworkClient sender) {
        Sync.OnRate(message);
    }

    private void HandleViewDistanceCap(ViewDistanceCapMessage message, NetworkClient sender) {
        ref int maxTerrainRadius = ref message.MaxTerrainRadius;
        _ = HostMaxTerrainRadius;
        m_receivedCap = maxTerrainRadius;
    }

    private void HandleExplosion(ExplosionMessage message, NetworkClient sender) {
        double num = Sync.EstimateServerGameTimeNow();
        if (!double.IsNaN(num) && !(num - message.GameTime > ExplosionMessage.MaxAge(m_client.InterpolationDelay)) && m_explosionBudget.TryTake(m_client.Clock())) {
            ExplosionsShown++;
            m_explosions.Show(message);
        }
        else {
            ExplosionsDropped++;
        }
    }

    private void HandleTerrainCheckResult(TerrainCheckResultMessage message, NetworkClient sender) {
        TerrainCheckResultMessage terrainCheckResultMessage = new TerrainCheckResultMessage {
            Checked = message.Checked,
            Equal = message.Equal,
            Skipped = message.Skipped
        };
        terrainCheckResultMessage.Differing.AddRange(message.Differing);
        LastCheckResult = terrainCheckResultMessage;
        string text = $"Terrain check: {terrainCheckResultMessage.Checked} checked, {terrainCheckResultMessage.Equal} equal, {terrainCheckResultMessage.Skipped} skipped, {terrainCheckResultMessage.Differing.Count} differ";
        if (terrainCheckResultMessage.Differing.Count == 0) {
            Log.Information($"{text} (Net/Desync)");
        }
        else {
            Log.Warning(string.Format("{0}: {1} (Net/Desync)", text, string.Join(" ", terrainCheckResultMessage.Differing)));
        }
        m_observer.ShowMessage(text);
    }

    private void HandleResumed() {
        if (!m_isDisposed) {
            Receiver.RestartAssemblyTimers(m_client.Clock());
        }
    }

    private void HandleEntitySpawn(EntitySpawnMessage message, NetworkClient sender) {
        Mirror.OnSpawn(message);
        CheckOwnEntity();
    }

    private void HandleEntityDespawn(EntityDespawnMessage message, NetworkClient sender) {
        if (Actions != null) {
            foreach (var entry in message.Entries) {
                int item = entry.NetId;
                Actions.OnEntityDespawned(item);
            }
        }
        Mirror.OnDespawn(message);
        CheckOwnEntity();
    }

    private void HandleEntityState(EntityStateMessage message, NetworkClient sender) {
        Mirror.OnState(message);
    }

    private void HandleEntitySnapshot(EntitySnapshotMessage message, NetworkClient sender) {
        Mirror.OnSnapshot(message);
    }

    private void HandlePlayerInfo(PlayerInfoMessage message, NetworkClient sender) {
        Roster.OnInfo(message);
    }

    private void HandlePlayerLeft(PlayerLeftMessage message, NetworkClient sender) {
        Roster.OnLeft(message);
    }

    private void HandlePlayerList(PlayerListMessage message, NetworkClient sender) {
        Roster.OnList(message);
    }

    private void HandleCorrection(PlayerCorrectionMessage message, NetworkClient sender) {
        LocalPlayerPredictor predictor = Predictor;
        PlayerCorrection message2 = message.Correction;
        if (predictor.OnCorrection(in message2)) {
            m_hasReadyPosition = false;
            m_isHeld = false;
        }
    }

    private void HandleImpulse(PlayerImpulseMessage message, NetworkClient sender) {
        Predictor.OnImpulse(message.Impulse, message.Shaking, message.StunTime);
    }

    private void HandleHudState(PlayerHudStateMessage message, NetworkClient sender) {
        Hud.OnState(message.State);
    }

    private void HandleSpawnState(PlayerSpawnStateMessage message, NetworkClient sender) {
        if (message.State.Mode == 0) {
            m_hasViewerFallback = true;
            m_viewerFallback = message.State.Position;
            if (!m_observer.TryGetBody(out var _, out var _)) {
                int num = Math.Clamp(m_sentRadius, 64, 256);
                Receiver.SetViewer(m_viewerFallback.XZ, num + 16);
            }
        }
        PlayerSpawnState state = message.State;
        if (!m_players.ApplySpawnState(state)) {
            m_pendingSpawnState = state;
            m_hasPendingSpawnState = true;
        }
    }

    private void HandleText(PlayerTextMessage message, NetworkClient sender) {
        if (message.FromSign && !WordList.IsAllowed(message.Text)) {
            SignTextsDropped++;
            return;
        }
        m_players.ShowText(message.Text, message.Color, message.PlayNotificationSound, message.Blinking);
        TextsShown++;
    }

    private void HandleRosterAdded(RosterEntry entry) {
        bool flag = (entry.Flags & 1) != 0;
        try {
            m_players.AddPlayer(entry, flag, flag ? new Action(SendRespawnRequest) : null);
        }
        catch (Exception ex) {
            m_client.Violation($"Roster: player {entry.PlayerIndex} not added: {ex.Message}");
            return;
        }
        if (flag && m_hasPendingSpawnState && m_players.ApplySpawnState(m_pendingSpawnState)) {
            m_hasPendingSpawnState = false;
        }
    }

    private void HandleRosterChanged(RosterEntry entry) {
        m_players.ChangePlayer(entry);
    }

    private void HandleRosterRemoved(RosterEntry entry, DisconnectReason reason) {
        m_players.RemovePlayer(entry.PlayerIndex);
    }

    private void HandleListReceived() {
        List<RosterEntry> list = new List<RosterEntry>();
        Roster.GetEntries(list);
        foreach (RosterEntry item in list) {
            if ((item.Flags & 1) == 0) {
                m_players.SetLevel(item.PlayerIndex, PlayerHudLink.ClampLevel(item.Level));
            }
        }
    }

    public void SendRespawnRequest() {
        if (!m_isDisposed && m_client.End == null) {
            NetTransport transport = m_client.Transport;
            if (transport != null && transport.ServerBundler != null) {
                RespawnRequestMessage message = (RespawnRequestMessage)MessageRegistry.Get(typeof(RespawnRequestMessage)).Rent();
                transport.Send(null, message);
                RespawnRequestsSent++;
            }
        }
    }

    private void OnViolation(string reason) {
        m_client.Violation("Terrain: " + reason);
    }

    private void HandleActionResult(ActionResultMessage message, NetworkClient sender) {
        Actions.OnResult(message);
    }

    private void HandleAimStopped(AimStoppedMessage message, NetworkClient sender) {
        Actions.OnAimStopped(message);
    }

    private void HandleOpenUi(OpenUiMessage message, NetworkClient sender) {
        string text = m_actionHost.OpenUi(message);
        if (text != null) {
            m_client.Violation("OpenUi: " + text);
        }
    }

    private void HandleOpenFurnitureBuild(OpenFurnitureBuildMessage message, NetworkClient sender) {
        string text = m_actionHost.OpenFurnitureBuild(message);
        if (text != null) {
            m_client.Violation("OpenFurnitureBuild: " + text);
        }
    }

    private void HandleFurnitureSets(FurnitureSetsMessage message, NetworkClient sender) {
        FurnitureSets.Handle(message);
    }

    private void HandlePickableAdd(PickableAddMessage message, NetworkClient sender) {
        Pickables.OnAdd(message);
    }

    private void HandlePickableUpdate(PickableUpdateMessage message, NetworkClient sender) {
        Pickables.OnUpdate(message);
    }

    private void HandlePickableRemove(PickableRemoveMessage message, NetworkClient sender) {
        Pickables.OnRemove(message);
    }

    private void HandleProjectileAdd(ProjectileAddMessage message, NetworkClient sender) {
        Projectiles.OnAdd(message);
    }

    private void HandleProjectileUpdate(ProjectileUpdateMessage message, NetworkClient sender) {
        Projectiles.OnUpdate(message);
    }

    private void HandleProjectileRemove(ProjectileRemoveMessage message, NetworkClient sender) {
        Projectiles.OnRemove(message);
    }

    private void HandleMovingBlockSetAdd(MovingBlockSetAddMessage message, NetworkClient sender) {
        MovingBlocks.OnAdd(message);
    }

    private void HandleMovingBlockSetChange(MovingBlockSetChangeMessage message, NetworkClient sender) {
        MovingBlocks.OnChange(message);
    }

    private void HandleMovingBlockSetRemove(MovingBlockSetRemoveMessage message, NetworkClient sender) {
        MovingBlocks.OnRemove(message);
    }

    private void HandleDisplayStates(DisplayStatesMessage message, NetworkClient sender) {
        DisplayStates.SetLevels(message.States);
    }

    public void SendActionRequest(Message message) {
        if (!m_isDisposed && m_client.End == null) {
            NetTransport transport = m_client.Transport;
            if (transport != null && transport.ServerBundler != null) {
                transport.Send(null, message);
                return;
            }
        }
        MessageRegistry.Get(message.GetType()).Return(message);
    }

    public bool LogStats(double now) {
        if (double.IsNaN(m_nextStatsTime)) {
            m_nextStatsTime = now + 1.0;
        }
        if (now < m_nextStatsTime) {
            return false;
        }
        m_nextStatsTime = now + 1.0;
        long num = 0L;
        NetStats.Counter[] bundlesReceived = m_client.Transport.Stats.BundlesReceived;
        foreach (NetStats.Counter counter in bundlesReceived) {
            num += Interlocked.Read(in counter.Bytes);
        }
        long[] array = new long[8] { num, Receiver.ChunksApplied, Receiver.CellsApplied, Receiver.ChunksDiscarded, Receiver.ChunksCount, Receiver.IncompleteChunksCount, Receiver.PendingDecodesCount, BodyHoldFrames };
        long[] lastStats = m_lastStats;
        m_lastStats = array;
        bool flag = false;
        for (int j = 0; j < array.Length; j++) {
            flag |= lastStats[j] != array[j];
        }
        return flag;
    }
}
