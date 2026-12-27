using System.Xml.Linq;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;
using XmlUtilities;

namespace Game {
    public static class GameManager {
        public static WorldInfo m_worldInfo;

        public static Project m_project;

        public static SubsystemUpdate m_subsystemUpdate;

        public static ManualResetEvent m_saveCompleted = new(true);

        public static Project Project => m_project;

        public static WorldInfo WorldInfo => m_worldInfo;

        public static int UpdatesCount { get; private set; }

        public static bool IsDisposingProject { get; private set; }

        public static List<Func<bool>> SyncDispatcher = [];

        public static event Action<Project> ProjectDisposed;

        public const string fName = "GameManager";

        public static void RepairAndUpgradeWorld(WorldInfo worldInfo) {
            ArgumentNullException.ThrowIfNull(worldInfo);
            if (worldInfo.IsNetworkClient) {
                throw new InvalidOperationException("A remote world cannot be upgraded on the client.");
            }
            m_saveCompleted.WaitOne();
            WorldsManager.RepairWorldIfNeeded(worldInfo.DirectoryName);
            VersionsManager.UpgradeWorld(worldInfo.DirectoryName);
            worldInfo.SerializationVersion = VersionsManager.SerializationVersion;
        }

        public static void LoadProject(WorldInfo worldInfo, ContainerWidget gamesWidget) {
            LoadProject(worldInfo, gamesWidget, hostOnly: false);
        }

        internal static void LoadProject(WorldInfo worldInfo, ContainerWidget gamesWidget, bool hostOnly) {
            ArgumentNullException.ThrowIfNull(worldInfo);
            DisposeProject();
            RepairAndUpgradeWorld(worldInfo);
            LoadPreparedProject(worldInfo, gamesWidget);
        }

        // 加载界面已在后台线程完成修复和转换，避免在主线程再读两遍 Project.xml。
        internal static void LoadPreparedProject(WorldInfo worldInfo, ContainerWidget gamesWidget) {
            BlocksManager.LoadBlocksStaticly = string.IsNullOrEmpty(worldInfo.APIVersion);
            ProjectData projectData;
            using (Stream stream = Storage.OpenFile(Storage.CombinePaths(worldInfo.DirectoryName, "Project.xml"), OpenFileMode.Read)) {
                ValuesDictionary valuesDictionary = new();
                ValuesDictionary valuesDictionary2 = new();
                valuesDictionary.SetValue("GameInfo", valuesDictionary2);
                valuesDictionary2.SetValue("WorldDirectoryName", worldInfo.DirectoryName);
                ValuesDictionary valuesDictionary3 = new();
                valuesDictionary.SetValue("Views", valuesDictionary3);
                valuesDictionary3.SetValue("GamesWidget", gamesWidget);
                XElement projectNode = XmlUtils.LoadXmlFromStream(stream, null, true);
                ModsManager.HookAction(
                    "ProjectXmlLoad",
                    loader => {
#pragma warning disable CS0618
                        loader.ProjectXmlLoad(projectNode);
#pragma warning restore CS0618
                        loader.ProjectXmlLoad(projectNode, worldInfo, gamesWidget);
                        return false;
                    }
                );
                projectData = new ProjectData(DatabaseManager.GameDatabase, projectNode, valuesDictionary, true);
            }
            LoadProject(worldInfo, projectData, gamesWidget);
        }

        public static void LoadProject(WorldInfo worldInfo, ProjectData projectData, ContainerWidget gamesWidget) {
            ArgumentNullException.ThrowIfNull(worldInfo);
            ArgumentNullException.ThrowIfNull(projectData);
            projectData.ValuesDictionary.GetValue<ValuesDictionary>("Views", null)?.SetValue("GamesWidget", gamesWidget);
            if (NetworkManager.Role == NetworkRole.Client || worldInfo.IsNetworkClient) {
                LoadNetworkProject(worldInfo, projectData);
                Log.Information($"Loaded network world, GameMode={worldInfo.WorldSettings.GameMode}, VisibilityRange={SettingsManager.VisibilityRange}.");
            }
            else {
                CreateProject(worldInfo, projectData);
                CompleteLocalWorldLoad(worldInfo);
            }
            GC.Collect();
        }

        internal static void LoadNetworkProject(WorldInfo worldInfo, ProjectData data) {
            ArgumentNullException.ThrowIfNull(worldInfo);
            ArgumentNullException.ThrowIfNull(data);
            worldInfo.IsNetworkClient = true;
            CreateProject(worldInfo, data);
        }

        static void CreateProject(WorldInfo worldInfo, ProjectData projectData) {
            DisposeProject();
            m_saveCompleted.WaitOne();
            BlocksManager.LoadBlocksStaticly = string.IsNullOrEmpty(worldInfo.APIVersion);
            Project.OnProjectLoad += OnProjectLoaded;
            Project.EntityAdded += OnEntityAdded;
            Project.EntityRemoved += OnEntityRemoved;
            Entity.EntityComponentsInitialized += OnEntityComponentsInitialized;
            Project.BeforeSubsystemsAndEntitiesLoad += BeforeSubsystemsAndEntitiesLoad;
            Project project = null;
            try {
                project = new Project(DatabaseManager.GameDatabase, projectData);
                m_subsystemUpdate = project.FindSubsystem<SubsystemUpdate>(true);
                m_project = project;
                m_worldInfo = worldInfo;
            }
            catch {
                DetachProjectHooks();
                project?.Dispose();
                PlayedTimeTracker.StopProject();
                throw;
            }
        }

        static void DetachProjectHooks() {
            Project.OnProjectLoad -= OnProjectLoaded;
            Project.EntityAdded -= OnEntityAdded;
            Project.EntityRemoved -= OnEntityRemoved;
            Entity.EntityComponentsInitialized -= OnEntityComponentsInitialized;
            Project.BeforeSubsystemsAndEntitiesLoad -= BeforeSubsystemsAndEntitiesLoad;
        }

        static void OnProjectLoaded(Project project) {
            PlayedTimeTracker.StartProject(project);
            ModsManager.HookAction("OnProjectLoaded", loader => {
                loader.OnProjectLoaded(project);
                return false;
            });
        }

        static void OnEntityAdded(object sender, EntityAddRemoveEventArgs arg) {
            ModsManager.HookAction("OnEntityAdd", loader => {
                loader.OnEntityAdd(arg.Entity);
                return false;
            });
        }

        static void OnEntityRemoved(object sender, EntityAddRemoveEventArgs arg) {
            ModsManager.HookAction("OnEntityRemove", loader => {
                loader.OnEntityRemove(arg.Entity);
                return false;
            });
        }

        static void OnEntityComponentsInitialized(Entity entity, List<KeyValuePair<int, Component>> componentList) {
            ModsManager.HookAction("EntityComponentsInitialized", loader => {
                loader.EntityComponentsInitialized(entity, componentList);
                return false;
            });
        }

        static void BeforeSubsystemsAndEntitiesLoad(Project project) {
            ModsManager.HookAction("ProjectBeforeSubsystemsAndEntitiesLoad", loader => {
                loader.ProjectBeforeSubsystemsAndEntitiesLoad(project);
                return false;
            });
        }

        static void CompleteLocalWorldLoad(WorldInfo worldInfo) {
            Log.Information(
                LanguageControl.Get(fName, "1"),
                LanguageControl.Get("GameMode", worldInfo.WorldSettings.GameMode.ToString()),
                LanguageControl.Get("StartingPositionMode", worldInfo.WorldSettings.StartingPositionMode.ToString()),
                worldInfo.WorldSettings.Name,
                SettingsManager.VisibilityRange.ToString(),
                LanguageControl.Get("ResolutionMode", SettingsManager.ResolutionMode.ToString())
            );
        }

        public static bool IsSaveAllowed(WorldInfo worldInfo) => worldInfo?.IsNetworkClient != true;

        internal static bool IsSaveAllowed(SubsystemNetwork network) => network?.IsAuthority ?? true;

        public static void SaveProject(bool waitForCompletion, bool showErrorDialog) {
            Project project = m_project;
            if (project != null && IsSaveAllowed(m_worldInfo) && IsSaveAllowed(project.FindSubsystem<SubsystemNetwork>(false))) {
                double realTime = Time.RealTime;
                ProjectData projectData = project.FindSubsystem<SubsystemPlayers>(false)?.SaveProjectData() ?? project.Save();
                string directoryName = project.FindSubsystem<SubsystemGameInfo>(true).DirectoryName;
                m_saveCompleted.WaitOne();
                m_saveCompleted.Reset();
                Task.Run(() => InternalSaveProject(projectData, directoryName, showErrorDialog));
                if (waitForCompletion) {
                    m_saveCompleted.WaitOne();
                }
                Log.Verbose(string.Format(LanguageControl.Get(fName, "4"), Math.Round((Time.RealTime - realTime) * 1000.0)));
            }
        }

        public static void InternalSaveProject(ProjectData projectData, string directoryName, bool showErrorDialog) {
            try {
                // 保留模组可直接调用的旧入口，也要排除远端世界。
                if (!IsSaveAllowed(m_worldInfo)) {
                    return;
                }
                string projectFileName = Storage.CombinePaths(directoryName, "Project.xml");
                WorldsManager.MakeQuickWorldBackup(directoryName);
                XElement xElement = new("Project");
                ModsManager.HookAction(
                    "ProjectXmlSave",
                    loader => {
                        loader.ProjectXmlSave(xElement);
                        return false;
                    }
                );
                projectData.Save(xElement);
                XmlUtils.SetAttributeValue(xElement, "Version", VersionsManager.SerializationVersion);
                XmlUtils.SetAttributeValue(xElement, "APIVersion", ModsManager.APIVersionString);
                Storage.CreateDirectory(directoryName);
                PlayedTimeTracker.OnProjectXmlSaved();
                ModsManager.HookAction(
                    "OnProjectXmlSaved",
                    loader => {
                        loader.OnProjectXmlSaved(xElement);
                        return false;
                    }
                );
                string pending = projectFileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try {
                    using (Stream stream = Storage.OpenFile(pending, OpenFileMode.Create)) {
                        XmlUtils.SaveXmlToStream(xElement, stream, null, true);
                    }
                    Storage.MoveFileSafely(pending, projectFileName);
                }
                finally {
                    Storage.TryDeleteFile(pending);
                }
            }
            catch (Exception ex) {
                if (showErrorDialog) {
                    Dispatcher.Dispatch(
                        delegate {
                            DialogsManager.ShowDialog(
                                null,
                                new MessageDialog(
                                    LanguageControl.Get(fName, "2"),
                                    $"{ex.Message}\n{LanguageControl.Get(fName, "3")}",
                                    LanguageControl.Ok,
                                    null,
                                    null
                                )
                            );
                        }
                    );
                }
                Log.Error($"{LanguageControl.Get(fName, "2")}\n{ex}");
            }
            finally {
                m_saveCompleted.Set();
            }
        }

        public static void UpdateProject() {
            if (SyncDispatcher.Count > 0
                && SyncDispatcher[0].Invoke()) {
                SyncDispatcher.RemoveAt(0);
            }
            if (m_project != null) {
                UpdatesCount++;
                m_subsystemUpdate.Update();
            }
        }

        public static void DisposeProject() {
            Project project = m_project;
            if (project == null || IsDisposingProject) {
                return;
            }
            IsDisposingProject = true;
            try {
                try {
                    ProjectDisposed?.Invoke(project);
                }
                finally {
                    project.Dispose();
                }
            }
            finally {
                DetachProjectHooks();
                m_project = null;
                m_subsystemUpdate = null;
                m_worldInfo = null;
                IsDisposingProject = false;
                PlayedTimeTracker.StopProject();
                ModsManager.HookAction("OnProjectDisposed", loader => {
                    loader.OnProjectDisposed();
                    return false;
                });
            }
            GC.Collect();
        }
    }
}
