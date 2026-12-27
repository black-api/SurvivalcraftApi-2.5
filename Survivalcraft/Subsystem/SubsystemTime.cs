using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game {
    public class SubsystemTime : Subsystem {
        public const float MaxGameTimeFactor = 1024f;
        public const float FastForwardTimeStep = 0.05f;
        public const int FastForwardUpdatesPerFrame = 20;
        private const double FastForwardUpdatesAllowance = 0.05;

        public struct DelayedExecutionRequest {
            public double GameTime;

            public Action Action;
        }

        public float? m_maxGameTimeDelta;
        public float? m_maxFixedGameTimeDelta;

        public float MaxGameTimeDelta {
            get => m_maxGameTimeDelta ?? (1f / SettingsManager.LowFPSToTimeDeceleration);
            set => m_maxGameTimeDelta = value;
        }

        public float MaxFixedGameTimeDelta {
            get => m_maxFixedGameTimeDelta ?? (1f / SettingsManager.LowFPSToTimeDeceleration);
            set => m_maxFixedGameTimeDelta = value;
        }

        public float DefaultFixedTimeStep = 0.05f;
        public int DefaultFixedUpdateStep = 20;

        public float GameMenuDialogTimeFactor = 0f;

        public double m_gameTime;

        public float m_gameTimeDelta;

        public float m_prevGameTimeDelta;

        public float m_gameTimeFactor = 1f;

        public float BasicGameTimeFactor { get; set; } = 1f;

        public float? m_gameTimeFactorSleep = 60f;

        public HashSet<DelayedExecutionRequest> m_delayedExecutionsRequests = [];

        public SubsystemPlayers m_subsystemPlayers;

        public SubsystemUpdate m_subsystemUpdate;
        private SubsystemGameInfo m_subsystemGameInfo;
        private SubsystemNetwork m_subsystemNetwork;
        private bool m_isAuthority = true;
        private bool m_isHostPaused;
        private bool m_clientFastForward;
        private float m_clientFastForwardRate;
        private Func<NetworkClient, bool> m_hasBody;
        private int m_nextFrameIndex = -1;
        private double m_clockCorrection;

        public double ClockCorrection {
            get => m_clockCorrection;
            set {
                if (!double.IsFinite(value)) {
                    throw new ArgumentOutOfRangeException(nameof(value));
                }
                m_clockCorrection = value;
            }
        }

        public bool IsPaused => GameTimeFactor == 0f || m_isHostPaused;

        public float CurrentFrameGameTimeDelta => m_nextFrameIndex == Time.FrameIndex ? m_gameTimeDelta : 0f;

        public static float HostFrameDuration => Time.AverageFrameDuration > 0f ? Time.AverageFrameDuration : Time.FrameDuration;

        public double GameTime => m_gameTime;

        public float GameTimeDelta => m_gameTimeDelta;

        public float PreviousGameTimeDelta => m_prevGameTimeDelta;

        public float GameTimeFactor {
            get => m_gameTimeFactor;
            set {
                if (m_isAuthority) {
                    m_gameTimeFactor = Math.Clamp(value, 0f, MaxGameTimeFactor);
                }
            }
        }

        public float? FixedTimeStep { get; private set; }

        public void SetGameTime(double gameTime) {
            if (!double.IsFinite(gameTime)) {
                throw new ArgumentOutOfRangeException(nameof(gameTime));
            }
            m_gameTime = gameTime;
            m_clockCorrection = 0;
        }

        public bool CorrectClocks(double delta) {
            if (!double.IsFinite(delta)) {
                throw new ArgumentOutOfRangeException(nameof(delta));
            }
            if (IsPaused) {
                return false;
            }
            if (Math.Abs(delta) <= 1.0) {
                m_clockCorrection = delta;
                return false;
            }
            AdjustClocks(delta);
            return true;
        }

        public void AdjustClocks(double delta) {
            if (!double.IsFinite(delta)) {
                throw new ArgumentOutOfRangeException(nameof(delta));
            }
            m_subsystemGameInfo.SetTotalElapsedGameTime(m_subsystemGameInfo.TotalElapsedGameTime + delta);
            m_gameTime += delta;
            m_clockCorrection = 0;
        }

        public void ApplyServerRate(SimulationMode mode, float gameTimeFactor, float fastForwardRate) =>
            ApplyServerRate((byte)mode, gameTimeFactor, fastForwardRate);

        public void ApplyServerRate(byte mode, float gameTimeFactor, float fastForwardRate) {
            if (!m_isAuthority) {
                m_gameTimeFactor = mode == (byte)SimulationMode.Paused ? 0f : gameTimeFactor;
                m_clientFastForward = mode == (byte)SimulationMode.FastForward;
                m_clientFastForwardRate = fastForwardRate;
            }
        }

        public static float CalculateGameTimeDelta(float duration, float factor) => Math.Min(duration * factor, factor > 1f ? 10f : 0.1f);

        public static int GetHostFastForwardUpdatesPerFrame(float duration, float factor, bool hasRemoteClients) {
            float step = CalculateGameTimeDelta(FastForwardTimeStep, factor);
            if (!hasRemoteClients || !(step > 0f) || !(duration > 0f) || !float.IsFinite(duration)) {
                return FastForwardUpdatesPerFrame;
            }
            double updates = Math.Floor(duration * 60.0 / step + FastForwardUpdatesAllowance);
            return (int)Math.Clamp(updates, 1, FastForwardUpdatesPerFrame);
        }

        private int GetClientUpdatesPerFrame(float factor) {
            float step = CalculateGameTimeDelta(FastForwardTimeStep, factor);
            if (!(step > 0f)) {
                return 1;
            }
            double updates = Math.Round((double)m_clientFastForwardRate * Time.FrameDuration / step);
            return (int)Math.Clamp(updates, 1, FastForwardUpdatesPerFrame);
        }

        public static void DecideMode(
            int players,
            int sleeping,
            int dead,
            bool allMenusOpen,
            bool hasRemoteClients,
            out bool fastForward,
            out bool pause
        ) {
            fastForward = sleeping + dead == players && sleeping > 0;
            pause = !hasRemoteClients && (players == 0 || allMenusOpen);
        }

        private bool HasBody(NetworkClient client) {
            foreach (ComponentPlayer player in m_subsystemPlayers.ComponentPlayers) {
                if (player.PlayerData.Owner == client) {
                    return true;
                }
            }
            return false;
        }

        public static int CountClientsWithoutBody(IReadOnlyList<NetworkClient> clients, Func<NetworkClient, bool> hasBody) {
            int count = 0;
            foreach (NetworkClient client in clients) {
                if (client.State != ServerJoinState.Leaving && !hasBody(client)) {
                    count++;
                }
            }
            return count;
        }

        public virtual float CalculateGameTimeDalta() {
            if (!m_isAuthority || m_subsystemNetwork?.IsNetworked == true) {
                return CalculateGameTimeDelta(FixedTimeStep ?? Time.FrameDuration, m_isHostPaused ? 0f : GameTimeFactor);
            }
            if (FixedTimeStep.HasValue) {
                return MathUtils.Min(FixedTimeStep.Value, MaxFixedGameTimeDelta) * m_gameTimeFactor;
            }
            return MathUtils.Min(Time.FrameDuration, MaxGameTimeDelta) * m_gameTimeFactor;
        }

        public virtual bool IsAllPlayerLivingSleeping() {
            try {
                int numSleepingPlayers = 0;
                int numDeadPlayers = 0;
                foreach (ComponentPlayer componentPlayer in m_subsystemPlayers.ComponentPlayers) {
                    if (componentPlayer.ComponentHealth.Health == 0f) {
                        numDeadPlayers++;
                    }
                    else if (componentPlayer.ComponentSleep.SleepFactor == 1f) {
                        numSleepingPlayers++;
                    }
                }
                return numSleepingPlayers + numDeadPlayers == m_subsystemPlayers.ComponentPlayers.Count && numSleepingPlayers >= 1;
            }
            catch (Exception) {
                return false;
            }
        }

        public virtual void NextFrame() {
            m_prevGameTimeDelta = m_gameTimeDelta;
            m_nextFrameIndex = Time.FrameIndex;
            m_isHostPaused = !m_isAuthority && m_subsystemNetwork?.IsHostPaused == true;
            if (!m_isAuthority) {
                FixedTimeStep = m_clientFastForward && !m_isHostPaused && GameTimeFactor > 0f ? FastForwardTimeStep : null;
                m_subsystemUpdate.UpdatesPerFrame = FixedTimeStep.HasValue ? GetClientUpdatesPerFrame(GameTimeFactor) : 1;
            }
            m_gameTimeDelta = CalculateGameTimeDalta();
            ModsManager.HookAction(
                "ChangeGameTimeDelta",
                loader => {
                    loader.ChangeGameTimeDelta(this, ref m_gameTimeDelta);
                    return false;
                }
            );
            if (!m_isAuthority && IsPaused) {
                m_gameTimeDelta = 0f;
            }
            if (m_clockCorrection != 0 && m_gameTimeDelta > 0f) {
                float limit = 0.1f * m_gameTimeDelta;
                double correction = Math.Clamp(m_clockCorrection, -limit, limit);
                m_clockCorrection -= correction;
                m_gameTimeDelta += (float)correction;
            }
            m_gameTime += m_gameTimeDelta;
            List<DelayedExecutionRequest> due = null;
            foreach (DelayedExecutionRequest delayedExecutionRequest in m_delayedExecutionsRequests) {
                if (delayedExecutionRequest.GameTime >= 0
                    && GameTime >= delayedExecutionRequest.GameTime) {
                    (due ??= []).Add(delayedExecutionRequest);
                }
            }
            if (due != null) {
                foreach (DelayedExecutionRequest request in due) {
                    m_delayedExecutionsRequests.Remove(request);
                    request.Action();
                }
            }
            if (!m_isAuthority) {
                return;
            }
            if (m_subsystemNetwork?.IsNetworked == true) {
                UpdateServerRate();
                return;
            }
            if (IsAllPlayerLivingSleeping()) {
                if (SettingsManager.UseAPISleepTimeAcceleration) {
                    if (m_gameTimeFactorSleep != null) {
                        m_gameTimeFactor = m_gameTimeFactorSleep.Value;
                    }
                }
                else {
                    FixedTimeStep = DefaultFixedTimeStep;
                    m_subsystemUpdate.UpdatesPerFrame = DefaultFixedUpdateStep;
                }
            }
            else {
                FixedTimeStep = null;
                m_subsystemUpdate.UpdatesPerFrame = 1;
                if (m_gameTimeFactorSleep != null) {
                    m_gameTimeFactor = BasicGameTimeFactor;
                }
            }
            bool flag = true;
            foreach (ComponentPlayer componentPlayer2 in m_subsystemPlayers.ComponentPlayers) {
                if (!componentPlayer2.ComponentGui.IsGameMenuDialogVisible()) {
                    flag = false;
                    break;
                }
            }
            if (flag) {
                GameTimeFactor = GameMenuDialogTimeFactor;
            }
            else if (GameTimeFactor == GameMenuDialogTimeFactor) {
                GameTimeFactor = BasicGameTimeFactor;
            }
        }

        private void UpdateServerRate() {
            int players = 0;
            int sleeping = 0;
            int dead = 0;
            bool allMenusOpen = true;
            foreach (ComponentPlayer player in m_subsystemPlayers.ComponentPlayers) {
                NetworkClient owner = player.PlayerData?.Owner;
                if (owner?.State == ServerJoinState.Leaving) {
                    continue;
                }
                players++;
                // Pending joins prevent fast-forward until their characters are fully initialized.
                if (owner != null && owner.State != ServerJoinState.Playing) {
                    continue;
                }
                if (owner == null && !player.ComponentGui.IsGameMenuDialogVisible()) {
                    allMenusOpen = false;
                }
                if (player.ComponentHealth.Health == 0f) {
                    dead++;
                }
                else if (player.ComponentSleep.SleepFactor == 1f) {
                    sleeping++;
                }
            }
            if (m_subsystemNetwork.Session is ServerSession server) {
                players += CountClientsWithoutBody(server.Clients, m_hasBody ??= HasBody);
            }
            bool hasRemoteClients = m_subsystemNetwork.HasRemoteClients;
            DecideMode(players, sleeping, dead, allMenusOpen, hasRemoteClients, out bool fastForward, out bool pause);
            FixedTimeStep = fastForward ? FastForwardTimeStep : null;
            m_subsystemUpdate.UpdatesPerFrame = fastForward
                ? GetHostFastForwardUpdatesPerFrame(HostFrameDuration, GameTimeFactor, hasRemoteClients)
                : 1;
            if (pause) {
                GameTimeFactor = 0f;
            }
            else if (GameTimeFactor == 0f) {
                GameTimeFactor = BasicGameTimeFactor;
            }
        }

        public void QueueGameTimeDelayedExecution(double gameTime, Action action) {
            m_delayedExecutionsRequests.Add(new DelayedExecutionRequest { GameTime = gameTime, Action = action });
        }

        public bool PeriodicGameTimeEvent(double period, double offset) {
            double num = GameTime - offset;
            double num2 = Math.Floor(num / period) * period;
            if (num >= num2) {
                return num - GameTimeDelta < num2;
            }
            return false;
        }

        public override void Load(ValuesDictionary valuesDictionary) {
            Initialize(
                Project.FindSubsystem<SubsystemPlayers>(true),
                Project.FindSubsystem<SubsystemUpdate>(true),
                Project.FindSubsystem<SubsystemGameInfo>(true),
                NetworkManager.Role != NetworkRole.Client
            );
            m_subsystemNetwork = Project.FindSubsystem<SubsystemNetwork>();
        }

        internal void Initialize(SubsystemPlayers players, SubsystemUpdate update, SubsystemGameInfo gameInfo, bool isAuthority) {
            m_subsystemPlayers = players;
            m_subsystemUpdate = update;
            m_subsystemGameInfo = gameInfo;
            m_isAuthority = isAuthority;
        }
    }
}
