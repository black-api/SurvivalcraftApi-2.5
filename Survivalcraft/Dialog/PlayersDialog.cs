using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Engine;

namespace Game;

public class PlayersDialog : FullScreenDialog {
    private const double RefreshPeriod = 1.0;

    private readonly LabelWidget m_titleLabel;

    private readonly List<PlayerWidget> m_localRows = new List<PlayerWidget>();

    private readonly List<NetworkPlayerWidget> m_remoteRows = new List<NetworkPlayerWidget>();

    private List<RosterEntry> m_remoteEntries = new List<RosterEntry>();

    private NetworkSession m_session;

    private bool m_isClient;

    private bool m_isEntered;

    private double m_refreshTime = double.MinValue;

    private StackPanelWidget m_playersPanel;
    private PastPlayersWidget m_pastPlayers;

    private ButtonWidget m_addPlayerButton;

    private ButtonWidget m_screenLayoutButton;

    private readonly SubsystemPlayers m_subsystemPlayers;

    private CharacterSkinsCache m_characterSkinsCache = new CharacterSkinsCache();

    private bool hostLog;

    private bool hostOnlyPage;

    private LabelWidget hostWaiting;

    private Widget hostPlayerView;

    private Widget hostLogView;

    private ScrollPanelWidget hostScroll;

    private StackPanelWidget hostLogPanel;

    private Widget hostEmpty;

    private ButtonWidget hostStatistics;

    private int hostSeen;

    private int hostRevision;

    private int hostScrollFrames;

    public PlayersDialog(SubsystemPlayers players) {
        if (players == null && NetworkManager.IsHostOnly) {
            hostOnlyPage = true;
            m_session = NetworkManager.Session;
            LoadContents(this, FindDialogLayout("Dialogs/HostingDialog"));
            m_titleLabel = Children.Find<LabelWidget>("TopBar.Label");
            m_playersPanel = Children.Find<StackPanelWidget>("HostingDialog.List");
            hostWaiting = Children.Find<LabelWidget>("HostingDialog.Waiting");
            hostPlayerView = Children.Find<Widget>("HostingDialog.PlayersView");
            hostLogView = Children.Find<Widget>("HostingDialog.LogView");
            hostScroll = Children.Find<ScrollPanelWidget>("HostingDialog.LogScroll");
            hostLogPanel = Children.Find<StackPanelWidget>("HostingDialog.Log");
            hostEmpty = Children.Find<Widget>("HostingDialog.LogEmpty");
            m_screenLayoutButton = Children.Find<ButtonWidget>("HostingDialog.ViewButton");
            m_addPlayerButton = Children.Find<ButtonWidget>("HostingDialog.SettingsButton");
            hostStatistics = Children.Find<ButtonWidget>("HostingDialog.StatisticsButton");
            hostRevision = -1;
            SetHostLogShown(false);
        }
        else {
            XElement node = ContentManager.Get<XElement>("Screens/PlayersScreen");
            LoadContents(this, node);
            m_titleLabel = Children.Find<LabelWidget>("TopBar.Label");
            m_playersPanel = Children.Find<StackPanelWidget>("PlayersPanel");
            m_addPlayerButton = Children.Find<ButtonWidget>("AddPlayerButton");
            m_screenLayoutButton = Children.Find<ButtonWidget>("ScreenLayoutButton");
            m_subsystemPlayers = players;
            m_session = NetworkManager.Session;
            m_isClient = m_session != null && NetworkManager.Role == NetworkRole.Client;
            m_addPlayerButton.IsVisible = !m_isClient & !NetworkManager.IsHostOnly;
            m_screenLayoutButton.IsVisible = !m_isClient & !NetworkManager.IsHostOnly;
        }
    }

    protected override void Enter() {
        if (hostOnlyPage) {
            m_refreshTime = double.MinValue;
            return;
        }
        m_isEntered = true;
        m_subsystemPlayers.PlayerAdded += PlayersChanged;
        m_subsystemPlayers.PlayerRemoved += PlayersChanged;
        m_remoteEntries = new List<RosterEntry>();
        UpdatePlayersPanel();
    }

    protected override void Leave() {
        if (hostOnlyPage) {
            m_playersPanel.Children.Clear();
            m_remoteRows.Clear();
            m_remoteEntries.Clear();
            hostLogPanel.Children.Clear();
            hostRevision = -1;
        }
        else {
            m_isEntered = false;
            m_subsystemPlayers.PlayerAdded -= PlayersChanged;
            m_subsystemPlayers.PlayerRemoved -= PlayersChanged;
            m_characterSkinsCache.Clear();
            m_playersPanel.Children.Clear();
            m_localRows.Clear();
            m_remoteRows.Clear();
        }
    }

    protected override void UpdatePage() {
        if (!hostOnlyPage && m_session != null && (NetworkManager.Session != m_session || m_session.End != null)) {
            Close();
            return;
        }
        if (hostOnlyPage) {
            if (NetworkManager.Role != NetworkRole.Server || NetworkManager.Server == null || GameManager.Project == null || !NetworkManager.IsHostOnly) {
                return;
            }
            UpdateHostPanel();
        }
        else {
            if (m_session != null && m_isEntered && Time.RealTime >= m_refreshTime) {
                Refresh();
            }
            if (this != GameScreen.hostingPage) {
                if (m_addPlayerButton.IsVisible && m_addPlayerButton.IsClicked) {
                    SubsystemGameInfo subsystemGameInfo = m_subsystemPlayers.Project.FindSubsystem<SubsystemGameInfo>(throwOnError: true);
                    if (subsystemGameInfo.WorldSettings.GameMode == GameMode.Cruel) {
                        DialogsManager.ShowDialog(ParentWidget, new MessageDialog(LanguageControl.Unavailable, LanguageControl.GetContentWidgets(PlayersScreen.fName, 3), LanguageControl.Ok, null, null));
                    }
                    else if (subsystemGameInfo.WorldSettings.GameMode == GameMode.Adventure) {
                        DialogsManager.ShowDialog(ParentWidget, new MessageDialog(LanguageControl.Unavailable, LanguageControl.GetContentWidgets(PlayersScreen.fName, 4), LanguageControl.Ok, null, null));
                    }
                    else if (m_subsystemPlayers.LocalPlayersCount < 4) {
                        if (IsServerFull()) {
                            DialogsManager.ShowDialog(ParentWidget, new MessageDialog(LanguageControl.Unavailable, string.Format(NetworkUi.Text("NetworkUi.HostingFull", "The game is full: a maximum of {0} players are allowed while hosting."), NetworkManager.Server.MaxPlayers), LanguageControl.Ok, null, null));
                        }
                        else {
                            FullScreenDialog.Open(this, new PlayerDialog(PlayerDialog.Mode.Add, m_subsystemPlayers.Project));
                        }
                    }
                    else {
                        DialogsManager.ShowDialog(ParentWidget, new MessageDialog(LanguageControl.Unavailable, string.Format(null, LanguageControl.GetContentWidgets(PlayersScreen.fName, 5), 4), LanguageControl.Ok, null, null));
                    }
                }
                if (m_screenLayoutButton.IsVisible && m_screenLayoutButton.IsClicked) {
                    ScreenLayout[] array = null;
                    int localPlayersCount;
                    if ((localPlayersCount = m_subsystemPlayers.LocalPlayersCount) == 1) {
                        array = new ScreenLayout[1];
                    }
                    else {
                        switch (localPlayersCount) {
                        case 2:
                            array = new ScreenLayout[3] {
                                ScreenLayout.DoubleVertical,
                                ScreenLayout.DoubleHorizontal,
                                ScreenLayout.DoubleOpposite
                            };
                            break;
                        case 3:
                            array = new ScreenLayout[4] {
                                ScreenLayout.TripleVertical,
                                ScreenLayout.TripleHorizontal,
                                ScreenLayout.TripleEven,
                                ScreenLayout.TripleOpposite
                            };
                            break;
                        case 4:
                            array = new ScreenLayout[2] {
                                ScreenLayout.Quadruple,
                                ScreenLayout.QuadrupleOpposite
                            };
                            break;
                        }
                    }
                    if (array != null) {
                        DialogsManager.ShowDialog(ParentWidget, new ListSelectionDialog(LanguageControl.GetContentWidgets(PlayersScreen.fName, 6), array, 80f, (object o) => {
                            string text = o.ToString();
                            string name = "Textures/Atlas/ScreenLayout" + text;
                            return new StackPanelWidget {
                                Direction = LayoutDirection.Horizontal,
                                VerticalAlignment = WidgetAlignment.Center,
                                Children = {
                                    (Widget)new RectangleWidget {
                                        Size = new Vector2(98f, 56f),
                                        Subtexture = ContentManager.Get<Subtexture>(name),
                                        FillColor = Color.White,
                                        OutlineColor = Color.Transparent,
                                        Margin = new Vector2(10f, 0f)
                                    },
                                    (Widget)new StackPanelWidget {
                                        Direction = LayoutDirection.Vertical,
                                        VerticalAlignment = WidgetAlignment.Center,
                                        Margin = new Vector2(10f, 0f),
                                        Children = {
                                            (Widget)new LabelWidget {
                                                Text = StringsManager.GetString("ScreenLayout." + text + ".Name")
                                            },
                                            (Widget)new LabelWidget {
                                                Text = StringsManager.GetString("ScreenLayout." + text + ".Description"),
                                                Color = Color.Gray
                                            }
                                        }
                                    }
                                }
                            };
                        }, (object o) => {
                            if (o != null) {
                                if (m_subsystemPlayers.LocalPlayersCount == 1) {
                                    SettingsManager.ScreenLayout1 = (ScreenLayout)o;
                                }
                                if (m_subsystemPlayers.LocalPlayersCount == 2) {
                                    SettingsManager.ScreenLayout2 = (ScreenLayout)o;
                                }
                                if (m_subsystemPlayers.LocalPlayersCount == 3) {
                                    SettingsManager.ScreenLayout3 = (ScreenLayout)o;
                                }
                                if (m_subsystemPlayers.LocalPlayersCount == 4) {
                                    SettingsManager.ScreenLayout4 = (ScreenLayout)o;
                                }
                            }
                        }));
                    }
                }
            }
        }
        if (!Input.Back && !Input.Cancel && !Children.Find<ButtonWidget>("TopBar.Back").IsClicked) {
            return;
        }
        if (this == GameScreen.hostingPage) {
            ReadOnlyList<Dialog> dialogs = DialogsManager.Dialogs;
            int count = dialogs.Count;
            if (count != 0 && dialogs[count - 1] == this && !DialogsManager.HasDialogs(this)) {
                NetworkUi.ConfirmStopHostOnly(this);
            }
        }
        else {
            Close();
        }
    }

    private void UpdatePlayersPanel() {
        BuildRows(ReadEntries());
    }

    private List<RosterEntry> ReadEntries() {
        if (m_session == null) {
            return null;
        }
        List<RosterEntry> list = new List<RosterEntry>();
        NetworkManager.GetPlayerList(list);
        return list;
    }

    private void BuildRows(List<RosterEntry> entries) {
        m_playersPanel.Children.Clear();
        m_localRows.Clear();
        m_remoteRows.Clear();
        List<RosterEntry> list;
        if (hostOnlyPage) {
            list = entries;
        }
        else {
            foreach (PlayerData localPlayersDatum in m_subsystemPlayers.LocalPlayersData) {
                PlayerWidget playerWidget = new PlayerWidget(localPlayersDatum, m_characterSkinsCache) {
                    IsEditable = !m_isClient
                };
                m_localRows.Add(playerWidget);
                m_playersPanel.Children.Add(playerWidget);
            }
            if (entries == null) {
                return;
            }
            m_remoteEntries = entries.Where((RosterEntry entry) => !IsLocalEntry(entry, m_isClient)).ToList();
            list = m_remoteEntries;
        }
        foreach (RosterEntry item in list) {
            NetworkPlayerWidget networkPlayerWidget = new NetworkPlayerWidget(item, m_session is ServerSession, (!hostOnlyPage) ? m_characterSkinsCache : null);
            m_remoteRows.Add(networkPlayerWidget);
            m_playersPanel.Children.Add(networkPlayerWidget);
        }
        if (m_session is ServerSession) {
            m_pastPlayers = new PastPlayersWidget(m_characterSkinsCache);
            m_playersPanel.Children.Add(m_pastPlayers);
            m_pastPlayers.Refresh(entries);
        }
        if (hostOnlyPage) {
            m_remoteEntries = entries;
        }
        else {
            ApplyEntries(entries);
        }
    }

    private void Refresh() {
        List<RosterEntry> list = ReadEntries();
        List<RosterEntry> list2 = ((!hostOnlyPage) ? list.Where((RosterEntry entry) => !IsLocalEntry(entry, m_isClient)).ToList() : list);
        if (!NetworkPlayerWidget.IsSameList(m_remoteEntries, list2)) {
            BuildRows(list);
            return;
        }
        for (int num = 0; num < ((!hostOnlyPage) ? m_remoteRows.Count : list2.Count); num++) {
            m_remoteRows[num].Entry = list2[num];
        }
        m_remoteEntries = list2;
        m_pastPlayers?.Refresh(list);
        ApplyEntries(list);
    }

    private void ApplyEntries(List<RosterEntry> entries) {
        if (hostOnlyPage) {
            return;
        }
        m_refreshTime = Time.RealTime + 1.0;
        if (m_titleLabel != null) {
            int count = entries.Count;
            int sessionMaxPlayers = NetworkUi.GetSessionMaxPlayers();
            m_titleLabel.Text = ((sessionMaxPlayers > 0) ? NetworkUi.GetPlayersOfTitle(count, sessionMaxPlayers) : NetworkUi.GetPlayersTitle(count));
        }
        foreach (PlayerWidget row in m_localRows) {
            int num = entries.FindIndex((RosterEntry entry) => IsLocalEntry(entry, m_isClient) && entry.PlayerIndex == row.PlayerData.PlayerIndex);
            row.NetworkDetails = ((num < 0) ? null : NetworkPlayerWidget.GetDetails(entries[num], null));
        }
        m_addPlayerButton.IsEnabled = !m_isClient;
    }

    public static bool IsLocalEntry(RosterEntry entry, bool isClient) {
        return (entry.Flags & (isClient ? 1 : 2)) != 0;
    }

    private static bool IsServerFull() {
        if (NetworkManager.Role == NetworkRole.Server) {
            ServerSession server = NetworkManager.Server;
            if (server != null) {
                return server.PlayersCount >= server.MaxPlayers;
            }
        }
        return false;
    }

    private void PlayersChanged(PlayerData playerData) {
        UpdatePlayersPanel();
    }

    internal void CaptureHostNotice(string noticeText) => HostingPanelState.CaptureNotice(noticeText);

    internal void PaintHostLog() {
        HostingPanelState.CaptureNotice(null);
        List<string> notices = HostingPanelState.Notices;
        WidgetsList children = hostLogPanel.Children;
        if (hostRevision != HostingPanelState.noticeRevision) {
            children.Clear();
            hostRevision = HostingPanelState.noticeRevision;
            hostSeen = HostingPanelState.noticeNumber - notices.Count;
            hostScrollFrames = 2;
        }
        int num = HostingPanelState.noticeNumber - hostSeen;
        if (num > 0) {
            if (hostScroll.ScrollPosition >= HostScrollEnd() - 5f) {
                hostScrollFrames = 2;
            }
            for (num = Math.Max(notices.Count - num, 0); num < notices.Count; num++) {
                children.Add(new FontTextWidget {
                    Text = notices[num],
                    WordWrap = true,
                    Margin = new Vector2(0f, 2f)
                });
            }
            while (children.Count > notices.Count) {
                children.RemoveAt(0);
            }
            hostSeen = HostingPanelState.noticeNumber;
        }
        hostEmpty.IsVisible = notices.Count == 0;
        if (hostScrollFrames > 0) {
            hostScrollFrames--;
            hostScroll.ScrollPosition = HostScrollEnd();
        }
    }

    internal void SetHostLogShown(bool isShown) {
        hostLog = isShown;
        hostPlayerView.IsVisible = !isShown;
        hostLogView.IsVisible = isShown;
        m_screenLayoutButton.Text = HostingPanelState.GetViewButtonText(!isShown);
        if (isShown) {
            hostScrollFrames = 2;
        }
    }

    internal static PlayersDialog FindHostPage() {
        ReadOnlyList<Dialog> dialogs = DialogsManager.Dialogs;
        for (int i = 0; i < dialogs.Count; i++) {
            if (dialogs[i] is PlayersDialog { hostOnlyPage: not false } playersDialog) {
                return playersDialog;
            }
        }
        return null;
    }

    internal void UpdateHostPanel() {
        string waitingText = HostingPanelState.Create(NetworkUi.GetPlayersOnline()).WaitingText;
        m_session = NetworkManager.Session;
        string worldName = NetworkManager.Server.BuildInfo().WorldName;
        m_titleLabel.Text = ((!string.IsNullOrEmpty(worldName)) ? string.Format(NetworkUi.Text("NetworkUi.HostingWorld", "Hosting {0}"), worldName) : NetworkUi.Text("NetworkUi.HostingTitle", "Hosting"));
        hostWaiting.Text = waitingText ?? "";
        hostWaiting.IsVisible = waitingText != null && m_pastPlayers?.IsVisible != true;
        if (Time.RealTime >= m_refreshTime) {
            m_refreshTime = Time.RealTime + 1.0;
            Refresh();
        }
        PaintHostLog();
        if (m_screenLayoutButton.IsClicked) {
            SetHostLogShown(!hostLog);
        }
        if (m_addPlayerButton.IsClicked) {
            NetworkUi.ShowHostSettings(this);
        }
        if (hostStatistics.IsClicked) {
            DialogsManager.ShowDialog(this, new NetworkStatisticsDialog());
        }
    }

    internal bool get_IsLogShown() {
        return hostLog;
    }

    internal static XElement FindDialogLayout(string layoutName) {
        return ContentManager.Get<XElement>(layoutName);
    }

    internal float HostScrollEnd() {
        return MathUtils.Max(hostScroll.CalculateScrollAreaLength() - hostScroll.ActualSize.Y, 0f);
    }
}
