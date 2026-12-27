using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using Engine;
using GameEntitySystem;

namespace Game;

internal static class NetworkUi {
    private const string MissingString = "<Plchldr>";

    private static HostAwayDialog m_hostAwayDialog;

    private static Dialog m_leaveConfirmDialog;

    private static WeakReference m_joinUiClient;

    public static bool CanHostWorlds => NetworkManager.IsAvailable;

    public static string GetMenuRole(NetworkRole role) {
        return role switch {
            NetworkRole.Client => Text("NetworkUi.Client", "Client"),
            NetworkRole.Server => Text("NetworkUi.Host", "Host"),
            _ => Text("NetworkUi.NotNetworked", "Not networked"),
        };
    }

    public static string FormatPing(float ping) {
        if (!(ping > 0f) || float.IsInfinity(ping)) {
            return "-";
        }
        double num = Math.Round((double)ping * 1000.0);
        if (!(num < 1.0)) {
            return num.ToString("0", CultureInfo.InvariantCulture) + " ms";
        }
        return "<1 ms";
    }

    public static string FormatMenuAddress(IPAddress address, int port) {
        string text = port.ToString(CultureInfo.InvariantCulture);
        if (address != null) {
            return address.ToString() + ":" + text;
        }
        return FormatText(Text("NetworkUi.Port", "port {0}"), text, null);
    }

    public static string FormatPlayersCount(int count, int max) {
        string text = count.ToString(CultureInfo.InvariantCulture);
        if (max <= 0) {
            return text;
        }
        return FormatText(Text("NetworkUi.PlayersFraction", "{0} of {1}"), text, max.ToString(CultureInfo.InvariantCulture));
    }

    public static string FormatTraffic(long bytes, long packets) {
        string format = packets == 1
            ? Text("NetworkUi.TrafficOne", "{0} bytes, {1} packet")
            : Text("NetworkUi.Traffic", "{0} bytes, {1} packets");
        return FormatText(format, bytes.ToString("N0"), packets.ToString("N0"));
    }

    public static string GetTitle(SessionEnd end) {
        ArgumentNullException.ThrowIfNull(end, "end");
        if (end.Refusal == RefuseReason.ContentMismatch) {
            return Text(end.TitleKey, "Incompatible content");
        }
        return GetString(end.TitleKey) ?? Text("NetworkError.Unknown.Title", "Disconnected");
    }

    public static string GetText(SessionEnd end, JoinRequest request) {
        ArgumentNullException.ThrowIfNull(end, "end");
        if (end.Refusal == RefuseReason.ContentMismatch) {
            return Text(end.TextKey, "Enable the same mods, versions and load order as the host before joining.");
        }
        string key = end.TextKey;
        string text = end.Text ?? "";
        string second = "";
        RefuseReason valueOrDefault = end.Refusal.GetValueOrDefault();
        int result2;
        if (valueOrDefault == RefuseReason.ProtocolMismatch) {
            second = LocalIdentity.CurrentProtocolVersion.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (!int.TryParse(text, out var result) || result == LocalIdentity.CurrentProtocolVersion) {
                key = "NetworkError.ProtocolMismatch.SameVersion.Text";
            }
        }
        else if (valueOrDefault == RefuseReason.SerializationMismatch) {
            second = VersionsManager.SerializationVersion;
        }
        else if (valueOrDefault != RefuseReason.Banned && end.Disconnect != DisconnectReason.Banned) {
            if (end.Disconnect == DisconnectReason.JoinTimedOut) {
                if (text == "PlayerSetup") {
                    key = "NetworkError.JoinTimedOut.PlayerSetup.Text";
                }
            }
            else if (end.Failure.HasValue && end.Failure.GetValueOrDefault() == ClientFailure.NotResponding && request != null) {
                text = request.Address.Address.ToString();
                second = request.Address.Port.ToString(CultureInfo.InvariantCulture);
            }
        }
        else if (int.TryParse(text, out result2) && result2 > 0) {
            key = ((result2 == 1) ? "NetworkError.Banned.OneMinute.Text" : "NetworkError.Banned.Text");
        }
        else {
            key = "NetworkError.Banned.Forever.Text";
            text = "";
        }
        string text2 = GetString(key);
        if (text2 != null) {
            return FormatText(text2, text, second);
        }
        string format = Text("NetworkError.Unknown.Text", "{0}");
        string text3 = end.Name;
        if (!string.IsNullOrEmpty(end.Text)) {
            text3 = text3 + ": " + end.Text;
        }
        return FormatText(format, text3, null);
    }

    public static string GetHostErrorTitleKey(ClientFailure? failure) {
        if (failure != ClientFailure.PortInUse) {
            return "NetworkError.HostFailed.Title";
        }
        return "NetworkError.PortInUse.Title";
    }

    public static string GetHostErrorTitle(ClientFailure? failure) {
        return GetString(GetHostErrorTitleKey(failure)) ?? "Cannot host";
    }

    public static string GetHostErrorText(ClientFailure? failure, string details) {
        if (failure == ClientFailure.PortInUse) {
            return FormatText(Text("NetworkError.PortInUse.Text", "Ports {0} to {1} are in use by other programs."), 40200.ToString(CultureInfo.InvariantCulture), 40209.ToString(CultureInfo.InvariantCulture));
        }
        return details ?? Text("NetworkUi.HostingFailed", "Hosting failed.");
    }

    internal static string FormatText(string format, string first, string second) {
        if (format == null) {
            return string.Empty;
        }
        string text;
        try {
            text = string.Format(CultureInfo.InvariantCulture, format, first ?? string.Empty, second ?? string.Empty);
        }
        catch (FormatException) {
            text = format;
        }
        return text.Replace(" ()", "").Replace("()", "").Trim();
    }

    public static string GetString(string key) {
        string text = LanguageControl.Get(out bool found, "Strings", key);
        return found && text != MissingString ? text : null;
    }

    public static string Text(string key, string fallback) {
        return GetString(key) ?? fallback;
    }

    public static string GetHostAwayTitle() {
        return Text("NetworkUi.HostAwayTitle", "The host is away");
    }

    public static string GetHostAwayText(int seconds) {
        return FormatText(Text("NetworkUi.HostAwayText", "Waiting for the host to return ({0} sec)..."), Math.Max(seconds, 0).ToString(CultureInfo.InvariantCulture), null);
    }

    public static string GetLocalNetworkOffTitle() =>
        Text("NetworkUi.LocalNetworkOff", "Local Network access is off");

    public static string GetLocalNetworkOffText() => GetLocalNetworkOffText(OperatingSystem.IsAndroid());

    public static string GetLocalNetworkOffText(bool android) => android
        ? Text("NetworkUi.LocalNetworkOffDetailAndroid", "Survivalcraft needs it to find and join games on your network and to let others join yours. Allow it in App info, Permissions, Nearby devices.")
        : Text("NetworkUi.LocalNetworkOffDetail", "Survivalcraft needs it to find and join games on your network and to let others join yours. Allow it in Settings.");

    public static void ShowLocalNetworkOff(ContainerWidget parent, Action cancel) =>
        DialogsManager.ShowDialog(parent, CreateLocalNetworkOffDialog(GetLocalNetworkOffText(), cancel));

    internal static MessageDialog CreateLocalNetworkOffDialog() =>
        CreateLocalNetworkOffDialog(GetLocalNetworkOffText(), null);

    internal static MessageDialog CreateLocalNetworkOffDialog(string detail, Action cancel) {
        var dialog = new MessageDialog(GetLocalNetworkOffTitle(), detail,
            Text("NetworkUi.OpenSettings", "Settings"), Text("NetworkUi.NotNow", "Not Now"), button => {
                if (button == MessageDialogButton.Button1)
                    LanServices.OpenPermissionSettings();
                else
                    cancel?.Invoke();
            });
        foreach (string name in new[] { "MessageDialog.Button1", "MessageDialog.Button2" })
            dialog.Children.Find<ButtonWidget>(name).Size = new Vector2(200, 60);
        return dialog;
    }

    public static void ShowError(ContainerWidget parent, SessionEnd end, JoinRequest request, Action retry, Action cancel) {
        if (end.Failure == ClientFailure.TrialNotAllowed) {
            ShowTrialNotAllowed(parent, null);
            return;
        }
        bool canRetry = retry != null && CanRetry(end);
        DialogsManager.ShowDialog(parent, new MessageDialog(GetTitle(end), GetText(end, request), canRetry ? "Retry" : "OK", canRetry ? "Cancel" : null, (MessageDialogButton button) => {
            if (canRetry && button == MessageDialogButton.Button1) {
                retry();
            }
            else {
                cancel?.Invoke();
            }
        }));
    }

    public static bool CanRetry(SessionEnd end) {
        if (end.Disconnect.HasValue) {
            switch (end.Disconnect.Value) {
            case DisconnectReason.HostStopped:
            case DisconnectReason.HostSuspended:
            case DisconnectReason.WorldRestarting:
            case DisconnectReason.ServerRestarting:
            case DisconnectReason.ConnectionLost:
            case DisconnectReason.JoinTimedOut:
            case DisconnectReason.SuspendedTooLong:
            case DisconnectReason.ContentTransferFailed:
                return true;
            default:
                return false;
            }
        }
        if (end.Refusal.HasValue) {
            RefuseReason value = end.Refusal.Value;
            if (value == RefuseReason.ServerRestarted || value - 11 <= RefuseReason.SerializationMismatch || value == RefuseReason.HostAway) {
                return true;
            }
            return false;
        }
        if (end.Failure != ClientFailure.NotResponding) {
            return end.Failure == ClientFailure.DifferentServer;
        }
        return true;
    }

    public static void AskPassword(ContainerWidget parent, Action<string> handler) {
        parent.Input.EnterText(parent, "Server Password", "", 32, passwordMode: true, handler);
    }

    public static ServerSettings GetStartNowSettings(ServerSettings settings) {
        ServerSettings serverSettings = settings.Clone();
        serverSettings.HostOnStart = true;
        serverSettings.HostOnly = false;
        return serverSettings;
    }

    public static ServerSettings GetStartNowFailedSettings(ServerSettings settings, ServerSettings original) {
        ServerSettings serverSettings = settings.Clone();
        serverSettings.HostOnStart = original.HostOnStart;
        serverSettings.HostOnly = original.HostOnly;
        return serverSettings;
    }

    internal static void ShowPlayerActions(ContainerWidget parent, int index, string name) {
        DialogsManager.ShowDialog(parent, new ListSelectionDialog("Player Actions", new[] { "Report" },
            60f, item => (string)item, _ => ChooseReport(parent, index, name)));
    }

    private static void ChooseReport(ContainerWidget parent, int index, string name) {
        var client = NetworkManager.Client;
        if (client == null)
            return;
        if (client.HasReported(index)) {
            DialogsManager.ShowDialog(parent, new MessageDialog("Report Player",
                $"You already reported {name}.", "OK", null, null));
            return;
        }
        DialogsManager.ShowDialog(parent, new ListSelectionDialog("Report Player", PlayerReports.Categories,
            60f, item => PlayerReports.GetName((ReportCategory)item), item => {
                var category = (ReportCategory)item;
                DialogsManager.ShowDialog(parent, new MessageDialog(PlayerReports.GetConfirmText(name, category),
                    null, LanguageControl.Yes ?? "Yes", LanguageControl.No ?? "No", button => {
                        if (button == MessageDialogButton.Button1 && client == NetworkManager.Client &&
                            client.SendReport(index, category))
                            DialogsManager.ShowDialog(parent, new MessageDialog("Report Player",
                                "Report sent to the host.", "OK", null, null));
                    }));
            }));
    }

    private static WorldSettings GetRunningWorldSettings() =>
        GameManager.Project?.FindSubsystem<SubsystemGameInfo>(throwOnError: false)?.WorldSettings;

    public static ServerSettings LoadWorldSettings(string directory) {
        return ServerSettings.LoadFromWorld(directory) ?? new ServerSettings();
    }

    public static ServerSettings WithListenPort(ServerSettings settings) {
        ServerSettings serverSettings = settings.Clone();
        serverSettings.Port = 40200;
        return serverSettings;
    }

    public static bool IsAppliedButNotSaved(string error, ServerSettings before, ServerSettings after) {
        if (error != null) {
            return after != before;
        }
        return false;
    }

    public static List<NetworkClient> GetConnectedClients() {
        List<NetworkClient> list = new List<NetworkClient>();
        ServerSession server = NetworkManager.Server;
        if (server != null) {
            foreach (NetworkClient client in server.Clients) {
                if (client.State != ServerJoinState.Leaving) {
                    list.Add(client);
                }
            }
        }
        return list;
    }

    public static List<RosterEntry> GetPlayerList() {
        List<RosterEntry> list = new List<RosterEntry>();
        NetworkManager.GetPlayerList(list);
        return list;
    }

    public static string GetPlayersTitle(int count) {
        return FormatText(Text("NetworkUi.Players", "Players ({0})"), count.ToString(CultureInfo.InvariantCulture), null);
    }

    public static string GetPlayersOfTitle(int count, int max) {
        return FormatText(Text("NetworkUi.PlayersOf", "Players ({0} of {1})"), count.ToString(CultureInfo.InvariantCulture), max.ToString(CultureInfo.InvariantCulture));
    }

    public static int GetSessionMaxPlayers() {
        if (NetworkManager.Role != NetworkRole.Server) {
            if (NetworkManager.Role != NetworkRole.Client) {
                return 0;
            }
        }
        else {
            ServerSession server = NetworkManager.Server;
            if (server != null) {
                return server.MaxPlayers;
            }
        }
        if (NetworkManager.Role != NetworkRole.Client) {
            return 0;
        }
        return (NetworkManager.Client?.Info?.MaxPlayers).GetValueOrDefault();
    }

    public static int GetPlayersOnline() {
        if (NetworkManager.Role != NetworkRole.Server) {
            return 0;
        }
        ServerSession server = NetworkManager.Server;
        if (server == null) {
            return 0;
        }
        return server.PlayersCount - server.Clients.Count + GetConnectedClients().Count;
    }

    public static string GetStopHostingQuestion() {
        return GetStopHostingText(GetConnectedClients().Count);
    }

    public static string GetStopHostingText(int count) {
        if (count > 0) {
            if (count != 1) {
                return FormatText(Text("NetworkUi.StopHostingMany", "{0} players will be disconnected."), count.ToString(CultureInfo.InvariantCulture), null);
            }
            return Text("NetworkUi.StopHostingOne", "1 player will be disconnected.");
        }
        return null;
    }

    public static bool ShouldCloseAfterRestart(bool hostOnly, bool hosting, bool restarted) {
        if (hostOnly) {
            if (hosting) {
                return !restarted;
            }
            return true;
        }
        return false;
    }

    public static bool IsHostedWorld(ServerSettings settings, bool canHost) {
        if (canHost && settings != null) {
            return settings.HostOnStart;
        }
        return false;
    }

    public static string GetNetworkButtonText(ServerSettings settings) {
        if (settings == null || !settings.HostOnStart) {
            return Text("NetworkUi.NotHosted", "Not hosted");
        }
        return Text("NetworkUi.Hosted", "Hosted");
    }

    public static string SaveWorldSettings(ServerSettings settings, string directory) {
        try {
            settings.SaveToWorld(directory);
        }
        catch (Exception ex) {
            return "The settings could not be saved: " + ex.Message;
        }
        return null;
    }

    public static void UpdateHostAwayDialog(ContainerWidget parent, ClientSession client) {
        if (m_hostAwayDialog != null) {
            if (parent != null && m_hostAwayDialog.ParentWidget == parent) {
                return;
            }
            if (m_hostAwayDialog.ParentWidget != null) {
                HideHostAwayDialog();
            }
            else {
                m_hostAwayDialog = null;
            }
        }
        if (parent != null) {
            m_hostAwayDialog = new HostAwayDialog(() => GetHostAwayText(client.HostAwaySecondsLeft));
            DialogsManager.ShowDialog(parent, m_hostAwayDialog);
        }
    }

    public static void HideHostAwayDialog() {
        HostAwayDialog hostAwayDialog = m_hostAwayDialog;
        m_hostAwayDialog = null;
        if (hostAwayDialog != null && hostAwayDialog.ParentWidget != null) {
            DialogsManager.HideDialog(hostAwayDialog);
        }
    }

    public static void ConfirmLeave(ContainerWidget parent) {
        ClientSession client = NetworkManager.Client;
        if (client == null || m_leaveConfirmDialog != null) {
            return;
        }
        ShowLeaveConfirmDialog(parent, new MessageDialog(Text("NetworkUi.LeaveConfirmTitle", "Leave game?"), null, LanguageControl.Yes ?? "Yes", LanguageControl.No ?? "No", (MessageDialogButton result) => {
            m_leaveConfirmDialog = null;
            if (result == MessageDialogButton.Button1 && client == NetworkManager.Client) {
                NetworkManager.Leave();
            }
        }));
    }

    private static void ShowLeaveConfirmDialog(ContainerWidget parent, Dialog dialog) {
        HideLeaveConfirmDialog();
        m_leaveConfirmDialog = dialog;
        DialogsManager.ShowDialog(parent, dialog);
    }

    public static void HideLeaveConfirmDialog() {
        Dialog leaveConfirmDialog = m_leaveConfirmDialog;
        m_leaveConfirmDialog = null;
        if (leaveConfirmDialog != null) {
            DialogsManager.HideDialog(leaveConfirmDialog);
        }
    }

    public static void UpdateClientJoin(ContainerWidget parent) {
        if (NetworkManager.Role != NetworkRole.Client) {
            return;
        }
        ClientSession client = NetworkManager.Client;
        if (client != null && (m_joinUiClient == null || m_joinUiClient.Target != client)) {
            switch (NetworkManager.ClientJoinStep) {
            default:
                return;
            case ClientJoinUiStep.SetupPlayer: {
                PlayerData playerData = new PlayerData(client.World.Project, isLocal: true);
                FullScreenDialog.Show(parent, new PlayerDialog(PlayerDialog.Mode.Initial, playerData));
                break;
            }
            case ClientJoinUiStep.Joining:
                FullScreenDialog.Show(parent, new JoinProgressDialog());
                break;
            case ClientJoinUiStep.Playing:
                break;
            }
            m_joinUiClient = new WeakReference(client);
        }
    }

    public static void ShowTrialNotAllowed(ContainerWidget parent, Action cancel) {
        SessionEnd end = SessionEnd.FromFailure(ClientFailure.TrialNotAllowed);
        MessageDialog messageDialog = new MessageDialog(GetTitle(end), GetText(end, null), "Buy", "Cancel", (MessageDialogButton _) => {
            cancel?.Invoke();
            if (_ == MessageDialogButton.Button1) {
                MarketplaceManager.ShowMarketplace();
            }
        });
        BevelledButtonWidget bevelledButtonWidget = messageDialog.Children.Find<BevelledButtonWidget>("MessageDialog.Button1");
        bevelledButtonWidget.BevelColor = new Color(4280522290u);
        bevelledButtonWidget.CenterColor = new Color(4280522290u);
        DialogsManager.ShowDialog(parent, messageDialog);
    }

    public static bool StopsTrial() {
        if (!MarketplaceManager.IsTrialMode) {
            return false;
        }
        ScreensManager.SwitchScreen("MainMenu", new object[0]);
        ShowTrialNotAllowed(null, null);
        return true;
    }

    public static void AddGameMenuActions(List<Tuple<string, Action>> actions, ContainerWidget parent) {
        if (!CanHostWorlds) {
            return;
        }
        switch (NetworkManager.Role) {
        case NetworkRole.None:
            if (GameManager.Project != null && GameManager.WorldInfo != null) {
                actions.Add(new Tuple<string, Action>(Text("NetworkUi.Settings", "Network Settings"), () => {
                    OpenToNetwork(parent);
                }));
            }
            break;
        case NetworkRole.Server:
            if (NetworkManager.Server != null) {
                actions.Add(new Tuple<string, Action>(Text("NetworkUi.Settings", "Network Settings"), () => {
                    ShowHostSettings(parent);
                }));
            }
            break;
        }
    }

    private static void OpenToNetwork(ContainerWidget parent) {
        ContainerWidget parent2 = parent;
        if (MarketplaceManager.IsTrialMode) {
            ShowTrialNotAllowed(parent, null);
        }
        else {
            if (NetworkManager.Role != NetworkRole.None || GameManager.WorldInfo == null || GameManager.Project == null) {
                return;
            }
            Project project = GameManager.Project;
            string directory = GameManager.WorldInfo.DirectoryName;
            ServerSettings original = ServerSettings.LoadFromWorld(directory) ?? new ServerSettings();
            FullScreenDialog.Open(parent2, new HostGameDialog(HostGameDialog.Mode.StartNow, original, GetRunningWorldSettings(), directory, delegate(ServerSettings settings, out ClientFailure? failure) {
                failure = null;
                if (project != GameManager.Project || NetworkManager.Session != null || NetworkManager.Reconnects.IsActive) {
                    return (string)null;
                }
                if (!settings.HostOnStart) {
                    return SaveWorldSettings(settings, directory);
                }
                string text = StartHosting(GetStartNowSettings(settings), out failure);
                if (text == null) {
                    return (string)null;
                }
                string text2 = SaveWorldSettings(GetStartNowFailedSettings(settings, original), directory);
                if (text2 != null) {
                    Log.Warning(text2);
                }
                return text;
            }));
        }
    }

    private static string StartHosting(ServerSettings settings, out ClientFailure? failure) {
        failure = null;
        if (NetworkManager.Role == NetworkRole.None) {
            if (GameManager.Project == null) {
                return "No world is loaded.";
            }
            try {
                ServerSettings serverSettings = settings.Clone();
                serverSettings.Port = 40200;
                string error;
                return NetworkManager.StartServer(serverSettings, out error, out failure) ? null : GetHostErrorText(failure, error);
            }
            catch (Exception ex) {
                Log.Error($"Hosting failed. Reason: {ex}");
                return "Hosting failed: " + ex.Message;
            }
        }
        return "Already in a network game.";
    }

    public static void HostOnStart(WorldInfo world, ContainerWidget parent) {
        if (!CanHostWorlds || world == null || NetworkManager.Role != NetworkRole.None || GameManager.Project == null) {
            return;
        }
        ServerSettings serverSettings = ServerSettings.LoadFromWorld(world.DirectoryName);
        if (serverSettings == null || !serverSettings.HostOnStart) {
            return;
        }
        string text = StartHosting(serverSettings, out var failure);
        if (text == null) {
            if (serverSettings.HostOnly) {
                text = TryEnterHostOnly();
                if (text != null) {
                    if (NetworkManager.Role != NetworkRole.Server || NetworkManager.Server == null) {
                        goto IL_0090;
                    }
                    NetworkManager.StopServer(DisconnectReason.HostStopped, wait: true);
                }
            }
            if (text == null) {
                return;
            }
            if (serverSettings.HostOnly) {
                goto IL_0090;
            }
        }
        DialogsManager.ShowDialog(parent, new MessageDialog(GetHostErrorTitle(failure), text, "OK", null, null));
        return;
        IL_0090:
        CloseHostedWorld(GetHostErrorTitle(failure), text);
    }

    private static string TryEnterHostOnly() {
        try {
            NetworkManager.EnterHostOnly();
            return null;
        }
        catch (Exception ex) {
            Log.Error($"Hosting without a player failed. Reason: {ex}");
            return "Hosting without a player failed: " + ex.Message;
        }
    }

    internal static void CloseHostedWorld(string title, string error) {
        FullScreenDialog.CloseAll(ScreensManager.FindScreen<Screen>("Game"));
        GameManager.SaveProject(waitForCompletion: true, showErrorDialog: true);
        GameManager.DisposeProject();
        ScreensManager.SwitchScreen("MainMenu");
        if (!string.IsNullOrEmpty(error)) {
            DialogsManager.ShowDialog(ScreensManager.FindScreen<Screen>("MainMenu"), new MessageDialog(title, error, "OK", null, null));
        }
    }

    public static HostOnlyEndAction GetHostOnlyEndAction(DisconnectReason reason, bool hostOnly, bool worldOpen) {
        if (reason == DisconnectReason.WorldRestarting) {
            return HostOnlyEndAction.Restart;
        }
        if (!hostOnly) {
            return HostOnlyEndAction.ContinueSinglePlayer;
        }
        if (reason != DisconnectReason.HostSuspended) {
            return HostOnlyEndAction.CloseWorld;
        }
        if (!worldOpen) {
            return HostOnlyEndAction.StayPaused;
        }
        return HostOnlyEndAction.CloseWorld;
    }

    public static string GetHostOnlyEndText(DisconnectReason reason) {
        if (reason != DisconnectReason.HostSuspended) {
            return "Hosting stopped, so the world was closed.";
        }
        return "Survivalcraft was in the background for too long while players were connected, so hosting stopped and the world was closed.";
    }

    public static void CloseHostOnlyWorld(DisconnectReason reason) {
        Log.Information($"Closing the host-only world: hosting ended ({reason}) (Net/Session)");
        CloseHostedWorld(Text("NetworkUi.HostingStopped", "Hosting stopped"), GetHostOnlyEndText(reason));
    }

    public static bool IsHostedLoad(WorldInfo world) {
        if (!CanHostWorlds || world == null) {
            return false;
        }
        if (NetworkManager.IsRestartingHostedWorld) {
            return false;
        }
        return ServerSettings.LoadFromWorld(world.DirectoryName)?.HostOnStart ?? false;
    }

    public static void ShowAdminResult(ContainerWidget parent, string title, AdminResult result) {
        if (result != null && !result.Success) {
            DialogsManager.ShowDialog(parent, new MessageDialog(title, result.Text, "OK", null, null));
        }
    }

    internal static string GetBanConfirmText(string name, int? minutes) =>
        GetBanConfirmTitle(name, minutes.HasValue, minutes.GetValueOrDefault());

    internal static void ConfirmUnban(ContainerWidget parent, Guid guid, string name, Action done) {
        var server = NetworkManager.Server;
        DialogsManager.ShowDialog(parent, new MessageDialog(Text("NetworkUi.UnbanPlayer", "Unban Player"), FormatText(Text("NetworkUi.UnbanPrompt", "Unban {0}?"), name, null), LanguageControl.Yes ?? "Yes", LanguageControl.No ?? "No", button =>
        {
            if (button != MessageDialogButton.Button1 || server == null || server != NetworkManager.Server)
                return;
            var result = AdminCommands.Execute(server.Admin, CommandSource.Host, AdminCommands.UnbanLine(guid));
            if (result.Success)
                done?.Invoke();
            else
                DialogsManager.ShowDialog(parent, new MessageDialog(Text("NetworkUi.UnbanPlayer", "Unban Player"), result.Text, "OK", null, null));
        }));
    }

    public static string GetBanConfirmTitle(string playerName, bool banned, int minutes) {
        if (!banned) {
            return "Ban " + playerName + " forever?";
        }
        return minutes switch {
            60 => "Ban " + playerName + " for 1 hour?",
            1440 => "Ban " + playerName + " for 1 day?",
            _ => $"Ban {playerName} for {minutes} minutes?",
        };
    }

    public static Dialog CreateLocalNetworkOffDialog(Action cancel) =>
        CreateLocalNetworkOffDialog(GetLocalNetworkOffText(), cancel);

    public static void StopHostOnly() {
        if (NetworkManager.Role == NetworkRole.Server && NetworkManager.Server != null) {
            NetworkManager.StopServer(DisconnectReason.HostStopped, wait: true);
            NetworkManager.TakeHostOnlyEnd();
        }
        CloseHostedWorld(null, null);
    }

    public static void ConfirmStopHostOnly(ContainerWidget parent) {
        string stopHostingQuestion = GetStopHostingQuestion();
        if (string.IsNullOrEmpty(stopHostingQuestion)) {
            StopHostOnly();
            return;
        }
        DialogsManager.ShowDialog(parent, new MessageDialog(Text("NetworkUi.StopHostingPrompt", "Stop hosting?"), stopHostingQuestion, LanguageControl.Yes ?? "Yes", LanguageControl.No ?? "No", (MessageDialogButton result) => {
            if (result == MessageDialogButton.Button1) {
                StopHostOnly();
            }
        }));
    }

    public static void ShowHostingStopped() {
        DialogsManager.ShowDialog(null, new MessageDialog(Text("NetworkUi.HostingStopped", "Hosting stopped"), "Survivalcraft was in the background for too long, so the world was closed to the network. Open it to the network again from the game menu.", "OK", null, null));
    }

    internal static void ShowHostSettings(ContainerWidget parent) {
        ServerSession server = NetworkManager.Server;
        if (NetworkManager.Role != NetworkRole.Server || server == null) {
            return;
        }
        FullScreenDialog.Open(parent, new HostGameDialog(HostGameDialog.Mode.Hosting, server.Settings, GetRunningWorldSettings(), GameManager.WorldInfo?.DirectoryName, delegate(ServerSettings settings, out ClientFailure? failure) {
            failure = null;
            ServerSession serverSession = server;
            ServerSession server2 = NetworkManager.Server;
            if (serverSession != ((server2 != null && server2.State == ServerState.Running) ? NetworkManager.Server : null)) {
                return Text("NetworkUi.ServerNotRunning", "The server is not running.");
            }
            if (!settings.HostOnStart && !NetworkManager.IsHostOnly) {
                StopHostingAndSave(parent, settings, server.WorldDirectory);
                return (string)null;
            }
            ServerSettings settings2 = server.Settings;
            string text = server.ApplySettings(settings);
            if (text != null && server.Settings != settings2) {
                DialogsManager.ShowDialog(parent, new MessageDialog(Text("NetworkUi.Settings", "Network Settings"), text, "OK", null, null));
                return (string)null;
            }
            return text;
        }));
    }

    private static void StopHostingAndSave(ContainerWidget parent, ServerSettings settings, string directory) {
        StopHosting();
        if (directory != null) {
            ServerSettings serverSettings = settings.Clone();
            ServerSettings serverSettings2 = ServerSettings.LoadFromWorld(directory);
            if (serverSettings2 != null) {
                serverSettings.Port = serverSettings2.Port;
            }
            string text = SaveWorldSettings(serverSettings, directory);
            if (text != null) {
                DialogsManager.ShowDialog(parent, new MessageDialog(Text("NetworkUi.Settings", "Network Settings"), text, "OK", null, null));
            }
        }
    }

    private static void StopHosting() {
        if (NetworkManager.Role == NetworkRole.Server) {
            NetworkManager.StopServer();
            NetworkManager.ShowHostNotice(Text("NetworkUi.HostingStopped", "Hosting stopped"));
        }
    }
}
