using System.Xml.Linq;
using Engine;
using TemplatesDatabase;

namespace Game {
    public class ModifyWorldScreen : Screen {
        public TextBoxWidget m_nameTextBox;

        public LabelWidget m_seedLabel;

        public ButtonWidget m_gameModeButton;

        public ButtonWidget m_worldOptionsButton;

        public LabelWidget m_errorLabel;

        public LabelWidget m_descriptionLabel;

        public ButtonWidget m_applyButton;

        public ButtonWidget m_deleteButton;

        public ButtonWidget m_uploadButton;

        public string m_directoryName;

        public WorldSettings m_worldSettings;

        WorldSettings m_originalWorldSettings;

        public ValuesDictionary m_worldSettingsData = [];

        public ValuesDictionary m_originalWorldSettingsData = [];

        public bool m_changingGameModeAllowed;

        public bool m_cruelAllowed = true;

        readonly ButtonWidget m_networkButton;
        ServerSettings m_hostSettings;
        ServerSettings m_originalHostSettings;

        public const string fName = "ModifyWorldScreen";

        public ModifyWorldScreen() {
            XElement node = ContentManager.Get<XElement>("Screens/ModifyWorldScreen");
            LoadContents(this, node);
            m_networkButton = Children.Find<ButtonWidget>("Network", false);
            Widget networkRow = Children.Find("NetworkRow", false) ?? m_networkButton;
            if (networkRow != null) {
                networkRow.IsVisible = NetworkManager.IsAvailable;
            }
            m_nameTextBox = Children.Find<TextBoxWidget>("Name");
            m_seedLabel = Children.Find<LabelWidget>("Seed");
            m_gameModeButton = Children.Find<ButtonWidget>("GameMode");
            m_worldOptionsButton = Children.Find<ButtonWidget>("WorldOptions");
            m_errorLabel = Children.Find<LabelWidget>("Error");
            m_descriptionLabel = Children.Find<LabelWidget>("Description");
            m_applyButton = Children.Find<ButtonWidget>("Apply");
            m_deleteButton = Children.Find<ButtonWidget>("Delete");
            m_uploadButton = Children.Find<ButtonWidget>("Upload");
            m_nameTextBox.TextChanged += delegate { m_worldSettings.Name = m_nameTextBox.Text; };
            m_nameTextBox.MaximumLength = 128;
        }

        public override void Enter(object[] parameters) {
            if (!(ScreensManager.PreviousScreen is IWorldOptionsScreen)) {
                m_directoryName = (string)parameters[0];
                m_hostSettings = null;
                m_originalHostSettings = NetworkManager.IsAvailable ? ServerSettings.LoadFromWorld(m_directoryName) : null;
                m_worldSettings = (WorldSettings)parameters[1];
                m_originalWorldSettingsData.Clear();
                m_worldSettings.Save(m_originalWorldSettingsData, true);
                m_originalWorldSettings = new WorldSettings();
                m_originalWorldSettings.Load(m_originalWorldSettingsData);
                m_changingGameModeAllowed = m_worldSettings.GameMode != GameMode.Cruel;
            }
        }

        public override void Update() {
            if (FullScreenDialog.HasPages(this)) {
                return;
            }
            if (m_networkButton?.IsClicked == true && NetworkManager.IsAvailable) {
                FullScreenDialog.Show(this, new HostGameDialog(
                    HostGameDialog.Mode.WorldSettings,
                    m_hostSettings ?? m_originalHostSettings ?? new ServerSettings(),
                    m_worldSettings,
                    m_directoryName,
                    delegate(ServerSettings settings, out ClientFailure? failure) {
                        failure = null;
                        m_hostSettings = settings.Clone();
                        return null;
                    }
                ));
                return;
            }
            if (m_gameModeButton.IsClicked && m_changingGameModeAllowed) {
                DialogsManager.ShowDialog(
                    null,
                    new SelectGameModeDialog(string.Empty, true, m_cruelAllowed, delegate(GameMode gameMode) { m_worldSettings.GameMode = gameMode; })
                );
            }
            m_worldSettingsData.Clear();
            m_worldSettings.Save(m_worldSettingsData, true);
            bool worldChanged = !CompareValueDictionaries(m_originalWorldSettingsData, m_worldSettingsData);
            bool networkChanged = m_hostSettings != null
                && HostGameDialog.GetSettingsKey(m_hostSettings) != HostGameDialog.GetSettingsKey(m_originalHostSettings);
            bool flag = worldChanged || networkChanged;
            if (m_networkButton != null) {
                m_networkButton.Text = (m_hostSettings ?? m_originalHostSettings)?.HostOnStart == true
                    ? NetworkUi.Text("NetworkUi.Hosted", "Hosted")
                    : LanguageControl.GetContentWidgets(NewWorldScreen.fName, "NotHosted");
            }
            bool flag2 = WorldsManager.ValidateWorldName(m_worldSettings.Name);
            m_nameTextBox.Text = m_worldSettings.Name;
            m_seedLabel.Text = $"{(string.IsNullOrEmpty(m_worldSettings.Seed) ? LanguageControl.Get(fName, "6") : m_worldSettings.Seed)} ({m_worldSettings.WorldSeed})";
            m_gameModeButton.Text = LanguageControl.Get("GameMode", m_worldSettings.GameMode.ToString());
            m_gameModeButton.IsEnabled = m_changingGameModeAllowed;
            m_errorLabel.IsVisible = !flag2;
            m_descriptionLabel.IsVisible = flag2;
            m_uploadButton.IsEnabled = flag2 && !flag;
            m_applyButton.IsEnabled = flag2 && flag;
            m_descriptionLabel.Text = StringsManager.GetString($"GameMode.{m_worldSettings.GameMode}.Description");
            if (m_worldOptionsButton.IsClicked) {
                ScreensManager.SwitchScreen("WorldOptions", m_worldSettings, true);
            }
            if (m_deleteButton.IsClicked) {
                Dialog dialog = null;
                if (SettingsManager.DeleteWorldNeedToText) {
                    TextBoxDialog textBoxDialog = new(
                        LanguageControl.Get(fName, 1) + LanguageControl.Get(fName, 5),
                        string.Empty,
                        3,
                        delegate(string content) {
                            if (content?.ToLowerInvariant() == "yes") {
                                WorldsManager.DeleteWorld(m_directoryName);
                                ScreensManager.SwitchScreen("Play");
                                // ReSharper disable AccessToModifiedClosure
                                DialogsManager.HideDialog(dialog);
                            }
                            else {
                                DialogsManager.HideDialog(dialog);
                            }
                        }
                    );
                    dialog = textBoxDialog;
                    textBoxDialog.Children.Find<LabelWidget>("TextBoxDialog.Title").Color = Color.Red;
                    textBoxDialog.AutoHide = false;
                }
                else {
                    dialog = new MessageDialog(
                        LanguageControl.Get(fName, 1),
                        LanguageControl.Get(fName, 2),
                        LanguageControl.Yes,
                        LanguageControl.No,
                        delegate(MessageDialogButton button) {
                            if (button == MessageDialogButton.Button1) {
                                WorldsManager.DeleteWorld(m_directoryName);
                                ScreensManager.SwitchScreen("Play");
                                DialogsManager.HideDialog(dialog);
                            }
                            else {
                                DialogsManager.HideDialog(dialog);
                                // ReSharper restore AccessToModifiedClosure
                            }
                        }
                    );
                }
                DialogsManager.ShowDialog(null, dialog);
            }
            if (m_uploadButton.IsClicked
                && flag2
                && !flag) {
                ExternalContentManager.ShowUploadUi(ExternalContentType.World, m_directoryName);
            }
            if (m_applyButton.IsClicked
                && flag2
                && flag) {
                if (networkChanged) {
                    string error = NetworkUi.SaveWorldSettings(m_hostSettings, m_directoryName);
                    if (error != null) {
                        DialogsManager.ShowDialog(this, new MessageDialog(
                            NetworkUi.Text("NetworkUi.Settings", "Network Settings"), error, LanguageControl.Ok, null, null
                        ));
                        return;
                    }
                }
                if (worldChanged) {
                    if (m_worldSettings.GameMode != GameMode.Creative && m_worldSettings.GameMode != GameMode.Adventure) {
                        m_worldSettings.ResetOptionsForNonCreativeMode(m_originalWorldSettings);
                    }
                    WorldsManager.ChangeWorld(m_directoryName, m_worldSettings);
                }
                ScreensManager.SwitchScreen("Play");
            }
            if (!Input.Back
                && !Input.Cancel
                && !Children.Find<ButtonWidget>("TopBar.Back").IsClicked) {
                return;
            }
            if (flag) {
                DialogsManager.ShowDialog(
                    null,
                    new MessageDialog(
                        LanguageControl.Get(fName, 3),
                        LanguageControl.Get(fName, 4),
                        LanguageControl.Yes,
                        LanguageControl.No,
                        delegate(MessageDialogButton button) {
                            if (button == MessageDialogButton.Button1) {
                                ScreensManager.SwitchScreen("Play");
                            }
                        }
                    )
                );
            }
            else {
                ScreensManager.SwitchScreen("Play");
            }
        }

        public static bool CompareValueDictionaries(ValuesDictionary d1, ValuesDictionary d2) {
            if (d1.Count != d2.Count) {
                return false;
            }
            foreach (KeyValuePair<string, object> item in d1) {
                object value = d2.GetValue<object>(item.Key, null);
                if (value is ValuesDictionary valuesDictionary) {
                    if (item.Value is not ValuesDictionary valuesDictionary2
                        || !CompareValueDictionaries(valuesDictionary, valuesDictionary2)) {
                        return false;
                    }
                }
                else if (!Equals(value, item.Value)) {
                    return false;
                }
            }
            return true;
        }
    }
}