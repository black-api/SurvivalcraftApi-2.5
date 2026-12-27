using System;
using System.Linq;
using Engine;
using GameEntitySystem;

namespace Game;

public class GameClientPlayers : IClientPlayerHost, IClientActionHost, IClientLivingHost {
    private readonly Project m_project;

    private readonly SubsystemPlayers m_subsystemPlayers;

    private readonly GameEntitySink m_sink;

    private readonly GameClientActor m_actor;

    private readonly GamePickableSink m_pickableSink;

    private readonly ClientPanels m_panels;

    private ClientActions m_actions;

    internal ClientSession Session;

    public Project Project => m_project;

    public GameEntitySink EntitySink => m_sink;

    public GameLocalBody LocalBody { get; set; }

    public PlayerData OwnPlayerData => m_subsystemPlayers.LocalPlayersData.FirstOrDefault();

    public bool HasOwnPlayer => m_subsystemPlayers.LocalPlayersData.FirstOrDefault() != null;

    public ComponentPlayer OwnPlayer => m_subsystemPlayers.LocalPlayersData.FirstOrDefault()?.ComponentPlayer;

    public ComponentPlayer OwnComponentPlayer => m_subsystemPlayers.LocalPlayersData.FirstOrDefault()?.ComponentPlayer;

    public IClientActor Actor => m_actor;

    public SubsystemFurnitureBlockBehavior FurnitureSets => m_project.FindSubsystem<SubsystemFurnitureBlockBehavior>(throwOnError: true);

    public GamePickableSink PickableSink => m_pickableSink;

    public GameClientPlayers(Project project) {
        if (project == null) {
            throw new ArgumentNullException("project");
        }
        m_project = project;
        m_subsystemPlayers = project.FindSubsystem<SubsystemPlayers>(throwOnError: true);
        m_sink = new GameEntitySink(project);
        LocalBody = new GameLocalBody(() => OwnComponentPlayer, m_sink.GetEntity);
        m_actor = new GameClientActor(project, m_sink, () => OwnComponentPlayer);
        m_pickableSink = new GamePickableSink(project);
        m_panels = new ClientPanels(project, m_sink, () => OwnComponentPlayer);
        m_panels.m_placementPrediction = ClientPlayerActions.CreatePlacementPrediction(project);
    }

    public void AddPlayer(RosterEntry info, bool isLocal, Action respawnRequestSink) {
        PlayerClass playerClass = info.Class;
        if (isLocal && m_subsystemPlayers.LocalPlayersData.FirstOrDefault() != null) {
            throw new InvalidOperationException("A second own player " + info.PlayerIndex + ".");
        }
        PlayerData playerData = new PlayerData(m_project, isLocal) { IsReplicated = true };
        playerData.PlayerIndex = info.PlayerIndex;
        playerData.PlayerClass = playerClass;
        playerData.CharacterSkinName = (NetworkSkins.IsBuiltInFor(playerClass, info.SkinName) ? info.SkinName : NetworkSkins.DefaultFor(playerClass));
        playerData.Name = info.Name;
        playerData.Level = Math.Max(info.Level, 1f);
        if (isLocal) {
            playerData.RespawnRequestSink = respawnRequestSink;
        }
        playerData.SpawnPosition = info.SpawnPosition;
        m_subsystemPlayers.AddPlayerData(playerData, fromRoster: true);
    }

    public void ChangePlayer(RosterEntry info) {
        PlayerData playerData = Find(info.PlayerIndex);
        if (playerData != null) {
            playerData.Name = info.Name;
            PlayerClass playerClass = playerData.PlayerClass;
            playerData.CharacterSkinName = (NetworkSkins.IsBuiltInFor(playerClass, info.SkinName) ? info.SkinName : NetworkSkins.DefaultFor(playerClass));
            playerData.SpawnPosition = info.SpawnPosition;
        }
    }

    public void RemovePlayer(int playerIndex) {
        PlayerData playerData = Find(playerIndex);
        if (playerData != null) {
            m_subsystemPlayers.RemovePlayerData(playerData);
        }
    }

    public void SetLevel(int playerIndex, float level) {
        PlayerData playerData = Find(playerIndex);
        if (playerData != null && !playerData.IsLocal) {
            playerData.Level = PlayerHudLink.ClampLevel(level);
        }
    }

    public bool HasEntity(int netId) {
        return m_sink.HasEntity(netId);
    }

    public bool ApplySpawnState(PlayerSpawnState state) {
        PlayerData playerData = m_subsystemPlayers.LocalPlayersData.FirstOrDefault();
        if (playerData == null) {
            return false;
        }
        playerData.ApplyNetworkSpawnState(state);
        return true;
    }

    public bool ApplyHud(PlayerHudLink state) {
        PlayerData playerData = m_subsystemPlayers.LocalPlayersData.FirstOrDefault();
        if (playerData == null || playerData.ComponentPlayer == null) {
            return false;
        }
        state.ApplyFrame(playerData.ComponentPlayer);
        return true;
    }

    public void ShowText(string text, Color color, bool playSound, bool blinking) {
        ComponentPlayer componentPlayer = m_subsystemPlayers.LocalPlayersData.FirstOrDefault()?.ComponentPlayer;
        if (componentPlayer != null && componentPlayer.ComponentGui != null) {
            componentPlayer.ComponentGui.DisplaySmallMessage(text, color, blinking, playSound);
        }
    }

    public void SetActions(ClientActions actions) {
        m_actions = actions;
        m_panels.SetActions(actions);
        if (actions != null) {
            return;
        }
        ComponentPlayer componentPlayer = m_subsystemPlayers.LocalPlayersData.FirstOrDefault()?.ComponentPlayer;
        if (componentPlayer != null) {
            if (componentPlayer.ActionDriver is ClientPlayerActions clientPlayerActions) {
                clientPlayerActions.Detach();
                componentPlayer.ActionDriver = null;
            }
            if (componentPlayer.ActionRequests is ClientActionRequests) {
                componentPlayer.ActionRequests = new LocalActionRequests(componentPlayer);
            }
        }
    }

    public void OnOwnEntity() {
        ComponentPlayer own = m_subsystemPlayers.LocalPlayersData.FirstOrDefault()?.ComponentPlayer;
        ClientActions actions = m_actions;
        if (own != null && actions != null && (!(own.ActionDriver is ClientPlayerActions clientPlayerActions) || clientPlayerActions.ComponentPlayer != own)) {
            own.ActionDriver = new ClientPlayerActions(own, actions, m_actor, m_panels);
            own.ActionRequests = new ClientActionRequests(own, actions, m_actor, () => GetNetId(own), m_panels);
        }
    }

    public string OpenUi(OpenUiMessage message) {
        return m_panels.OpenUi(message);
    }

    public string OpenFurnitureBuild(OpenFurnitureBuildMessage message) {
        return m_panels.OpenFurnitureBuild(message);
    }

    public GameProjectileSink CreateProjectileSink() {
        return new GameProjectileSink(m_project, m_sink.GetEntity);
    }

    public GameMovingBlockSink CreateMovingBlockSink() {
        return new GameMovingBlockSink(m_project.FindSubsystem<SubsystemMovingBlocks>(throwOnError: true));
    }

    public GameWeatherHost CreateWeatherHost() {
        return new GameWeatherHost(m_project.FindSubsystem<SubsystemWeather>(throwOnError: true));
    }

    public GameSimulationRate CreateSimulationRate() {
        return new GameSimulationRate(m_project.FindSubsystem<SubsystemTime>(throwOnError: true));
    }

    public IDisplayStateSink CreateDisplayStateSink() {
        return m_project.FindSubsystem<SubsystemElectricDisplays>(throwOnError: false);
    }

    public IExplosionSink CreateExplosionSink() {
        return m_project.FindSubsystem<SubsystemExplosions>(throwOnError: false);
    }

    public int GetNetId(ComponentPlayer player) {
        int netId = 0;
        if (player.Entity != null && m_sink.TryGetNetId(player.Entity, out netId)) {
            return netId;
        }
        return 0;
    }

    public PlayerData Find(int playerIndex) {
        ReadOnlyList<PlayerData> playersData = m_subsystemPlayers.PlayersData;
        for (int i = 0; i < playersData.Count; i++) {
            PlayerData playerData = playersData[i];
            if (playerData.PlayerIndex == playerIndex) {
                return playerData;
            }
        }
        return null;
    }
}
