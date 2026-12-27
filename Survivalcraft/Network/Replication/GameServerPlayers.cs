using System;
using System.Collections.Generic;
using GameEntitySystem;

namespace Game;

public class GameServerPlayers : IServerPlayerHost {
    private readonly Project m_project;

    private readonly SubsystemPlayers m_subsystemPlayers;

    private readonly SubsystemGameInfo m_subsystemGameInfo;

    private readonly Dictionary<NetworkClient, GameRemoteActor> m_actors = new Dictionary<NetworkClient, GameRemoteActor>();

    public GameEntityHost EntityHost { get; set; }

    GameEntityHost IServerPlayerHost.EntityHost => EntityHost;

    public GamePlayerDirectory Directory { get; set; }

    public SubsystemFurnitureBlockBehavior FurnitureSets => m_project.FindSubsystem<SubsystemFurnitureBlockBehavior>(throwOnError: true);

    public GameServerPlayers(Project project) {
        if (project == null) {
            throw new ArgumentNullException("project");
        }
        m_project = project;
        m_subsystemPlayers = project.FindSubsystem<SubsystemPlayers>(throwOnError: true);
        m_subsystemGameInfo = project.FindSubsystem<SubsystemGameInfo>(throwOnError: true);
        EntityHost = new GameEntityHost(project);
        Directory = new GamePlayerDirectory(m_subsystemPlayers);
    }

    public void SetEntityListener(ServerWorldLink listener) {
        EntityHost.SetListener(listener);
    }

    public GameRemotePlayer RestorePlayer(NetworkClient client, ServerWorldLink link) {
        if (client == null) {
            throw new ArgumentNullException("owner");
        }
        if (m_subsystemPlayers.FindRemoteRecordIndex(client.PlayerGuid) < 0) {
            return null;
        }
        GameRemotePlayer controller;
        GameRemotePlayer gameRemotePlayer = (controller = new GameRemotePlayer(link.GetController(client), m_subsystemGameInfo, FindActor(client)));
        gameRemotePlayer.PlayerData = m_subsystemPlayers.RestoreRemotePlayer(client.PlayerGuid, client, null, controller);
        return gameRemotePlayer;
    }

    public GameRemotePlayer CreatePlayer(NetworkClient client, PlayerClass playerClass, string skinName, ServerWorldLink link) {
        if (client == null) {
            throw new ArgumentNullException("owner");
        }
        GameRemotePlayer controller;
        GameRemotePlayer gameRemotePlayer = (controller = new GameRemotePlayer(link.GetController(client), m_subsystemGameInfo, FindActor(client)));
        gameRemotePlayer.PlayerData = m_subsystemPlayers.CreateRemotePlayer(client.PlayerGuid, client, client.Name, playerClass, skinName, controller);
        return gameRemotePlayer;
    }

    public GamePickableHost CreatePickableHost(ServerWorldLink link) {
        return new GamePickableHost(m_project, EntityHost, link);
    }

    public GameRemoteActor CreateActor(NetworkClient client, RemotePlayerController controller) {
        if (client == null) {
            throw new ArgumentNullException("client");
        }
        GameRemoteActor gameRemoteActor = new GameRemoteActor(client, m_project, EntityHost, controller.World);
        m_actors[client] = gameRemoteActor;
        return gameRemoteActor;
    }

    public void ReleaseActor(NetworkClient client, GameRemoteActor actor) {
        if (client != null && m_actors.TryGetValue(client, out var value) && value == actor) {
            m_actors.Remove(client);
        }
        actor?.Dispose();
    }

    public GameProjectileHost CreateProjectileHost(ServerWorldLink link) {
        return new GameProjectileHost(m_project, EntityHost, link);
    }

    public GameMovingBlockHost CreateMovingBlockHost() {
        return new GameMovingBlockHost(m_project.FindSubsystem<SubsystemMovingBlocks>(throwOnError: true));
    }

    public GameWeatherHost CreateWeatherHost() {
        return new GameWeatherHost(m_project.FindSubsystem<SubsystemWeather>(throwOnError: true));
    }

    public GameSimulationRate CreateSimulationRate() {
        return new GameSimulationRate(m_project.FindSubsystem<SubsystemTime>(throwOnError: true));
    }

    public ElectricDisplayLevels GetDisplayLevels() {
        return m_project.FindSubsystem<SubsystemElectricity>(throwOnError: false)?.DisplayLevels;
    }

    public GameRemoteActor FindActor(NetworkClient client) {
        if (!m_actors.TryGetValue(client, out var value)) {
            return null;
        }
        return value;
    }

    public bool StorePlayer(GameRemotePlayer player) {
        if (player == null) {
            throw new ArgumentException("Not a player of this world.", "player");
        }
        player.SetSink(null);
        PlayerData playerData = player.PlayerData;
        if (playerData != null && m_subsystemPlayers.PlayersData.Contains(playerData)) {
            return m_subsystemPlayers.StoreRemotePlayer(playerData);
        }
        return false;
    }
}
