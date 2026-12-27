using System;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Xml.Linq;
using Engine;

namespace Game;

public class HostGameDialog : FullScreenDialog {
    public enum Mode {
        StartNow,
        WorldSettings,
        Hosting
    }

    public delegate string ConfirmHandler(ServerSettings settings, out ClientFailure? failure);

    private readonly ConfirmHandler m_handler;

    private readonly string m_directory;

    private readonly ButtonWidget m_internetButton;
    private readonly LabelWidget m_internetLabel;
    private readonly Widget m_internetStatusArea;
    private readonly ButtonWidget m_friendlyFireButton;
    private readonly Widget m_friendlyFireRow;
    private readonly ButtonWidget m_explosivesButton;
    private readonly ButtonWidget m_lavaButton;
    private readonly SliderWidget m_signMessagesSlider;
    private readonly WorldSettings m_worldSettings;
    private bool m_isFriendlyFireEnabled;
    private ServerSettings m_settings;

    private readonly TextBoxWidget m_passwordWidget;

    private readonly SliderWidget m_maxPlayersSlider;

    private readonly SliderWidget m_viewDistanceSlider;

    private readonly BevelledButtonWidget m_lanButton;

    private readonly BevelledButtonWidget m_cheatChecksButton;

    private readonly BevelledButtonWidget m_openButton;

    private readonly CheckboxWidget m_hostOnlyCheckbox;

    private readonly Widget m_openRow;

    private readonly Widget m_hostOnlyRow;

    private readonly Widget[] m_rows;

    private readonly BevelledButtonWidget m_bannedButton;

    private readonly Widget m_bannedRow;

    private readonly LabelWidget m_addressLabel;

    private readonly BevelledButtonWidget m_backButton;

    private IPAddress m_address;

    private readonly int[] m_viewDistanceChoices;

    private string m_initialKey;

    private ServerSettings m_initialSettings;

    private MessageDialog m_stopDialog;

    private double m_nextRefreshTime = double.NegativeInfinity;

    private readonly Mode m_mode;

    private int m_banCount;

    private readonly bool m_showOpenSwitch;

    private readonly bool m_showHostOnly;

    private readonly bool m_initialOpen;

    private bool m_stopDialogJustClosed;

    private int m_stopDialogClosedFrame;

    public bool IsOpenToNetwork {
        get {
            if (m_showOpenSwitch) {
                return m_settings.HostOnStart;
            }
            return true;
        }
        set {
            if (m_showOpenSwitch) {
                m_settings.HostOnStart = value;
            }
            UpdateControls();
        }
    }

    private ServerSession Server {
        get {
            if (m_mode != Mode.Hosting || NetworkManager.Role != NetworkRole.Server) {
                return null;
            }
            return NetworkManager.Server;
        }
    }

    public int MinMaxPlayers {
        get {
            int val = 0;
            if (Server != null) {
                val = Server.PlayersCount - Enumerable.Count(Server.Clients, (NetworkClient client) => client.State == ServerJoinState.Leaving);
            }
            return Math.Max(2, Math.Min(val, MaxPlayersLimit));
        }
    }

    public static int MaxPlayersLimit => Math.Min(32, NetworkTuning.MaxPlayersHost);

    public static bool ShowsOpenSwitch(Mode mode, bool hostOnly) {
        return !((mode == Mode.Hosting) & hostOnly);
    }

    public static bool ShowsHostOnlyCheckbox(Mode mode) {
        return mode == Mode.WorldSettings;
    }

    public static bool GetInitialOpen(Mode mode, ServerSettings settings) {
        return mode switch {
            Mode.Hosting => true,
            Mode.StartNow => false,
            _ => settings.HostOnStart,
        };
    }

    public static ServerSettings GetSwitchedOff(ServerSettings settings) {
        ServerSettings serverSettings = settings.Clone();
        serverSettings.HostOnStart = false;
        serverSettings.HostOnly = false;
        return serverSettings;
    }

    public static bool StopsHosting(Mode mode, bool hasSwitch, bool open) {
        if ((mode == Mode.Hosting) & hasSwitch) {
            return !open;
        }
        return false;
    }

    public static bool AppliesUnchanged(Mode mode, bool changed, bool open) {
        return (mode == Mode.StartNow && !changed) & open;
    }

    public static ServerSettings ParseFields(ServerSettings settings, string password, out string error) {
        ServerSettings serverSettings = settings.Clone();
        serverSettings.Password = password ?? string.Empty;
        error = serverSettings.Validate();
        if (error != null) {
            return null;
        }
        return serverSettings;
    }

    internal static string GetBanLeft(BanEntry ban, DateTime now) => ban.GetRemainingMinutes(now) switch {
        null => NetworkUi.Text("NetworkUi.ForeverBan", "forever"),
        1 => NetworkUi.Text("NetworkUi.MinuteBan", "1 minute remaining"),
        int minutes => string.Format(NetworkUi.Text("NetworkUi.MinutesBan", "{0} minutes remaining"), minutes)
    };

    public static string GetBanRow(BanEntry entry, DateTime now) {
        return entry.Name + " (" + GetBanLeft(entry, now) + ")";
    }

    public static string GetAddressText(IPAddress address, int port) {
        if (address == null) {
            return "Not found";
        }
        return NetworkUi.FormatMenuAddress(address, port);
    }

    internal static string GetSettingsKey(ServerSettings settings) {
        if (settings == null) {
            return null;
        }
        XElement xElement = new XElement("Settings");
        settings.Save(xElement);
        return xElement.ToString(SaveOptions.DisableFormatting);
    }

    public HostGameDialog(Mode mode, ServerSettings settings, string directory, ConfirmHandler handler)
        : this(mode, settings, null, directory, handler) { }

    public HostGameDialog(Mode mode, ServerSettings settings, WorldSettings world, string directory, ConfirmHandler handler) {
        ArgumentNullException.ThrowIfNull(settings, "settings");
        ArgumentNullException.ThrowIfNull(handler, "handler");
        XElement node = ContentManager.Get<XElement>("Dialogs/HostGameDialog");
        LoadContents(this, node);
        m_passwordWidget = Children.Find<TextBoxWidget>("HostGameDialog.Password");
        m_maxPlayersSlider = Children.Find<SliderWidget>("HostGameDialog.MaxPlayersSlider");
        m_viewDistanceSlider = Children.Find<SliderWidget>("HostGameDialog.ViewDistanceSlider");
        m_internetButton = Children.Find<ButtonWidget>("HostGameDialog.InternetButton");
        m_internetLabel = Children.Find<LabelWidget>("HostGameDialog.InternetStatus");
        m_internetStatusArea = Children.Find<Widget>("HostGameDialog.InternetStatusArea");
        m_friendlyFireButton = Children.Find<ButtonWidget>("HostGameDialog.FriendlyFireButton");
        m_friendlyFireRow = Children.Find<Widget>("HostGameDialog.FriendlyFireRow");
        m_explosivesButton = Children.Find<ButtonWidget>("HostGameDialog.ExplosivesButton");
        m_lavaButton = Children.Find<ButtonWidget>("HostGameDialog.LavaButton");
        m_signMessagesSlider = Children.Find<SliderWidget>("HostGameDialog.SignMessagesSlider");
        m_worldSettings = world;
        m_isFriendlyFireEnabled = world?.IsFriendlyFireEnabled ?? true;
        m_lanButton = Children.Find<BevelledButtonWidget>("HostGameDialog.LanButton");
        m_cheatChecksButton = Children.Find<BevelledButtonWidget>("HostGameDialog.CheatChecksButton");
        m_openButton = Children.Find<BevelledButtonWidget>("HostGameDialog.OpenToNetworkButton");
        m_hostOnlyCheckbox = Children.Find<CheckboxWidget>("HostGameDialog.HostOnlyCheckbox");
        m_openRow = Children.Find<Widget>("HostGameDialog.OpenToNetworkRow");
        m_hostOnlyRow = Children.Find<Widget>("HostGameDialog.HostOnlyRow");
        m_rows = new[] { "AddressRow", "PasswordRow", "MaxPlayersRow", "ExplosivesRow", "LavaRow", "SignMessagesRow", "ViewDistanceRow", "LanRow", "InternetRow", "CheatChecksRow" }.Select((string name) => Children.Find<Widget>("HostGameDialog." + name)).ToArray();
        m_bannedButton = Children.Find<BevelledButtonWidget>("HostGameDialog.BannedButton");
        m_bannedRow = Children.Find<Widget>("HostGameDialog.BannedRow");
        m_addressLabel = Children.Find<LabelWidget>("HostGameDialog.Address");
        m_backButton = Children.Find<BevelledButtonWidget>("TopBar.Back");
        m_mode = mode;
        m_directory = directory;
        m_handler = handler;
        m_settings = settings.Clone();
        m_initialOpen = settings.HostOnStart;
        m_showOpenSwitch = ShowsOpenSwitch(mode, NetworkManager.IsHostOnly);
        m_showHostOnly = ShowsHostOnlyCheckbox(mode);
        if (m_showOpenSwitch) {
            m_settings.HostOnStart = GetInitialOpen(mode, m_settings);
        }
        m_settings.MaxPlayers = Math.Min(m_settings.MaxPlayers, MaxPlayersLimit);
        m_viewDistanceChoices = ServerSettings.GetJoinedViewDistanceChoices(NetworkTuning.MaxTerrainRadius);
        if (!m_viewDistanceChoices.Contains(m_settings.MaxJoinedViewDistance)) {
            m_settings.MaxJoinedViewDistance = 128;
        }
        m_maxPlayersSlider.MinValue = 2f;
        m_maxPlayersSlider.MaxValue = MaxPlayersLimit;
        m_maxPlayersSlider.Value = m_settings.MaxPlayers;
        m_signMessagesSlider.MinValue = 0;
        m_signMessagesSlider.MaxValue = ServerSettings.SignMessageRangeChoices.Length - 1;
        m_signMessagesSlider.Value = Array.IndexOf(ServerSettings.SignMessageRangeChoices, m_settings.SignMessageRange);
        m_viewDistanceSlider.MinValue = 0f;
        m_viewDistanceSlider.MaxValue = m_viewDistanceChoices.Length - 1;
        m_viewDistanceSlider.Value = Math.Max(0, Array.IndexOf(m_viewDistanceChoices, m_settings.MaxJoinedViewDistance));
        Children.Find<LabelWidget>("TopBar.Label").Text = NetworkUi.Text("NetworkUi.HostSettingsTitle", "Network Settings");
        m_passwordWidget.Text = m_settings.Password ?? "";
        try {
            m_address = LocalAddresses.GetIPv4Addresses().FirstOrDefault();
        }
        catch (Exception) {
            m_address = null;
        }
        RefreshCounts();
        UpdateControls();
        m_initialSettings = m_settings.Clone();
        m_initialKey = GetSettingsKey(CurrentSettings());
    }

    private void Apply(ServerSettings settings) {
        bool previous = m_worldSettings?.IsFriendlyFireEnabled ?? true;
        if (m_worldSettings != null)
            m_worldSettings.IsFriendlyFireEnabled = m_isFriendlyFireEnabled;
        string text = m_handler(settings, out ClientFailure? failure);
        if (text != null && m_worldSettings != null)
            m_worldSettings.IsFriendlyFireEnabled = previous;
        if (text == null) {
            Close();
            return;
        }
        ContainerWidget parentWidget = ParentWidget;
        Close();
        string largeMessage = ((m_mode == Mode.StartNow) ? NetworkUi.GetHostErrorTitle(failure) : NetworkUi.Text("NetworkUi.HostSettingsTitle", "Network Settings"));
        DialogsManager.ShowDialog(parentWidget, new MessageDialog(largeMessage, text, LanguageControl.Ok, null, null));
    }

    private void CloseAndApply() {
        ServerSettings settings = CurrentSettings();
        if (settings == null) {
            Close();
            return;
        }
        if ((m_worldSettings == null || m_isFriendlyFireEnabled == m_worldSettings.IsFriendlyFireEnabled) && GetSettingsKey(settings) == m_initialKey && (m_mode != Mode.StartNow || IsOpenToNetwork || !m_initialOpen)) {
            Close();
            return;
        }
        string text = (StopsHosting(m_mode, m_showOpenSwitch, IsOpenToNetwork) ? NetworkUi.GetStopHostingText(NetworkUi.GetConnectedClients().Count) : null);
        if (text == null) {
            Apply(settings);
            return;
        }
        Input.Clear();
        DialogsManager.ShowDialog(dialog: m_stopDialog = new MessageDialog(NetworkUi.Text("NetworkUi.StopHostingPrompt", "Stop hosting?"), text, LanguageControl.Yes, LanguageControl.No, (MessageDialogButton button) => {
            m_stopDialog = null;
            m_stopDialogJustClosed = true;
            m_stopDialogClosedFrame = Time.FrameIndex;
            if (button == MessageDialogButton.Button1 && IsOpen) {
                Apply(settings);
            }
        }), parentWidget: ParentWidget);
    }

    private ServerSettings CurrentSettings() {
        ServerSettings serverSettings = ParseFields(m_settings, m_passwordWidget.Text, out string error);
        if (IsOpenToNetwork) {
            return serverSettings;
        }
        if (serverSettings == null) {
            ServerSettings serverSettings2 = m_initialSettings ?? m_settings;
            serverSettings = ParseFields(m_settings, serverSettings2.Password, out error) ?? serverSettings2;
        }
        return GetSwitchedOff(serverSettings);
    }

    private BanEntry[] GetBans(out AccessList access) {
        access = null;
        if (Server != null) {
            return Server.Access?.GetBans(DateTime.UtcNow) ?? new BanEntry[0];
        }
        if (m_directory != null && NetworkManager.Role != NetworkRole.Server) {
            access = AccessList.Load(m_directory);
            if (access != null) {
                return access.GetBans(DateTime.UtcNow);
            }
        }
        return new BanEntry[0];
    }

    private void RefreshCounts() {
        m_nextRefreshTime = Time.RealTime + 1.0;
        m_banCount = GetBans(out _).Length;
    }

    private void UpdateControls() {
        bool isOpenToNetwork = IsOpenToNetwork;
        m_openRow.IsVisible = m_showOpenSwitch;
        Widget[] rows = m_rows;
        for (int i = 0; i < rows.Length; i++) {
            rows[i].IsVisible = isOpenToNetwork;
        }
        m_hostOnlyRow.IsVisible = isOpenToNetwork && m_showHostOnly;
        m_openButton.Text = (isOpenToNetwork ? LanguageControl.Yes : LanguageControl.No);
        m_hostOnlyCheckbox.IsChecked = m_settings.HostOnly;
        if (!m_maxPlayersSlider.IsSliding) {
            m_maxPlayersSlider.Value = m_settings.MaxPlayers;
        }
        m_maxPlayersSlider.Text = m_settings.MaxPlayers.ToString(CultureInfo.InvariantCulture);
        m_viewDistanceSlider.Text = string.Format(CultureInfo.InvariantCulture, NetworkUi.Text("NetworkUi.BlocksCount", "{0} blocks"), m_settings.MaxJoinedViewDistance);
        m_viewDistanceSlider.IsEnabled = m_viewDistanceChoices.Length > 1;
        m_lanButton.Text = (m_settings.IsLanVisible ? LanguageControl.Yes : LanguageControl.No);
        m_friendlyFireRow.IsVisible = isOpenToNetwork && m_worldSettings != null;
        m_friendlyFireButton.Text = m_isFriendlyFireEnabled ? NetworkUi.Text("NetworkUi.Allowed", "Allowed") : NetworkUi.Text("NetworkUi.Disallowed", "Disallowed");
        m_explosivesButton.Text = m_settings.AreExplosivesAllowed ? NetworkUi.Text("NetworkUi.Allowed", "Allowed") : NetworkUi.Text("NetworkUi.Disallowed", "Disallowed");
        m_lavaButton.Text = m_settings.IsLavaHostOnly ? NetworkUi.Text("NetworkUi.HostOnlyChoice", "Host Only") : NetworkUi.Text("NetworkUi.EveryoneChoice", "Everyone");
        m_signMessagesSlider.Text = m_settings.SignMessageRange switch {
            -1 => NetworkUi.Text("NetworkUi.EveryoneChoice", "Everyone"),
            0 => LanguageControl.Off,
            int range => string.Format(NetworkUi.Text("NetworkUi.BlocksCount", "{0} blocks"), range)
        };
        m_internetButton.Text = m_settings.IsInternetVisible ? LanguageControl.Yes : LanguageControl.No;
        m_internetStatusArea.IsVisible = isOpenToNetwork && m_settings.IsInternetVisible;
        InternetAdvertiser advertiser = Server?.InternetAdvertiser;
        m_internetLabel.Text = advertiser?.State switch {
            InternetHostState.Listed => string.Format(NetworkUi.Text("NetworkUi.ListedAs", "Listed as {0}"), advertiser.PublicAddress),
            InternetHostState.ServiceUnreachable => NetworkUi.Text("NetworkUi.UnavailableList", "Not listed: the list service does not answer"),
            InternetHostState.ServiceFull => NetworkUi.Text("NetworkUi.ListFull", "Not listed: too many games are listed"),
            InternetHostState.NotReachable => string.Format(NetworkUi.Text("NetworkUi.NotReachable", "Not reachable from the internet ({0})"), advertiser.PublicAddress),
            null => Server == null ? NetworkUi.Text("NetworkUi.ListOnHosting", "Listed when the world is hosted") : NetworkUi.Text("NetworkUi.ListOnLeave", "Listed after you leave this menu"),
            _ => NetworkUi.Text("NetworkUi.Checking", "Checking...")
        };
        m_cheatChecksButton.Text = (m_settings.CheatChecks ? LanguageControl.On : LanguageControl.Off);
        m_bannedRow.IsVisible = isOpenToNetwork;
        m_bannedButton.IsEnabled = m_banCount > 0;
        int port = Server?.ActualPort ?? 40200;
        m_addressLabel.Text = ((m_address != null) ? NetworkUi.FormatMenuAddress(m_address, port) : NetworkUi.Text("NetworkUi.AddressNotFound", "Not found"));
    }

    private void ShowBanned() {
        BanEntry[] bans = GetBans(out AccessList access);
        if (bans.Length == 0) {
            RefreshCounts();
            return;
        }
        DateTime now = DateTime.UtcNow;
        DialogsManager.ShowDialog(ParentWidget, new ListSelectionDialog(NetworkUi.Text("NetworkUi.BannedPlayers", "Banned Players"), bans, 60f, (object item) => GetBanRow((BanEntry)item, now), (object item) => {
            BanEntry entry = (BanEntry)item;
            DialogsManager.ShowDialog(ParentWidget, new MessageDialog(NetworkUi.Text("NetworkUi.UnbanPlayer", "Unban Player"), string.Format(NetworkUi.Text("NetworkUi.UnbanPrompt", "Unban {0}?"), entry.Name), LanguageControl.Yes, LanguageControl.No, (MessageDialogButton button) => {
                if (button == MessageDialogButton.Button1) {
                    Unban(entry, access);
                }
            }));
        }));
    }

    private void Unban(BanEntry entry, AccessList access) {
        string text;
        if (Server == null) {
            text = ((access != null || NetworkManager.Role != NetworkRole.Server) ? UnbanOffline(entry.Guid, access, m_directory) : NetworkUi.Text("NetworkUi.ServerNotRunning", "The server is not running."));
        }
        else {
            AdminResult adminResult = AdminCommands.Execute(Server.Admin, CommandSource.Host, AdminCommands.UnbanLine(entry.Guid));
            text = (adminResult.Success ? null : adminResult.Text);
        }
        RefreshCounts();
        if (text != null) {
            DialogsManager.ShowDialog(ParentWidget, new MessageDialog(NetworkUi.Text("NetworkUi.Unban", "Unban"), text, LanguageControl.Ok, null, null));
        }
    }

    public static string UnbanOffline(Guid id, AccessList access, string directory) {
        if (directory == null) {
            return NetworkUi.Text("NetworkUi.ServerNotRunning", "The server is not running.");
        }
        try {
            AccessList accessList = access ?? AccessList.Load(directory);
            accessList.Unban(id);
            accessList.Save(directory);
            return null;
        }
        catch (Exception ex) {
            return string.Format(NetworkUi.Text("NetworkUi.BanSaveFailure", "The ban list could not be saved: {0}"), ex.Message);
        }
    }

    protected override void UpdatePage() {
        m_settings.MaxPlayers = MathUtils.Clamp((int)MathUtils.Round(m_maxPlayersSlider.Value), MinMaxPlayers, MaxPlayersLimit);
        int num = MathUtils.Clamp((int)MathUtils.Round(m_viewDistanceSlider.Value), 0, m_viewDistanceChoices.Length - 1);
        m_settings.MaxJoinedViewDistance = m_viewDistanceChoices[num];
        int[] ranges = ServerSettings.SignMessageRangeChoices;
        m_settings.SignMessageRange = ranges[Math.Clamp((int)Math.Round(m_signMessagesSlider.Value), 0, ranges.Length - 1)];
        if (m_explosivesButton.IsClicked)
            m_settings.AreExplosivesAllowed = !m_settings.AreExplosivesAllowed;
        if (m_lavaButton.IsClicked)
            m_settings.IsLavaHostOnly = !m_settings.IsLavaHostOnly;
        if (m_friendlyFireButton.IsClicked)
            m_isFriendlyFireEnabled = !m_isFriendlyFireEnabled;
        if (m_internetButton.IsClicked) {
            m_settings.IsInternetVisible = !m_settings.IsInternetVisible;
            if (m_settings.IsInternetVisible) {
                Input.Clear();
                DialogsManager.ShowDialog(ParentWidget, m_stopDialog = new MessageDialog(NetworkUi.Text("NetworkUi.InternetHosting", "Internet Hosting"),
                    NetworkUi.Text("NetworkUi.InternetHostingNotice", "Your device needs to be visible from the internet: forward port 40200 on the router to your device's IP address.\n\nInternet hosting over mobile data usually does not work.\n\nWhile this setting is on, your game will be on a public list. Anyone can find it there and try to join. Set a password to choose who can."),
                    LanguageControl.Ok, null, _ => {
                        m_stopDialog = null;
                        m_stopDialogJustClosed = true;
                        m_stopDialogClosedFrame = Time.FrameIndex;
                    }));
            }
        }
        if (m_lanButton.IsClicked) {
            m_settings.IsLanVisible = !m_settings.IsLanVisible;
        }
        if (m_cheatChecksButton.IsClicked) {
            m_settings.CheatChecks = !m_settings.CheatChecks;
        }
        if (m_openButton.IsClicked) {
            m_settings.HostOnStart = !m_settings.HostOnStart;
        }
        if (m_hostOnlyCheckbox.IsClicked) {
            m_settings.HostOnly = !m_settings.HostOnly;
        }
        if (m_bannedButton.IsClicked) {
            ShowBanned();
        }
        if (Server != null && Time.RealTime >= m_nextRefreshTime) {
            RefreshCounts();
        }
        UpdateControls();
        bool num2 = Input.Back || Input.Cancel || m_backButton.IsClicked;
        if (m_stopDialog != null && !DialogsManager.Dialogs.Contains(m_stopDialog)) {
            m_stopDialog = null;
            m_stopDialogJustClosed = true;
            m_stopDialogClosedFrame = Time.FrameIndex;
        }
        bool flag = m_stopDialog != null || (m_stopDialogJustClosed && Time.FrameIndex - m_stopDialogClosedFrame <= 1);
        if (num2 && !flag && DialogsManager.Dialogs.LastOrDefault() == this) {
            CloseAndApply();
        }
    }
}
