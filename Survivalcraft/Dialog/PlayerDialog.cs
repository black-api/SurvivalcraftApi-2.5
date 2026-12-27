using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Engine;
using Engine.Graphics;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game;

public class PlayerDialog : FullScreenDialog {
    public enum Mode {
        Initial,
        Add,
        Edit,
        Client
    }

    private class InputDeviceWidget : LabelWidget {
        public WidgetInputDevice Device;

        public InputDeviceWidget() {
            HorizontalAlignment = WidgetAlignment.Center;
            VerticalAlignment = WidgetAlignment.Center;
        }

        public override void Update() {
            Text = GetDeviceDisplayName(Device);
        }
    }

    private PlayerData m_playerData;

    private readonly Mode m_mode;

    private CharacterSkinsCache m_characterSkinsCache;

    private BusyDialog m_joiningDialog;

    private bool m_nameWasInvalid;

    private bool m_isClientSetup;

    private PlayerModelWidget m_playerModel;

    private ButtonWidget m_playerClassButton;

    private TextBoxWidget m_nameTextBox;
    private bool UsesNetworkNameRules => WordList.IsInUse || m_mode == Mode.Client;

    private LabelWidget m_characterSkinLabel;

    private ButtonWidget m_characterSkinButton;

    private LabelWidget m_controlsLabel;

    private ButtonWidget m_controlsButton;

    private LabelWidget m_descriptionLabel;

    private ButtonWidget m_addButton;

    private ButtonWidget m_addAnotherButton;

    private ButtonWidget m_deleteButton;

    private ButtonWidget m_playButton;

    private static WidgetInputDevice[] m_allInputDevices => PlayerScreen.m_allInputDevices;

    public static ReadOnlyList<WidgetInputDevice> AllInputDevices => new ReadOnlyList<WidgetInputDevice>(m_allInputDevices);

    public PlayerDialog(Mode mode, Project project)
        : this(mode, (mode == Mode.Edit) ? null : new PlayerData(project)) {
    }

    public PlayerDialog(PlayerData playerData)
        : this(Mode.Edit, playerData) {
    }

    internal PlayerDialog(Mode mode, PlayerData playerData) {
        m_mode = mode;
        m_playerData = playerData;
        XElement node = ContentManager.Get<XElement>("Screens/PlayerScreen");
        LoadContents(this, node);
        m_playerModel = Children.Find<PlayerModelWidget>("Model");
        m_playerClassButton = Children.Find<ButtonWidget>("PlayerClassButton");
        m_nameTextBox = Children.Find<TextBoxWidget>("Name");
        m_characterSkinLabel = Children.Find<LabelWidget>("CharacterSkinLabel");
        m_characterSkinButton = Children.Find<ButtonWidget>("CharacterSkinButton");
        m_controlsLabel = Children.Find<LabelWidget>("ControlsLabel");
        m_controlsButton = Children.Find<ButtonWidget>("ControlsButton");
        m_descriptionLabel = Children.Find<LabelWidget>("DescriptionLabel");
        m_addButton = Children.Find<ButtonWidget>("AddButton");
        m_addAnotherButton = Children.Find<ButtonWidget>("AddAnotherButton");
        m_deleteButton = Children.Find<ButtonWidget>("DeleteButton");
        m_playButton = Children.Find<ButtonWidget>("PlayButton");
        m_characterSkinsCache = new CharacterSkinsCache();
        m_playerModel.CharacterSkinsCache = m_characterSkinsCache;
        // Check 会将焦点转交给 WordInputDialog。玩家名直接编辑，提交时再校验。
        if (UsesNetworkNameRules) {
            m_nameTextBox.MaximumLength = 11;
        }
        m_nameTextBox.FocusLost += _ => ApplyName();
        Initialize();
    }

    public static void ShowInitial(Project project) {
        ReadOnlyList<Dialog> dialogs = DialogsManager.Dialogs;
        for (int i = 0; i < dialogs.Count; i++) {
            if (dialogs[i] is PlayerDialog { m_mode: Mode.Initial }) {
                return;
            }
        }
        FullScreenDialog.Show(null, new PlayerDialog(Mode.Initial, project));
    }

    private int CountLocalPlayers() {
        return Enumerable.Count(m_playerData.SubsystemPlayers.PlayersData, (PlayerData p) => p.IsLocal);
    }

    private void Initialize() {
        m_isClientSetup = NetworkManager.Role == NetworkRole.Client && (m_mode is Mode.Initial or Mode.Client);
        m_controlsButton.IsVisible = !m_isClientSetup;
        m_joiningDialog = null;
        if (m_isClientSetup) {
            m_playerData.CharacterSkinName = NetworkSkins.Sanitize(m_playerData.PlayerClass, m_playerData.CharacterSkinName);
            if (m_playerData.IsDefaultName) {
                m_playerData.ResetName();
            }
            string text = SettingsManager.PlayerName ?? string.Empty;
            if ((WordList.IsInUse ? NameFilter.VerifyNewName(text) : PlayerData.VerifyName(text)) && text != m_playerData.Name) {
                m_playerData.Name = text;
            }
        }
        if (m_mode is Mode.Initial or Mode.Client) {
            m_playerClassButton.IsEnabled = true;
            m_addButton.IsVisible = false;
            m_deleteButton.IsVisible = false;
            m_playButton.IsVisible = true;
            m_addAnotherButton.IsVisible = !m_isClientSetup && CountLocalPlayers() < 3;
        }
        else if (m_mode == Mode.Add) {
            m_playerClassButton.IsEnabled = true;
            m_addButton.IsVisible = true;
            m_deleteButton.IsVisible = false;
            m_playButton.IsVisible = false;
            m_addAnotherButton.IsVisible = false;
        }
        else if (m_mode == Mode.Edit) {
            m_playerClassButton.IsEnabled = false;
            m_addButton.IsVisible = false;
            m_deleteButton.IsVisible = CountLocalPlayers() > 1;
            m_playButton.IsVisible = false;
            m_addAnotherButton.IsVisible = false;
        }
    }

    protected override void Leave() {
        if (m_joiningDialog != null) {
            DialogsManager.HideDialog(m_joiningDialog);
        }
        m_joiningDialog = null;
        m_characterSkinsCache.Clear();
        m_playerData = null;
    }

    protected override void UpdatePage() {
        m_characterSkinsCache.GetTexture(m_playerData.CharacterSkinName);
        m_playerModel.PlayerClass = m_playerData.PlayerClass;
        m_playerModel.CharacterSkinName = m_playerData.CharacterSkinName;
        m_playerModel.PlayerData = m_playerData;
        m_playerClassButton.Text = LanguageControl.GetEnumDisplayName(m_playerData.PlayerClass);
        if (!m_nameTextBox.HasFocus) {
            m_nameTextBox.Text = m_playerData.Name;
        }
        m_characterSkinLabel.Text = CharacterSkinsManager.GetDisplayName(m_playerData.CharacterSkinName);
        m_controlsLabel.Text = GetDeviceDisplayName(m_allInputDevices.Where((WidgetInputDevice id) => (id & m_playerData.InputDevice) != 0).FirstOrDefault());
        ValuesDictionary valuesDictionary = DatabaseManager.FindValuesDictionaryForComponent(DatabaseManager.FindEntityValuesDictionary(m_playerData.GetEntityTemplateName(), throwIfNotFound: true), typeof(ComponentCreature));
        string description = valuesDictionary.GetValue<string>("Description");
        int separator = description.IndexOf(':');
        if (separator > 0 && description.StartsWith('[') && description.EndsWith(']')) {
            description = LanguageControl.GetDatabase("Description", description[(separator + 1)..^1]);
        }
        m_descriptionLabel.Text = description;
        if (m_playerClassButton.IsClicked) {
            m_playerData.PlayerClass = ((m_playerData.PlayerClass == PlayerClass.Male) ? PlayerClass.Female : PlayerClass.Male);
            if (m_isClientSetup) {
                string[] builtInSkins = NetworkSkins.GetBuiltInSkins(m_playerData.PlayerClass);
                m_playerData.CharacterSkinName = builtInSkins[new Random().Int(0, builtInSkins.Length - 1)];
            }
            else {
                m_playerData.RandomizeCharacterSkin();
            }
            if (m_playerData.IsDefaultName) {
                m_playerData.ResetName();
            }
        }
        if (m_characterSkinButton.IsClicked) {
            CharacterSkinsManager.UpdateCharacterSkinsList();
            IEnumerable<string> enumerable;
            if (!m_isClientSetup) {
                enumerable = CharacterSkinsManager.CharacterSkinsNames.Where((string n) => CharacterSkinsManager.GetPlayerClass(n) == m_playerData.PlayerClass || !CharacterSkinsManager.GetPlayerClass(n).HasValue);
            }
            else {
                IEnumerable<string> builtInSkins2 = NetworkSkins.GetBuiltInSkins(m_playerData.PlayerClass);
                enumerable = builtInSkins2;
            }
            IEnumerable<string> items = enumerable;
            ListSelectionDialog dialog = new ListSelectionDialog(LanguageControl.Get(PlayerScreen.fName, "1"), items, 64f, (object item) => {
                XElement node = ContentManager.Get<XElement>("Widgets/CharacterSkinItem");
                ContainerWidget containerWidget = (ContainerWidget)Widget.LoadWidget(this, node, null);
                Texture2D texture = m_characterSkinsCache.GetTexture((string)item);
                containerWidget.Children.Find<LabelWidget>("CharacterSkinItem.Text").Text = CharacterSkinsManager.GetDisplayName((string)item);
                containerWidget.Children.Find<LabelWidget>("CharacterSkinItem.Details").Text = $"{texture?.Width ?? 0}x{texture?.Height ?? 0}";
                PlayerModelWidget playerModelWidget = containerWidget.Children.Find<PlayerModelWidget>("CharacterSkinItem.Model");
                playerModelWidget.PlayerClass = m_playerData.PlayerClass;
                playerModelWidget.CharacterSkinTexture = texture;
                return containerWidget;
            }, (object item) => {
                m_playerData.CharacterSkinName = (string)item;
                if (m_playerData.IsDefaultName) {
                    m_playerData.ResetName();
                }
            });
            DialogsManager.ShowDialog(ParentWidget, dialog);
        }
        if (m_controlsButton.IsClicked && !m_isClientSetup) {
            DialogsManager.ShowDialog(ParentWidget, new ListSelectionDialog(LanguageControl.Get(PlayerScreen.fName, "2"), m_allInputDevices, 56f, (object d) => new InputDeviceWidget {
                Device = (WidgetInputDevice)d
            }, (object d) => {
                WidgetInputDevice widgetInputDevice = (WidgetInputDevice)d;
                m_playerData.InputDevice = widgetInputDevice;
                foreach (PlayerData playersDatum in m_playerData.SubsystemPlayers.PlayersData) {
                    if (playersDatum != m_playerData && playersDatum.IsLocal && (playersDatum.InputDevice & widgetInputDevice) != 0) {
                        playersDatum.InputDevice &= ~widgetInputDevice;
                    }
                }
            }));
        }
        if (m_isClientSetup) {
            UpdateClientButtons();
            m_nameWasInvalid = false;
            return;
        }
        if (m_addButton.IsClicked && VerifyName()) {
            m_playerData.SubsystemPlayers.AddPlayerData(m_playerData);
            Close();
        }
        if (m_deleteButton.IsClicked) {
            DialogsManager.ShowDialog(ParentWidget, new MessageDialog(LanguageControl.Warning, LanguageControl.Get(PlayerScreen.fName, "3"), LanguageControl.Ok, LanguageControl.Cancel, (MessageDialogButton b) => {
                if (b == MessageDialogButton.Button1) {
                    m_playerData.SubsystemPlayers.RemovePlayerData(m_playerData);
                    Close();
                }
            }));
        }
        if (m_playButton.IsClicked && VerifyName()) {
            m_playerData.SubsystemPlayers.AddPlayerData(m_playerData);
            Close();
        }
        if (m_addAnotherButton.IsClicked && VerifyName()) {
            ContainerWidget parentWidget = ParentWidget;
            Project project = m_playerData.SubsystemPlayers.Project;
            m_playerData.SubsystemPlayers.AddPlayerData(m_playerData);
            Close();
            FullScreenDialog.Show(parentWidget, new PlayerDialog(Mode.Initial, project));
            return;
        }
        if ((Input.Back || Input.Cancel || Children.Find<ButtonWidget>("TopBar.Back").IsClicked) && VerifyName()) {
            if (m_mode == Mode.Initial) {
                Close();
                GameManager.SaveProject(waitForCompletion: true, showErrorDialog: true);
                GameManager.DisposeProject();
                ScreensManager.SwitchScreen("MainMenu");
                return;
            }
            if (m_mode == Mode.Add || m_mode == Mode.Edit) {
                Close();
                return;
            }
        }
        m_nameWasInvalid = false;
    }

    private void UpdateClientButtons() {
        if (NetworkManager.Role != NetworkRole.Client) {
            return;
        }
        ClientSession client = NetworkManager.Client;
        if (client == null || client.End != null) {
            return;
        }
        if (m_playButton.IsClicked && m_joiningDialog == null && VerifyName()) {
            string text = m_nameTextBox.Text.Trim();
            if (text != m_playerData.Name) {
                m_playerData.Name = text;
            }
            PlayerClass playerClass = m_playerData.PlayerClass;
            string skinName = NetworkSkins.Sanitize(playerClass, m_playerData.CharacterSkinName);
            NetworkManager.RequestCreatePlayer(playerClass, skinName, text);
            if (client.HasSentCreatePlayer) {
                SettingsManager.PlayerName = text;
                SettingsManager.SaveSettings();
                m_joiningDialog = new BusyDialog(NetworkUi.Text("NetworkUi.Joining", "Joining"), null);
                DialogsManager.ShowDialog(ParentWidget, m_joiningDialog);
            }
        }
        if (m_joiningDialog != null) {
            if (NetworkManager.ClientHasOwnPlayer) {
                Close();
            }
        }
        else if (Input.Back || Input.Cancel || Children.Find<ButtonWidget>("TopBar.Back").IsClicked) {
            NetworkUi.ConfirmLeave(this);
        }
    }

    public static string GetDeviceDisplayName(WidgetInputDevice device) => PlayerScreen.GetDeviceDisplayName(device);

    private void ApplyName() {
        if (m_playerData == null)
            return;
        if (VerifyName())
            m_playerData.Name = m_nameTextBox.Text.Trim();
        else
            m_nameWasInvalid = true;
    }

    private bool VerifyName() {
        if (m_nameWasInvalid) {
            return false;
        }
        string name = m_nameTextBox.Text.Trim();
        string error = UsesNetworkNameRules ? NameFilter.CheckPlayerName(name) : null;
        if (error == null && (UsesNetworkNameRules ? NameFilter.VerifyNewName(name) : PlayerData.VerifyName(name))) {
            return true;
        }
        DialogsManager.ShowDialog(ParentWidget, new MessageDialog(LanguageControl.Error, UsesNetworkNameRules ? error ?? NetworkUi.Text("NetworkUi.ChooseName", "Choose another name") : LanguageControl.Get(PlayerScreen.fName, "12"), LanguageControl.Ok, null, null));
        return false;
    }
}
