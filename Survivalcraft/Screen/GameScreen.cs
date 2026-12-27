using System.Xml.Linq;
using Engine;
using Engine.Graphics;

namespace Game {
    public class GameScreen : Screen {
        public double m_lastAutosaveTime;

        bool m_hadRemoteClients;
        readonly GamesWidget m_gamesWidget;
        bool m_isInputBlocked;

        public static PlayersDialog hostingPage;
        public bool IsCovered { get; private set; }

        public GameScreen() {
            XElement node = ContentManager.Get<XElement>("Screens/GameScreen");
            LoadContents(this, node);
            IsDrawRequired = true;
            m_gamesWidget = Children.Find<GamesWidget>("GamesWidget");
            // Mod reloads rebuild the screen table without disposing the old game screen.
            Window.Deactivated -= SaveWhenInactive;
            Window.Deactivated += SaveWhenInactive;
            Window.Closed -= GameManager.DisposeProject;
            Window.Closed += GameManager.DisposeProject;
        }

        static void SaveWhenInactive() {
            GameManager.SaveProject(true, false);
        }

        public override void Enter(object[] parameters) {
            IsCovered = false;
            m_isInputBlocked = false;
            m_hadRemoteClients = false;
            m_gamesWidget.IsEnabled = true;
            m_gamesWidget.IsVisible = true;
            if (GameManager.Project != null) {
                GameManager.Project.FindSubsystem<SubsystemAudio>(true).Unmute();
            }
            MusicManager.StopMusic();
            MusicManager.CurrentMix = MusicManager.Mix.InGame;
        }

        public override void Leave() {
            NetworkUi.HideHostAwayDialog();
            NetworkUi.HideLeaveConfirmDialog();
            HostingPanelState.UpdateScreenKeepAwake();
            hostingPage = null;
            if (GameManager.Project != null) {
                GameManager.Project.FindSubsystem<SubsystemAudio>(true).Mute();
                GameManager.SaveProject(true, true);
            }
            ShowHideCursors(true);
            MusicManager.CurrentMix = MusicManager.Mix.Menu;
        }

        public static void GetInputState(bool attached, bool hasDialogs, bool covered, out bool blocked, out bool enabled) {
            blocked = attached && hasDialogs;
            enabled = !blocked && !covered;
        }

        void UpdateCovering() {
            bool covered = FullScreenDialog.HasPages(this);
            if (covered != IsCovered) {
                IsCovered = covered;
                if (GameManager.Project != null) {
                    SubsystemAudio audio = GameManager.Project.FindSubsystem<SubsystemAudio>(true);
                    if (covered) {
                        audio.Mute();
                        GameManager.SaveProject(!NetworkManager.IsSessionAttached, true);
                    }
                    else {
                        audio.Unmute();
                    }
                }
                MusicManager.CurrentMix = covered ? MusicManager.Mix.Menu : MusicManager.Mix.InGame;
            }
            if (covered && NetworkManager.IsHostOnly) {
                MusicManager.CurrentMix = MusicManager.Mix.None;
            }
            GetInputState(NetworkManager.IsSessionAttached, DialogsManager.HasDialogs(this), covered, out m_isInputBlocked, out bool enabled);
            m_gamesWidget.IsEnabled = enabled;
            m_gamesWidget.IsVisible = !covered || !FullScreenDialog.HasOpaquePage(this);
        }

        void BlockGameInput() {
            foreach (Widget child in m_gamesWidget.Children) {
                if (child is GameWidget gameWidget) {
                    gameWidget.WidgetsHierarchyInput ??= new WidgetInput(WidgetInputDevice.None);
                    gameWidget.WidgetsHierarchyInput.Clear();
                }
            }
        }

        public override void Update() {
            if (NetworkManager.ClosePendingHostOnlyWorld()) {
                return;
            }
            NetworkUi.UpdateClientJoin(this);
            if (NetworkManager.IsHostOnly || HostingPanelState.hostScreenAwake) {
                hostingPage = PlayersDialog.FindHostPage();
                switch (HostingPanelState.GetPanelAction(NetworkManager.IsHostOnly, hostingPage != null, GameManager.Project != null)) {
                    case HostingPanelAction.Show:
                        hostingPage = new PlayersDialog(null);
                        FullScreenDialog.Show(this, hostingPage);
                        break;
                    case HostingPanelAction.CloseStack:
                        PlayersDialog page = hostingPage;
                        hostingPage = null;
                        page.CloseStack();
                        break;
                }
                HostingPanelState.UpdateScreenKeepAwake();
            }
            UpdateCovering();
            if (GameManager.Project != null && (!IsCovered || NetworkManager.IsSessionAttached)) {
                double realTime = Time.RealTime;
                bool hasRemoteClients = NetworkManager.HasRemoteClients;
                WorldSaveDecision decision = ParkedPlayers.DecideSave(
                    NetworkManager.IsHostOnly, m_hadRemoteClients, hasRemoteClients, realTime - m_lastAutosaveTime > 300.0
                );
                m_hadRemoteClients = hasRemoteClients;
                if (decision != WorldSaveDecision.None) {
                    m_lastAutosaveTime = realTime;
                    if (decision != WorldSaveDecision.AutosaveSkipped) {
                        GameManager.SaveProject(false, true);
                    }
                    SettingsManager.SaveSettings();
                }
                if (MarketplaceManager.IsTrialMode
                    && GameManager.Project.FindSubsystem<SubsystemGameInfo>(true).TotalElapsedGameTime > 1140.0) {
                    GameManager.SaveProject(true, false);
                    GameManager.DisposeProject();
                    ScreensManager.SwitchScreen("TrialEnded");
                    return;
                }
                if (m_isInputBlocked) {
                    BlockGameInput();
                }
                GameManager.UpdateProject();
            }
            ShowHideCursors(
                GameManager.Project == null
                || DialogsManager.HasDialogs(this)
                || DialogsManager.HasDialogs(RootWidget)
                || ScreensManager.CurrentScreen != this
            );
        }

        public override void Draw(DrawContext dc) {
            if (!ScreensManager.IsAnimating
                && SettingsManager.ResolutionMode == ResolutionMode.High) {
                Display.Clear(Color.Black, 1f, 0);
            }
        }

        public void ShowHideCursors(bool show) {
            Input.IsMouseCursorVisible = show;
            Input.IsPadCursorVisible = show;
            Input.IsVrCursorVisible = show;
        }
    }
}