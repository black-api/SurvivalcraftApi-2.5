using System.Xml.Linq;
using Engine;

namespace Game {
    internal sealed class PastPlayerWidget : CanvasWidget {
        private readonly LabelWidget m_details;
        private readonly LabelWidget m_reports;
        private readonly ButtonWidget m_edit;

        public AdminPlayer Player { get; private set; }
        public string ShownName { get; }

        public PastPlayerWidget(AdminPlayer player, CharacterSkinsCache skins) {
            Player = player;
            LoadContents(this, ContentManager.Get<XElement>("Widgets/PlayerWidget"));
            PlayerModelWidget model = Children.Find<PlayerModelWidget>("PlayerModel");
            model.CharacterSkinsCache = skins;
            model.PlayerClass = ServerRoster.SanitizeClass(player.PlayerClass);
            model.CharacterSkinName = NetworkSkins.Sanitize(model.PlayerClass, player.SkinName);
            model.ColorTransform = new Color(0xFF606060u);
            LabelWidget label = Children.Find<LabelWidget>("Name");
            label.Color = new Color(0xFFA0A0A0u);
            ShownName = NameFilter.GetShownName(ServerRoster.SanitizeName(player.Name, model.PlayerClass), player.PlayerIndex);
            label.Text = ShownName;
            m_details = Children.Find<LabelWidget>("Details");
            m_reports = NetworkPlayerWidget.AddReportsLabel(m_details);
            m_edit = Children.Find<ButtonWidget>("EditButton");
        }

        public void SetDetails(AdminPlayer player, double time, BanEntry ban, DateTime now) {
            Player = player;
            float dayDuration = GameManager.Project?.FindSubsystem<SubsystemTimeOfDay>()?.DayDuration ?? 1200f;
            double days = Math.Max(0, time - player.LastSeenTime) / dayDuration;
            string text = string.Format(NetworkUi.Text("NetworkUi.LastSeen", "Last seen {0} days ago"), $"{days:N1}");
            text += "\n" + NetworkPlayerWidget.GetLevel(player.Level);
            if (ban != null) {
                text += " | " + string.Format(NetworkUi.Text("NetworkUi.Banned", "Banned ({0})"), HostGameDialog.GetBanLeft(ban, now));
            }
            NetworkPlayerWidget.SetReports(m_reports, player.Reports);
            m_details.Text = text;
        }

        public override void Update() {
            if (!m_edit.IsClicked || NetworkManager.Server is not { State: ServerState.Running } server) {
                return;
            }
            ContainerWidget host = FullScreenDialog.FindPage(this)?.ParentWidget ?? ParentWidget;
            Guid guid = Player.Guid;
            if (server.Access.FindBan(guid, server.UtcClock()) != null) {
                NetworkUi.ConfirmUnban(host, guid, ShownName, null);
                return;
            }
            NetworkPlayerWidget.ShowBanDialog(host, ShownName, server, guid, () => !server.Clients.Any(client => client.PlayerGuid == guid));
        }
    }

    internal sealed class PastPlayersWidget : StackPanelWidget {
        private readonly CharacterSkinsCache m_skins;
        private readonly LabelWidget m_title;
        public IList<PastPlayerWidget> Rows { get; } = new List<PastPlayerWidget>();

        public PastPlayersWidget(CharacterSkinsCache skins) {
            m_skins = skins;
            Direction = LayoutDirection.Vertical;
            IsVisible = false;
            m_title = new LabelWidget {
                Text = NetworkUi.Text("NetworkUi.PastPlayers", "Past players"),
                Color = new Color(0xFF808080u),
                Margin = new Vector2(0, 10)
            };
        }

        public void Refresh(IEnumerable<RosterEntry> entries) {
            ServerSession server = NetworkManager.Server;
            if (server?.Records == null) {
                IsVisible = false;
                return;
            }
            HashSet<Guid> online = entries.Where(entry => entry.Owner != null).Select(entry => entry.Owner.PlayerGuid).ToHashSet();
            List<AdminPlayer> offline = server.Records.GetOfflineRecords()
                .Where(player => player.Guid != Guid.Empty && !online.Contains(player.Guid))
                .OrderByDescending(player => player.LastSeenTime)
                .ThenBy(player => player.Guid)
                .ToList();
            if (!Rows.Select(row => Identity(row.Player)).SequenceEqual(offline.Select(Identity))) {
                Rows.Clear();
                Children.Clear();
                Children.Add(m_title);
                foreach (AdminPlayer player in offline) {
                    PastPlayerWidget row = new(player, m_skins);
                    Rows.Add(row);
                    Children.Add(row);
                }
            }
            IsVisible = Rows.Count > 0;
            double time = GameManager.Project?.FindSubsystem<SubsystemGameInfo>()?.TotalElapsedGameTime ?? 0;
            DateTime now = server.UtcClock();
            for (int i = 0; i < Rows.Count; i++) {
                AdminPlayer player = offline[i];
                Rows[i].SetDetails(player, time, server.Access.FindBan(player.Guid, now), now);
            }
        }

        private static (Guid, int, string, PlayerClass, string) Identity(AdminPlayer player) =>
            (player.Guid, player.PlayerIndex, player.Name, player.PlayerClass, player.SkinName);
    }
}
