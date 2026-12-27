using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public sealed class RemotePlayerController : IRemotePlayerController, IRemotePlayerSink, IDisposable {
    private sealed class BodyProxy : IRemoteBody {
        public IRemoteBody Body;

        public GameRemoteActor Actor;

        public bool Exists {
            get {
                if (Body != null) {
                    return Body.Exists;
                }
                return false;
            }
        }

        public Vector3 Position {
            get {
                if (Body == null) {
                    return Vector3.Zero;
                }
                return Body.Position;
            }
        }

        public bool IsAlive {
            get {
                if (Body != null) {
                    return Body.IsAlive;
                }
                return false;
            }
        }

        public bool IsCreative {
            get {
                if (Body != null) {
                    return Body.IsCreative;
                }
                return false;
            }
        }

        public bool IsAirborne {
            get {
                if (Body != null) {
                    return Body.IsAirborne;
                }
                return false;
            }
        }

        public bool IsImmersed {
            get {
                if (Body != null) {
                    return Body.IsImmersed;
                }
                return false;
            }
        }

        public float BaseWalkCap {
            get {
                if (Body == null) {
                    return 0f;
                }
                return Body.BaseWalkCap;
            }
        }

        public float SpeedFactor {
            get {
                if (Body == null) {
                    return 1f;
                }
                return Body.SpeedFactor;
            }
        }

        public bool IsOnLadder {
            get {
                if (Body != null) {
                    return Body.IsOnLadder;
                }
                return false;
            }
        }

        public float CreativeFlySpeed {
            get {
                if (Body == null) {
                    return 0f;
                }
                return Body.CreativeFlySpeed;
            }
        }

        public float JumpSpeed {
            get {
                if (Body == null) {
                    return 0f;
                }
                return Body.JumpSpeed;
            }
        }

        public float VerticalVelocity {
            get {
                if (Body == null) {
                    return 0f;
                }
                return Body.VerticalVelocity;
            }
        }

        public Vector3 Velocity {
            get {
                if (Body == null) {
                    return Vector3.Zero;
                }
                return Body.Velocity;
            }
        }

        public float Yaw {
            get {
                if (Body == null) {
                    return 0f;
                }
                return Body.Yaw;
            }
        }

        public bool IsInvulnerable {
            set {
                if (Body != null) {
                    Body.IsInvulnerable = value;
                }
            }
        }

        public int MountNetId {
            get {
                if (!Exists) {
                    return 0;
                }
                return Actor?.MountNetId ?? Body.MountNetId;
            }
        }

        public float? FloorHeightWithin(float distance) {
            return Body?.FloorHeightWithin(distance);
        }

        public void Chase(Vector3 target, float interval, float horizontalCap, float upCap, float downCap) {
            if (Body != null) {
                Body.Chase(target, interval, horizontalCap, upCap, downCap);
            }
        }

        public void SetReportedVelocity(Vector3 velocity) {
            if (Body != null) {
                Body.SetReportedVelocity(velocity);
            }
        }

        public void SetLandingSpeedHint(float speed) {
            if (Body != null) {
                Body.SetLandingSpeedHint(speed);
            }
        }

        public void SetContactDirection(Vector2 direction) {
            if (Body != null) {
                Body.SetContactDirection(direction);
            }
        }

        public void StopChase() {
            if (Body != null) {
                Body.StopChase();
            }
        }

        public void Hold() {
            if (Body != null) {
                Body.Hold();
            }
        }

        public void SetLook(float yaw, float angularSpeed, Vector2 lookAngles) {
            if (Body != null) {
                Body.SetLook(yaw, angularSpeed, lookAngles);
            }
        }

        public void SetModelMove(Vector3 direction) {
            if (Body != null) {
                Body.SetModelMove(direction);
            }
        }

        public void SetInput(Vector3 move, bool jump, PlayerBodyFlags flags) {
            if (Body != null) {
                Body.SetInput(move, jump, flags);
            }
        }

        public bool PlayJump(float height, bool silent) {
            if (Body != null) {
                return Body.PlayJump(height, silent);
            }
            return false;
        }

        public void PutAt(Vector3 position, Vector3 velocity) {
            if (Body != null) {
                Body.PutAt(position, velocity);
            }
        }

        public bool TakeServerMove() {
            if (Body != null) {
                return Body.TakeServerMove();
            }
            return false;
        }

        public Vector3 TakeMovingBlockMotion(out float speed) {
            speed = 0f;
            if (Body == null) {
                return Vector3.Zero;
            }
            return Body.TakeMovingBlockMotion(out speed);
        }

        public void ShiftChaseTarget(Vector3 delta) {
            if (Body != null) {
                Body.ShiftChaseTarget(delta);
            }
        }

        public void Detach() {
            if (Body != null) {
                Body.Detach();
            }
        }

        public void SetMountedInput(Vector3 move, bool jump, float yaw, float pitch) {
            if (Body != null) {
                Body.SetMountedInput(move, jump, yaw, pitch);
            }
        }
    }

    private readonly ServerWorldLink link;

    private readonly BodyProxy m_body = new BodyProxy();

    private readonly List<PlayerSpawnState> m_pendingSpawnStates = new List<PlayerSpawnState>();

    private Action<Message> m_send;

    private bool m_detached;

    private bool m_respawnRequested;

    private bool m_hasLastSpawnState;

    private PlayerSpawnState m_lastSpawnState;

    private Vector3 m_streamingCentre;

    private Vector3 m_lastBodyPosition;

    public int Spawns;

    public int CorrectionsSent;

    public int HudStatesSent;

    public int TextsSent;

    public int TextsDropped;

    public int ImpulsesSent;

    public int RespawnRequests;

    public int SpawnStatesSent;

    public int SpawnStatesSkipped;

    internal GameActionWorld World;

    private double m_nextHudTime = double.MinValue;

    private double m_textWindowStart = double.MinValue;

    private int m_textsInWindow;

    public NetworkClient Client { get; private set; }

    public IRemotePlayer Player { get; private set; }

    public GameRemoteActor Actor { get; private set; }

    public RemotePlayerDriver Driver { get; private set; }

    public PlayerCorrection LastCorrection { get; private set; }

    public bool IsFrozen { get; private set; }

    public bool HasLeftSpawning {
        get {
            if (m_hasLastSpawnState) {
                return m_lastSpawnState.Mode != 0;
            }
            return true;
        }
    }

    public Vector3 StreamingCentre => m_streamingCentre;

    public RemotePlayerActions Actions { get; private set; }

    public RemotePlayerController(ServerWorldLink link, NetworkClient client) {
        this.link = link ?? throw new ArgumentNullException("link");
        Client = client ?? throw new ArgumentNullException("client");
        World = link.ActionHost;
        Driver = new RemotePlayerDriver(m_body) {
            m_controllerName = client.Name,
            ChecksEnabled = true
        };
        client.Movement = Driver;
        IsFrozen = true;
        Driver.IsFrozen = true;
        client.IsFrozen = true;
        if (link.PlayerHost != null) {
            Actor = link.PlayerHost.CreateActor(Client, this);
            if (Actor == null) {
                throw new InvalidOperationException("No actor for " + Client?.ToString() + ".");
            }
            try {
                Actions = new RemotePlayerActions(Client, Actor, link.ActionHost);
                m_body.Actor = Actor;
            }
            catch (Exception) {
                link.PlayerHost.ReleaseActor(client, Actor);
                Actor = null;
                throw;
            }
        }
    }

    public void SetPlayer(IRemotePlayer player) {
        if (player == null) {
            throw new ArgumentNullException("player");
        }
        if (Player != null) {
            throw new InvalidOperationException("The remote player of " + Client?.ToString() + " already exists.");
        }
        Player = player;
        Client.Player = player;
        m_body.Body = player.Body;
        player.SetSink(this);
    }

    public void OnBodyState(in PlayerBodyState state, bool allow) {
        m_lastBodyPosition = state.Position;
        Driver.OnState(in state, allow);
    }

    public void Tick(double now) {
        if (m_detached) {
            return;
        }
        if (Player != null && (Client.State == ServerJoinState.Spawning || Client.State == ServerJoinState.Playing) && now >= m_nextHudTime) {
            PlayerHudState state = default;
            if (Player.CaptureHud(ref state)) {
                PlayerHudStateMessage playerHudStateMessage = (PlayerHudStateMessage)MessageRegistry.Get(typeof(PlayerHudStateMessage)).Rent();
                playerHudStateMessage.State = state;
                link.Send(Client, playerHudStateMessage);
                HudStatesSent++;
                double num = m_nextHudTime + 0.1;
                if (!(num > now)) {
                    num = now + 0.1;
                }
                m_nextHudTime = num;
            }
        }
        if (m_pendingSpawnStates.Count <= 0 || Player == null || Client.State == ServerJoinState.Leaving) {
            return;
        }
        foreach (PlayerSpawnState pendingSpawnState in m_pendingSpawnStates) {
            PlayerSpawnStateMessage playerSpawnStateMessage = (PlayerSpawnStateMessage)MessageRegistry.Get(typeof(PlayerSpawnStateMessage)).Rent();
            playerSpawnStateMessage.State = pendingSpawnState;
            if (playerSpawnStateMessage.State.Mode == 0) {
                playerSpawnStateMessage.State.Position = m_streamingCentre;
            }
            link.Send(Client, playerSpawnStateMessage);
            SpawnStatesSent++;
        }
        m_pendingSpawnStates.Clear();
    }

    public void Update(double now) {
        if (m_detached) {
            return;
        }
        bool flag = Client.State != ServerJoinState.Playing || Client.IsSuspended;
        if (IsFrozen != flag) {
            IsFrozen = flag;
            Driver.IsFrozen = flag;
            Client.IsFrozen = flag;
        }
        IRemotePlayer player;
        if ((player = Player) != null) {
            player.Update();
            if (Driver.Update(now, GetPing(), out var correction)) {
                PlayerCorrectionMessage playerCorrectionMessage = (PlayerCorrectionMessage)MessageRegistry.Get(typeof(PlayerCorrectionMessage)).Rent();
                playerCorrectionMessage.Correction = correction;
                link.Send(Client, playerCorrectionMessage);
                CorrectionsSent++;
                LastCorrection = correction;
                link.Terrain.SetCenter(Client, correction.Position, float.NaN, updateNow: true);
            }
        }
    }

    public void UpdateActions() {
        if (!m_detached) {
            Actions?.Update();
        }
    }

    public void FlushActions() {
        if (m_detached || Actions == null || Actions.QueuedCount == 0) {
            return;
        }
        if (m_send == null) {
            m_send = (Message message) => {
                link.Send(Client, message);
            };
        }
        Actions.Flush(m_send);
    }

    public float GetPing() {
        float num;
        try {
            num = Client.PeerData.Ping;
            if (float.IsNaN(num) || num < 0f) {
                num = 0f;
            }
        }
        catch (Exception) {
            num = 0f;
        }
        return num;
    }

    public static bool IsSpawnStateDue(in PlayerSpawnState previous, in PlayerSpawnState current) {
        bool flag = previous.Mode != current.Mode;
        if (!flag) {
            flag = current.Mode switch {
                0 => current.Reason != previous.Reason || current.RespawnTicks != previous.RespawnTicks || Math.Abs(current.Health - previous.Health) >= 0.049999f || (current.Health >= 1f && previous.Health < 1f),
                2 => previous.DeathKind != current.DeathKind || previous.CauseOfDeath != current.CauseOfDeath,
                _ => false,
            };
        }
        return flag;
    }

    private static void LogSpawnState(in PlayerSpawnState state) {
    }

    public void RequestRespawn() {
        m_respawnRequested = true;
        RespawnRequests++;
    }

    public bool TakeRespawnRequest() {
        bool respawnRequested = m_respawnRequested;
        m_respawnRequested = false;
        return respawnRequested;
    }

    /// <summary>
    ///     服务端把该客户端玩家传送到指定位置（模组指令等）：重置移动驱动目标并立即下发 Teleport 校正，落点不漂移。
    /// </summary>
    public bool Teleport(Vector3 position) {
        if (m_detached || Player == null || Driver == null) {
            return false;
        }
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z)) {
            return false;
        }
        PlayerCorrection correction = Driver.Teleport(link.Clock(), GetPing(), position);
        PlayerCorrectionMessage playerCorrectionMessage = (PlayerCorrectionMessage)MessageRegistry.Get(typeof(PlayerCorrectionMessage)).Rent();
        playerCorrectionMessage.Correction = correction;
        link.Send(Client, playerCorrectionMessage);
        CorrectionsSent++;
        LastCorrection = correction;
        link.Terrain.SetCenter(Client, correction.Position, float.NaN, updateNow: true);
        return true;
    }

    public void OnText(string text, Color color, bool blinking, bool playSound, bool fromSign) {
        if (m_detached || Client.State == ServerJoinState.Leaving) {
            return;
        }
        string text2 = PlayerTextMessage.SanitizeText(text, 256, allowNewline: true);
        if (!string.IsNullOrEmpty(text2)) {
            double num = link.Clock();
            if (!(m_textWindowStart + 1.0 > num) || m_textWindowStart > num) {
                m_textWindowStart = num;
                m_textsInWindow = 0;
            }
            if (m_textsInWindow >= 4) {
                TextsDropped++;
                return;
            }
            m_textsInWindow++;
            PlayerTextMessage playerTextMessage = (PlayerTextMessage)MessageRegistry.Get(typeof(PlayerTextMessage)).Rent();
            playerTextMessage.Text = text2;
            playerTextMessage.FromSign = fromSign;
            playerTextMessage.Color = color;
            playerTextMessage.Blinking = blinking;
            playerTextMessage.PlayNotificationSound = playSound;
            link.Send(Client, playerTextMessage);
            TextsSent++;
        }
    }

    public void OnImpulse(Vector3 impulse, float shaking, float stun) {
        if (!m_detached && Client.State != ServerJoinState.Leaving) {
            PlayerImpulseMessage playerImpulseMessage = (PlayerImpulseMessage)MessageRegistry.Get(typeof(PlayerImpulseMessage)).Rent();
            playerImpulseMessage.Impulse = impulse;
            playerImpulseMessage.Shaking = shaking;
            playerImpulseMessage.StunTime = stun;
            link.Send(Client, playerImpulseMessage);
            ImpulsesSent++;
            if (impulse.LengthSquared() >= 0.0001f || shaking >= 0.01f) {
                Driver.OnImpulse(link.Clock(), impulse, shaking);
            }
        }
    }

    public void SendSpawnState(PlayerSpawnState state) {
        if (m_detached) {
            return;
        }
        if (m_hasLastSpawnState && !IsSpawnStateDue(in m_lastSpawnState, in state)) {
            SpawnStatesSkipped++;
            return;
        }
        m_hasLastSpawnState = true;
        m_lastSpawnState = state;
        int count = m_pendingSpawnStates.Count;
        int num = count - 1;
        if (count < 8) {
            if (num >= 0 && state.Mode == 0) {
                PlayerSpawnState playerSpawnState = m_pendingSpawnStates[num];
                if (playerSpawnState.Mode == 0 && playerSpawnState.Reason == state.Reason) {
                    goto IL_009f;
                }
            }
            m_pendingSpawnStates.Add(state);
            return;
        }
        goto IL_009f;
        IL_009f:
        m_pendingSpawnStates[num] = state;
    }

    public void OnEntityAdded(ComponentPlayer player) {
        if (!m_detached) {
            Spawns++;
            Driver.OnSpawned(link.Clock());
            IRemotePlayer player2;
            if ((player2 = Player) != null) {
                player2.TryGetBody(out var _, out var _);
            }
        }
    }

    public void SetStreamingCentre(Vector3 position) {
        Vector3 streamingCentre = m_streamingCentre;
        m_streamingCentre = NetSerialization.ClampPosition(position);
        if (!m_hasLastSpawnState || m_lastSpawnState.Mode != 0 || m_streamingCentre == streamingCentre) {
            return;
        }
        if (m_pendingSpawnStates.Count > 0) {
            List<PlayerSpawnState> pendingSpawnStates = m_pendingSpawnStates;
            if (pendingSpawnStates[pendingSpawnStates.Count - 1].Mode == 0) {
                List<PlayerSpawnState> pendingSpawnStates2 = m_pendingSpawnStates;
                pendingSpawnStates2[pendingSpawnStates2.Count - 1] = m_lastSpawnState;
                return;
            }
        }
        if (m_pendingSpawnStates.Count < 8) {
            m_pendingSpawnStates.Add(m_lastSpawnState);
        }
    }

    public void SetTerrainCenter(Vector3 position) {
        if (!m_detached) {
            link.Terrain.SetCenter(Client, position, float.NaN, updateNow: true);
            SetStreamingCentre(position);
        }
    }

    public float GetTerrainProgress(Vector3 position, bool detailed) {
        if (m_detached) {
            return 0f;
        }
        TerrainReplicator terrain = link.Terrain;
        float serverFraction = terrain.GetServerFraction(position, 64f);
        if (!detailed) {
            return serverFraction;
        }
        return Math.Min(serverFraction, terrain.GetSentFraction(Client, position, 16f));
    }

    public void Dispose() {
        if (m_detached) {
            return;
        }
        m_detached = true;
        Player?.SetSink(null);
        m_pendingSpawnStates.Clear();
        if (Actions == null) {
            return;
        }
        try {
            Actions.Close();
        }
        finally {
            m_body.Actor = null;
            link.PlayerHost?.ReleaseActor(Client, Actor);
        }
    }
}
