using System.Diagnostics;
using System.Net;
using System.Runtime.CompilerServices;
using Engine;
using Game;
using GameEntitySystem;

// DOTNET_STARTUP_HOOKS requires an unqualified StartupHook with a parameterless Initialize method.
public static class StartupHook {
    enum Phase { Menu, Loading, AwaitPlayer, AwaitBaseline, AwaitUpdate, Leaving, Finished }

    // These fields are private in the recovered build. Read and inject the same input in both games.
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "m_componentPlayer")]
    static extern ref ComponentPlayer InputOwner(ComponentInput input);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "m_playerInput")]
    static extern ref PlayerInput InputState(ComponentInput input);

    // Feed one short walk between ComponentInput and ComponentPlayer, without moving the OS cursor or sending keystrokes.
    sealed class Walk(ComponentInput input) : IUpdateable {
#if RECOVERY
        public UpdateOrder UpdateOrder => UpdateOrder.Input + 1;
#else
        public float FloatUpdateOrder => (float)UpdateOrder.Input + 0.5f;
#endif
        public int Steps { get; private set; }

        public void Update(float dt) {
            if (Steps >= 40 || Distance(InputOwner(input)) > 0.85f) return;
            InputState(input).Move = m_round % 2 == 0 ? -Vector3.UnitZ : Vector3.UnitZ;
            Steps++;
        }
    }

    static string Config(string name) => Environment.GetEnvironmentVariable($"SC_SMOKE_{name}") ?? throw new InvalidOperationException(name);

    static readonly Stopwatch Clock = Stopwatch.StartNew();
    static readonly string Root = Config("ROOT");
    static readonly int Rounds = int.Parse(Config("ROUNDS"));
    static readonly GameMode Mode = Enum.Parse<GameMode>(Config("MODE"), ignoreCase: true);
    static readonly int Port = int.Parse(Config("PORT"));
    static readonly bool Host = Config("ROLE") == "host";
    static readonly string LocalName = Host ? "Alice" : "Bob";
    static Phase m_phase;
    static double m_started;
    static int m_round = 1;
    static int m_playerIndex = -1;
    static int m_frames;
    static Vector3 m_origin;
    static Point3 m_cell;
    static int m_contents;
    static Walk m_walk;
    static ClientSession m_session;
    static string m_worldsPath;

    public static void Initialize() {
        string directory = Path.Combine(Root, Host ? "host" : "client");
        if (!Path.IsPathFullyQualified(directory)
            || !string.Equals(directory, Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase)
            || !string.Equals(directory, Environment.CurrentDirectory, StringComparison.OrdinalIgnoreCase)
            || !File.Exists(Path.Combine(Root, "isolated.flag"))
            || Directory.Exists("Mods") || Directory.Exists("doc/Worlds") || Directory.Exists("data") || File.Exists("smoke.log")) {
            throw new InvalidOperationException("Expected a new isolated test directory.");
        }
        Storage.DataDirectory = Path.Combine(directory, "data");
#if RECOVERY
        RecoveryStartup.Initialize();
        m_worldsPath = Path.GetFullPath(Storage.GetSystemPath("data:/Worlds"));
#else
        m_worldsPath = Path.GetFullPath(Storage.GetSystemPath(ModsManager.WorldsDirectoryName));
#endif
        if (!m_worldsPath.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) {
            throw new InvalidOperationException("Refusing to use a world directory outside the test run.");
        }
        Window.Frame += Tick;
        Window.UnhandledException += info => Fail(info.Exception);
        Window.Closed += () => LogStep("Window closed");
        LogStep($"Starting {LocalName} using game {typeof(Game.Program).Assembly.GetName().Version}, {Mode}");
    }

    static void LogStep(string message) => File.AppendAllText("smoke.log", $"[{Clock.Elapsed.TotalSeconds:0.00}] #{m_round} {message}\n");

    static void Enter(Phase phase) {
        m_started = Clock.Elapsed.TotalSeconds;
        m_phase = phase;
        m_frames = 0;
        LogStep(phase.ToString());
    }

    // File markers coordinate test assertions only. The game transfers all player and terrain state over its regular UDP transport.
    static string Marker(string name) => Path.Combine(Root, $"{m_round}-{name}");
    static bool Seen(string name) => File.Exists(Marker(name));

    static void Signal(string name, string message = "ok") {
        string path = Marker(name);
        File.WriteAllText(path + ".tmp", message);
        File.Move(path + ".tmp", path);
    }

    static void Fail(Exception error) {
        Window.Frame -= Tick;
        LogStep($"FAIL {m_phase}, screen={ScreensManager.CurrentScreen?.GetType().Name}, session={m_session?.State}. {error}");
        File.WriteAllText(Path.Combine(Root, LocalName + ".failed"), error.Message);
        Environment.ExitCode = 1;
        Window.Close();
    }

    static void Tick() {
        try {
            if (Time.FrameIndex <= 0 || m_phase == Phase.Finished) return;
#if RECOVERY
            SettingsManager.MotdNextUpdateTime = DateTime.Now.AddDays(1);
#else
            SettingsManager.FileAssociationEnabled = false;
            MotdManager.CanDownloadMotd = false;
#endif
            SettingsManager.WordChangesNextUpdateTime = DateTime.UtcNow.AddDays(1);
            if (Time.FrameIndex == 1) {
                Window.Size = new Point2(640, 400);
                SettingsManager.MusicVolume = SettingsManager.SoundsVolume = 0;
                SettingsManager.VisibilityRange = 32;
                SettingsManager.PlayerName = LocalName;
                if (SettingsManager.PlayerGuid == Guid.Empty) throw new Exception("Missing test player GUID.");
            }
            if (File.Exists(Path.Combine(Root, Host ? "Bob.failed" : "Alice.failed"))) throw new Exception("Other game process failed.");
            if (Clock.Elapsed.TotalSeconds - m_started > 60) throw new TimeoutException("No progress for 60 seconds.");
            if (m_phase == Phase.Menu) {
                if (ScreensManager.CurrentScreen is not (MainMenuScreen or JoinGameScreen) || ScreensManager.IsAnimating) return;
                if (ScreensManager.FindScreen<Screen>("JoinGame") == null) throw new Exception("JoinGame not registered.");
                if (!Host && !Seen("hosting")) return;
                if (m_round == 1) {
                    File.WriteAllLines("templates.txt", NetNameTable.EntityTemplates);
                    LogStep($"FemalePlayer={NetNameTable.IndexOf("FemalePlayer")}, MalePlayer={NetNameTable.IndexOf("MalePlayer")}");
                }
                if (Host) {
                    WorldInfo world = WorldsManager.CreateWorld(new WorldSettings {
                        Name = "APISmoke", Seed = "101", OriginalSerializationVersion = VersionsManager.SerializationVersion,
                        GameMode = Mode, TerrainGenerationMode = TerrainGenerationMode.FlatContinent
                    });
                    ScreensManager.SwitchScreen("GameLoading", world, null);
                }
                else {
                    JoinRequest request = new(new ServerAddress(IPAddress.Loopback, Port), null, Config("PASSWORD"));
                    NetworkManager.Connect(request);
                    m_session = NetworkManager.Client;
                    ScreensManager.SwitchScreen("GameLoading", request, null);
                }
                Enter(Phase.Loading);
            }
            else if (Host) TickHost();
            else TickClient();
        }
        catch (Exception error) {
            Fail(error);
        }
    }

    static float Distance(ComponentPlayer player) {
        Vector3 delta = player.ComponentBody.Position - m_origin;
        return MathF.Sqrt(delta.X * delta.X + delta.Z * delta.Z);
    }

    static void CheckIndex(int index) {
        if (m_playerIndex < 0) m_playerIndex = index;
        if (index < 0 || m_playerIndex != index) throw new Exception($"Unexpected player index {index}, expected {m_playerIndex}.");
    }

    static void TickHost() {
        Project project = GameManager.Project;
        if (project == null) return;
        SubsystemPlayers players = project.FindSubsystem<SubsystemPlayers>(true);
        SubsystemTerrain terrain = project.FindSubsystem<SubsystemTerrain>(true);
        if (m_phase == Phase.Loading) {
            if (players.PlayersData.Count == 0) {
                // Keep repeated walking tests inland. Default flat-world spawns are deliberately near the ocean.
                players.GlobalSpawnPosition = new Vector3(0.5f, 65.01f, 0.5f);
                players.AddPlayerData(new PlayerData(project) { PlayerClass = PlayerClass.Female, CharacterSkinName = "$Female1", Name = LocalName });
            }
            if (players.PlayersData[0].ComponentPlayer == null || ScreensManager.IsAnimating || ++m_frames < 10) return;
            ServerSettings settings = new() {
                Port = Port, Password = Config("PASSWORD"), IsLanVisible = false, IsInternetVisible = false,
                MaxPlayers = 2, MaxJoinedViewDistance = 64
            };
            if (!NetworkManager.StartServer(settings, out string error)) throw new Exception(error);
            Signal("hosting");
            Enter(Phase.AwaitPlayer);
            return;
        }
        if (NetworkManager.Server == null) throw new Exception("Host stopped prematurely.");
        PlayerData remote = players.PlayersData.FirstOrDefault(p => !p.IsLocal && p.ComponentPlayer != null);
        switch (m_phase) {
            case Phase.AwaitPlayer:
                if (!NetworkManager.HasRemoteClients || remote == null) return;
                if (remote.Name != "Bob" || remote.GameWidget != null || remote.ComponentPlayer.GameWidget != null) {
                    throw new Exception("Remote player identity or viewport mismatch.");
                }
                CheckIndex(remote.PlayerIndex);
                m_origin = remote.ComponentPlayer.ComponentBody.Position;
                m_cell = new Point3(Terrain.ToCell(m_origin.X) + 3, Terrain.ToCell(m_origin.Y) + 1, Terrain.ToCell(m_origin.Z));
                int before = terrain.Terrain.GetCellContents(m_cell.X, m_cell.Y, m_cell.Z);
                m_contents = before == 3 ? 4 : 3;
                Signal("cell", $"{m_cell.X},{m_cell.Y},{m_cell.Z},{before},{m_contents}");
                Enter(Phase.AwaitBaseline);
                break;
            case Phase.AwaitBaseline:
                if (!Seen("ready")) return;
                terrain.ChangeCell(m_cell.X, m_cell.Y, m_cell.Z, Terrain.MakeBlockValue(m_contents));
                if (terrain.Terrain.GetCellContents(m_cell.X, m_cell.Y, m_cell.Z) != m_contents) throw new Exception("Host cell change failed.");
                LogStep($"Host changed {m_cell} to {m_contents}");
                Signal("changed");
                Enter(Phase.AwaitUpdate);
                break;
            case Phase.AwaitUpdate:
                if (remote == null || Distance(remote.ComponentPlayer) < 0.3f) return;
                List<RosterEntry> roster = [];
                NetworkManager.GetPlayerList(roster);
                if (!roster.Any(p => p.PlayerIndex == m_playerIndex && p.IsPlaying && p.Name == "Bob")) return;
                LogStep($"Bob/{m_playerIndex} playing, moved by {Distance(remote.ComponentPlayer):0.00}");
                Signal("moved");
                Enter(Phase.Leaving);
                break;
            case Phase.Leaving:
                if (!Seen("synced") || NetworkManager.HasRemoteClients || players.PlayersData.Count != 1) return;
                Signal("detached");
                if (m_round < Rounds) {
                    m_round++;
                    Signal("hosting");
                    Enter(Phase.AwaitPlayer);
                    return;
                }
                GameManager.SaveProject(true, false);
                NetworkManager.StopServer(DisconnectReason.HostStopped, true);
                Signal("stopped");
                Finish();
                break;
        }
    }

    static void TickClient() {
        if (m_phase == Phase.Leaving) {
            if (NetworkManager.Role != NetworkRole.None || GameManager.Project != null || !Seen("detached")) return;
            if (Directory.Exists(m_worldsPath) && Directory.EnumerateFileSystemEntries(m_worldsPath).Any()) {
                throw new Exception("Remote session created a persistent world.");
            }
            if (m_round < Rounds) {
                m_round++;
                m_session = null;
                Enter(Phase.Menu);
            }
            else if (Seen("stopped")) Finish();
            return;
        }
        if (m_session.End != null) throw new Exception($"Early disconnect: {m_session.End.Name} {m_session.End.Text}");
        if (m_phase == Phase.Loading) {
            if (NetworkManager.ClientJoinStep == ClientJoinUiStep.SetupPlayer
                && ScreensManager.CurrentScreen is GameScreen && !ScreensManager.IsAnimating) {
                if (m_round > 1) throw new Exception("Host forgot returning player.");
                if (!NetworkManager.RequestCreatePlayer(PlayerClass.Male, "$Male1", LocalName)) throw new Exception("Player setup failed.");
                FullScreenDialog.CloseAll(ScreensManager.CurrentScreen);
                Enter(Phase.AwaitPlayer);
            }
            else if (m_round > 1 && m_session.State == ClientJoinState.Playing) Enter(Phase.AwaitPlayer);
            return;
        }
        if (m_session.State != ClientJoinState.Playing || !Seen("cell")) return;
        Project project = GameManager.Project;
        if (project.FindSubsystem<SubsystemGameInfo>(true).WorldSettings.GameMode != Mode)
            throw new Exception($"Expected {Mode} after joining.");
        ClientWorldLink link = project.FindSubsystem<SubsystemNetwork>(true).ClientLink;
        Terrain terrain = project.FindSubsystem<SubsystemTerrain>(true).Terrain;
        ClientWorld world = (ClientWorld)m_session.World;
        PlayerData own = world.PlayerData;
        ComponentPlayer player = own?.ComponentPlayer;
        if (m_phase == Phase.AwaitPlayer) {
            if (player == null || !world.HasOwnPlayer || !world.IsPlayerSpawned || !own.IsLocal || own.Name != LocalName
                || own.PlayerIndex != link.Roster.OwnPlayerIndex || !link.Roster.TryGetEntry(own.PlayerIndex, out RosterEntry entry)
                || (entry.Flags & (byte)RosterFlags.IsYou) == 0 || player.PlayerData != own || player.ComponentInput == null
                || InputOwner(player.ComponentInput) != player) {
                throw new Exception("Own roster entry, entity or input mapping failed.");
            }
            CheckIndex(own.PlayerIndex);
            PlayerData remote = project.FindSubsystem<SubsystemPlayers>(true).PlayersData.FirstOrDefault(p => !p.IsLocal && p.Name == "Alice");
            if (remote?.ComponentPlayer == null || !own.IsReadyForPlaying || link.BodyStatesSent < 3
                || !link.WasBodyReleased || ++m_frames < 8) return;
            if (player.Entity.ValuesDictionary.DatabaseObject.Name != "MalePlayer"
                || remote.ComponentPlayer.Entity.ValuesDictionary.DatabaseObject.Name != "FemalePlayer") {
                throw new Exception("Client did not spawn the expected male and female player templates.");
            }
            ReadOnlyList<GameWidget> views = project.FindSubsystem<SubsystemGameWidgets>(true).GameWidgets;
            const WidgetInputDevice required = WidgetInputDevice.Keyboard | WidgetInputDevice.Mouse;
            if (views.Count != 1 || views[0] != own.GameWidget || views[0].PlayerData != own || player.ViewWidget == null
                || own.GameWidget.ActiveCamera == null || (own.GameWidget.Input.Devices & required) != required
                || !NetScopes.ShouldUpdate(player.ComponentInput) || !NetScopes.ShouldUpdate(player) || remote.ComponentPlayer.GameWidget != null) {
                throw new Exception("Client view or input routing failed.");
            }
            int[] expected = File.ReadAllText(Marker("cell")).Split(',').Select(int.Parse).ToArray();
            m_cell = new Point3(expected[0], expected[1], expected[2]);
            if (terrain.GetCellContents(m_cell.X, 40, m_cell.Z) == 0) return;
            if (terrain.GetCellContents(m_cell.X, m_cell.Y, m_cell.Z) != expected[3]) throw new Exception("Initial terrain mismatch.");
            m_contents = expected[4];
            LogStep($"Own {LocalName}/{own.PlayerIndex}, one view, {own.GameWidget.Input.Devices}, remote {remote.Name}, baseline {expected[3]}");
            m_walk = new Walk(player.ComponentInput);
            m_origin = player.ComponentBody.Position;
            project.FindSubsystem<SubsystemUpdate>(true).AddUpdateable(m_walk);
            Signal("ready");
            Enter(Phase.AwaitUpdate);
        }
        else if (Seen("changed") && Seen("moved") && terrain.GetCellContents(m_cell.X, m_cell.Y, m_cell.Z) == m_contents
            && m_walk.Steps > 0 && Distance(player) >= 0.3f) {
            project.FindSubsystem<SubsystemUpdate>(true).RemoveUpdateable(m_walk);
            LogStep($"Moved by {Distance(player):0.00} in {m_walk.Steps} inputs, "
                + $"{link.BodyStatesSent} body states, received {m_cell} = {m_contents}");
            m_walk = null;
            Signal("synced");
            Enter(Phase.Leaving);
            NetworkManager.Leave();
        }
    }

    static void Finish() {
        Enter(Phase.Finished);
        LogStep($"PASS {Rounds} rounds");
        Window.Close();
    }
}
