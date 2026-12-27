using System.Globalization;
using Engine;
using Engine.Input;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game {
    public class PlayerData : IDisposable {
        public enum SpawnMode {
            InitialIntro = 0,
            InitialNoIntro = 1,
            Respawn = 2
        }

        public static string fName = "PlayerData";

        public Project m_project;

        public SubsystemTerrain m_subsystemTerrain;

        public SubsystemGameInfo m_subsystemGameInfo;

        public SubsystemSky m_subsystemSky;

        public GameWidget m_gameWidget;

        public StateMachine m_stateMachine = new();

        public PlayerClass m_playerClass;

        public string m_name;

        public SpawnMode m_spawnMode;

        private SpawnTextKind m_spawnTextKind;

        private bool m_hasNetworkSpawnState;

        private bool m_respawnRequested;

        private bool m_clientDeathDisplayed;

        private double m_clientDeathTime;

        public double? m_playerDeathTime;

        public double m_terrainWaitStartTime;
        public double TerrainMaxWaitTime { get; set; } = 15;

        public SpawnDialog m_spawnDialog;

        public float m_progress;

        public Guid PlayerGuid;

        public PlayerReports Reports { get; private set; } = new();

        internal static float LevelAfterDeath(float level, GameMode mode) {
            float loss = mode switch {
                GameMode.Survival => 0.25f,
                GameMode.Challenging => 1f / 3f,
                GameMode.Cruel => 0.5f,
                _ => 0f
            };
            return loss == 0f ? level : MathUtils.Max(MathF.Floor(level - MathUtils.Max(level * loss, 1f)), 1f);
        }

        internal bool IsReplicated;

        private bool m_searchFromIntroSpot;

        private DeathRule m_deathRuleAtEntry;

        private bool m_seenSpawnMode;

        private byte m_lastSpawnMode;

        private byte m_lastSpawnReason;

        private Vector3 m_remoteTerrainCenter;

        private bool m_clientRespawnRequested;

        public bool SpawnedWithIntro { get; private set; }

        public Vector3 SpawnSearchStart { get; private set; }

        private bool IsRemoteOnServer => !IsReplicated && !IsLocal;

        public int PlayerIndex { get; set; }

        public bool IsLocal { get; set; } = true;

        public NetworkClient Owner { get; set; }

        public bool HasOwner => Owner != null;

        internal IRemotePlayerController RemoteController { get; set; }

        public bool HasNetworkSpawnState => m_hasNetworkSpawnState;

        public PlayerSpawnState NetworkSpawnState { get; private set; }

        public Action RespawnRequestSink { get; set; }

        public SubsystemGameWidgets SubsystemGameWidgets { get; set; }

        public SubsystemPlayers SubsystemPlayers { get; set; }

        public ComponentPlayer ComponentPlayer { get; set; }

        public Entity LastDeadPlayer { get; set; }

        public GameWidget GameWidget {
            get {
                if (!IsLocal) {
                    return null;
                }
                if (m_gameWidget == null) {
                    foreach (GameWidget gameWidget in SubsystemGameWidgets.GameWidgets) {
                        if (gameWidget.PlayerData == this) {
                            m_gameWidget = gameWidget;
                            break;
                        }
                    }
                    if (m_gameWidget == null) {
                        throw new InvalidOperationException(LanguageControl.Get(fName, 11));
                    }
                }
                return m_gameWidget;
            }
        }

        public Vector3 SpawnPosition { get; set; }

        public double FirstSpawnTime { get; set; }

        public double LastSpawnTime { get; set; }

        public int SpawnsCount { get; set; }

        public string Name {
            get => m_name;
            set {
                if (value != m_name) {
                    m_name = value;
                    IsDefaultName = false;
                }
            }
        }

        public bool IsDefaultName { get; set; }

        public PlayerClass PlayerClass {
            get => m_playerClass;
            set {
                if (SubsystemPlayers.PlayersData.Contains(this)) {
                    throw new InvalidOperationException(LanguageControl.Get(fName, 1));
                }
                m_playerClass = value;
            }
        }

        public float Level { get; set; }
        public bool ReduceLevelUponDeath = true;
        public string CharacterSkinName { get; set; }

        public WidgetInputDevice InputDevice { get; set; }

        public bool IsReadyForPlaying {
            get {
                if (IsReplicated) {
                    return HasNetworkSpawnState && NetworkSpawnState.Mode != 0 && ComponentPlayer != null;
                }
                if (m_stateMachine.CurrentState != "Playing") {
                    return m_stateMachine.CurrentState == "PlayerDead";
                }
                return true;
            }
        }

        public double m_initialSpawnWaitTime = 0;
        public double m_respawnWaitTime = 2.0;

        public bool IsTimeReadyToSpawn {
            get {
                if (m_spawnMode == SpawnMode.Respawn) {
                    return Time.FrameStartTime - m_terrainWaitStartTime > m_respawnWaitTime;
                }
                return Time.FrameStartTime - m_terrainWaitStartTime > m_initialSpawnWaitTime;
            }
        }

        public PlayerData() { }

        public PlayerData(Project project) : this(project, true) { }

        public PlayerData(Project project, bool isLocal) {
            IsLocal = isLocal;
            m_project = project;
            SubsystemPlayers = project.FindSubsystem<SubsystemPlayers>(true);
            SubsystemGameWidgets = project.FindSubsystem<SubsystemGameWidgets>(true);
            m_subsystemTerrain = project.FindSubsystem<SubsystemTerrain>(true);
            m_subsystemGameInfo = project.FindSubsystem<SubsystemGameInfo>(true);
            m_subsystemSky = project.FindSubsystem<SubsystemSky>(true);
            m_playerClass = PlayerClass.Male;
            Level = 1f;
            FirstSpawnTime = -1.0;
            LastSpawnTime = -1.0;
            RandomizeCharacterSkin();
            ResetName();
            InputDevice = WidgetInputDevice.None;
            if (isLocal && NetworkManager.Session == null && !NetworkManager.Reconnects.IsActive) {
                List<WidgetInputDevice> devices = [WidgetInputDevice.Keyboard | WidgetInputDevice.Mouse];
                for (int i = 0; i < 4; i++) {
                    if (GamePad.IsConnected(i)) {
                        devices.Add((WidgetInputDevice)((int)WidgetInputDevice.GamePad1 << i));
                    }
                }
                InputDevice = devices.FirstOrDefault(d => SubsystemPlayers.LocalPlayersData.All(pd => (pd.InputDevice & d) == 0));
            }
            m_stateMachine.AddState(
                "FirstUpdate",
                null,
                delegate {
                    if (ComponentPlayer != null) {
                        ReportSpawning(SpawnTextKind.Spawning);
                        m_stateMachine.TransitionTo("WaitForTerrain");
                    }
                    else {
                        m_stateMachine.TransitionTo("PrepareSpawn");
                    }
                    ModsManager.HookAction(
                        "PlayerDataFirstUpdate",
                        loader => {
                            loader.PlayerDataFirstUpdate(this);
                            return false;
                        }
                    );
                },
                null
            );
            m_stateMachine.AddState(
                "PrepareSpawn",
                delegate {
                    m_searchFromIntroSpot = false;
                    if (SpawnPosition == Vector3.Zero) {
                        if (SubsystemPlayers.GlobalSpawnPosition == Vector3.Zero) {
                            PlayerData playerData = SubsystemPlayers.PlayersData.FirstOrDefault(pd => pd.SpawnPosition != Vector3.Zero);
                            if (playerData != null) {
                                if (playerData.ComponentPlayer != null) {
                                    SpawnPosition = playerData.ComponentPlayer.ComponentBody.Position;
                                    m_spawnMode = SpawnMode.InitialNoIntro;
                                }
                                else {
                                    SpawnPosition = playerData.SpawnPosition;
                                    m_spawnMode = SpawnMode.InitialNoIntro;
                                }
                            }
                            else {
                                SpawnPosition = m_subsystemTerrain.TerrainContentsGenerator.FindCoarseSpawnPosition();
                                m_spawnMode = SpawnMode.InitialIntro;
                            }
                            SubsystemPlayers.GlobalSpawnPosition = SpawnPosition;
                        }
                        else {
                            SpawnPosition = SubsystemPlayers.GlobalSpawnPosition;
                            m_spawnMode = SpawnMode.InitialNoIntro;
                            m_searchFromIntroSpot = IsRemoteOnServer;
                        }
                    }
                    else {
                        m_spawnMode = SpawnMode.Respawn;
                    }
                    ReportSpawning(m_spawnMode == SpawnMode.Respawn ? SpawnTextKind.Respawning : SpawnTextKind.Spawning);
                    if (IsRemoteOnServer) {
                        RemoteController?.SetTerrainCenter(SpawnPosition);
                    }
                    else {
                        m_subsystemTerrain.TerrainUpdater.SetUpdateLocation(PlayerIndex, SpawnPosition.XZ, 0f, 64f);
                    }
                    m_terrainWaitStartTime = Time.FrameStartTime;
                },
                delegate {
                    if (Time.PeriodicEvent(0.1, 0.0)) {
                        float updateProgress2 = IsRemoteOnServer
                            ? GetRemoteTerrainProgress(SpawnPosition, false)
                            : m_subsystemTerrain.TerrainUpdater.GetUpdateProgress(PlayerIndex, 0f, 64f);
                        ReportSpawnProgress(0.5f * updateProgress2);
                        if (!(updateProgress2 < 1f)
                            || !(Time.FrameStartTime - m_terrainWaitStartTime < TerrainMaxWaitTime)) {
                            SpawnSearchStart = FindSpawnSearchStart(SpawnPosition);
                            switch (m_spawnMode) {
                                case SpawnMode.InitialIntro: SpawnPosition = FindIntroSpawnPosition(SpawnSearchStart.XZ); break;
                                case SpawnMode.InitialNoIntro: SpawnPosition = FindNoIntroSpawnPosition(SpawnSearchStart, false); break;
                                case SpawnMode.Respawn: SpawnPosition = FindNoIntroSpawnPosition(SpawnSearchStart, true); break;
                                default: throw new InvalidOperationException(LanguageControl.Get(fName, 5));
                            }
                            m_stateMachine.TransitionTo("WaitForTerrain");
                        }
                    }
                },
                null
            );
            m_stateMachine.AddState(
                "WaitForTerrain",
                delegate {
                    m_terrainWaitStartTime = Time.FrameStartTime;
                    Vector3 center = ComponentPlayer?.ComponentBody.Position ?? SpawnPosition;
                    if (IsRemoteOnServer) {
                        m_remoteTerrainCenter = center;
                        RemoteController?.SetTerrainCenter(center);
                    }
                    else {
                        m_subsystemTerrain.TerrainUpdater.SetUpdateLocation(PlayerIndex, center.XZ, MathUtils.Min(m_subsystemSky.VisibilityRange, 64f), 0f);
                    }
                },
                delegate {
                    if (Time.PeriodicEvent(0.1, 0.0)) {
                        float updateProgress = IsRemoteOnServer
                            ? GetRemoteTerrainProgress(m_remoteTerrainCenter, true)
                            : m_subsystemTerrain.TerrainUpdater.GetUpdateProgress(PlayerIndex, MathUtils.Min(m_subsystemSky.VisibilityRange, 64f), 0f);
                        ReportSpawnProgress(0.5f + 0.5f * updateProgress);
                        double maxWait = IsRemoteOnServer ? 30.0 : TerrainMaxWaitTime;
                        if ((updateProgress >= 1f && (IsRemoteOnServer || IsTimeReadyToSpawn))
                            || Time.FrameStartTime - m_terrainWaitStartTime >= maxWait) {
                            if (ComponentPlayer == null) {
                                try {
                                    SpawnPlayer(SpawnPosition, m_spawnMode);
                                    SubsystemPlayers.PlayerStartedPlaying = true;
                                }
                                catch (Exception ex) when (IsLocal) {
                                    Log.Error("Spawning Player Error!");
                                    Log.Error(ex);
                                    ScreensManager.SwitchScreen(ScreensManager.FindScreen<PlayScreen>("Play"));
                                    ViewGameLogDialog dialog = new();
                                    dialog.SetErrorHead(12, 10);
                                    DialogsManager.ShowDialog(null, dialog);
                                    GameManager.DisposeProject();
                                    return;
                                }
                            }
                            if (m_playerDeathTime.HasValue
                                || ComponentPlayer?.ComponentHealth.Health <= 0f) {
                                m_playerDeathTime = Time.RealTime;
                                m_stateMachine.TransitionTo("PlayerDead");
                            }
                            else {
                                m_stateMachine.TransitionTo("Playing");
                            }
                        }
                    }
                },
                null
            );
            m_stateMachine.AddState(
                "Playing",
                delegate {
                    if (IsRemoteOnServer) {
                        SendSpawnState(new PlayerSpawnState { Mode = 1 });
                    }
                    else {
                        HideSpawnDialog();
                    }
                },
                delegate {
                    if (ComponentPlayer == null) {
                        m_stateMachine.TransitionTo("PrepareSpawn");
                    }
                    else if (m_playerDeathTime.HasValue) {
                        m_stateMachine.TransitionTo("PlayerDead");
                    }
                    else {
                        lock (ComponentPlayer.ComponentHealth) {
                            if (ComponentPlayer.ComponentHealth.Health <= 0f) {
                                m_playerDeathTime = Time.RealTime;
                            }
                        }
                    }
                },
                null
            );
            m_stateMachine.AddState(
                "PlayerDead",
                delegate {
                    WorldSettings settings = m_subsystemGameInfo.WorldSettings;
                    m_deathRuleAtEntry = ChooseDeathRule(settings.GameMode, settings.IsAdventureRespawnAllowed);
                    if (IsRemoteOnServer) {
                        SendSpawnState(new PlayerSpawnState {
                            Mode = 2,
                            DeathKind = (byte)m_deathRuleAtEntry,
                            CauseOfDeath = ComponentPlayer?.ComponentHealth.CauseOfDeath
                        });
                    }
                    else {
                        HideSpawnDialog();
                        NotifyLocalDeath();
                    }
                    if (ReduceLevelUponDeath && m_stateMachine.PreviousState == "Playing") {
                        Level = LevelAfterDeath(Level, settings.GameMode);
                    }
                },
                delegate {
                    if (ComponentPlayer == null) {
                        m_stateMachine.TransitionTo("PrepareSpawn");
                        return;
                    }
                    if (IsRemoteOnServer) {
                        double deathTime = m_playerDeathTime ?? Time.RealTime;
                        if (ShouldAcceptRespawn(m_deathRuleAtEntry, m_respawnRequested, Time.RealTime, deathTime)) {
                            m_project.RemoveEntity(ComponentPlayer.Entity, true);
                        }
                        else if (ShouldRestartAdventure(m_deathRuleAtEntry, m_respawnRequested, Time.RealTime, deathTime)) {
                            NetworkManager.RestartHostedWorld("AdventureRestart");
                        }
                        return;
                    }
                    (bool respawn, bool tapped) = GetRespawnInput(m_playerDeathTime ?? 0);
                    if (tapped) {
                        if (m_subsystemGameInfo.WorldSettings.GameMode == GameMode.Cruel) {
                            DialogsManager.ShowDialog(ComponentPlayer.GuiWidget, new GameMenuDialog(ComponentPlayer));
                        }
                        else if (m_subsystemGameInfo.WorldSettings.GameMode == GameMode.Adventure
                            && !m_subsystemGameInfo.WorldSettings.IsAdventureRespawnAllowed) {
                            if (!NetworkManager.RestartHostedWorld("AdventureRestart")) {
                                ScreensManager.SwitchScreen("GameLoading", GameManager.WorldInfo, "AdventureRestart");
                            }
                        }
                        else {
                            respawn = true;
                        }
                    }
                    if (respawn) {
                        if (NetworkManager.Server != null) {
                            m_project.RemoveEntity(ComponentPlayer.Entity, true);
                        }
                        else {
                            LastDeadPlayer = ComponentPlayer.Entity;
                            ComponentPlayer = null;
                        }
                    }
                },
                null
            );
            m_stateMachine.TransitionTo("FirstUpdate");
        }

        private void NotifyLocalDeath() {
            ModsManager.HookAction(
                "OnPlayerDead",
                modLoader => {
                    modLoader.OnPlayerDead(this);
                    return false;
                }
            );
        }

        private (bool Respawn, bool Tapped) GetRespawnInput(double deathTime) {
            bool respawn = false;
            bool disableTap = false;
            ModsManager.HookAction(
                "UpdateDeathCameraWidget",
                loader => {
                    loader.UpdateDeathCameraWidget(this, ref disableTap, ref respawn);
                    return false;
                }
            );
            bool tapped = !disableTap && Time.RealTime - deathTime > 1.5
                && !DialogsManager.HasDialogs(ComponentPlayer.GuiWidget)
                && ComponentPlayer.GameWidget.Input.Any;
            return (respawn, tapped);
        }

        public virtual void Dispose() {
            HideSpawnDialog();
        }

        public virtual void RandomizeCharacterSkin() {
            CharacterSkinsManager.UpdateCharacterSkinsList();
            if (CharacterSkinsManager.UseEmptySkinAsDefault) {
                CharacterSkinName = "$Empty";
                return;
            }
            Random random = new();
            string[] array = CharacterSkinsManager.CharacterSkinsNames
                .Where(n => CharacterSkinsManager.IsBuiltIn(n) && CharacterSkinsManager.GetPlayerClass(n) == m_playerClass)
                .ToArray();
            string[] second = SubsystemPlayers.PlayersData.Select(pd => pd.CharacterSkinName).ToArray();
            string[] array2 = array.Except(second).ToArray();
            CharacterSkinName = array2.Length != 0 ? array2[random.Int(0, array2.Length - 1)] : array[random.Int(0, array.Length - 1)];
        }

        public virtual void ResetName() {
            m_name = CharacterSkinsManager.GetDisplayName(CharacterSkinName);
            IsDefaultName = true;
        }

        public static bool VerifyName(string name) {
            if (name == null || name.Length > 14 || name.Length < 2) {
                return false;
            }
            foreach (char c in name) {
                if (!char.IsLetterOrDigit(c) && c != ' ') {
                    return false;
                }
            }
            if (name[0] == ' ' || name[name.Length - 1] == ' ') {
                return false;
            }
            return true;
        }

        internal static DeathRule ChooseDeathRule(GameMode mode, bool adventureRespawnAllowed) {
            return mode switch {
                GameMode.Cruel => DeathRule.Cruel,
                GameMode.Adventure when !adventureRespawnAllowed => DeathRule.NoRespawnAdventure,
                _ => DeathRule.Respawn
            };
        }

        internal static string DeathMessageText(DeathRule rule, string cause, GameMode mode) {
            string detail = string.Format(LanguageControl.Get(fName, 13), string.IsNullOrEmpty(cause) ? LanguageControl.Get(fName, 12) : cause);
            return rule switch {
                DeathRule.Cruel => string.Format(LanguageControl.Get(fName, 7), detail, LanguageControl.Get("GameMode", mode.ToString())),
                DeathRule.NoRespawnAdventure => string.Format(LanguageControl.Get(fName, 8), detail),
                _ => string.Format(LanguageControl.Get(fName, 9), detail)
            };
        }

        internal static string SpawnLargeText(SpawnTextKind kind, string name, float level) =>
            string.Format(LanguageControl.Get(fName, kind == SpawnTextKind.Respawning ? 2 : 4), name, level);

        internal static string SpawnSmallText(SpawnTextKind kind) =>
            kind == SpawnTextKind.Respawning ? LanguageControl.Get(fName, 3) : null;

        internal static bool ShouldAcceptRespawn(DeathRule rule, bool requested, double now, double deathTime) {
            return rule == DeathRule.Respawn && requested && now - deathTime > 1.5;
        }

        internal static bool ShouldRestartAdventure(DeathRule rule, bool requested, double now, double deathTime) {
            return rule == DeathRule.NoRespawnAdventure && requested && now - deathTime > 1.5;
        }

        internal static bool FollowsSpawnStates(bool authority, bool local, bool hasState) {
            return !authority && local && hasState;
        }

        internal static bool IsIntroSpotOnTerrain(Vector3 position, bool allocated) {
            return allocated && position.Y >= 2f;
        }

        private Vector3 FindSpawnSearchStart(Vector3 desired) {
            if (m_searchFromIntroSpot) {
                Vector3 vector = FindIntroSpawnPosition(desired.XZ);
                if (IsIntroSpotOnTerrain(vector, m_subsystemTerrain.Terrain.GetChunkAtCell(Terrain.ToCell(vector.X), Terrain.ToCell(vector.Z)) != null)) {
                    return vector;
                }
            }
            return desired;
        }

        private void ReportSpawning(SpawnTextKind kind) {
            if (IsRemoteOnServer) {
                m_progress = 0f;
                m_spawnTextKind = kind;
                SendSpawnState(new PlayerSpawnState {
                    Mode = 0,
                    Reason = (byte)kind,
                    Health = 0f
                });
            }
            else {
                UpdateSpawnDialog(SpawnLargeText(kind, Name, MathF.Floor(Level)), SpawnSmallText(kind), 0f, resetProgress: true);
            }
        }

        private void ReportSpawnProgress(float progress) {
            if (!IsRemoteOnServer) {
                UpdateSpawnDialog(null, null, progress, resetProgress: false);
                return;
            }
            m_progress = MathUtils.Max(progress, m_progress);
            SendSpawnState(new PlayerSpawnState {
                Mode = 0,
                Reason = (byte)m_spawnTextKind,
                Health = m_progress
            });
        }

        private void SendSpawnState(PlayerSpawnState state) {
            if (RemoteController != null) {
                state.RespawnTicks = Math.Max(1, (int)MathF.Floor(Level));
                RemoteController.SendSpawnState(state);
            }
        }

        private float GetRemoteTerrainProgress(Vector3 position, bool detailed) {
            float num = RemoteController?.GetTerrainProgress(position, detailed) ?? 1f;
            if (float.IsNaN(num)) {
                num = 0f;
            }
            return MathUtils.Saturate(num);
        }

        public virtual void Update() {
            if (!IsReplicated) {
                if (IsRemoteOnServer) {
                    m_respawnRequested = RemoteController?.TakeRespawnRequest() ?? false;
                }
                m_stateMachine.Update();
            }
            else if (FollowsSpawnStates(!IsReplicated, IsLocal, HasNetworkSpawnState)) {
                UpdateClientSpawnState();
            }
        }

        internal void ApplyNetworkSpawnState(PlayerSpawnState state) {
            if (!IsReplicated) {
                throw new InvalidOperationException("Spawn states are applied only on a client.");
            }
            state.Health = (float.IsNaN(state.Health) ? 0f : MathUtils.Saturate(state.Health));
            state.RespawnTicks = Math.Max(state.RespawnTicks, 1);
            NetworkSpawnState = state;
            m_hasNetworkSpawnState = true;
        }

        private void UpdateClientSpawnState() {
            PlayerSpawnState state = NetworkSpawnState;
            bool changed = !m_seenSpawnMode || m_lastSpawnMode != state.Mode;
            if (state.Mode == 0) {
                if (changed || m_lastSpawnReason != state.Reason) {
                    HideSpawnDialog();
                    m_spawnTextKind = (SpawnTextKind)state.Reason;
                    UpdateSpawnDialog(
                        SpawnLargeText(m_spawnTextKind, Name, state.RespawnTicks),
                        SpawnSmallText(m_spawnTextKind),
                        state.Health,
                        true
                    );
                }
                else {
                    UpdateSpawnDialog(null, null, state.Health, false);
                }
            }
            else if (changed) {
                HideSpawnDialog();
                if (state.Mode == 2) {
                    m_clientDeathTime = Time.RealTime;
                    m_clientDeathDisplayed = false;
                    m_clientRespawnRequested = false;
                }
            }
            m_seenSpawnMode = true;
            m_lastSpawnMode = state.Mode;
            m_lastSpawnReason = state.Reason;
            if (state.Mode != 2 || ComponentPlayer == null) {
                return;
            }
            if (!m_clientDeathDisplayed) {
                m_clientDeathDisplayed = true;
                ComponentPlayer.ComponentHealth.CauseOfDeath = state.CauseOfDeath;
                NotifyLocalDeath();
            }
            else {
                (bool respawn, bool tapped) = GetRespawnInput(m_clientDeathTime);
                if (!tapped && (!respawn || Time.RealTime - m_clientDeathTime <= 1.5)) {
                    return;
                }
                DeathRule rule = (DeathRule)state.DeathKind;
                if (rule != DeathRule.Respawn && rule != DeathRule.NoRespawnAdventure) {
                    DialogsManager.ShowDialog(ComponentPlayer.GuiWidget, new GameMenuDialog(ComponentPlayer));
                }
                else if (!m_clientRespawnRequested) {
                    m_clientRespawnRequested = true;
                    RespawnRequestSink?.Invoke();
                }
            }
        }

        public virtual void Load(ValuesDictionary valuesDictionary) {
            SpawnPosition = valuesDictionary.GetValue("SpawnPosition", Vector3.Zero);
            FirstSpawnTime = valuesDictionary.GetValue("FirstSpawnTime", 0.0);
            LastSpawnTime = valuesDictionary.GetValue("LastSpawnTime", 0.0);
            SpawnsCount = valuesDictionary.GetValue("SpawnsCount", 0);
            Name = valuesDictionary.GetValue("Name", "Walter");
            PlayerClass = valuesDictionary.GetValue("PlayerClass", PlayerClass.Male);
            Reports = PlayerReports.ReadFrom(valuesDictionary);
            Level = valuesDictionary.GetValue("Level", 1f);
            CharacterSkinName = valuesDictionary.GetValue("CharacterSkinName", CharacterSkinsManager.CharacterSkinsNames[0]);
            InputDevice = valuesDictionary.GetValue("InputDevice", InputDevice);
        }

        public virtual void Save(ValuesDictionary valuesDictionary) {
            valuesDictionary.SetValue("SpawnPosition", SpawnPosition);
            valuesDictionary.SetValue("FirstSpawnTime", FirstSpawnTime);
            valuesDictionary.SetValue("LastSpawnTime", LastSpawnTime);
            valuesDictionary.SetValue("SpawnsCount", SpawnsCount);
            valuesDictionary.SetValue("Name", Name);
            valuesDictionary.SetValue("PlayerClass", PlayerClass);
            valuesDictionary.SetValue("Level", Level);
            if (Reports.Count > 0) {
                valuesDictionary.SetValue("Reports", Reports.Write());
            }
            valuesDictionary.SetValue("CharacterSkinName", CharacterSkinName);
            valuesDictionary.SetValue("InputDevice", InputDevice);
        }

        public virtual void OnEntityAdded(Entity entity) {
            ComponentPlayer componentPlayer = entity.FindComponent<ComponentPlayer>();
            if (componentPlayer != null
                && componentPlayer.PlayerData == this) {
                //多维世界mod会提前为PlayerData.ComponentPlayer赋值，原版行为会在SubsystemPlayers.OnEntityAdded再次赋值
                //为阻止再次赋值时引发异常所以加了条ComponentPlayer != componentPlayer判断
                if (ComponentPlayer != null && ComponentPlayer != componentPlayer) {
                    throw new InvalidOperationException(string.Format(LanguageControl.Get(fName, 10), PlayerIndex));
                }
                ComponentPlayer = componentPlayer;
                if (IsLocal) {
                    GameWidget.ActiveCamera = GameWidget.FindCamera<FppCamera>();
                    GameWidget.Target = componentPlayer;
                }
                if (FirstSpawnTime < 0.0) {
                    FirstSpawnTime = m_subsystemGameInfo.TotalElapsedGameTime;
                }
                if (IsReplicated) {
                    LastSpawnTime = m_subsystemGameInfo.TotalElapsedGameTime;
                }
                RemoteController?.OnEntityAdded(componentPlayer);
            }
        }

        public virtual void OnEntityRemoved(Entity entity) {
            if (ComponentPlayer != null && entity == ComponentPlayer.Entity) {
                ComponentPlayer = null;
                m_playerDeathTime = null;
                SpawnedWithIntro = false;
            }
        }

        public virtual Vector3 FindIntroSpawnPosition(Vector2 desiredSpawnPosition) {
            Vector2 vector = Vector2.Zero;
            float num = float.MinValue;
            for (int i = -30; i <= 30; i += 2) {
                for (int j = -30; j <= 30; j += 2) {
                    int num2 = Terrain.ToCell(desiredSpawnPosition.X) + i;
                    int num3 = Terrain.ToCell(desiredSpawnPosition.Y) + j;
                    float num4 = ScoreIntroSpawnPosition(desiredSpawnPosition, num2, num3);
                    if (num4 > num) {
                        num = num4;
                        vector = new Vector2(num2, num3);
                    }
                }
            }
            float num5 = m_subsystemTerrain.Terrain.CalculateTopmostCellHeight(Terrain.ToCell(vector.X), Terrain.ToCell(vector.Y)) + 1;
            return new Vector3(vector.X + 0.5f, num5 + 0.01f, vector.Y + 0.5f);
        }

        public virtual Vector3 FindNoIntroSpawnPosition(Vector3 desiredSpawnPosition, bool respawn) {
            Vector3 vector = Vector3.Zero;
            float num = float.MinValue;
            for (int i = -8; i <= 8; i++) {
                for (int j = -8; j <= 8; j++) {
                    for (int k = -8; k <= 8; k++) {
                        int num2 = Terrain.ToCell(desiredSpawnPosition.X) + i;
                        int num3 = Terrain.ToCell(desiredSpawnPosition.Y) + j;
                        int num4 = Terrain.ToCell(desiredSpawnPosition.Z) + k;
                        float num5 = ScoreNoIntroSpawnPosition(desiredSpawnPosition, num2, num3, num4);
                        if (num5 > num) {
                            num = num5;
                            vector = new Vector3(num2, num3, num4);
                        }
                    }
                }
            }
            return new Vector3(vector.X + 0.5f, vector.Y + 0.01f, vector.Z + 0.5f);
        }

        public virtual float ScoreIntroSpawnPosition(Vector2 desiredSpawnPosition, int x, int z) {
            float num = -0.01f * Vector2.Distance(new Vector2(x, z), desiredSpawnPosition);
            int num2 = m_subsystemTerrain.Terrain.CalculateTopmostCellHeight(x, z);
            if (num2 < 64
                || num2 > 85) {
                num -= 5f;
            }
            if (m_subsystemTerrain.Terrain.GetSeasonalTemperature(x, z) < 8) {
                num -= 5f;
            }
            int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, num2, z);
            Block ground = BlocksManager.Blocks[Terrain.ExtractContents(cellValue)];
            if (ground.IsTransparent_(cellValue)) {
                num -= 5f;
            }
            if (ground is FluidBlock) {
                num -= 5f;
            }
            for (int i = x - 1; i <= x + 1; i++) {
                for (int j = z - 1; j <= z + 1; j++) {
                    if (m_subsystemTerrain.Terrain.GetCellContents(i, num2 + 2, j) != 0) {
                        num -= 1f;
                    }
                }
            }
            Vector2 vector = ComponentIntro.FindOceanDirection(m_subsystemTerrain.TerrainContentsGenerator, new Vector2(x, z));
            Vector3 vector2 = new(x, num2 + 1.5f, z);
            for (int k = -1; k <= 1; k++) {
                Vector3 end = vector2 + new Vector3(30f * vector.X, 5f * k, 30f * vector.Y);
                TerrainRaycastResult? terrainRaycastResult = m_subsystemTerrain.Raycast(
                    vector2,
                    end,
                    false,
                    true,
                    (value, _) => Terrain.ExtractContents(value) != 0
                );
                if (terrainRaycastResult.HasValue) {
                    CellFace cellFace = terrainRaycastResult.Value.CellFace;
                    int cellContents2 = m_subsystemTerrain.Terrain.GetCellContents(cellFace.X, cellFace.Y, cellFace.Z);
                    if (cellContents2 != 18
                        && cellContents2 != 0) {
                        num -= 2f;
                    }
                }
            }
            return num;
        }

        public virtual float ScoreNoIntroSpawnPosition(Vector3 desiredSpawnPosition, int x, int y, int z) {
            float num = -0.01f * Vector3.Distance(new Vector3(x, y, z), desiredSpawnPosition);
            if (y < 1
                || y >= 255) {
                num -= 100f;
            }
            int objvalue = m_subsystemTerrain.Terrain.GetCellValue(x, y - 1, z);
            int blockvalue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
            int block2value = m_subsystemTerrain.Terrain.GetCellValue(x, y + 1, z);
            Block obj = BlocksManager.Blocks[Terrain.ExtractContents(objvalue)];
            Block block = BlocksManager.Blocks[Terrain.ExtractContents(blockvalue)];
            Block block2 = BlocksManager.Blocks[Terrain.ExtractContents(block2value)];
            if (obj.IsTransparent_(objvalue)) {
                num -= 10f;
            }
            if (!obj.IsCollidable_(objvalue)) {
                num -= 10f;
            }
            if (block.IsCollidable_(blockvalue)) {
                num -= 10f;
            }
            if (block2.IsCollidable_(block2value)) {
                num -= 10f;
            }
            if (block is FluidBlock || block2 is FluidBlock) {
                num -= 5f;
            }
            foreach (PlayerData playersDatum in SubsystemPlayers.PlayersData) {
                if (playersDatum != this
                    && Vector3.DistanceSquared(playersDatum.SpawnPosition, new Vector3(x, y, z)) < MathUtils.Sqr(2)) {
                    num -= 1f;
                }
            }
            return num;
        }

        public virtual bool CheckIsPointInWater(Point3 p) {
            for (int i = p.X - 1; i < p.X + 1; i++) {
                for (int j = p.Z - 1; j < p.Z + 1; j++) {
                    for (int num = p.Y; num > 0; num--) {
                        int cellValue = m_subsystemTerrain.Terrain.GetCellValue(p.X, num, p.Z);
                        Block block = BlocksManager.Blocks[Terrain.ExtractContents(cellValue)];
                        if (block.IsCollidable_(cellValue)) {
                            return false;
                        }
                        if (block is WaterBlock) {
                            break;
                        }
                    }
                }
            }
            return true;
        }

        public virtual void SpawnPlayer(Vector3 position, SpawnMode spawnMode) {
            SpawnedWithIntro = spawnMode == SpawnMode.InitialIntro;
            if (LastDeadPlayer != null) {
                m_project.RemoveEntity(LastDeadPlayer, false);
            }
            m_playerDeathTime = null;
            ComponentMount componentMount = null;
            if (spawnMode != SpawnMode.Respawn
                && CheckIsPointInWater(Terrain.ToCell(position))) {
                Entity entity = DatabaseManager.CreateEntity(m_project, "Boat", true);
                entity.FindComponent<ComponentBody>(true).Position = position;
                entity.FindComponent<ComponentBody>(true).Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathUtils.DegToRad(45f));
                componentMount = entity.FindComponent<ComponentMount>(true);
                m_project.AddEntity(entity);
                position.Y += entity.FindComponent<ComponentBody>(true).BoxSize.Y;
            }
            string value = "";
            string value2 = "";
            string value3 = "";
            string value4 = "";
            int value5 = 0;
            if (spawnMode != SpawnMode.Respawn) {
                GetStartingClothes(PlayerClass, CharacterSkinName, out value, out value2, out value3, out value4);
                value5 = m_subsystemGameInfo.WorldSettings.GameMode <= GameMode.Survival ? 1 : 0;
            }
            ValuesDictionary overrides = new() {
                { "Player", new ValuesDictionary { { "PlayerIndex", PlayerIndex } } },
                { "Intro", new ValuesDictionary { { "PlayIntro", spawnMode == SpawnMode.InitialIntro && IsLocal } } }, {
                    "Clothing",
                    new ValuesDictionary {
                        { "Clothes", new ValuesDictionary { { "Feet", value4 }, { "Legs", value3 }, { "Torso", value2 }, { "Head", value } } }
                    }
                }, {
                    "Inventory",
                    new ValuesDictionary {
                        { "Slots", new ValuesDictionary { { "Slot1", new ValuesDictionary { { "Contents", 162 }, { "Count", value5 } } } } }
                    }
                }
            };
            Vector2 v = ComponentIntro.FindOceanDirection(m_subsystemTerrain.TerrainContentsGenerator, position.XZ);
            string entityTemplateName = GetEntityTemplateName();
            Entity entity2 = DatabaseManager.CreateEntity(m_project, entityTemplateName, overrides, true);
            entity2.FindComponent<ComponentBody>(true).Position = position;
            entity2.FindComponent<ComponentBody>(true).Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Vector2.Angle(v, -Vector2.UnitY));
            m_project.AddEntity(entity2);
            if (componentMount != null) {
                entity2.FindComponent<ComponentRider>(true).StartMounting(componentMount);
            }
            LastSpawnTime = m_subsystemGameInfo.TotalElapsedGameTime;
            ++SpawnsCount;
            ModsManager.HookAction(
                "OnPlayerSpawned",
                modLoader => {
                    modLoader.OnPlayerSpawned(spawnMode, entity2.FindComponent<ComponentPlayer>(), position);
                    return false;
                }
            );
            LastDeadPlayer = null;
        }

        public virtual string GetEntityTemplateName() {
            if (PlayerClass != 0) {
                return "FemalePlayer";
            }
            return "MalePlayer";
        }

        public virtual void UpdateSpawnDialog(string largeMessage, string smallMessage, float progress, bool resetProgress) {
            if (!IsLocal) {
                return;
            }
            if (resetProgress) {
                m_progress = 0f;
            }
            m_progress = MathUtils.Max(progress, m_progress);
            if (m_spawnDialog == null) {
                m_spawnDialog = new SpawnDialog();
                DialogsManager.ShowDialog(GameWidget.GuiWidget, m_spawnDialog);
            }
            m_spawnDialog.TimeOfYear = m_subsystemGameInfo.WorldSettings.TimeOfYear;
            if (largeMessage != null) {
                m_spawnDialog.LargeMessage = largeMessage;
            }
            if (smallMessage != null) {
                m_spawnDialog.SmallMessage = smallMessage;
            }
            m_spawnDialog.Progress = m_progress;
        }

        public virtual void HideSpawnDialog() {
            if (m_spawnDialog != null) {
                DialogsManager.HideDialog(m_spawnDialog);
                m_spawnDialog = null;
            }
        }

        internal static void GetStartingClothes(PlayerClass playerClass, string skinName,
            out string head, out string torso, out string legs, out string feet) {
            string skin = NetworkSkins.Sanitize(playerClass, skinName);
            switch (skin) {
                default:
                    head = MakeClothingValue(32, 0);
                    torso = MakeClothingValue(37, 0) + ";" + MakeClothingValue(1, 9);
                    legs = MakeClothingValue(0, 12);
                    feet = MakeClothingValue(26, 6) + ";" + MakeClothingValue(29, 0);
                    break;
                case "$Male2":
                    head = "";
                    torso = MakeClothingValue(13, 0) + ";" + MakeClothingValue(5, 0);
                    legs = MakeClothingValue(25, 8);
                    feet = MakeClothingValue(26, 6) + ";" + MakeClothingValue(29, 0);
                    break;
                case "$Male3":
                    head = MakeClothingValue(32, 0);
                    torso = MakeClothingValue(37, 5);
                    legs = MakeClothingValue(0, 15);
                    feet = MakeClothingValue(26, 6) + ";" + MakeClothingValue(8, 0);
                    break;
                case "$Male4":
                    head = MakeClothingValue(31, 0);
                    torso = MakeClothingValue(15, 14);
                    legs = MakeClothingValue(0, 0);
                    feet = MakeClothingValue(26, 6) + ";" + MakeClothingValue(8, 0);
                    break;
                case "$Male5":
                    head = "";
                    torso = MakeClothingValue(14, 0);
                    legs = MakeClothingValue(12, 0);
                    feet = MakeClothingValue(26, 15) + ";" + MakeClothingValue(29, 0);
                    break;
                case "$Male6":
                    head = MakeClothingValue(30, 12);
                    torso = MakeClothingValue(13, 8);
                    legs = MakeClothingValue(0, 15);
                    feet = MakeClothingValue(8, 0);
                    break;
                case "$Male7":
                    head = "";
                    torso = MakeClothingValue(13, 7);
                    legs = MakeClothingValue(16, 11);
                    feet = MakeClothingValue(27, 0);
                    break;
                case "$Male8":
                    head = MakeClothingValue(11, 0);
                    torso = MakeClothingValue(37, 0) + ";" + MakeClothingValue(5, 0);
                    legs = MakeClothingValue(25, 8);
                    feet = MakeClothingValue(26, 6) + ";" + MakeClothingValue(29, 0);
                    break;
                case "$Male9":
                    head = "";
                    torso = MakeClothingValue(13, 0) + ";" + MakeClothingValue(5, 0);
                    legs = MakeClothingValue(16, 11);
                    feet = MakeClothingValue(26, 6) + ";" + MakeClothingValue(8, 0);
                    break;
                case "$Male10":
                    head = MakeClothingValue(32, 3);
                    torso = MakeClothingValue(24, 6);
                    legs = MakeClothingValue(0, 15);
                    feet = MakeClothingValue(27, 0);
                    break;
                case "$Male11":
                    head = MakeClothingValue(31, 0);
                    torso = MakeClothingValue(14, 0);
                    legs = MakeClothingValue(12, 0);
                    feet = MakeClothingValue(26, 6) + ";" + MakeClothingValue(8, 0);
                    break;
                case "$Male12":
                    head = "";
                    torso = MakeClothingValue(37, 4);
                    legs = MakeClothingValue(0, 12);
                    feet = MakeClothingValue(26, 15) + ";" + MakeClothingValue(29, 0);
                    break;
                case "$Female1":
                    head = MakeClothingValue(30, 12);
                    torso = MakeClothingValue(37, 3) + ";" + MakeClothingValue(1, 3);
                    legs = MakeClothingValue(0, 12);
                    feet = MakeClothingValue(26, 6) + ";" + MakeClothingValue(29, 0);
                    break;
                case "$Female2":
                    head = "";
                    torso = MakeClothingValue(37, 2);
                    legs = MakeClothingValue(16, 14);
                    feet = MakeClothingValue(26, 6) + ";" + MakeClothingValue(27, 0);
                    break;
                case "$Female3":
                    head = MakeClothingValue(31, 0);
                    torso = MakeClothingValue(13, 7) + ";" + MakeClothingValue(5, 0);
                    legs = MakeClothingValue(17, 15);
                    feet = MakeClothingValue(29, 0);
                    break;
                case "$Female4":
                    head = MakeClothingValue(30, 7);
                    torso = MakeClothingValue(14, 6);
                    legs = MakeClothingValue(25, 7);
                    feet = MakeClothingValue(26, 6) + ";" + MakeClothingValue(8, 0);
                    break;
                case "$Female5":
                    head = MakeClothingValue(31, 0);
                    torso = MakeClothingValue(14, 3) + ";" + MakeClothingValue(5, 0);
                    legs = MakeClothingValue(16, 11);
                    feet = MakeClothingValue(26, 6) + ";" + MakeClothingValue(8, 0);
                    break;
                case "$Female6":
                    head = "";
                    torso = MakeClothingValue(13, 14);
                    legs = MakeClothingValue(0, 12);
                    feet = MakeClothingValue(29, 0);
                    break;
                case "$Female7":
                    head = MakeClothingValue(30, 15);
                    torso = MakeClothingValue(37, 7) + ";" + MakeClothingValue(1, 13);
                    legs = MakeClothingValue(16, 15);
                    feet = MakeClothingValue(26, 6) + ";" + MakeClothingValue(27, 0);
                    break;
                case "$Female8":
                    head = "";
                    torso = MakeClothingValue(15, 4);
                    legs = MakeClothingValue(17, 3);
                    feet = MakeClothingValue(26, 2) + ";" + MakeClothingValue(8, 0);
                    break;
            }
        }

        public static string MakeClothingValue(int index, int color) => Terrain
            .MakeBlockValue(203, 0, ClothingBlock.SetClothingIndex(ClothingBlock.SetClothingColor(0, color), index))
            .ToString(CultureInfo.InvariantCulture);
    }
}
