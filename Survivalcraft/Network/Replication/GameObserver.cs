using System;
using Engine;
using GameEntitySystem;

namespace Game;

public class GameObserver : IClientObserver {
    private readonly ClientSession m_client;

    private readonly SubsystemPlayers m_subsystemPlayers;

    public Vector3 SpawnPosition => m_subsystemPlayers.GlobalSpawnPosition;

    public GameObserver(ClientSession client, Project project) {
        if (client == null) {
            throw new ArgumentNullException("client");
        }
        if (project == null) {
            throw new ArgumentNullException("project");
        }
        m_client = client;
        m_subsystemPlayers = project.FindSubsystem<SubsystemPlayers>(throwOnError: true);
    }

    public bool TryGetBody(out Vector3 position, out float yaw) {
        ComponentPlayer player = GetPlayer();
        if (player == null || player.ComponentBody == null) {
            position = Vector3.Zero;
            yaw = 0f;
            return false;
        }
        position = player.ComponentBody.Position;
        yaw = ((player.ComponentCreatureModel != null) ? player.ComponentCreatureModel.EyeRotation : player.ComponentBody.Rotation).ToYawPitchRoll().X;
        return true;
    }

    public void HoldBody(Vector3 position) {
        ComponentPlayer player = GetPlayer();
        if (player != null && player.ComponentBody != null) {
            if (position != player.ComponentBody.Position) {
                player.ComponentBody.Position = position;
            }
            player.ComponentBody.Velocity = Vector3.Zero;
        }
    }

    public void ShowMessage(string text) {
        ComponentPlayer player = GetPlayer();
        if (player != null && player.ComponentGui != null) {
            player.ComponentGui.DisplaySmallMessage(text, Color.White, blinking: false, playNotificationSound: false);
        }
    }

    private ComponentPlayer GetPlayer() {
        return m_client.World?.PlayerData?.ComponentPlayer;
    }
}
