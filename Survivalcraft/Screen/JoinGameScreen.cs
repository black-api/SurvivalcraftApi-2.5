using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Engine;

namespace Game;

public class JoinGameScreen : Screen {
    private const double SearchingTime = 2.0;

    private readonly ListPanelWidget m_serversList;

    private readonly BevelledButtonWidget m_lanButton;
    private readonly BevelledButtonWidget m_internetButton;
    private static bool m_isInternet;

    private readonly ButtonWidget m_backButton;

    private readonly ButtonWidget m_refreshButton;

    private readonly ButtonWidget m_addressButton;

    private readonly ButtonWidget m_joinButton;

    private readonly LabelWidget m_topBarLabel;

    private readonly LabelWidget m_emptyLabel;

    private readonly Widget m_searchingBar;

    private readonly Dictionary<ServerEntry, ContainerWidget> m_itemWidgets = new Dictionary<ServerEntry, ContainerWidget>();

    private readonly LanPendingJoin m_pendingJoin = new LanPendingJoin();

    private readonly LanPermissionAsker m_lanPermission = new LanPermissionAsker();

    private readonly LocalIdentity m_identity = LocalIdentity.Create();

    private ServerBrowser m_browser;

    private double m_searchingUntil;

    private bool m_isEntered;

    private string m_lastAddress = "";

    private readonly Widget m_emptyPanel;

    private static string submittedAddress;

    public JoinGameScreen() {
        LoadContents(this, ContentManager.Get<XElement>("Screens/JoinGameScreen"));
        m_serversList = Children.Find<ListPanelWidget>("ServersList");
        m_topBarLabel = Children.Find<LabelWidget>("TopBar.Label");
        m_emptyPanel = Children.Find<Widget>("EmptyPanel");
        m_emptyLabel = Children.Find<LabelWidget>("EmptyLabel");
        m_searchingBar = Children.Find<Widget>("SearchingBar");
        m_lanButton = Children.Find<BevelledButtonWidget>("Lan");
        m_internetButton = Children.Find<BevelledButtonWidget>("Internet");
        m_joinButton = Children.Find<ButtonWidget>("Join");
        m_addressButton = Children.Find<ButtonWidget>("Address");
        m_refreshButton = Children.Find<ButtonWidget>("Refresh");
        m_backButton = Children.Find<ButtonWidget>("TopBar.Back");
        m_serversList.ItemWidgetFactory = (object item) => {
            ServerEntry serverEntry = (ServerEntry)item;
            XElement node = ContentManager.Get<XElement>("Widgets/ServerItem");
            ContainerWidget containerWidget = (ContainerWidget)Widget.LoadWidget(this, node, null);
            m_itemWidgets[serverEntry] = containerWidget;
            UpdateItemWidget(serverEntry, containerWidget);
            return containerWidget;
        };
        m_serversList.ItemClicked += (object item) => {
            if (item != null && item == m_serversList.SelectedItem) {
                Join((ServerEntry)item);
            }
        };
    }

    public override void Enter(object[] parameters) {
        m_isEntered = true;
        Window.Deactivated += HandleDeactivated;
        Window.Activated += HandleActivated;
        LanServices.RefreshAccess();
        CreateBrowser();
        m_serversList.SelectedItem = null;
        SessionEnd sessionEnd = null;
        JoinRequest request = null;
        if (parameters != null && parameters.Length != 0) {
            sessionEnd = parameters[0] as SessionEnd;
            if (parameters.Length > 1) {
                request = parameters[1] as JoinRequest;
            }
        }
        m_lanPermission.EnterJoinScreen(sessionEnd);
        if (sessionEnd != null) {
            HandleSessionEnd(sessionEnd, request);
        }
    }

    public override void Leave() {
        m_isEntered = false;
        Window.Deactivated -= HandleDeactivated;
        Window.Activated -= HandleActivated;
        m_pendingJoin.Drop();
        DisposeBrowser();
    }

    private void HandleActivated() {
        if (m_isEntered) {
            LanServices.RefreshAccess();
            m_browser?.RetryLanServicesAndRefresh();
        }
    }

    private void HandleDeactivated() {
        m_lanPermission.Request.Deactivated();
    }

    private void DisposeBrowser() {
        ServerBrowser browser = m_browser;
        if (browser != null) {
            browser.Dispose();
            m_browser = null;
        }
        m_serversList.ClearItems();
        m_itemWidgets.Clear();
    }

    private void CreateBrowser() {
        DisposeBrowser();
        if (!m_isEntered) {
            return;
        }
        try {
            m_browser = new ServerBrowser(m_identity, (int port) => NetTransport.CreatePeer(port));
            m_pendingJoin.SubnetsSource = () => m_browser?.LocalSubnets ?? LocalAddresses.GetSubnets();
            m_browser.Refresh();
            m_searchingUntil = Time.RealTime + 2.0;
            SyncList();
        }
        catch (Exception ex) {
            DisposeBrowser();
            Log.Error($"Cannot search for network games. Reason: {ex.Message}");
        }
    }

    private void SyncList() {
        if (m_browser == null) {
            return;
        }
        IReadOnlyList<ServerEntry> servers = m_isInternet && m_browser.Internet != null ? m_browser.Internet.Servers : m_browser.Servers;
        if (!m_serversList.Items.SequenceEqual(servers)) {
            ServerEntry serverEntry = m_serversList.SelectedItem as ServerEntry;
            m_serversList.ClearItems();
            m_itemWidgets.Clear();
            m_serversList.AddItems(servers);
            if (serverEntry != null && servers.Contains(serverEntry)) {
                m_serversList.SelectedItem = serverEntry;
            }
        }
        foreach (KeyValuePair<ServerEntry, ContainerWidget> itemWidget in m_itemWidgets) {
            UpdateItemWidget(itemWidget.Key, itemWidget.Value);
        }
    }

    private static string FormatDetails(ServerEntry server) {
        ServerInfo info = server.Info;
        if (info == null) {
            return server.Address.ToString();
        }
        string mode = LanguageControl.TryGet(out string name, "GameMode", info.GameMode.ToString())
            ? name
            : LanguageControl.GetEnumDisplayName(info.GameMode);
        string text = mode + " | "
            + string.Format(NetworkUi.Text("NetworkUi.DetailsPlayers", "{0}/{1} players"), info.PlayersCount, info.MaxPlayers);
        string shownHost = WordList.GetShownHostName(info.HostName);
        if (!string.IsNullOrEmpty(shownHost)) {
            text = shownHost + " | " + text;
        }
        if (info.PasswordRequired) {
            text += " | " + NetworkUi.Text("NetworkUi.DetailsPassword", "password");
        }
        if (!server.IsCompatible) {
            text += " | " + string.Format(NetworkUi.Text("NetworkUi.DetailsVersion", "version {0}"), info.GameVersion);
        }
        return text;
    }

    private void UpdateItemWidget(ServerEntry server, ContainerWidget row) {
        LabelWidget labelWidget = row.Children.Find<LabelWidget>("ServerItem.Name", throwIfNotFound: false) ?? row.Children.Find<LabelWidget>("WorldItem.Name");
        ServerInfo info = server.Info;
        labelWidget.Text = ((info != null) ? WordList.GetShownWorldName(info.WorldName, info.HostName) : server.Address.ToString());
        LabelWidget labelWidget2;
        (labelWidget2 = row.Children.Find<LabelWidget>("ServerItem.Details", throwIfNotFound: false) ?? row.Children.Find<LabelWidget>("WorldItem.Details")).Text = FormatDetails(server);
        labelWidget2.Color = new Color((!server.IsCompatible) ? 4282401023u : 4286611584u);
        LabelWidget labelWidget3 = row.Children.Find<LabelWidget>("ServerItem.Ping", throwIfNotFound: false);
        string text = server.Info == null ? "-" : server.IsInternet && server.DirectQuery != DirectQueryState.Answered
            ? (server.DirectQuery == DirectQueryState.NotResponding ? NetworkUi.Text("NetworkUi.NoAnswer", "no answer") : "-")
            : $"{(int)Math.Round(server.Ping * 1000f)} ms";
        if (labelWidget3 != null) {
            labelWidget3.Text = text;
        }
        else {
            labelWidget2.Text = labelWidget2.Text + " | " + text;
        }
    }

    private void EnterAddress() {
        DialogsManager.ShowDialog(this, new TextBoxDialog(NetworkUi.Text("NetworkUi.Address", "Server Address"), submittedAddress ?? m_lastAddress, 64, (string text) => {
            if (text != null) {
                submittedAddress = text.Trim();
                if (ServerAddress.TryParse(submittedAddress, out ServerAddress result)) {
                    Join(result, null);
                }
                else {
                    NetworkUi.ShowError(this, SessionEnd.FromFailure(ClientFailure.InvalidAddress, submittedAddress), null, null, null);
                }
            }
        }));
    }

    private void Join(ServerEntry server) {
        if (server.Info != null && !server.IsCompatible) {
            (bool incompatible, RefuseReason reason) = m_identity.GetIncompatibility(server.Info);
            if (!incompatible)
                reason = RefuseReason.ProtocolMismatch;
            NetworkUi.ShowError(this, SessionEnd.FromRefusal(reason, server.Info.GetMismatchDetail(reason)), null, null, null);
            return;
        }
        Join(server.ServerAddress, server.Info);
    }

    private void Join(ServerAddress address, ServerInfo info) {
        ServerAddress pendingAddress = address;
        if (!m_pendingJoin.Check(address, () => {
            Join(pendingAddress, info);
        }, (Action cancel) => {
            NetworkUi.ShowLocalNetworkOff(this, cancel);
        })) {
            m_lanPermission.Request.MarkAsked();
        }
        else {
            JoinNow();
        }
        void JoinNow() {
            ServerInfo serverInfo = info;
            if (serverInfo != null && serverInfo.PasswordRequired) {
                NetworkUi.AskPassword(this, (string password) => {
                    if (password != null) {
                        Connect(new JoinRequest(pendingAddress, info, password), reconnect: false);
                    }
                });
            }
            else {
                Connect(new JoinRequest(pendingAddress, info), reconnect: false);
            }
        }
    }

    private void Connect(JoinRequest request, bool reconnect) {
        if (NetworkManager.Role != NetworkRole.None || ScreensManager.CurrentScreen != this || NetworkUi.StopsTrial()) {
            return;
        }
        try {
            if (reconnect) {
                request = NetworkManager.Reconnect(request);
            }
            else {
                NetworkManager.Connect(request);
            }
        }
        catch (Exception ex) {
            Log.Error($"Cannot connect to {request.Address}. Reason: {ex}");
            DialogsManager.ShowDialog(this, new MessageDialog(NetworkUi.Text("NetworkUi.CannotConnect", "Cannot connect"), ex.Message, LanguageControl.Ok, null, null));
            return;
        }
        ScreensManager.SwitchScreen("GameLoading", request, null);
    }

    private void HandleSessionEnd(SessionEnd end, JoinRequest request) {
        SessionEnd end2 = end;
        JoinRequest request2 = request;
        Action action = default;
        if (request != null) {
            action = () => {
                if (!end2.AsksPassword) {
                    Connect(request2, reconnect: true);
                }
                else {
                    NetworkUi.AskPassword(this, (string password) => {
                        if (password != null) {
                            request2.Password = password;
                            Connect(request2, reconnect: true);
                        }
                    });
                }
            };
            if (end.AsksPassword) {
                if (end.Refusal != RefuseReason.WrongPassword) {
                    action();
                }
                else {
                    NetworkUi.ShowError(this, end, request, null, action);
                }
                return;
            }
        }
        if (end.ShowsDialog) {
            NetworkUi.ShowError(this, end, request, action, null);
        }
    }

    public override void Update() {
        if (m_lanButton.IsClicked || m_internetButton.IsClicked) {
            m_isInternet = m_internetButton.IsClicked;
            m_serversList.SelectedItem = null;
        }
        static void ShowChosen(BevelledButtonWidget button, bool chosen) {
            button.IsChecked = chosen;
            button.CenterColor = button.BevelColor = new Color(chosen ? 0xFF239632u : 0xFF9AACB5u);
        }
        ShowChosen(m_lanButton, !m_isInternet);
        ShowChosen(m_internetButton, m_isInternet);
        m_browser?.Internet?.SetActive(m_isInternet, m_browser.Clock());
        m_browser?.Update();
        SyncList();
        bool flag = m_isEntered && !DialogsManager.HasDialogs(this) && NetworkManager.Session == null && !NetworkManager.Reconnects.IsActive;
        switch (m_lanPermission.Update(m_browser?.LanAccess ?? LanServices.Access, Time.RealTime, flag && !m_pendingJoin.HasPending)) {
        case LanPermissionAction.Request:
            Log.Information("Local network access askable: requesting it on the Join screen (Net/Session)");
            LanServices.RequestAccess();
            return;
        case LanPermissionAction.ShowDialog:
            Log.Information("Local Network access is off: asking on the Join screen (Net/Session)");
            NetworkUi.ShowLocalNetworkOff(this, null);
            return;
        }
        Action action = m_pendingJoin.Take(flag);
        if (action == null) {
            int count = m_serversList.Items.Count;
            string text;
            bool flag2 = default;
            if (m_browser != null) {
                text = m_browser.Error;
                if (count == 0 && text == null) {
                    flag2 = m_isInternet
                        ? m_browser.Internet is { HasList: false, IsUnavailable: false }
                        : Time.RealTime < m_searchingUntil;
                }
            }
            else {
                text = "";
            }
            m_topBarLabel.Text = count switch {
                1 => NetworkUi.Text("NetworkUi.OneGame", "1 game found"),
                0 => (!flag2) ? NetworkUi.Text("NetworkUi.NoGames", "No games found") : NetworkUi.Text("NetworkUi.Searching", "Searching..."),
                _ => string.Format(NetworkUi.Text("NetworkUi.GameCount", "{0} games found"), count),
            };
            m_emptyPanel.IsVisible = count == 0;
            m_searchingBar.IsVisible = flag2;
            LabelWidget emptyLabel = m_emptyLabel;
            string text2;
            if (text != null) {
                text2 = string.Format(NetworkUi.Text("NetworkUi.NetworkUnavailable", "The network is not available{0}.\nTo join by address, tap Address... and enter the host's address."), string.IsNullOrEmpty(text) ? "" : " (" + text + ")");
            }
            else {
                text2 = (flag2 ? NetworkUi.Text("NetworkUi.SearchingLan", "Searching for games on your network...") : NetworkUi.Text("NetworkUi.LanEmpty", "No games found on your network.\nTo join over the internet, tap Internet, or tap Address... and enter the host's address."));
            }
            if (m_isInternet && m_browser?.Internet is { } service)
                text2 = service.IsUnavailable ? NetworkUi.Text("NetworkUi.InternetUnavailable", "Internet list unavailable.\nTo join by address, tap Address... and enter the host's address.")
                    : flag2 ? NetworkUi.Text("NetworkUi.SearchingInternet", "Searching for games on the internet...") : NetworkUi.Text("NetworkUi.InternetEmpty", "No games found on the internet.");
            emptyLabel.Text = text2;
            ButtonWidget joinButton = m_joinButton;
            ServerEntry serverEntry = m_serversList.SelectedItem as ServerEntry;
            joinButton.IsEnabled = serverEntry != null;
            if (m_joinButton.IsClicked && serverEntry != null) {
                Join(serverEntry);
            }
            if (m_addressButton.IsClicked) {
                EnterAddress();
            }
            if (m_refreshButton.IsClicked && m_browser != null) {
                m_browser.Refresh();
                m_browser.Internet?.Refresh(m_browser.Clock());
                m_searchingUntil = Time.RealTime + 2.0;
            }
            if (Input.Back || Input.Cancel || m_backButton.IsClicked) {
                ScreensManager.SwitchScreen("Play");
            }
        }
        else {
            action();
        }
    }
}
