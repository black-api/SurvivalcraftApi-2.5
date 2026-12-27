using Engine;
using System.Xml.Linq;

namespace Game {
    public class GameLoadingScreen : Screen {
        public WorldInfo m_worldInfo;

        public string m_worldSnapshotName;

        public LabelWidget m_loadingLabel;

        readonly LabelWidget m_detailLabel;
        readonly Widget m_leavePanel;
        readonly ButtonWidget m_leaveButton;
        bool m_isClientMode;
        bool m_buildingShown;
        bool m_switched;
        bool m_trialStopped;

        public StateMachine m_stateMachine = new();

        public volatile bool m_upgradeCompleted;

        public volatile Exception m_upgradeError;
        public static string fName = "GameLoadingScreen";

        public GameLoadingScreen() {
            XElement node = ContentManager.Get<XElement>("Screens/GameLoadingScreen");
            LoadContents(this, node);
            m_loadingLabel = Children.Find<LabelWidget>("LoadingLabel", false) ?? Children.Find<LabelWidget>(false);
            m_detailLabel = Children.Find<LabelWidget>("DetailLabel", false);
            m_leavePanel = Children.Find("LeavePanel", false);
            m_leaveButton = Children.Find<ButtonWidget>("LeaveButton", false);
            m_stateMachine.AddState(
                "WaitingForFadeIn",
                null,
                delegate {
                    if (!ScreensManager.IsAnimating) {
                        if (string.IsNullOrEmpty(m_worldSnapshotName)) {
                            m_stateMachine.TransitionTo("Upgrading");
                        }
                        else {
                            m_stateMachine.TransitionTo("RestoringSnapshot");
                        }
                    }
                },
                null
            );
            m_stateMachine.AddState(
                "Upgrading",
                delegate {
                    GameManager.DisposeProject();
                    m_upgradeCompleted = false;
                    m_upgradeError = null;
                    Task.Run(
                        delegate {
                            try {
                                GameManager.RepairAndUpgradeWorld(m_worldInfo);
                                m_upgradeCompleted = true;
                            }
                            catch (Exception upgradeError) {
                                m_upgradeError = upgradeError;
                            }
                        }
                    );
                },
                delegate {
                    if (m_upgradeCompleted) {
                        m_stateMachine.TransitionTo("Loading");
                    }
                    else if (m_upgradeError != null) {
                        throw m_upgradeError;
                    }
                },
                null
            );
            m_stateMachine.AddState(
                "Loading",
                null,
                delegate {
                    ContainerWidget gamesWidget = ScreensManager.FindScreen<GameScreen>("Game").Children.Find<ContainerWidget>("GamesWidget");
                    GameManager.LoadPreparedProject(m_worldInfo, gamesWidget);
                    ScreensManager.SwitchScreen("Game");
                    if (NetworkManager.IsRestartingHostedWorld) {
                        ResumeHosting();
                    }
                    else if (NetworkManager.IsAvailable) {
                        NetworkUi.HostOnStart(m_worldInfo, ScreensManager.FindScreen<GameScreen>("Game"));
                    }
                },
                null
            );
            m_stateMachine.AddState(
                "RestoringSnapshot",
                null,
                delegate {
                    GameManager.DisposeProject();
                    WorldsManager.RestoreWorldFromSnapshot(m_worldInfo.DirectoryName, m_worldSnapshotName);
                    m_stateMachine.TransitionTo("Upgrading");
                },
                null
            );
        }

        void ResumeHosting() {
            bool resumed = NetworkManager.ResumeHostingAfterRestart(out string error, out ClientFailure? failure, out bool hostOnly);
            if (hostOnly && (!resumed || !NetworkManager.IsHostOnly)) {
                NetworkUi.CloseHostedWorld(NetworkUi.GetHostErrorTitle(failure), error ?? "Hosting did not start again, so the world was closed.");
            }
            else if (!resumed) {
                DialogsManager.ShowDialog(
                    ScreensManager.FindScreen<GameScreen>("Game"),
                    new MessageDialog(NetworkUi.GetHostErrorTitle(failure), error ?? "Hosting failed.", LanguageControl.Ok, null, null)
                );
            }
        }

        bool UpdateClientStatus() {
            if (!NetworkManager.GetClientStatus(out string title, out string details)) {
                return false;
            }
            if (m_loadingLabel != null) {
                m_loadingLabel.Text = title ?? string.Empty;
            }
            if (m_detailLabel != null) {
                m_detailLabel.Text = details ?? string.Empty;
            }
            return true;
        }

        void UpdateClientMode() {
            if (!UpdateClientStatus()) {
                if (!ScreensManager.IsAnimating && ScreensManager.CurrentScreen == this) {
                    ScreensManager.SwitchScreen(ScreensManager.ContainsScreen("JoinGame") ? "JoinGame" : "Play");
                }
                return;
            }
            if (m_leaveButton?.IsClicked == true || Input.Back || Input.Cancel) {
                NetworkManager.Leave();
                return;
            }
            ClientSession client = NetworkManager.Client;
            if (client == null || client.End != null) {
                return;
            }
            if (client.State == ClientJoinState.BuildingProject) {
                if (!m_buildingShown) {
                    m_buildingShown = true;
                    return;
                }
                NetworkManager.BuildClientWorld(ScreensManager.FindScreen<GameScreen>("Game").Children.Find<GamesWidget>("GamesWidget"));
            }
            if (client.End == null && client.State == ClientJoinState.ReceivingWorld
                && !m_switched && NetworkManager.ClientJoinStep > ClientJoinUiStep.LoadingScreen) {
                m_switched = true;
                ScreensManager.SwitchScreen("Game");
            }
        }

        public override void Update() {
            try {
                if (m_trialStopped) {
                    if (!ScreensManager.IsAnimating) {
                        m_trialStopped = false;
                        NetworkUi.StopsTrial();
                    }
                }
                else if (m_isClientMode) {
                    UpdateClientMode();
                }
                else {
                    m_stateMachine.Update();
                    if (m_loadingLabel != null) {
                        m_loadingLabel.Text = NetworkManager.IsRestartingHostedWorld
                            ? NetworkUi.Text("NetworkUi.RestartingAdventure", "Restarting the adventure")
                            : ProgressManager.OperationName;
                    }
                }
            }
            catch (Exception ex) {
                Log.Error($"Error loading world: {ex}");
                if (m_isClientMode) {
                    NetworkManager.Leave();
                    return;
                }
                NetworkManager.CancelHostedRestart();
                ScreensManager.SwitchScreen(ScreensManager.PreviousScreen);
                ViewGameLogDialog dialog = new();
                dialog.SetErrorHead(11, 10);
                DialogsManager.ShowDialog(null, dialog);
            }
        }

        public override void Enter(object[] parameters) {
            m_isClientMode = parameters[0] != null && parameters[0] is not WorldInfo;
            m_worldInfo = parameters[0] as WorldInfo;
            m_buildingShown = false;
            m_switched = false;
            m_trialStopped = false;
            if (m_detailLabel != null) {
                m_detailLabel.Text = string.Empty;
                m_detailLabel.IsVisible = m_isClientMode;
            }
            if (m_leavePanel != null) {
                m_leavePanel.IsVisible = m_isClientMode;
            }
            if (m_isClientMode) {
                m_worldSnapshotName = null;
                UpdateClientStatus();
                return;
            }
            m_worldSnapshotName = (string)parameters[1];
            m_trialStopped = NetworkManager.IsAvailable && MarketplaceManager.IsTrialMode && NetworkUi.IsHostedLoad(m_worldInfo);
            if (!m_trialStopped) {
                m_stateMachine.TransitionTo("WaitingForFadeIn");
                ProgressManager.UpdateProgress(LanguageControl.GetContentWidgets(fName, 1), 0f);
            }
            OriginalCommunityContentScreen originalCommunityContentScreen = ScreensManager.FindScreen<OriginalCommunityContentScreen>("OriginalCommunityContent");
            if (originalCommunityContentScreen != null) {
                originalCommunityContentScreen.m_listPanel.ClearItems();
                originalCommunityContentScreen.m_listPanel.ScrollPosition = 0f;
                originalCommunityContentScreen.m_itemsCacheExpiryTime = 0;
            }
        }
    }
}