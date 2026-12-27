using System.Xml.Linq;

namespace Game {
    public class PlayerWidget : CanvasWidget {
        public PlayerModelWidget m_playerModel;
        public LabelWidget m_nameLabel;
        public LabelWidget m_detailsLabel;
        public ButtonWidget m_editButton;

        public PlayerData m_playerData;
        public SubsystemTimeOfDay m_subsystemTimeOfDay;
        public const string fName = "PlayerWidget";

        public PlayerData PlayerData => m_playerData;

        public bool IsEditable {
            get => m_editButton.IsEnabled;
            set => m_editButton.IsEnabled = value;
        }

        public string NetworkDetails { get; set; }

        public static string GetTimeInGame(PlayerData player, SubsystemGameInfo gameInfo) =>
            GetTimeInGame(player, gameInfo, gameInfo.Project?.FindSubsystem<SubsystemTimeOfDay>());

        private static string GetTimeInGame(PlayerData player, SubsystemGameInfo gameInfo, SubsystemTimeOfDay timeOfDay) {
            if (!(player.LastSpawnTime >= 0.0)) {
                return LanguageControl.Get(fName, 2);
            }
            double days = (gameInfo.TotalElapsedGameTime - player.LastSpawnTime) / (timeOfDay?.DayDuration ?? 1200f);
            return string.Format(LanguageControl.Get(fName, 1), $"{days:N1}");
        }

        public PlayerWidget(PlayerData playerData, CharacterSkinsCache characterSkinsCache) {
            XElement node = ContentManager.Get<XElement>("Widgets/PlayerWidget");
            LoadContents(this, node);
            m_playerModel = Children.Find<PlayerModelWidget>("PlayerModel");
            m_nameLabel = Children.Find<LabelWidget>("Name");
            m_detailsLabel = Children.Find<LabelWidget>("Details");
            m_editButton = Children.Find<ButtonWidget>("EditButton");
            m_playerModel.CharacterSkinsCache = characterSkinsCache;
            m_playerData = playerData;
        }

        public override void Update() {
            SubsystemGameInfo subsystemGameInfo = m_playerData.SubsystemPlayers.Project.FindSubsystem<SubsystemGameInfo>(true);
            m_playerModel.PlayerClass = m_playerData.PlayerClass;
            m_playerModel.CharacterSkinName = m_playerData.CharacterSkinName;
            m_playerModel.PlayerData = m_playerData;
            m_nameLabel.Text = NameFilter.GetShownName(m_playerData);
            string details = string.Format(
                LanguageControl.Get(fName, 0),
                m_playerData.PlayerClass + "\n",
                PlayerScreen.GetDeviceDisplayName(m_playerData.InputDevice)
            );
            m_subsystemTimeOfDay ??= subsystemGameInfo.Project.FindSubsystem<SubsystemTimeOfDay>();
            details += "\n" + GetTimeInGame(m_playerData, subsystemGameInfo, m_subsystemTimeOfDay);
            if (!string.IsNullOrEmpty(NetworkDetails)) {
                details += "\n" + NetworkDetails;
            }
            m_detailsLabel.Text = details;
            if (IsEditable && m_editButton.IsClicked && m_playerData.IsLocal && NetworkManager.Role != NetworkRole.Client) {
                if (FullScreenDialog.FindPage(this) != null) {
                    FullScreenDialog.Open(this, new PlayerDialog(PlayerDialog.Mode.Edit, m_playerData));
                }
                else {
                    ScreensManager.SwitchScreen("Player", PlayerScreen.Mode.Edit, m_playerData);
                }
            }
        }
    }
}
