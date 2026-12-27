using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using Comms;
using Engine;
using GameEntitySystem;

namespace Game;

internal static class NetworkManager {
    private sealed class DyingPeer {
        public Peer Peer;

        public IPEndPoint[] Addresses;

        public ServerSession Server;

        public double Deadline;
    }

    private sealed class GameServerWorld(Project project) : IServerWorld, IServerWorldSnapshot {
        public string WorldName {
            get {
                SubsystemGameInfo subsystemGameInfo = project.FindSubsystem<SubsystemGameInfo>(throwOnError: false);
                if (subsystemGameInfo == null) {
                    return "";
                }
                return subsystemGameInfo.WorldSettings.Name;
            }
        }

        public string HostName => SettingsManager.PlayerName ?? string.Empty;

        public GameMode GameMode => project.FindSubsystem<SubsystemGameInfo>(throwOnError: false)?.WorldSettings.GameMode ?? GameMode.Survival;

        public IEnumerable<Guid> LocalPlayerGuids => new Guid[1] { SettingsManager.PlayerGuid };

        public IEnumerable<string> LocalPlayerNames => GamePlayerDirectory.GetLocalNames(project.FindSubsystem<SubsystemPlayers>(throwOnError: false));

        public int LocalPlayersCount => project.FindSubsystem<SubsystemPlayers>(throwOnError: false)?.LocalPlayersData.Count((PlayerData player) => player.IsLocal) ?? 0;

        public int FindReturningPlayerIndex(Guid playerGuid) {
            return project.FindSubsystem<SubsystemPlayers>(throwOnError: false)?.FindRemoteRecordIndex(playerGuid) ?? (-1);
        }

        public WorldSnapshot BuildSnapshot() {
            var snapshot = WorldSnapshotBuilder.Build(project);
            WorldSnapshotBuilder.CleanForOthers(snapshot, HostName);
            return snapshot;
        }

        internal Project GetNoticeProject() {
            return project;
        }
    }

    private static bool m_isInitialized;

    private static LanPermissionAsker m_hostLanPermission = new LanPermissionAsker();

    private static ServerSession m_permissionServer;

    private static bool m_wasAdvertising;

    private static Func<ILanServiceBrowser> m_lanBrowserFactory;

    private static Func<int, string, ILanServiceAdvertiser> m_lanAdvertiserFactory;

    private static Func<double> m_backgroundClock = SleepCountingClock.CreateDefault();

    private static double? m_backgroundTime;

    private static ClientSession m_foregroundClient;

    private static double m_foregroundDeadline;

    private static bool m_hostingStoppedInBackground;

    private static double m_lastAlarmCheck;

    private static bool m_alarmStalled;

    public const int DefaultPort = 40200;

    private static Project m_pendingHostOnlyEndProject;

    private static readonly List<DyingPeer> m_dyingPeers = new List<DyingPeer>();

    private static string m_restartSnapshot;

    private static ServerSettings m_restartSettings;

    private static bool m_restartHostOnly;

    private static double m_lastAlarmThreadError;

    private static Func<string, bool> ScreenExists;

    private static Action<string, object[]> ScreenSwitcher;

    private static Func<double> BackgroundClock;

    private static Action HostingStoppedSink;

    private static Func<ClientSession, ContainerWidget, IClientWorld> ClientWorldFactory;

    private static Func<string, bool> IsCurrentScreen;

    private static Func<NetworkSession, bool> IsAttached;

    private static Action<string> HostAwaySink;

    private static Action DialogsHider;

    private static Action<DisconnectReason> HostOnlyEndSink;

    private static Action LanPermissionDialogSink;

    private static Func<double> LanPermissionClock;

    private static Func<bool> CurrentScreenHasDialogs;

    private static Func<int, Peer> PeerFactory;

    private static Func<LocalIdentity> IdentityFactory;

    private static bool ChecksClientOnForeground;

    private static bool m_isResumingRestart;

    internal static Action<string> NoticeSink;

    public static Func<ILanServiceBrowser> LanBrowserFactory {
        get {
            return m_lanBrowserFactory ?? (m_lanBrowserFactory = LanServices.CreateBrowser);
        }
        set {
            m_lanBrowserFactory = value;
        }
    }

    public static Func<int, string, ILanServiceAdvertiser> LanAdvertiserFactory {
        get {
            return m_lanAdvertiserFactory ?? (m_lanAdvertiserFactory = LanServices.CreateAdvertiser);
        }
        set {
            m_lanAdvertiserFactory = value;
        }
    }

    public static bool HostingStoppedInBackground => m_hostingStoppedInBackground;

    public static NetworkRole Role { get; internal set; }

    public static bool IsWindows81 => false;

    // Browser WASM has no UDP sockets. Keep the offline world and local split screen available.
    public static bool IsAvailable => !OperatingSystem.IsBrowser();

    public static bool StopsHostingInBackground {
        get {
            if (!OperatingSystem.IsAndroid()) {
                return OperatingSystem.IsIOS();
            }
            return true;
        }
    }

    public static bool ClientHasOwnPlayer {
        get {
            if (Role == NetworkRole.Client) {
                ClientSession client = Client;
                if (client != null && client.End == null) {
                    IClientWorld world = client.World;
                    if (world != null) {
                        return world.HasOwnPlayer;
                    }
                }
            }
            return false;
        }
    }

    public static ClientJoinUiStep ClientJoinStep {
        get {
            if (Role == NetworkRole.Client) {
                ClientSession client = Client;
                if (client != null) {
                    return GetClientJoinStep(client.State, client.End != null, client.World?.Project != null, client.IsNewPlayer, ClientHasOwnPlayer);
                }
            }
            return ClientJoinUiStep.None;
        }
    }

    public static bool IsSessionAttached {
        get {
            NetworkSession session = Session;
            if (session != null) {
                return IsAttachedToCurrentProject(session);
            }
            return false;
        }
    }

    public static bool IsHostOnly { get; private set; }

    public static DisconnectReason? PendingHostOnlyEnd { get; private set; }

    public static bool IsHostOnlyOrEnding {
        get {
            if (!IsHostOnly) {
                return PendingHostOnlyEnd.HasValue;
            }
            return true;
        }
    }

    public static bool HasRemoteClients {
        get {
            object obj = Server;
            if (obj != null) {
                obj = ((NetworkSession)obj).SubsystemNetwork;
                if (obj != null) {
                    return ((SubsystemNetwork)obj).HasRemoteClients;
                }
            }
            return false;
        }
    }

    public static NetworkSession Session => (NetworkSession)(((object)Server) ?? ((object)Client));

    internal static int DyingPeersCount => m_dyingPeers.Count;

    public static ServerSession Server { get; private set; }

    public static ClientSession Client { get; private set; }

    public static bool IsRestartingHostedWorld {
        get {
            if (m_restartSnapshot == null) {
                return m_restartSettings != null;
            }
            return true;
        }
    }

    public static ReconnectMachine Reconnects { get; set; } = CreateReconnectMachine();

    internal static ClientJoinUiStep GetClientJoinStep(ClientJoinState state, bool ended, bool hasProject, bool newPlayer, bool hasPlayer) {
        if (ended || state == ClientJoinState.Disconnected) {
            return ClientJoinUiStep.None;
        }
        if (state < ClientJoinState.ReceivingWorld || !hasProject) {
            return ClientJoinUiStep.LoadingScreen;
        }
        if (hasPlayer) {
            return ClientJoinUiStep.Playing;
        }
        if (!newPlayer) {
            return ClientJoinUiStep.Joining;
        }
        return ClientJoinUiStep.SetupPlayer;
    }

    private static void AlarmThreadErrorHandler(Exception error) {
        double time = Comm.GetTime();
        while (true) {
            double lastAlarmThreadError = m_lastAlarmThreadError;
            if (!(time - lastAlarmThreadError < 1.0)) {
                if (Interlocked.CompareExchange(ref m_lastAlarmThreadError, time, lastAlarmThreadError) == lastAlarmThreadError) {
                    Log.Error($"Comms alarm thread error (the thread goes on): {error} (Net/Transport)");
                    break;
                }
                continue;
            }
            break;
        }
    }

    internal static bool IsAlarmStallStart(double now, double previous, double lastLoop, ref bool stalled) {
        if (now - lastLoop <= 2.0) {
            stalled = false;
        }
        else if (!stalled && now - previous < 0.5) {
            stalled = true;
            return true;
        }
        return false;
    }

    private static void CheckAlarmThread(double now) {
        double lastLoopTime = Alarm.LastLoopTime;
        if (IsAlarmStallStart(now, m_lastAlarmCheck, lastLoopTime, ref m_alarmStalled)) {
            Log.Error("Comms alarms have not run for {0:0.0} s: no keep-alive, ack or resend is sent (Net/Transport)", now - lastLoopTime);
        }
        m_lastAlarmCheck = now;
    }

    private static string FormatKilobytes(int bytes) {
        return (bytes + 1023) / 1024 + " KB";
    }

    private static string GetWorldName(ClientSession client) {
        string result;
        if (!string.IsNullOrEmpty(result = client.Accept?.WorldName)) {
            return WordList.GetShownWorldName(result, client.Info?.HostName);
        }
        if (!string.IsNullOrEmpty(result = client.Info?.WorldName)) {
            return WordList.GetShownWorldName(result, client.Info.HostName);
        }
        return client.Request.Address.ToString();
    }

    private static string ConnectionProgress(ClientSession client) {
        return client.State == ClientJoinState.Querying
            ? NetworkUi.FormatText(NetworkUi.Text("NetworkUi.Contacting", "Contacting {0}"), client.Request.Address?.ToString(), null)
            : NetworkUi.FormatText(NetworkUi.Text("NetworkUi.ConnectingTo", "Connecting to {0}"), GetWorldName(client), null);
    }

    public static bool GetClientStatus(out string title, out string details) {
        ClientSession client = Client;
        if (Reconnects.IsActive && (client == null || !client.IsAccepted)) {
            title = ReconnectMachine.GetStatusText(Reconnects.WorldName, Reconnects.SecondsLeft);
            details = client == null || client.End != null ? "" : ConnectionProgress(client);
            return true;
        }
        if (client == null) {
            title = details = null;
            return false;
        }
        if (client.IsHostPaused && client.End == null) {
            title = NetworkUi.GetHostAwayTitle();
            details = NetworkUi.GetHostAwayText(client.HostAwaySecondsLeft);
            return true;
        }
        details = "";
        switch (client.State) {
            case ClientJoinState.Querying:
            case ClientJoinState.Connecting:
                title = ConnectionProgress(client);
                break;
            case ClientJoinState.Accepted:
                title = NetworkUi.FormatText(NetworkUi.Text("NetworkUi.ConnectedTo", "Connected to {0}"), GetWorldName(client), null);
                string ping = ((int)Math.Round(client.Ping * 1000f)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                details = NetworkUi.FormatText(NetworkUi.Text("NetworkUi.Ping", "Ping {0} ms"), ping, null);
                break;
            case ClientJoinState.ReceivingSnapshot:
                title = NetworkUi.Text("NetworkUi.DownloadingWorld", "Downloading world");
                details = NetworkUi.FormatText(
                    NetworkUi.Text("NetworkUi.DownloadProgress", "{0} of {1}"),
                    FormatKilobytes(client.SnapshotReceivedBytes),
                    FormatKilobytes(client.SnapshotTotalBytes)
                );
                break;
            case ClientJoinState.ReceivingWorld:
            case ClientJoinState.Playing:
                title = NetworkUi.Text("NetworkUi.Joining", "Joining");
                break;
            case ClientJoinState.BuildingProject:
                title = NetworkUi.Text("NetworkUi.LoadingWorld", "Loading world");
                break;
            default:
                title = NetworkUi.Text("NetworkUi.Disconnecting", "Disconnecting");
                break;
        }
        return true;
    }

    public static void Leave() {
        if (Role == NetworkRole.None) {
            Reconnects.Cancel();
        }
        else if (Role == NetworkRole.Client) {
            Client?.Leave();
        }
    }

    public static double GetBackgroundClockTime() {
        return BackgroundClock?.Invoke() ?? (m_backgroundClock ?? (m_backgroundClock = SleepCountingClock.CreateDefault()))();
    }

    public static void AddGameMenuActions(List<Tuple<string, Action>> actions, ContainerWidget parent) {
        NetworkUi.AddGameMenuActions(actions, parent);
    }

    public static void AddScreens() {
        if (IsAvailable) {
            ScreensManager.AddScreen("JoinGame", new JoinGameScreen());
        }
    }

    public static void Initialize() {
        if (IsAvailable && !m_isInitialized) {
            MessageRegistry.Initialize();
            ChecksClientOnForeground = StopsHostingInBackground;
            Alarm.ThreadError += AlarmThreadErrorHandler;
            Window.Closed += WindowClosedHandler;
            GameManager.ProjectDisposed += ProjectDisposedHandler;
            LanServices.AccessChanged += OnLanAccessChanged;
            Window.Activated += OnLanActivated;
            Window.Deactivated += OnLanDeactivated;
            Window.Activated += HandleWindowActivated;
            Window.Deactivated += HandleWindowDeactivated;
            m_isInitialized = true;
            Log.Information($"Network initialized, protocol {LocalIdentity.CurrentProtocolVersion}, registry hash {MessageRegistry.Hash:X8} (Net/Session)");
        }
    }

    private static void OnLanDeactivated() {
        m_hostLanPermission.Request.Deactivated();
    }

    private static void OnLanActivated() {
        LanServices.RefreshAccess();
        if (Role == NetworkRole.Server && Server != null) {
            Server.RetryLanServiceNow();
        }
    }

    private static void OnLanAccessChanged() {
        if (Role == NetworkRole.Server && Server != null && LanServices.Access == LanAccess.Allowed) {
            Server.RetryLanServiceNow();
        }
    }

    private static bool HasDialogsOverHostingPanel() {
        foreach (Dialog dialog in DialogsManager.Dialogs) {
            if (dialog.ParentWidget != ScreensManager.CurrentScreen || dialog is HostGameDialog) {
                continue;
            }
            return true;
        }
        return false;
    }

    private static void UpdateHostLanPermission() {
        ServerSession serverSession;
        if (Role != NetworkRole.Server) {
            serverSession = null;
        }
        else {
            serverSession = Server;
            if (serverSession != null && serverSession == m_permissionServer) {
                bool isAdvertising;
                if ((isAdvertising = serverSession.IsAdvertising) && !m_wasAdvertising) {
                    LanServices.RefreshAccess();
                    m_hostLanPermission.Request.BeginHosting(isRestart: false);
                }
                m_wasAdvertising = isAdvertising;
                double time = LanPermissionClock?.Invoke() ?? Time.RealTime;
                bool canAsk = IsScreenCurrent("Game") && !(CurrentScreenHasDialogs?.Invoke() ?? HasDialogsOverHostingPanel());
                switch (m_hostLanPermission.Update(serverSession.LanAccess, time, canAsk)) {
                case LanPermissionAction.Request:
                    Log.Information("Local network access askable: requesting it for the host (Net/Session)");
                    LanServices.RequestAccess();
                    break;
                case LanPermissionAction.ShowDialog: {
                    Log.Information("Local Network access is off: asking the host (Net/Session)");
                    Action lanPermissionDialogSink = LanPermissionDialogSink;
                    if (lanPermissionDialogSink != null) {
                        lanPermissionDialogSink();
                    }
                    else {
                        NetworkUi.ShowLocalNetworkOff(ScreensManager.CurrentScreen, null);
                    }
                    break;
                }
                }
                return;
            }
        }
        m_permissionServer = serverSession;
        m_wasAdvertising = serverSession?.IsAdvertising ?? false;
    }

    private unsafe static void HandleWindowDeactivated() {
        object obj = GetBackgroundClockTime();
        ClientSession client = Client;
        if (client != null) {
            NetTransport transport = client.Transport;
            if (transport != null) {
                transport.CapQueuedBytes = true;
            }
        }
        ServerSession server = Server;
        if (server != null && server.State == ServerState.Running) {
            ServerSession.PrepareTransportForPause(server.Transport);
        }
        Dispatcher.Dispatch(() => DispatchBackground(obj));
    }

    private unsafe static void HandleWindowActivated() {
        object time = GetBackgroundClockTime();
        Dispatcher.Dispatch(() => DispatchForeground(time));
    }

    internal static void OnBackground() {
        OnBackground(GetBackgroundClockTime());
    }

    internal static void OnForeground() {
        OnForeground(GetBackgroundClockTime());
    }

    internal static void OnBackground(double now) {
        if (!m_backgroundTime.HasValue) {
            m_backgroundTime = now;
        }
        if (Role == NetworkRole.Client) {
            ClientSession client = Client;
            if (client != null) {
                NetTransport transport = client.Transport;
                if (transport != null) {
                    transport.CapQueuedBytes = true;
                }
                client.OnBackground();
            }
        }
        if (Role == NetworkRole.Server) {
            Server?.Pause();
        }
    }

    internal static void OnForeground(double now) {
        double? backgroundTime = m_backgroundTime;
        double valueOrDefault = default;
        if (backgroundTime.HasValue) {
            valueOrDefault = backgroundTime.GetValueOrDefault();
        }
        m_backgroundTime = null;
        if (Role == NetworkRole.Server) {
            ServerSession server = Server;
            if (server != null) {
                double num;
                if (!server.IsPaused) {
                    server.CancelPreparedPause();
                }
                else if (!((num = ((!backgroundTime.HasValue) ? 0.0 : (now - valueOrDefault))) >= 60.0)) {
                    server.Resume();
                }
                else {
                    Log.Information($"The host was {num:0.0} s in the background, over the grace of {60.0} s (Net/Session)");
                    if (NetworkUi.GetHostOnlyEndAction(DisconnectReason.HostSuspended, IsHostOnly, HasRemoteClients) == HostOnlyEndAction.StayPaused) {
                        ResumeHostOnlyAfterGrace(server);
                    }
                    else {
                        StopHostingForBackground(wait: false);
                    }
                }
            }
        }
        if (HostingStoppedInBackground) {
            m_hostingStoppedInBackground = false;
            NetworkUi.ShowHostingStopped();
        }
        ClientSession client = default;
        if (Role == NetworkRole.Client) {
            client = Client;
        }
        CheckClientOnForeground(client, backgroundTime, now);
        client?.OnForeground();
    }

    internal static void CheckClientOnForeground(ClientSession client, double? started, double now) {
        if (!ChecksClientOnForeground || !started.HasValue || client == null) {
            return;
        }
        double num = now - started.Value;
        if (num < 2.0) {
            return;
        }
        if (client.End == null) {
            ClientJoinState state = client.State;
            double num2 = ((state == ClientJoinState.Querying || state == ClientJoinState.Connecting) ? 2 : 10);
            if (num >= num2) {
                Log.Information("Client was {0:0.0} s in the background while {1} (Net/Session)", num, client.State);
                client.EndSession(SessionEnd.FromDisconnect(DisconnectReason.SuspendedTooLong));
                return;
            }
        }
        m_foregroundClient = client;
        m_foregroundDeadline = now + 15.0;
    }

    private static void ResumeHostOnlyAfterGrace(ServerSession server) {
        try {
            server.Resume();
        }
        catch (Exception arg) {
            Log.Error($"Resuming host-only hosting failed: {arg} (Net/Session)");
            goto IL_0084;
        }
        if (server.State == ServerState.Running && server.End == null && server.Transport?.Peer != null) {
            Log.Information("Host-only hosting resumed: no client was connected (Net/Session)");
            return;
        }
        Log.Warning("Host-only hosting cannot resume: the server is {0} (Net/Session)", server.State);
        goto IL_0084;
        IL_0084:
        StopHostingForBackground(wait: false);
    }

    private static void StopHostingForBackground(bool wait) {
        try {
            StopServer(DisconnectReason.HostSuspended, wait);
        }
        finally {
            if (Role != NetworkRole.Server) {
                m_hostingStoppedInBackground = !PendingHostOnlyEnd.HasValue;
                Log.Information("Hosting stopped: the app was in the background for too long (Net/Session)");
            }
        }
    }

    private static void WindowClosedHandler() {
        try {
            if (Role == NetworkRole.Server) {
                if (Server != null) {
                    StopServer(DisconnectReason.HostStopped, wait: true);
                }
            }
            else if (Role == NetworkRole.Client) {
                ClientSession client = Client;
                if (client != null) {
                    client.EndSession(SessionEnd.FromDisconnect((!client.IsAccepted) ? DisconnectReason.Cancelled : DisconnectReason.Left));
                    client.Dispose();
                    Client = null;
                    Role = NetworkRole.None;
                }
            }
            double num = Comm.GetTime() + 1.0;
            while (DyingPeersCount != 0 && Comm.GetTime() < num) {
                UpdateDyingPeers();
                if (DyingPeersCount == 0) {
                    break;
                }
                System.Threading.Tasks.Task.Delay(10).Wait();
            }
            UpdateDyingPeers(force: true);
        }
        catch (Exception ex) {
            Log.Error($"Network shutdown failed: {ex.Message} (Net/Session)");
        }
    }

    public static int GetPingMs(NetworkClient client) {
        int result;
        try {
            float num = client.PeerData?.Ping ?? 0f;
            result = 0;
            if (!float.IsNaN(num) && !(num <= 0f)) {
                result = (int)Math.Min(Math.Round(num * 1000f), 65535.0);
            }
        }
        catch (Exception) {
            result = 0;
        }
        return result;
    }

    public static void ShowHostingStopped() {
        Action hostingStoppedSink = HostingStoppedSink;
        if (hostingStoppedSink != null) {
            hostingStoppedSink();
        }
        else {
            NetworkUi.ShowHostingStopped();
        }
    }

    internal static DisconnectReason? TakeHostOnlyEnd() {
        DisconnectReason? pendingHostOnlyEnd = PendingHostOnlyEnd;
        PendingHostOnlyEnd = null;
        m_pendingHostOnlyEndProject = null;
        return pendingHostOnlyEnd;
    }

    internal static bool ClosePendingHostOnlyWorld() {
        if (!PendingHostOnlyEnd.HasValue) {
            return false;
        }
        Action<DisconnectReason> hostOnlyEndSink = HostOnlyEndSink;
        DisconnectReason? disconnectReason;
        if (hostOnlyEndSink != null) {
            disconnectReason = TakeHostOnlyEnd();
            if (!disconnectReason.HasValue) {
                return false;
            }
            hostOnlyEndSink(disconnectReason.Value);
            return true;
        }
        Project pendingHostOnlyEndProject = m_pendingHostOnlyEndProject;
        bool num = pendingHostOnlyEndProject != null && GameManager.Project == pendingHostOnlyEndProject;
        disconnectReason = TakeHostOnlyEnd();
        if (!num) {
            Log.Warning($"Host-only end {disconnectReason.Value} dropped: its world is not the loaded one (Net/Session)");
            return false;
        }
        NetworkUi.CloseHostOnlyWorld(disconnectReason.Value);
        return true;
    }

    public static void Update() {
        if (PendingHostOnlyEnd.HasValue) {
            ClosePendingHostOnlyWorld();
        }
        if (Session != null || Reconnects.IsActive) {
            CheckAlarmThread(Comm.GetTime());
        }
        NetworkSession session = Session;
        if (session != null) {
            if (IsAttachedToCurrentProject(session) && session.End == null && (IsScreenCurrent("MainMenu") || IsScreenCurrent("Play"))) {
                Log.Warning("The network world is attached while a menu screen is shown: ending the session (Net/Session)");
                session.EndSession(SessionEnd.FromDisconnect((session != Client) ? DisconnectReason.HostStopped : DisconnectReason.Left));
            }
            if (session.Transport != null && session.Transport.LastDrainFrame != Time.FrameIndex) {
                session.Drain();
            }
            session.Update();
            if (session.LastTickFrame != Time.FrameIndex) {
                session.Tick();
            }
            ClientSession client = Client;
            if (client == session) {
                UpdateHostAwayDialog(client);
            }
            if (session.End != null && Session == session) {
                TearDown(session);
            }
            if (PendingHostOnlyEnd.HasValue) {
                ClosePendingHostOnlyWorld();
            }
        }
        UpdateHostLanPermission();
        UpdateReconnect();
        UpdateRestart();
        UpdateDyingPeers();
    }

    private static void UpdateHostAwayDialog(ClientSession client) {
        if (client != null && client.IsHostPaused && client.End == null) {
            Action<string> hostAwaySink = HostAwaySink;
            if (hostAwaySink != null) {
                hostAwaySink(NetworkUi.GetHostAwayText(client.HostAwaySecondsLeft));
                return;
            }
            if (IsScreenCurrent("Game")) {
                NetworkUi.UpdateHostAwayDialog(ScreensManager.CurrentScreen, client);
                return;
            }
        }
        else {
            Action<string> hostAwaySink2 = HostAwaySink;
            if (hostAwaySink2 != null) {
                hostAwaySink2(null);
                return;
            }
        }
        NetworkUi.UpdateHostAwayDialog(null, client);
    }

    public static void Stop(string message = null) {
        Reconnects.Cancel();
        CancelHostedRestart();
        if (IsHostOnly) {
            IsHostOnly = false;
            PendingHostOnlyEnd = DisconnectReason.HostStopped;
            m_pendingHostOnlyEndProject = GameManager.Project;
        }
        bool num = Client?.World != null || (IsScreenCurrent("GameLoading") && Client != null);
        NetworkUi.HideHostAwayDialog();
        NetworkUi.HideLeaveConfirmDialog();
        if (Role == NetworkRole.Server && Server != null) {
            StopServer();
        }
        ClientSession client = Client;
        Client = null;
        if (client != null) {
            client.Notice -= ShowClientNotice;
        }
        client?.Dispose();
        if (num) {
            ScreensManager.SwitchScreen("MainMenu");
        }
        if (message != null) {
            DialogsManager.ShowDialog(ScreensManager.RootWidget, new MessageDialog("LAN game", message, "OK", null, null));
        }
    }

    internal static void ProjectDisposedHandler(Project project) {
        ClearHostOnly("the world was disposed");
        TakeHostOnlyEnd();
        if (Role == NetworkRole.Server) {
            if (Server != null) {
                SubsystemNetwork subsystemNetwork = Server.SubsystemNetwork;
                if (subsystemNetwork != null && subsystemNetwork.Project == project) {
                    StopServer(DisconnectReason.HostStopped, wait: true);
                }
            }
        }
        else {
            if (Role != NetworkRole.Client) {
                return;
            }
            ClientSession client = Client;
            if (client != null) {
                IClientWorld world = client.World;
                if (world != null && world.Project == project) {
                    Log.Information("The client world was disposed outside the session (Net/Session)");
                    client.EndSession(SessionEnd.FromDisconnect(DisconnectReason.Left));
                    TearDown(client);
                }
            }
        }
    }

    internal static void AddDyingPeer(Peer peer, IEnumerable<IPEndPoint> addresses) {
        AddDying(peer, addresses, null);
    }

    internal static void AddDyingPeer(Peer peer, IEnumerable<IPEndPoint> addresses, ServerSession owner) {
        AddDying(peer, addresses, owner);
    }

    private static DyingPeer AddDying(Peer peer, IEnumerable<IPEndPoint> addresses, ServerSession owner) {
        DyingPeer dyingPeer = new DyingPeer {
            Peer = (peer ?? throw new ArgumentNullException("peer"))
        };
        dyingPeer.Addresses = addresses?.Where(address => address != null).ToArray() ?? Array.Empty<IPEndPoint>();
        dyingPeer.Server = owner;
        dyingPeer.Deadline = Comm.GetTime() + 2.0;
        m_dyingPeers.Add(dyingPeer);
        return dyingPeer;
    }

    private static bool IsAcked(DyingPeer dying) {
        try {
            ServerSession server = dying.Server;
            IPEndPoint[] array = ((server == null) ? dying.Addresses : server.FormerAddresses.ToArray());
            foreach (IPEndPoint address in array) {
                if (dying.Peer.Comm.GetUnackedPacketsCount(address) > 0) {
                    goto IL_0062;
                }
            }
        }
        catch (Exception) {
        }
        return true;
        IL_0062:
        return false;
    }

    internal static void UpdateDyingPeers(bool force = false) {
        if (m_dyingPeers.Count == 0) {
            return;
        }
        double time = Comm.GetTime();
        DyingPeer[] array = m_dyingPeers.ToArray();
        foreach (DyingPeer dyingPeer in array) {
            dyingPeer.Server?.Drain();
            if (force || time >= dyingPeer.Deadline || IsAcked(dyingPeer)) {
                DisposeDying(dyingPeer);
            }
        }
    }

    private static void DisposeDyingServers() {
        DyingPeer[] array = m_dyingPeers.ToArray();
        foreach (DyingPeer dyingPeer in array) {
            if (dyingPeer.Server != null) {
                DrainAndDispose(dyingPeer, 0.3);
            }
        }
    }

    private static void DrainAndDispose(DyingPeer dying, double seconds) {
        double num = Comm.GetTime() + seconds;
        try {
            while (true) {
                dying.Server?.Drain();
                if (IsAcked(dying) || Comm.GetTime() >= num) {
                    break;
                }
                System.Threading.Tasks.Task.Delay(10).Wait();
            }
        }
        finally {
            DisposeDying(dying);
        }
    }

    private static void DisposeDying(DyingPeer dying) {
        m_dyingPeers.Remove(dying);
        try {
            dying.Server?.Drain();
        }
        catch (Exception arg) {
            Log.Error($"Final server drain failed: {arg} (Net/Session)");
        }
        finally {
            try {
                dying.Peer.Dispose();
            }
            catch (Exception arg) {
                Log.Error($"Peer dispose failed: {arg} (Net/Session)");
            }
            finally {
                dying.Server?.MarkStopped();
            }
        }
    }

    public static void Connect(JoinRequest request) {
        ArgumentNullException.ThrowIfNull(request, "request");
        if (Role != NetworkRole.None) {
            throw new InvalidOperationException($"Cannot connect: network role is {Role}.");
        }
        Reconnects.Cancel();
        StartClient(request);
    }

    private static LocalIdentity CreateIdentity(bool hosting = false) {
        Func<LocalIdentity> identityFactory = IdentityFactory;
        if (identityFactory != null) {
            return identityFactory();
        }
        return LocalIdentity.Create(hosting);
    }

    private static Func<int, Peer> CreatePeerFactory() {
        return PeerFactory ?? ((Func<int, Peer>)((int port) => NetTransport.CreatePeer(port)));
    }

    private static void StartClient(JoinRequest request) {
        if (!IsAvailable) {
            throw new PlatformNotSupportedException("Joining a network game requires UDP sockets.");
        }
        if (Role != NetworkRole.None) {
            throw new InvalidOperationException("Cannot connect: network role is " + Role.ToString() + ".");
        }
        if (request.PlayerGuid == Guid.Empty) {
            request.PlayerGuid = SettingsManager.PlayerGuid;
        }
        if (request.PlayerName == null) {
            request.PlayerName = SettingsManager.PlayerName ?? "";
        }
        if (request.ViewDistance == 0) {
            request.ViewDistance = SettingsManager.VisibilityRange;
        }
        ClientSession clientSession = new ClientSession(request, CreateIdentity(), CreatePeerFactory());
        clientSession.Notice += ShowClientNotice;
        Role = NetworkRole.Client;
        Client = clientSession;
        try {
            clientSession.Start();
        }
        catch (Exception) {
            Client = null;
            Role = NetworkRole.None;
            if (clientSession.Transport != null) {
                DisposeDying(AddDying(clientSession.Transport.Peer, null, null));
            }
            throw;
        }
    }

    public static bool StartServer(ServerSettings settings, out string error) {
        ClientFailure? failure;
        return StartServer(settings, out error, out failure);
    }

    public static bool StartServer(ServerSettings settings, out string error, out ClientFailure? failure) {
        ArgumentNullException.ThrowIfNull(settings);
        if (!IsAvailable) {
            error = "Hosting a network game requires UDP sockets.";
            failure = null;
            return false;
        }
        if (Role != NetworkRole.None)
            throw new InvalidOperationException($"Cannot host: network role is {Role}.");
        Project project = GameManager.Project ?? throw new InvalidOperationException("Cannot host: no world is loaded.");
        if (project.FindSubsystem<SubsystemFurnitureBlockBehavior>(false)?.HasUnsupportedNetworkDesigns == true) {
            error = NetworkUi.Text("NetworkError.FurnitureLimits.Text",
                "This world has furniture outside protocol 7 limits (1024 designs, resolution up to 16). It can still be played offline.");
            failure = null;
            return false;
        }
        SettingsManager.InitializePlayerGuid();
        SubsystemGameInfo subsystemGameInfo = project.FindSubsystem<SubsystemGameInfo>(throwOnError: true);
        string texture = subsystemGameInfo.WorldSettings.BlocksTextureName;
        return StartServer(settings, new GameServerWorld(project), project.FindSubsystem<SubsystemNetwork>(throwOnError: true), subsystemGameInfo.DirectoryName, out error, out failure, BlocksTexturesManager.IsBuiltIn(texture) ? null : ((Func<byte[]>)(() => BlocksTexturesManager.EncodeTextureForNetwork(texture))));
    }

    internal static bool StartServer(ServerSettings settings, IServerWorld world, SubsystemNetwork network, string directory, out string error) {
        ClientFailure? failure;
        return StartServer(settings, world, network, directory, out error, out failure, null);
    }

    internal static bool StartServer(ServerSettings settings, IServerWorld world, SubsystemNetwork network, string directory, out string error, out ClientFailure? failure, Func<byte[]> textureSource) {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(network, "subsystem");
        if (Role != NetworkRole.None)
            throw new InvalidOperationException($"Cannot host: network role is {Role}.");
        failure = null;
        if (MarketplaceManager.IsTrialMode) {
            error = "Hosting is unavailable in trial mode.";
            failure = ClientFailure.TrialNotAllowed;
            return false;
        }
        DisposeDyingServers();
        LanServices.RefreshAccess();
        LanServices.AccessChanged -= OnLanAccessChanged;
        LanServices.AccessChanged += OnLanAccessChanged;
        ServerSettings serverSettings = settings;
        if (settings.ServerGuid == Guid.Empty && directory != null &&
            ServerSettings.LoadFromWorld(directory) is { } saved && saved.ServerGuid != Guid.Empty)
        {
            serverSettings = settings.Clone();
            serverSettings.ServerGuid = saved.ServerGuid;
        }
        NetworkRole role = Role;
        ServerSession serverSession = new ServerSession(serverSettings, world, CreateIdentity(hosting: true), CreatePeerFactory()) {
            WorldDirectory = directory,
            TextureSource = textureSource,
            AdvertiserFactory = LanAdvertiserFactory
        };
        try {
            if (!serverSession.TryStart(out error, out failure)) {
                Log.Warning("Hosting failed: {0} (Net/Session)", error);
                return false;
            }
            network.Attach(serverSession);
            serverSession.Notice += ShowHostNotice;
            Server = serverSession;
            Role = NetworkRole.Server;
            TakeHostOnlyEnd();
            m_permissionServer = serverSession;
            if (m_wasAdvertising = serverSession.IsAdvertising) {
                m_hostLanPermission.Request.BeginHosting(m_isResumingRestart);
            }
            serverSession.SaveSettings();
            return true;
        }
        catch (Exception ex) {
            serverSession.Notice -= ShowHostNotice;
            Server = null;
            m_permissionServer = null;
            m_wasAdvertising = false;
            serverSession.TearDown();
            Role = role;
            error = ex.Message;
            return false;
        }
    }

    public static void StopServer(DisconnectReason reason = DisconnectReason.HostStopped, bool wait = false) {
        if (Role == NetworkRole.Server) {
            ServerSession server = Server;
            if (server != null) {
                if (m_restartSnapshot != null) {
                    m_restartSnapshot = null;
                    Log.Information("Adventure restart dropped: hosting stopped (Net/Session)");
                }
                if (IsHostOnly && reason != DisconnectReason.WorldRestarting) {
                    PendingHostOnlyEnd = reason;
                    m_pendingHostOnlyEndProject = server.SubsystemNetwork?.Project;
                }
                ClearHostOnly("hosting stopped");
                server.BeginStop(reason);
                server.Notice -= ShowHostNotice;
                Server = null;
                Role = NetworkRole.None;
                DyingPeer dying = AddDying(server.Transport.Peer, server.FormerAddresses, server);
                if (wait) {
                    DrainAndDispose(dying, (reason != DisconnectReason.HostSuspended) ? 1.0 : 0.3);
                }
                return;
            }
        }
        throw new InvalidOperationException("Not hosting.");
    }

    public static int EnterHostOnly() {
        return EnterHostOnly(GameManager.Project.FindSubsystem<SubsystemPlayers>(throwOnError: true).ParkLocalPlayers);
    }

    internal static int EnterHostOnly(Func<int> parkPlayers) {
        if (Role != NetworkRole.Server)
            throw new InvalidOperationException($"Cannot host without a player: network role is {Role}.");
        int parked = parkPlayers?.Invoke() ?? 0;
        IsHostOnly = true;
        Log.Information($"Hosting without a player ({parked} parked) (Net/Session)");
        return parked;
    }

    private static void ClearHostOnly(string reason) {
        if (IsHostOnly) {
            IsHostOnly = false;
            Log.Information("Host-only hosting ended: {0} (Net/Session)", reason);
        }
    }

    public static bool RequestCreatePlayer(PlayerClass playerClass, string skinName, string name) {
        if (Role == NetworkRole.Client) {
            ClientSession client = Client;
            if (client != null) {
                return client.SendCreatePlayer(playerClass, skinName, name);
            }
        }
        return false;
    }

    public static void GetPlayerList(List<RosterEntry> entries) {
        ArgumentNullException.ThrowIfNull(entries, "result");
        List<RosterEntry> list = entries;
        entries = new List<RosterEntry>();
        if (Role == NetworkRole.Server) {
            ServerSession server = Server;
            if (server != null) {
                if (server.Roster != null) {
                    server.Roster.GetEntries(entries);
                }
                else {
                    SubsystemNetwork subsystemNetwork = server.SubsystemNetwork;
                    AddLocalPlayers((subsystemNetwork != null) ? subsystemNetwork.Project : GameManager.Project, RosterFlags.IsHost, entries);
                }
                foreach (NetworkClient client in server.Clients) {
                    if (client.State != ServerJoinState.Leaving && !entries.Any((RosterEntry entry) => entry.Owner == client)) {
                        entries.Add(new RosterEntry {
                            PlayerIndex = -1,
                            Owner = client,
                            Name = client.Name,
                            Class = PlayerClass.Male,
                            SkinName = NetworkSkins.DefaultFor(PlayerClass.Male),
                            PingMs = GetPingMs(client)
                        });
                    }
                }
            }
        }
        else if (Role == NetworkRole.Client) {
            ClientSession client2 = Client;
            if (client2 != null) {
                if (client2.Roster != null) {
                    client2.Roster.GetEntries(entries);
                }
                else {
                    IClientWorld world = client2.World;
                    if (world != null) {
                        AddLocalPlayers(world.Project, RosterFlags.IsYou, entries);
                    }
                }
            }
        }
        int count = entries.Count;
        if (count == 0) {
            return;
        }
        RosterEntry[] array = new RosterEntry[count];
        long[] array2 = new long[count];
        int num = 0;
        do {
            RosterEntry rosterEntry = entries[num];
            long num2 = ((long)(((rosterEntry.Flags & 2) == 0) ? (((rosterEntry.PlayerIndex < 0) ? 1 : 0) + 1) : 0) << 32) | (uint)(rosterEntry.PlayerIndex ^ int.MinValue);
            int num3 = num;
            while (num3 != 0 && array2[num3 - 1] > num2) {
                array2[num3] = array2[num3 - 1];
                array[num3] = array[num3 - 1];
                num3--;
            }
            array2[num3] = num2;
            array[num3] = rosterEntry;
            num++;
        }
        while (num < count);
        list.AddRange(array);
    }

    private static void AddLocalPlayers(Project project, RosterFlags flags, List<RosterEntry> entries) {
        if (project == null) {
            return;
        }
        SubsystemPlayers subsystemPlayers = project.FindSubsystem<SubsystemPlayers>(throwOnError: false);
        if (subsystemPlayers == null) {
            return;
        }
        foreach (PlayerData localPlayersDatum in subsystemPlayers.LocalPlayersData) {
            RosterEntry item = default;
            item.PlayerIndex = localPlayersDatum.PlayerIndex;
            item.Name = localPlayersDatum.Name;
            item.Class = localPlayersDatum.PlayerClass;
            item.SkinName = NetworkSkins.Sanitize(item.Class, localPlayersDatum.CharacterSkinName);
            item.Level = localPlayersDatum.Level;
            item.Flags = (byte)flags;
            item.IsPlaying = true;
            entries.Add(item);
        }
    }

    internal static void ShowHostNotice(string text) {
        Action<string> noticeSink = NoticeSink;
        if (noticeSink != null) {
            noticeSink(text);
            return;
        }
        try {
            if (IsHostOnly) {
                HostingPanelState.CaptureNotice(PlayerReports.ToOneLine(text));
            }
            ShowNoticeOnLocalPlayers(HostNoticeProject(), text);
        }
        catch (Exception ex) {
            Log.Warning($"Host notice failed: {ex.Message} (Net/Session)");
        }
    }

    private static void ShowClientNotice(string text) {
        Action<string> noticeSink = NoticeSink;
        if (noticeSink != null) {
            noticeSink(text);
            return;
        }
        try {
            ClientSession client = Client;
            if (client != null) {
                IClientWorld world = client.World;
                if (world != null && IsScreenCurrent("Game")) {
                    ShowNoticeOnLocalPlayers(world.Project, text);
                }
            }
        }
        catch (Exception ex) {
            Log.Warning($"Client notice failed: {ex.Message} (Net/Session)");
        }
    }

    private static void ShowNoticeOnLocalPlayers(Project project, string text) {
        if (project == null) {
            return;
        }
        SubsystemPlayers subsystemPlayers = project.FindSubsystem<SubsystemPlayers>(throwOnError: false);
        if (subsystemPlayers == null) {
            return;
        }
        ReadOnlyList<ComponentPlayer> componentPlayers = subsystemPlayers.ComponentPlayers;
        int i = 0;
        try {
            for (; i < componentPlayers.Count; i++)
            {
                ComponentPlayer componentPlayer = componentPlayers[i];
                PlayerData playerData = componentPlayer.PlayerData;
                if (playerData != null && playerData.IsLocal) {
                    componentPlayer.ComponentGui.DisplaySmallMessage(text, Color.White, blinking: false, playNotificationSound: false);
                }
            }
        }
        finally {
        }
    }

    public static bool RestartHostedWorld(string snapshot) {
        if (string.IsNullOrEmpty(snapshot)) {
            throw new ArgumentException("No snapshot to restart from.", "snapshotName");
        }
        if (IsRestartingHostedWorld) {
            Log.Information("Adventure restart already under way: request ignored (Net/Session)");
            return true;
        }
        if (Role != NetworkRole.Server || Server == null) {
            return false;
        }
        m_restartSnapshot = snapshot;
        Log.Information($"Adventure restart requested ({snapshot}) (Net/Session)");
        return true;
    }

    private static void UpdateRestart() {
        if (m_restartSnapshot == null) {
            return;
        }
        ServerSession server = Server;
        if (server != null) {
            string restartSnapshot = m_restartSnapshot;
            m_restartSnapshot = null;
            ServerSettings serverSettings = server.Settings.Clone();
            serverSettings.Port = server.ActualPort;
            m_restartSettings = serverSettings;
            m_restartHostOnly = IsHostOnly;
            Log.Information(string.Format("Restarting the adventure ({0}) on port {1}{2} (Net/Session)", restartSnapshot, m_restartSettings.Port, (!m_restartHostOnly) ? "" : ", host only"));
            StopServer(DisconnectReason.WorldRestarting);
            Action dialogsHider = DialogsHider;
            if (dialogsHider != null) {
                dialogsHider();
            }
            else {
                DialogsManager.HideAllDialogs();
            }
            SwitchScreen("GameLoading", GameManager.WorldInfo, restartSnapshot);
        }
    }

    private static ServerSettings TakeRestartSettings(out bool hostOnly) {
        ServerSettings restartSettings = m_restartSettings;
        hostOnly = restartSettings != null && m_restartHostOnly;
        m_restartSnapshot = null;
        m_restartSettings = null;
        m_restartHostOnly = false;
        if (restartSettings == null || Role == NetworkRole.None) {
            return restartSettings;
        }
        if (restartSettings != null) {
            Log.Warning($"Not hosting again after the restart: network role is {Role} (Net/Session)");
        }
        return null;
    }

    public static void CancelHostedRestart() {
        if (IsRestartingHostedWorld) {
            m_restartSnapshot = null;
            m_restartSettings = null;
            m_restartHostOnly = false;
            Log.Warning("Adventure restart cancelled: the world did not load (Net/Session)");
        }
    }

    public static bool ResumeHostingAfterRestart(out string error, out ClientFailure? failure) {
        bool hostOnly;
        return ResumeHostingAfterRestart(out error, out failure, out hostOnly);
    }

    public static bool ResumeHostingAfterRestart(out string error, out ClientFailure? failure, out bool hostOnly) {
        ServerSettings serverSettings = TakeRestartSettings(out hostOnly);
        failure = null;
        error = null;
        if (serverSettings == null) {
            return true;
        }
        try {
            m_isResumingRestart = true;
            try {
                if (!StartServer(serverSettings, out error, out failure)) {
                    return false;
                }
                if (hostOnly) {
                    EnterHostOnly();
                }
                return true;
            }
            catch (Exception ex) {
                StopAfterFailedResume();
                error = GetRestartHostingError(ex);
                return false;
            }
        }
        finally {
            m_isResumingRestart = false;
        }
    }

    internal static bool ResumeHostingAfterRestart(IServerWorld world, SubsystemNetwork network, string directory, out string error, Func<int> parkPlayers) {
        ServerSettings serverSettings = TakeRestartSettings(out var hostOnly);
        error = null;
        if (serverSettings == null) {
            return true;
        }
        try {
            m_isResumingRestart = true;
            try {
                if (!StartServer(serverSettings, world, network, directory, out error)) {
                    return false;
                }
                if (hostOnly) {
                    EnterHostOnly(parkPlayers);
                }
                return true;
            }
            catch (Exception ex) {
                StopAfterFailedResume();
                error = GetRestartHostingError(ex);
                return false;
            }
        }
        finally {
            m_isResumingRestart = false;
        }
    }

    private static void StopAfterFailedResume() {
        try {
            if (Role == NetworkRole.Server && Server != null) {
                StopServer(DisconnectReason.HostStopped, wait: true);
            }
        }
        catch (Exception arg) {
            Log.Error($"Stopping the server after a failed resume failed: {arg} (Net/Session)");
        }
    }

    private static string GetRestartHostingError(Exception ex) {
        Log.Error("Hosting after the restart failed: {0} (Net/Session)", ex);
        return "Hosting failed: " + ex.Message;
    }

    private static ReconnectMachine CreateReconnectMachine() {
        return new ReconnectMachine(GetBackgroundClockTime, System.Random.Shared.NextDouble);
    }

    public static JoinRequest Reconnect(JoinRequest request) {
        ArgumentNullException.ThrowIfNull(request, "request");
        JoinRequest joinRequest = new JoinRequest(request.Address, null, request.Password) {
            PlayerGuid = request.PlayerGuid,
            PlayerName = request.PlayerName,
            Kind = request.Kind,
            ViewDistance = request.ViewDistance
        };
        Connect(joinRequest);
        return joinRequest;
    }

    public static void Disconnect(DisconnectReason reason) {
        if (Role == NetworkRole.Client) {
            Client?.EndSession(SessionEnd.FromDisconnect(reason));
        }
    }

    private static void UpdateReconnect() {
        ReconnectMachine reconnects;
        if (!(reconnects = Reconnects).IsActive) {
            return;
        }
        if (reconnects.State == ReconnectState.Attempting) {
            ClientSession client = Client;
            if (client != null && client.IsAccepted) {
                reconnects.OnAccepted();
            }
        }
        if (Role != NetworkRole.None) {
            return;
        }
        SessionEnd sessionEnd = reconnects.TakeExpiredEnd();
        if (sessionEnd != null) {
            ShowEnd(sessionEnd, reconnects.Request);
            return;
        }
        JoinRequest joinRequest = reconnects.TakeAttempt();
        if (joinRequest == null) {
            return;
        }
        try {
            StartClient(joinRequest);
        }
        catch (Exception arg) {
            Log.Error($"Reconnect attempt failed to start: {arg} (Net/Session)");
            reconnects.Cancel();
            ShowEnd(reconnects.OriginalEnd, reconnects.Request);
        }
    }

    public static void BuildClientWorld(ContainerWidget gamesWidget) {
        if (Role != NetworkRole.Client) {
            return;
        }
        ClientSession client = Client;
        if (client == null || client.End != null || client.State != ClientJoinState.BuildingProject || client.Snapshot == null) {
            return;
        }
        try {
            Func<ClientSession, ContainerWidget, IClientWorld> clientWorldFactory = ClientWorldFactory;
            object clientWorld;
            if (clientWorldFactory != null) {
                clientWorld = clientWorldFactory(client, gamesWidget);
            }
            else {
                BlocksTexturesManager.SetNetworkTexture(client.SnapshotTextureBytes);
                clientWorld = ClientWorld.Create(client.Snapshot, client, gamesWidget);
            }
            IClientWorld world = (IClientWorld)clientWorld;
            client.OnWorldBuilt(world);
        }
        catch (Exception ex) {
            Log.Error($"Building the client world failed: {ex} (Net/Session)");
            BlocksTexturesManager.SetNetworkTexture(null);
            client.EndSession(SessionEnd.FromDisconnect(DisconnectReason.HostSuspended, ex.Message));
            if (client.World == null && GameManager.Project != null) {
                GameManager.DisposeProject();
            }
        }
    }

    private static bool HasScreen(string name) {
        return ScreenExists?.Invoke(name) ?? (ScreensManager.FindScreen<Screen>(name) != null);
    }

    private static bool IsScreenCurrent(string name) {
        Func<string, bool> isCurrentScreen = IsCurrentScreen;
        if (isCurrentScreen != null) {
            return isCurrentScreen(name);
        }
        if (ScreensManager.CurrentScreen != null) {
            return ScreensManager.CurrentScreen == ScreensManager.FindScreen<Screen>(name);
        }
        return false;
    }

    private static void SwitchScreen(string name, params object[] parameters) {
        Action<string, object[]> screenSwitcher = ScreenSwitcher;
        if (screenSwitcher != null) {
            screenSwitcher(name, parameters);
        }
        else {
            ScreensManager.SwitchScreen(name, parameters);
        }
    }

    private static bool IsAttachedToCurrentProject(NetworkSession current) {
        Func<NetworkSession, bool> isAttached = IsAttached;
        if (isAttached != null) {
            return isAttached(current);
        }
        if (current?.SubsystemNetwork != null) {
            Project project = GameManager.Project;
            if (project != null) {
                return current.SubsystemNetwork.Project == project;
            }
        }
        return false;
    }

    private static void TearDown(NetworkSession current) {
        if (current is ServerSession { End: var end })
        {
            StopServer(end?.Disconnect ?? DisconnectReason.HostStopped);
            return;
        }
        ClientSession clientSession = (ClientSession)current;
        try {
            clientSession.TearDown();
        }
        finally {
            Client = null;
            Role = NetworkRole.None;
        }
        ClientSession clientSession2 = clientSession;
        SessionEnd sessionEnd = GetReportedEnd(clientSession2, clientSession2.End ?? SessionEnd.FromDisconnect(DisconnectReason.Cancelled));
        Log.Information($"Client session ended: {sessionEnd} (Net/Session)");
        JoinRequest originalRequest = clientSession2.Request;
        LastServer lastServer = clientSession2.LastServer ?? Reconnects.Server;
        bool wasAccepted = clientSession2.Accept != null;
        string worldName = GetWorldName(clientSession2);
        NetworkUi.HideLeaveConfirmDialog();
        NetworkUi.HideHostAwayDialog();
        clientSession2.Notice -= ShowClientNotice;
        if (originalRequest != null && lastServer != null) {
            sessionEnd = Reconnects.OnSessionEnded(sessionEnd, originalRequest, lastServer, worldName, wasAccepted, out originalRequest);
        }
        try {
            clientSession.World?.Dispose();
        }
        catch (Exception arg) {
            Log.Error($"Client world dispose failed: {arg} (Net/Session)");
        }
        if (sessionEnd == null) {
            if (!IsScreenCurrent("GameLoading")) {
                SwitchScreen("GameLoading", originalRequest, null);
            }
        }
        else {
            ShowEnd(sessionEnd, originalRequest);
        }
    }

    private static SessionEnd GetReportedEnd(ClientSession client, SessionEnd end) {
        if (client == m_foregroundClient) {
            m_foregroundClient = null;
            if ((end.Disconnect == DisconnectReason.ConnectionLost || end.Failure == ClientFailure.NotResponding) && !(GetBackgroundClockTime() >= m_foregroundDeadline)) {
                Log.Information("{0} soon after a return from the background: reported as SuspendedTooLong (Net/Session)", end);
                return SessionEnd.FromDisconnect(DisconnectReason.SuspendedTooLong);
            }
        }
        return end;
    }

    private static void ShowEnd(SessionEnd end, JoinRequest request) {
        if (HasScreen("JoinGame") && request != null) {
            SwitchScreen("JoinGame", end, request);
        }
        else {
            SwitchScreen("Play");
        }
    }

    internal static void DispatchBackground(object eventTime) {
        OnBackground((double)eventTime);
    }

    internal static void DispatchForeground(object eventTime) {
        OnForeground((double)eventTime);
    }

    internal static void ResetForTests() {
        NetworkSession session = Session;
        ServerSession server = Server;
        if (server != null && server.State == ServerState.Running) {
            try {
                server.BeginStop();
            }
            catch (Exception) {
            }
        }
        if (session != null) {
            NetTransport transport = session.Transport;
            if (transport != null) {
                try {
                    transport.Peer.Dispose();
                }
                catch (Exception) {
                }
            }
        }
        server = Server;
        if (server != null) {
            server.Notice -= ShowHostNotice;
        }
        Server = null;
        Client = null;
        Role = NetworkRole.None;
        UpdateDyingPeers(force: true);
        MulticastLock.ResetForTests();
        m_backgroundTime = null;
        m_hostingStoppedInBackground = false;
        m_foregroundClient = null;
        m_lanBrowserFactory = null;
        m_lanAdvertiserFactory = null;
        PeerFactory = null;
        IdentityFactory = null;
        ScreenExists = null;
        ScreenSwitcher = null;
        NoticeSink = null;
        BackgroundClock = null;
        HostingStoppedSink = null;
        ClientWorldFactory = null;
        IsCurrentScreen = null;
        IsAttached = null;
        HostAwaySink = null;
        DialogsHider = null;
        HostOnlyEndSink = null;
        LanPermissionDialogSink = null;
        LanPermissionClock = null;
        CurrentScreenHasDialogs = null;
        m_backgroundClock = SleepCountingClock.CreateDefault();
        m_hostLanPermission = new LanPermissionAsker();
        LanServices.ResetAccessForTests();
        m_permissionServer = null;
        m_wasAdvertising = false;
        ChecksClientOnForeground = false;
        m_isResumingRestart = false;
        m_restartSnapshot = null;
        m_restartSettings = null;
        m_restartHostOnly = false;
        Reconnects = CreateReconnectMachine();
        IsHostOnly = false;
        TakeHostOnlyEnd();
        HostingPanelState.ResetForTests();
        GameScreen.hostingPage = null;
    }

    internal static Project HostNoticeProject() {
        object obj = Server;
        if (obj != null) {
            obj = ((ServerSession)obj).GetNoticeWorld() as GameServerWorld;
            if (obj != null) {
                return ((GameServerWorld)obj).GetNoticeProject();
            }
        }
        return GameManager.Project;
    }
}
