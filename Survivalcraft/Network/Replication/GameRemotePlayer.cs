using System;
using Engine;

namespace Game;

public class GameRemotePlayer : IRemotePlayer, IRemotePlayerController {
    private IRemotePlayerController m_controller;

    private IRemotePlayerSink m_sink;

    private ComponentPlayer m_hooked;

    private readonly Action<string, Color, bool, bool, bool> m_forwarder;

    private readonly Action<ComponentBody, Vector3, float> m_impulseHandler;

    private readonly IRemoteUiOpener m_uiOpener;

    private float m_lastStunTime;

    public PlayerData PlayerData { get; set; }

    public int PlayerIndex {
        get {
            if (PlayerData == null) {
                return -1;
            }
            return PlayerData.PlayerIndex;
        }
    }

    public string Name {
        get {
            if (PlayerData == null) {
                return string.Empty;
            }
            return PlayerData.Name;
        }
        set {
            PlayerData playerData = PlayerData;
            if (playerData != null) {
                playerData.Name = value;
            }
        }
    }

    public IRemoteBody Body { get; set; }

    public bool HasEntity => CurrentPlayer != null;

    public Vector3 SpawnPosition {
        get {
            if (PlayerData == null) {
                return Vector3.Zero;
            }
            return PlayerData.SpawnPosition;
        }
    }

    public ComponentPlayer CurrentPlayer {
        get {
            ComponentPlayer componentPlayer = PlayerData?.ComponentPlayer;
            if (componentPlayer == null || !componentPlayer.Entity.IsAddedToProject) {
                return null;
            }
            return componentPlayer;
        }
    }

    public GameRemotePlayer(IRemotePlayerController controller, SubsystemGameInfo subsystemGameInfo)
        : this(controller, subsystemGameInfo, null) {
    }

    public GameRemotePlayer(IRemotePlayerController controller, SubsystemGameInfo subsystemGameInfo, IRemoteUiOpener uiOpener) {
        if (controller == null) {
            throw new ArgumentNullException("controller");
        }
        m_controller = controller;
        m_uiOpener = uiOpener;
        m_forwarder = OnText;
        m_impulseHandler = OnNetworkImpulse;
        Body = new GameRemoteBody(() => PlayerData?.ComponentPlayer, subsystemGameInfo);
    }

    public bool TryGetBody(out Vector3 position, out float yaw) {
        ComponentPlayer currentPlayer = CurrentPlayer;
        if (currentPlayer != null) {
            position = currentPlayer.ComponentBody.Position;
            yaw = currentPlayer.ComponentBody.Rotation.ToYawPitchRoll().X;
            return true;
        }
        position = Vector3.Zero;
        yaw = 0f;
        return false;
    }

    public bool CaptureHud(ref PlayerHudState state) {
        ComponentPlayer currentPlayer = CurrentPlayer;
        if (currentPlayer == null) {
            return false;
        }
        state = PlayerHudLink.Capture(currentPlayer);
        return true;
    }

    public void SetSink(IRemotePlayerSink sink) {
        m_sink = sink;
        if (sink != null) {
            Hook(CurrentPlayer);
        }
        else {
            Unhook();
        }
    }

    public void Update() {
        ComponentPlayer currentPlayer = CurrentPlayer;
        if (currentPlayer == null) {
            m_lastStunTime = 0f;
            return;
        }
        if (currentPlayer != m_hooked) {
            Hook(currentPlayer);
        }
        float stunTime = currentPlayer.ComponentLocomotion.StunTime;
        if (stunTime > m_lastStunTime + 0.0001f && m_sink != null) {
            m_sink?.OnImpulse(Vector3.Zero, 0f, stunTime);
        }
        m_lastStunTime = stunTime;
    }

    public void SetTerrainCenter(Vector3 position) {
        m_controller?.SetTerrainCenter(position);
    }

    public float GetTerrainProgress(Vector3 position, bool detailed) {
        return m_controller?.GetTerrainProgress(position, detailed) ?? 0f;
    }

    public void SendSpawnState(PlayerSpawnState state) {
        m_controller?.SendSpawnState(state);
    }

    public bool TakeRespawnRequest() {
        return m_controller?.TakeRespawnRequest() ?? false;
    }

    public void OnEntityAdded(ComponentPlayer player) {
        if (PlayerData == null && player != null) {
            PlayerData = player.PlayerData;
        }
        m_lastStunTime = player?.ComponentLocomotion.StunTime ?? 0f;
        if (m_sink != null) {
            Hook(player);
        }
        m_controller?.OnEntityAdded(player);
    }

    private void Hook(ComponentPlayer player) {
        if (player == m_hooked) {
            return;
        }
        Unhook();
        if (player == null || m_sink == null) {
            return;
        }
        bool flag = false;
        ComponentGui componentGui = player.ComponentGui;
        if (componentGui != null) {
            componentGui.MessageForwarder = m_forwarder;
            componentGui.RemoteActor = m_uiOpener as GameRemoteActor;
            flag = true;
        }
        try {
            player.ComponentBody.NetworkImpulse += m_impulseHandler;
            m_hooked = player;
        }
        catch (Exception) {
            if (flag) {
                player.ComponentGui.MessageForwarder = null;
                player.ComponentGui.RemoteActor = null;
            }
            throw;
        }
    }

    public void Unhook() {
        ComponentPlayer hooked = m_hooked;
        m_hooked = null;
        if (hooked != null) {
            if (hooked.ComponentGui != null && m_forwarder == hooked.ComponentGui.MessageForwarder) {
                hooked.ComponentGui.MessageForwarder = null;
            }
            if (hooked.ComponentGui != null && m_uiOpener != null && hooked.ComponentGui.RemoteActor == m_uiOpener as GameRemoteActor) {
                hooked.ComponentGui.RemoteActor = null;
            }
            hooked.ComponentBody.NetworkImpulse -= m_impulseHandler;
        }
    }

    private void OnText(string text, Color color, bool blinking, bool playSound, bool fromSign) {
        IRemotePlayerSink sink = m_sink;
        if (sink != null && !ActionScope.IsRemoteAim(m_hooked)) {
            sink.OnText(text, color, blinking, playSound, fromSign);
        }
    }

    private void OnNetworkImpulse(ComponentBody body, Vector3 impulse, float shaking) {
        IRemotePlayerSink sink = m_sink;
        if (sink != null && !ActionScope.IsRemoteAim(m_hooked)) {
            sink.OnImpulse(impulse, shaking, 0f);
        }
    }
}
