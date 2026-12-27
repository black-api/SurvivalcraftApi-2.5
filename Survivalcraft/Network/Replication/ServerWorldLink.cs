using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Engine;
using GameEntitySystem;

namespace Game;

public sealed class ServerWorldLink : IDisposable {
    private sealed class ProjectileViewer {
        public readonly Vector3[] Positions = new Vector3[1];

        public readonly int[] OwnNetIds = new int[1];
    }

    private readonly Project m_project;

    private readonly ServerSession server;

    private bool m_disposed;

    private readonly NetTransport transport;

    private readonly Dictionary<NetworkClient, RemotePlayerController> controllers = new Dictionary<NetworkClient, RemotePlayerController>();

    private readonly List<NetworkClient> m_clients = new List<NetworkClient>();

    private bool m_dirtySets;

    private readonly List<Action> m_unsubscribe = new List<Action>();

    private readonly GameServerPlayers m_players;

    private readonly GameEntityHost m_entities;

    internal readonly GameEntityHost EntityHost;

    private readonly GameTerrainHost m_terrainHost;

    private readonly SubsystemTerrain m_terrain;

    private readonly Dictionary<NetworkClient, ProjectileViewer> m_projectileViewers = new Dictionary<NetworkClient, ProjectileViewer>();

    private double m_nextStatsTime = double.NaN;

    private long m_lastSentBytes;

    private Dictionary<NetworkClient, long[]> m_lastTerrainStats = new Dictionary<NetworkClient, long[]>();

    public GameActionWorld ActionHost { get; private set; }

    public IServerPlayerHost Players => m_players;

    internal GameServerPlayers PlayerHost => m_players;

    public TerrainReplicator Replicator => Terrain;

    public ServerRoster Roster { get; private set; }

    public SimulationSync Sync { get; private set; }

    public bool HasRemoteClients => HasClientsNotLeaving(server);

    public int FurnitureSetTablesSent { get; private set; }

    public int PlayersStored { get; private set; }

    public int PlayersDiscarded { get; private set; }

    public long TerrainChecksDropped { get; private set; }

    public long BodyStatesIgnored { get; private set; }

    public long ActionRequestsIgnored { get; private set; }

    public EntityReplicator Entities { get; private set; }

    public TerrainReplicator Terrain { get; private set; }

    public PickableReplicator Pickables { get; private set; }

    public ProjectileReplicator Projectiles { get; private set; }

    public MovingBlockReplicator MovingBlocks { get; private set; }

    public DisplayStateReplicator DisplayStates { get; private set; }

    internal static bool HasClientsNotLeaving(ServerSession server) {
        IReadOnlyList<NetworkClient> clients = server.Clients;
        for (int i = 0; i < clients.Count; i++) {
            if (clients[i].State != ServerJoinState.Leaving) {
                return true;
            }
        }
        return false;
    }

    internal double Clock() {
        return server.Clock();
    }

    public bool IsPlayerSpawned(NetworkClient client) {
        RemotePlayerController controller = GetController(client);
        if (controller != null && controller.Player != null) {
            return controller.HasLeftSpawning;
        }
        return true;
    }

    internal void Send(NetworkClient client, Message message) {
        NetTransport netTransport;
        if ((netTransport = server.Transport) == null || client.State == ServerJoinState.Leaving) {
            MessageRegistry.Get(message.GetType()).Return(message);
        }
        else {
            netTransport.Send(client, message);
        }
    }

    public RemotePlayerController GetController(NetworkClient client) {
        if (client == null) {
            return null;
        }
        if (!controllers.TryGetValue(client, out var value)) {
            return null;
        }
        return value;
    }

    private void HandleClientSpawning(NetworkClient client, Vector3 position) {
        NetworkClient client2 = client;
        if (m_disposed || client.TerrainState != null) {
            return;
        }
        Vector3 vector = position;
        if (Players != null && !controllers.ContainsKey(client2)) {
            RemotePlayerController remotePlayerController = new RemotePlayerController(this, client2);
            controllers.Add(client2, remotePlayerController);
            m_clients.Add(client2);
            vector = position;
            if (client.AcceptedPlayerIndex >= 0) {
                IRemotePlayer remotePlayer;
                try {
                    remotePlayer = Players.RestorePlayer(client2, this);
                    if (remotePlayer == null) {
                        Log.Warning($"{client} was accepted as returning player {client.AcceptedPlayerIndex}, but its record is gone (Net/Players)");
                    }
                }
                catch (Exception arg) {
                    Log.Error($"Restoring {client} failed: {arg} (Net/Players)");
                    remotePlayer = null;
                }
                if (remotePlayer != null) {
                    remotePlayerController.SetPlayer(remotePlayer);
                    NamePlayer(remotePlayerController, remotePlayer);
                }
                else {
                    remotePlayer = CreatePlayer(remotePlayerController, PlayerClass.Male, NetworkSkins.DefaultFor(PlayerClass.Male), false);
                }
                if (remotePlayer == null) {
                    return;
                }
                vector = position;
                if (remotePlayer.TryGetBody(out var position2, out var _)) {
                    vector = position2;
                }
                else if (remotePlayer.SpawnPosition != Vector3.Zero) {
                    vector = remotePlayer.SpawnPosition;
                }
            }
        }
        try {
            Terrain.AddClient(client2, vector);
            GetController(client)?.SetStreamingCentre(vector);
        }
        catch (InvalidOperationException arg) {
            Log.Error($"{client} cannot stream: {arg.Message} (Net/Terrain)");
            server.Kick(client, DisconnectReason.ContentTransferFailed, "");
            return;
        }
        if (Entities != null) {
            Entities.AddClient(client2);
        }
        Roster.AddClient(client2);
        Pickables?.AddClient(client2.Bundler);
        Projectiles?.AddClient(client2);
        MovingBlocks?.AddClient(client2, (Point2 coords) => Terrain.IsChunkSent(client2, coords), (Message message) => {
            Send(client2, message);
        });
        DisplayStates?.AddClient(client2, (Point2 coords) => Terrain.IsChunkSent(client2, coords), (Message message) => {
            Send(client2, message);
        });
    }

    private void HandleClientRemoved(NetworkClient client) {
        RemotePlayerController controller = GetController(client);
        if (controller != null) {
            int num = controller.Player?.PlayerIndex ?? (-1);
            StorePlayer(controller);
            if (num >= 0 && Roster != null) {
                Roster.PlayerRemoved(num, ServerSession.GetLeaveReason(client));
            }
            controller.Dispose();
            controllers.Remove(client);
            m_clients.Remove(client);
            client.Player = null;
            client.Movement = null;
        }
        if (Entities != null) {
            Entities.RemoveClient(client);
            Roster.RemoveClient(client);
        }
        Pickables?.RemoveClient(client.Bundler);
        Projectiles?.RemoveClient(client);
        m_projectileViewers.Remove(client);
        MovingBlocks?.RemoveClient(client);
        DisplayStates?.RemoveClient(client);
        Terrain.RemoveClient(client);
        Sync.RemoveClient(client);
        m_lastTerrainStats.Remove(client);
    }

    public int GetNetId(Entity entity) {
        return Entities.GetNetId(m_entities.Find(entity));
    }

    public ServerWorldLink(Project project, ServerSession server, int maxTerrainRadius = 128) {
        this.server = server ?? throw new ArgumentNullException("server");
        transport = server.Transport ?? throw new InvalidOperationException("The server session is not started.");
        ActionHost = new GameActionWorld(this, server, new GameSimulationClock(project));
        m_project = project ?? throw new ArgumentNullException("project");
        m_terrainHost = new GameTerrainHost(project);
        Terrain = new TerrainReplicator(m_terrainHost, transport, maxTerrainRadius);
        m_players = new GameServerPlayers(project);
        m_entities = m_players.EntityHost;
        EntityHost = m_entities;
        Roster = new ServerRoster(m_players.Directory, transport);
        Sync = new SimulationSync(new GameSimulationClock(project), new WeatherSync(m_players.CreateWeatherHost()), new SimulationRateSync(m_players.CreateSimulationRate()));
        Entities = new EntityReplicator(m_entities, transport);
        m_terrain = project.FindSubsystem<SubsystemTerrain>(throwOnError: true);
        try {
            Pickables = new PickableReplicator(m_players.CreatePickableHost(this), transport);
            Projectiles = new ProjectileReplicator(m_players.CreateProjectileHost(this), Entities.AllocateNetId, Send);
            GameMovingBlockHost gameMovingBlockHost = m_players.CreateMovingBlockHost();
            if (gameMovingBlockHost != null) {
                MovingBlocks = new MovingBlockReplicator(gameMovingBlockHost, Entities.AllocateNetId);
            }
            ElectricDisplayLevels displayLevels = m_players.GetDisplayLevels();
            if (displayLevels != null) {
                DisplayStates = new DisplayStateReplicator(displayLevels);
            }
            Terrain.SendFailed += HandleTerrainSendFailed;
            server.Roster = Roster;
            SetActionHandlers(transport.Dispatcher);
            transport.AddBulkSource(Terrain);
            m_terrainHost.SetListener(Terrain);
            m_entities.SetListener(this);
            m_players.FurnitureSets.FurnitureSetsChanged += HandleFurnitureSetsChanged;
        }
        catch {
            Dispose();
            throw;
        }
        server.ClientSpawning += HandleClientSpawning;
        server.PlayerSetupRequested += HandlePlayerSetupRequested;
        server.ClientRemoved += HandleClientRemoved;
    }

    private void HandleTerrainSendFailed(NetworkClient client) =>
        server.Kick(client, DisconnectReason.ContentTransferFailed, "");

    private void HandlePlayerSetupRequested(NetworkClient client, PlayerClass playerClass, string skinName) {
        RemotePlayerController controller = GetController(client);
        if (!m_disposed && controller != null && controller.Player == null) {
            CreatePlayer(controller, playerClass, skinName, true);
        }
    }

    private IRemotePlayer CreatePlayer(RemotePlayerController controller, PlayerClass playerClass, string skin, bool verifyName) {
        GameRemotePlayer gameRemotePlayer;
        try {
            gameRemotePlayer = Players.CreatePlayer(controller.Client, playerClass, skin, this);
        }
        catch (Exception arg) {
            Log.Error($"Creating the player of {controller.Client} failed: {arg} (Net/Players)");
            server.Kick(controller.Client, DisconnectReason.ContentTransferFailed, "");
            goto IL_0067;
        }
        controller.SetPlayer(gameRemotePlayer);
        if (verifyName && !NameFilter.VerifyNewName(gameRemotePlayer.Name))
            gameRemotePlayer.Name = NameFilter.GetSubstituteName(gameRemotePlayer.PlayerIndex);
        NamePlayer(controller, gameRemotePlayer);
        return gameRemotePlayer;
        IL_0067:
        return null;
    }

    internal static bool IsOtherPlayer(RosterEntry entry, int joiningIndex) => entry.PlayerIndex != joiningIndex;

    private void NamePlayer(RemotePlayerController controller, IRemotePlayer player) {
        RemotePlayerController controller2 = controller;
        IRemotePlayer joiningPlayer = player;
        List<RosterEntry> list = new List<RosterEntry>();
        m_players.Directory.GetPlayers(list);
        List<string> list2 = new List<string>();
        m_players.Directory.GetReservedNames(list2);
        var reserved = list.Where(entry => IsOtherPlayer(entry, joiningPlayer.PlayerIndex))
            .Select(entry => entry.Name).Concat(list2).ToList();
        string text = HandshakeValidator.AssignName(player.Name ?? string.Empty, reserved);
        string shown = NameFilter.GetShownName(text ?? player.Name, player.PlayerIndex);
        if (shown != text)
            text = HandshakeValidator.AssignName(shown, reserved);
        if (text != null && text != player.Name) {
            player.Name = text;
        }
        controller2.Client.Name = NameFilter.GetShownName(player.Name, player.PlayerIndex);
        controller.Driver.m_controllerName = player.Name;
    }

    private void StorePlayer(RemotePlayerController controller) {
        if (!(controller.Player is GameRemotePlayer gameRemotePlayer) || Players == null) {
            return;
        }
        _ = gameRemotePlayer.PlayerIndex;
        try {
            if (!Players.StorePlayer(gameRemotePlayer)) {
                goto IL_0072;
            }
        }
        catch (Exception arg) {
            Log.Error($"Storing the player of {controller.Client} failed, its record is lost: {arg} (Net/Players)");
            goto IL_0072;
        }
        PlayersStored++;
        return;
        IL_0072:
        PlayersDiscarded++;
    }

    public void AfterDrain() {
        if (!m_disposed && server.Transport != null && m_clients.Count != 0) {
            double now = Clock();
            for (int i = 0; i < m_clients.Count; i++) {
                controllers[m_clients[i]].Update(now);
            }
            for (int i = 0; i < m_clients.Count; i++) {
                controllers[m_clients[i]].UpdateActions();
            }
        }
    }

    private void SetActionHandler<T>(MessageDispatcher dispatcher, Action<RemotePlayerActions, T> handle) where T : Message {
        m_unsubscribe.Add(dispatcher.ClearHandler<T>);
        dispatcher.SetHandler((T message, NetworkClient client) => {
            if (m_disposed || client == null || !controllers.TryGetValue(client, out var value) || value.Actions == null || client.IsSuspended || !SimulationSync.GetsWorldMessages(client)) {
                long actionRequestsIgnored = ActionRequestsIgnored;
                ActionRequestsIgnored = actionRequestsIgnored + 1;
            }
            else {
                handle(value.Actions, message);
            }
        });
    }

    private void SetActionHandlers(MessageDispatcher dispatcher) {
        dispatcher.SetHandler<PlayerBodyStateMessage>(HandleBodyState);
        dispatcher.SetHandler<TerrainSettingsMessage>(HandleTerrainSettings);
        dispatcher.SetHandler<TerrainCheckMessage>(HandleTerrainCheck);
        dispatcher.SetHandler<RespawnRequestMessage>(HandleRespawnRequest);
        m_unsubscribe.Add(dispatcher.ClearHandler<PlayerBodyStateMessage>);
        m_unsubscribe.Add(dispatcher.ClearHandler<TerrainSettingsMessage>);
        m_unsubscribe.Add(dispatcher.ClearHandler<TerrainCheckMessage>);
        m_unsubscribe.Add(dispatcher.ClearHandler<RespawnRequestMessage>);
        SetActionHandler(dispatcher, (RemotePlayerActions a, InteractRequestMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, DigStartMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, DigCancelMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, DigCompleteMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, AimStartMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, AimEndMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, AimRayMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, HitRequestMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, MountRequestMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, DismountRequestMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, InventoryOpRequestMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, DropRequestMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, SleepRequestMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, CreativeWorldRequestMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, PickBlockRequestMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, UiClosedMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, SetActiveSlotRequestMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, SetVisibleSlotsRequestMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, BlockEditRequestMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, ItemEditRequestMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, EditDataRequestMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, ChokeRequestMessage m) => a.Handle(m));
        SetActionHandler(dispatcher, (RemotePlayerActions a, WakeUpRequestMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, FurnitureBuildRequestMessage m) => {
            a.Handle(m);
        });
        SetActionHandler(dispatcher, (RemotePlayerActions a, FurnitureSetRequestMessage m) => {
            a.Handle(m);
        });
    }

    private void HandleTerrainSettings(TerrainSettingsMessage message, NetworkClient client) {
        if (client != null && client.State != ServerJoinState.Leaving) {
            double now = Clock();
            if (ClientRateLimits.Get(client, now).AllowTerrainSettings(now, message.RequestedRadius)) {
                Terrain.SetRequestedRadius(client, message.RequestedRadius);
            }
        }
    }

    private void HandleTerrainCheck(TerrainCheckMessage message, NetworkClient client) {
        if (client != null && client.State != ServerJoinState.Leaving) {
            double now = Clock();
            if (!ClientRateLimits.Get(client, now).AllowTerrainCheck(now)) {
                TerrainChecksDropped++;
            }
            else {
                server.Transport.Send(client, Terrain.Check(client, message));
            }
        }
    }

    private void HandleBodyState(PlayerBodyStateMessage message, NetworkClient client) {
        RemotePlayerController controller = GetController(client);
        if (m_disposed || controller == null || controller.Player == null || client.State == ServerJoinState.Leaving) {
            BodyStatesIgnored++;
            return;
        }
        double now = Clock();
        bool allow = ClientRateLimits.Get(client, now).AllowBodyState(now);
        PlayerBodyState state = message.State;
        controller.OnBodyState(in state, allow);
    }

    private void HandleRespawnRequest(RespawnRequestMessage message, NetworkClient client) {
        RemotePlayerController controller = GetController(client);
        if (!m_disposed && controller != null && client.State != ServerJoinState.Leaving) {
            double now = Clock();
            if (ClientRateLimits.Get(client, now).AllowRespawnRequest(now)) {
                controller.RequestRespawn();
            }
        }
    }

    private void HandleFurnitureSetsChanged() {
        m_dirtySets = true;
    }

    private void FlushFurnitureSets() {
        if (!m_dirtySets) {
            return;
        }
        m_dirtySets = false;
        List<FurnitureSetsMessage> list;
        try {
            list = FurnitureSetsMessage.Split(m_players.FurnitureSets.GetFurnitureSetRecords());
        }
        catch (Exception ex) {
            Log.Error($"Furniture sets not sent: {ex.Message} (Net/Terrain)");
            return;
        }
        FurnitureSetTablesSent++;
        foreach (NetworkClient client in m_clients) {
            if (!SimulationSync.GetsWorldMessages(client) || client.IsSuspended) {
                continue;
            }
            foreach (FurnitureSetsMessage item in list) {
                FurnitureSetsMessage furnitureSetsMessage = (FurnitureSetsMessage)MessageRegistry.Get(typeof(FurnitureSetsMessage)).Rent();
                furnitureSetsMessage.PartIndex = item.PartIndex;
                furnitureSetsMessage.PartsCount = item.PartsCount;
                furnitureSetsMessage.Sets.AddRange(item.Sets);
                transport.Send(client, furnitureSetsMessage);
            }
        }
    }

    public void Tick() {
        if (m_disposed || server.Transport == null) {
            return;
        }
        double num = Clock();
        float yaw;
        foreach (NetworkClient client in m_clients) {
            if (client.Player is GameRemotePlayer gameRemotePlayer && gameRemotePlayer.TryGetBody(out var position, out yaw)) {
                Terrain.SetCenter(client, position, yaw, updateNow: false);
            }
        }
        Terrain.Tick(num);
        FlushFurnitureSets();
        if (Entities != null) {
            int i = default;
            for (; i < m_clients.Count; i++) {
                NetworkClient current = m_clients[i];
                ClientTerrainState clientTerrainState = current.TerrainState as ClientTerrainState;
                if (!(current.Player is GameRemotePlayer gameRemotePlayer2) || !gameRemotePlayer2.TryGetBody(out var position2, out yaw)) {
                    if (clientTerrainState == null) {
                        continue;
                    }
                    position2 = new Vector3(clientTerrainState.Center.X, 0f, clientTerrainState.Center.Y);
                }
                Entities.SetViewer(current, position2, clientTerrainState?.SendRadius ?? 64f);
            }
            Entities.FlushRemovals();
            Roster.Tick(num);
            Entities.FlushAdds(num);
            foreach (NetworkClient client2 in m_clients) {
                if (client2.Player is GameRemotePlayer gameRemotePlayer3 && gameRemotePlayer3.TryGetBody(out var position3, out var _)) {
                    Pickables?.SetViewer(client2.Bundler, position3);
                }
            }
            Pickables?.Flush(num);
            List<NetworkClient>.Enumerator enumerator2;
            if (Projectiles != null) {
                enumerator2 = m_clients.GetEnumerator();
                while (enumerator2.MoveNext()) {
                    NetworkClient current2 = enumerator2.Current;
                    SetProjectileViewer(controllers[current2]);
                }
                Projectiles.Flush();
            }
            MovingBlocks?.Flush();
            DisplayStates?.Flush();
            Entities.FlushSnapshots(num);
            enumerator2 = m_clients.GetEnumerator();
            while (enumerator2.MoveNext()) {
                NetworkClient current2 = enumerator2.Current;
                controllers[current2].Tick(num);
            }
            enumerator2 = m_clients.GetEnumerator();
            while (enumerator2.MoveNext()) {
                NetworkClient current2 = enumerator2.Current;
                controllers[current2].FlushActions();
            }
        }
        Sync.ServerTick(num, server.Transport, server.Clients);
    }

    public void OnEntityAdded(IReplicatedEntity entity) {
        if (!m_disposed && Entities != null && entity != null) {
            Entities.Add(entity);
        }
    }

    public void OnEntityRemoved(IReplicatedEntity entity) {
        if (!m_disposed && Entities != null && entity != null) {
            Entities.Remove(entity);
        }
    }

    public int GetNetId(IReplicatedEntity entity) {
        return Entities.GetNetId(entity);
    }

    public void Dispose() {
        if (m_disposed) {
            return;
        }
        m_disposed = true;
        NetworkClient[] array = m_clients.ToArray();
        for (int i = 0; i < array.Length; i++) {
            RemotePlayerController controller = GetController(array[i]);
            if (controller != null) {
                StorePlayer(controller);
            }
        }
        if (m_players != null) {
            m_players.FurnitureSets.FurnitureSetsChanged -= HandleFurnitureSetsChanged;
        }
        try {
            m_entities.SetListener(null);
        }
        catch (Exception ex) {
            Log.Warning("Disconnecting the entity listener failed: {0} (Net/Players)", ex.Message);
        }
        List<NetworkClient>.Enumerator enumerator = m_clients.GetEnumerator();
        while (enumerator.MoveNext()) {
            NetworkClient current = enumerator.Current;
            GetController(current).Dispose();
            current.Player = null;
            current.Movement = null;
        }
        m_clients.Clear();
        controllers.Clear();
        m_projectileViewers.Clear();
        MovingBlockReplicator movingBlocks = MovingBlocks;
        if (movingBlocks != null) {
            try {
                movingBlocks.Dispose();
            }
            catch (Exception ex) {
                Log.Warning("Disconnecting the moving block sets failed: {0} (Net/Entities)", ex.Message);
            }
        }
        DisplayStates?.Dispose();
        PickableReplicator pickables = Pickables;
        if (pickables != null) {
            try {
                pickables.Dispose();
            }
            catch (Exception ex) {
                Log.Warning("Disconnecting the pickables failed: {0} (Net/Actions)", ex.Message);
            }
        }
        Terrain.SendFailed -= HandleTerrainSendFailed;
        server.ClientSpawning -= HandleClientSpawning;
        server.PlayerSetupRequested -= HandlePlayerSetupRequested;
        server.ClientRemoved -= HandleClientRemoved;
        if (server.Transport != null) {
            foreach (Action item in m_unsubscribe) {
                item();
            }
        }
        m_unsubscribe.Clear();
        if (server.Roster == Roster) {
            server.Roster = null;
        }
        server.Transport?.RemoveBulkSource(Terrain);
        Terrain.RemoveAllClients();
        m_terrainHost.SetListener(null);
        m_lastTerrainStats.Clear();
    }

    private void SetProjectileViewer(RemotePlayerController controller) {
        if (controller.Player != null && controller.Player.TryGetBody(out var position, out var _)) {
            NetworkClient client = controller.Client;
            if (!m_projectileViewers.TryGetValue(client, out var value)) {
                value = new ProjectileViewer();
                m_projectileViewers.Add(client, value);
            }
            value.Positions[0] = position;
            int ownNetId = Entities.GetOwnNetId(client);
            value.OwnNetIds[0] = ownNetId;
            Projectiles.SetViewers(client, value.Positions, (ownNetId == 0) ? Array.Empty<int>() : value.OwnNetIds);
        }
    }

    internal void LogStats(double currentTime) {
        if (double.IsNaN(m_nextStatsTime)) {
            m_nextStatsTime = currentTime + 1.0;
        }
        if (m_nextStatsTime > currentTime) {
            return;
        }
        m_nextStatsTime = currentTime + 1.0;
        NetStats.Counter[] bundlesSent = server.Transport.Stats.BundlesSent;
        int i = 0;
        long num = 0L;
        for (; i < bundlesSent.Length; i++) {
            num += Interlocked.Read(in bundlesSent[i].Bytes);
        }
        m_lastSentBytes = num;
        foreach (NetworkClient client in Terrain.Clients) {
            if (client != null && client.TerrainState is ClientTerrainState clientTerrainState) {
                long[] array = new long[8] {
                    clientTerrainState.statsChunksSent,
                    clientTerrainState.statsPartsSent,
                    clientTerrainState.statsCellsSent,
                    clientTerrainState.statsCellDataSent,
                    clientTerrainState.statsChunksUnloaded,
                    clientTerrainState.statsReadyDropped,
                    clientTerrainState.Held.Count,
                    clientTerrainState.Queue.Count
                };
                if (!m_lastTerrainStats.TryGetValue(client, out var value)) {
                    value = new long[8];
                }
                i = 0;
                do {
                    _ = value[i] == array[i];
                    i++;
                }
                while (i < 8);
                m_lastTerrainStats[client] = array;
            }
        }
    }
}
