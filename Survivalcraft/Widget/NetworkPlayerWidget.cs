using System.Xml.Linq;
using Engine;
using GameEntitySystem;

namespace Game {
    public class NetworkPlayerWidget : CanvasWidget {
        private static readonly Color PingWarningColor = new(0xFF00FFFFu);
        private readonly LabelWidget m_nameLabel;
        private readonly LabelWidget m_detailsLabel;
        private readonly LabelWidget m_reportsLabel;
        private readonly ButtonWidget m_faceButton;
        private readonly Color m_detailsColor;
        private readonly ServerSession m_session;
        private readonly bool m_canManage;
        private readonly PlayerModelWidget m_model;
        private RosterEntry m_entry;

        internal static LabelWidget AddReportsLabel(LabelWidget details) {
            LabelWidget label = new() {
                Font = details.Font,
                VectorFont = details.VectorFont,
                FontScale = details.FontScale,
                FontSpacing = details.FontSpacing,
                Color = new Color(0xFF4080E0u),
                Margin = new Vector2(0f, 2f),
                IsVisible = false
            };
            details.ParentWidget.Children.InsertAfter(details, label);
            return label;
        }

        internal static void SetReports(LabelWidget label, PlayerReports reports) {
            label.IsVisible = reports is { Count: > 0 };
            label.Text = label.IsVisible ? reports.GetCountsText() : string.Empty;
        }

        public RosterEntry Entry {
            get => m_entry;
            set {
                m_entry = value;
                m_model.PlayerClass = value.Class;
                m_model.CharacterSkinName = value.SkinName;
                m_model.IsVisible = value.PlayerIndex >= 0;
                m_nameLabel.Text = value.Name ?? string.Empty;
                string details = GetDetails(value, m_canManage ? GetAddress(value.Owner) : null);
                if (m_canManage && GetTimeInGame(value) is string time) {
                    details = time + "\n" + details;
                }
                m_detailsLabel.Text = details;
                m_detailsLabel.Color = m_canManage && IsPingWarning(value) ? PingWarningColor : m_detailsColor;
                PlayerReports reports = m_canManage && value.Owner != null ? m_session?.Records?.GetReports(value.Owner.PlayerGuid) : null;
                SetReports(m_reportsLabel, reports);
                m_faceButton.IsEnabled = HasActions(value, m_canManage);
            }
        }

        internal NetworkPlayerWidget(RosterEntry entry, bool canManage, CharacterSkinsCache skins) {
            m_session = NetworkManager.Server is { State: ServerState.Running } server ? server : null;
            LoadContents(this, ContentManager.Get<XElement>("Widgets/PlayerWidget"));
            m_model = Children.Find<PlayerModelWidget>("PlayerModel");
            m_nameLabel = Children.Find<LabelWidget>("Name");
            m_detailsLabel = Children.Find<LabelWidget>("Details");
            m_detailsColor = m_detailsLabel.Color;
            m_reportsLabel = AddReportsLabel(m_detailsLabel);
            m_faceButton = Children.Find<ButtonWidget>("EditButton");
            if (skins != null) {
                m_model.CharacterSkinsCache = skins;
            }
            m_canManage = canManage;
            Entry = entry;
        }

        public static bool IsSameList(IList<RosterEntry> first, IList<RosterEntry> second) {
            if (first.Count != second.Count) {
                return false;
            }
            // 延迟和等级会在原有行上刷新，不需要重建玩家模型。
            for (int i = 0; i < first.Count; i++) {
                RosterEntry a = first[i];
                RosterEntry b = second[i];
                if (a.PlayerIndex != b.PlayerIndex || a.Owner != b.Owner || a.Name != b.Name
                    || a.Class != b.Class || a.SkinName != b.SkinName || a.Flags != b.Flags) {
                    return false;
                }
            }
            return true;
        }

        public static bool IsPingWarning(RosterEntry entry) => entry.Owner != null && entry.PingMs > 500;

        public static bool CanReport(RosterEntry entry, bool canManage) =>
            !canManage && entry.PlayerIndex >= 0 && ((RosterFlags)entry.Flags & (RosterFlags.IsYou | RosterFlags.IsHost)) == 0;

        public static bool HasActions(RosterEntry entry, bool canManage) => canManage ? entry.Owner != null : CanReport(entry, false);

        public static string GetAddress(NetworkClient client) => client?.PeerData?.Address?.Address.ToString();

        public static string GetTimeInGame(RosterEntry entry) {
            Project project = GameManager.Project;
            if (entry.PlayerIndex < 0 || project == null) {
                return null;
            }
            SubsystemPlayers players = project.FindSubsystem<SubsystemPlayers>();
            SubsystemGameInfo gameInfo = project.FindSubsystem<SubsystemGameInfo>();
            if (players == null || gameInfo == null) {
                return null;
            }
            foreach (PlayerData player in players.PlayersData) {
                if (player.PlayerIndex == entry.PlayerIndex) {
                    return PlayerWidget.GetTimeInGame(player, gameInfo);
                }
            }
            return null;
        }

        internal static string GetLevel(float level) =>
            string.Format(NetworkUi.Text("NetworkUi.Level", "Level {0}"), ServerRoster.ToWireLevel(level));

        public static string GetDetails(RosterEntry entry, string timeInGame) {
            bool hasDetails = !string.IsNullOrEmpty(timeInGame);
            if (entry.PlayerIndex >= 0 && ((RosterFlags)entry.Flags & RosterFlags.IsHost) != 0) {
                return GetLevel(entry.Level) + " | " + NetworkUi.Text("NetworkUi.Host", "Host") + (hasDetails ? " | " + timeInGame : "");
            }
            string state = entry.PlayerIndex >= 0 ? GetLevel(entry.Level) : NetworkUi.Text("NetworkUi.Joining", "Joining");
            return state + " | " + (hasDetails ? timeInGame + " | " : "") + $"Ping {entry.PingMs} ms";
        }

        public override void Update() {
            if (m_faceButton.IsEnabled && m_faceButton.IsClicked) {
                ShowActions();
            }
        }

        private void ShowActions() {
            RosterEntry entry = Entry;
            ContainerWidget host = FullScreenDialog.FindPage(this)?.ParentWidget ?? ParentWidget;
            if (CanReport(entry, m_canManage)) {
                NetworkUi.ShowPlayerActions(host, entry.PlayerIndex, entry.Name);
                return;
            }
            if (!m_canManage || entry.Owner == null || m_session == null) {
                return;
            }
            string name = entry.Name ?? entry.Owner.Name;
            // 玩家可能在确认对话框打开期间离开、重连，甚至切换世界。
            bool StillConnected() => NetworkManager.Server == m_session && m_session.State == ServerState.Running
                && entry.Owner == Entry.Owner && m_session.Clients.Contains(entry.Owner);

            void SelectAction(object selection) {
                if (!StillConnected()) {
                    return;
                }
                if ((bool)selection) {
                    ShowBanDialog(host, name, m_session, entry.Owner.PlayerGuid, StillConnected);
                    return;
                }
                string title = NetworkUi.Text("NetworkUi.KickPlayerTitle", "Kick Player");
                string text = NetworkUi.FormatText(NetworkUi.Text("NetworkUi.KickPlayer", "Kick {0}?"), name, null);
                DialogsManager.ShowDialog(host, new MessageDialog(title, text, LanguageControl.Yes, LanguageControl.No, button => {
                    if (button == MessageDialogButton.Button1 && StillConnected()) {
                        AdminResult result = AdminCommands.Execute(m_session.Admin, CommandSource.Host, AdminCommands.KickLine(entry.Owner.PlayerGuid));
                        NetworkUi.ShowAdminResult(host, title, result);
                    }
                }));
            }

            DialogsManager.ShowDialog(host, new ListSelectionDialog(
                name,
                new[] { false, true },
                60f,
                item => (bool)item ? NetworkUi.Text("NetworkUi.Ban", "Ban") : NetworkUi.Text("NetworkUi.Kick", "Kick"),
                SelectAction
            ));
        }

        internal static void ShowBanDialog(ContainerWidget host, string name, ServerSession session, Guid guid, Func<bool> isCurrent) {
            string title = NetworkUi.Text("NetworkUi.BanPlayerTitle", "Ban Player");
            string FormatDuration(object item) => (int)item switch {
                60 => NetworkUi.Text("NetworkUi.Hour", "1 Hour"),
                1440 => NetworkUi.Text("NetworkUi.Day", "1 Day"),
                _ => NetworkUi.Text("NetworkUi.Forever", "Forever")
            };
            void Confirm(object item) {
                int? minutes = (int)item == 0 ? null : (int)item;
                string text = NetworkUi.GetBanConfirmText(name, minutes);
                DialogsManager.ShowDialog(host, new MessageDialog(title, text, LanguageControl.Yes, LanguageControl.No, button => {
                    if (button == MessageDialogButton.Button1 && session == NetworkManager.Server
                        && session.State == ServerState.Running && isCurrent()) {
                        NetworkUi.ShowAdminResult(host, title, session.Ban(guid, minutes));
                    }
                }));
            }
            DialogsManager.ShowDialog(host, new ListSelectionDialog(title, new[] { 60, 1440, 0 }, 60f, FormatDuration, Confirm));
        }
    }
}
