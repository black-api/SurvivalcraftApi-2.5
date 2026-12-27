using System;
using System.Globalization;
using System.Linq;
using Engine;
using Engine.Serialization;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game;

public class ClientWorld : IClientWorld, IDisposable {
    public const string ProjectTemplateName = "GameProject";

    // Keep the client session outside the local worlds directory.
    private static string SessionDirectory => Storage.CombinePaths(ModsManager.DocPath, "Multiplayer/Session");

    private Project m_project;

    private ContainerWidget m_gamesWidget;

    private bool m_isDisposed;

    private bool m_ownsProject;

    private SubsystemPlayers m_subsystemPlayers;

    private PlayerData m_ownPlayer;

    public Project Project => m_project;

    public PlayerData PlayerData {
        get {
            if (m_isDisposed) {
                return null;
            }
            return m_ownPlayer;
        }
    }

    public bool IsPlayerSpawned {
        get {
            PlayerData ownPlayer;
            if (!m_isDisposed && (ownPlayer = m_ownPlayer) != null) {
                return ownPlayer.ComponentPlayer != null;
            }
            return false;
        }
    }

    public bool HasOwnPlayer {
        get {
            if (!m_isDisposed) {
                return m_ownPlayer != null;
            }
            return false;
        }
    }

    public static ClientWorld Create(WorldSnapshot snapshot, ClientSession session, ContainerWidget gamesWidget) {
        return Create(snapshot, session, gamesWidget, null);
    }

    public static ClientWorld Create(WorldSnapshot snapshot, ClientSession session, ContainerWidget gamesWidget, Func<WorldInfo, ProjectData, ContainerWidget, Project> loadProject) {
        if (snapshot == null) {
            throw new ArgumentNullException("snapshot");
        }
        if (session == null) {
            throw new ArgumentNullException("session");
        }
        if (gamesWidget == null) {
            throw new ArgumentNullException("gamesWidget");
        }
        if (NetworkManager.Role != NetworkRole.Client)
            throw new InvalidOperationException("Client worlds are built only with the client role.");
        GameDatabase gameDatabase = DatabaseManager.GameDatabase;
        DatabaseObject projectTemplate = gameDatabase.Database.FindDatabaseObject("GameProject", gameDatabase.ProjectTemplateType, throwIfNotFound: true);
        ValuesDictionary overrides = BuildOverrides(snapshot, gamesWidget, session.SnapshotTextureBytes != null);
        ProjectData projectData = new ProjectData(gameDatabase, projectTemplate, overrides);
        WorldInfo worldInfo = new WorldInfo {
            IsNetworkClient = true,
            APIVersion = ModsManager.APIVersionString,
            DirectoryName = SessionDirectory,
            SerializationVersion = VersionsManager.SerializationVersion,
            WorldSettings = snapshot.WorldSettings
        };
        ClientWorld clientWorld;
        if (loadProject == null) {
            GameManager.LoadProject(worldInfo, projectData, gamesWidget);
            clientWorld = new ClientWorld {
                m_project = GameManager.Project,
                m_gamesWidget = gamesWidget
            };
        }
        else {
            clientWorld = new ClientWorld {
                m_project = loadProject(worldInfo, projectData, gamesWidget),
                m_gamesWidget = gamesWidget,
                m_ownsProject = true
            };
        }
        try {
            // Mods can override block registration during project creation. Verify the effective mapping before replaying any state.
            NetworkModProfile.ValidateClientBlocks(snapshot.BlockOverrides);
            clientWorld.m_subsystemPlayers = clientWorld.m_project.FindSubsystem<SubsystemPlayers>(throwOnError: true);
            clientWorld.m_subsystemPlayers.PlayerAdded += clientWorld.HandlePlayerAdded;
            clientWorld.m_subsystemPlayers.PlayerRemoved += clientWorld.HandlePlayerRemoved;
            SubsystemFurnitureBlockBehavior furniture = clientWorld.m_project.FindSubsystem<SubsystemFurnitureBlockBehavior>(throwOnError: true);
            ApplyFurniture(snapshot, furniture);
            clientWorld.m_project.FindSubsystem<SubsystemTimeOfDay>(throwOnError: true).SetStartsTimeOfYear(snapshot.StartsTimeOfYear);
            clientWorld.m_project.FindSubsystem<SubsystemTime>(throwOnError: true).SetGameTime(snapshot.ServerGameTime);
            clientWorld.m_project.FindSubsystem<SubsystemGameInfo>(throwOnError: true).SetTotalElapsedGameTime(snapshot.TotalElapsedGameTime);
            clientWorld.m_project.FindSubsystem<SubsystemNetwork>(throwOnError: true).Attach(session);
            return clientWorld;
        }
        catch {
            clientWorld.Dispose();
            throw;
        }
    }

    public void Dispose() {
        if (m_isDisposed) {
            return;
        }
        m_isDisposed = true;
        if (m_gamesWidget != null) {
            Dialog[] array = DialogsManager.Dialogs.ToArray();
            foreach (Dialog dialog in array) {
                Widget parentWidget = dialog.ParentWidget;
                if (parentWidget != null && (parentWidget == m_gamesWidget || parentWidget.ParentWidget == m_gamesWidget || (parentWidget.ParentWidget != null && parentWidget.IsChildWidgetOf(m_gamesWidget)))) {
                    DialogsManager.HideDialog(dialog);
                }
            }
        }
        if (m_project != null) {
            if (m_ownsProject) {
                m_project.Dispose();
            }
            else if (GameManager.Project == m_project && !GameManager.IsDisposingProject) {
                GameManager.DisposeProject();
            }
        }
        if (m_subsystemPlayers != null) {
            m_subsystemPlayers.PlayerAdded -= HandlePlayerAdded;
            m_subsystemPlayers.PlayerRemoved -= HandlePlayerRemoved;
            m_subsystemPlayers = null;
        }
        m_ownPlayer = null;
        m_project = null;
        BlocksTexturesManager.SetNetworkTexture(null);
    }

    private void HandlePlayerAdded(PlayerData playerData) {
        if (playerData.IsLocal) {
            m_ownPlayer = playerData;
        }
    }

    private void HandlePlayerRemoved(PlayerData playerData) {
        if (playerData == m_ownPlayer) {
            m_ownPlayer = null;
        }
    }

    private static void ApplyFurniture(WorldSnapshot snapshot, SubsystemFurnitureBlockBehavior furniture) {
        foreach (FurnitureDesignRecord design in snapshot.Designs) {
            furniture.SetDesignFromNetwork(design);
        }
        furniture.ResolveDesignLinksFromNetwork();
        furniture.SetFurnitureSetsFromNetwork(snapshot.FurnitureSets);
    }

    private static ValuesDictionary BuildOverrides(WorldSnapshot snapshot, ContainerWidget gamesWidget, bool hasTexture) {
        ValuesDictionary valuesDictionary = new ValuesDictionary();
        snapshot.WorldSettings.Save(valuesDictionary, liveModifiableParametersOnly: false);
        valuesDictionary.SetValue("BlockTextureName", hasTexture ? "#network" : string.Empty);
        valuesDictionary.SetValue("WorldSeed", snapshot.WorldSeed);
        valuesDictionary.SetValue("TotalElapsedGameTime", snapshot.TotalElapsedGameTime);
        valuesDictionary.SetValue("WorldDirectoryName", SessionDirectory);
        ValuesDictionary valuesDictionary2 = new ValuesDictionary();
        valuesDictionary2.SetValue("GamesWidget", gamesWidget);
        ValuesDictionary valuesDictionary3 = new ValuesDictionary();
        valuesDictionary3.SetValue("TimeOfDayOffset", snapshot.TimeOfDayOffset);
        ValuesDictionary valuesDictionary4 = new ValuesDictionary();
        valuesDictionary4.SetValue("GlobalSpawnPosition", snapshot.GlobalSpawnPosition);
        ValuesDictionary valuesDictionary5 = new ValuesDictionary();
        valuesDictionary5.SetValue("Magnets", HumanReadableConverter.ValuesListToString(';', snapshot.Magnets.ToArray()));
        ValuesDictionary valuesDictionary6 = new ValuesDictionary();
        ValuesDictionary blockOverrides = new ValuesDictionary();
        foreach (KeyValuePair<int, string> pair in snapshot.BlockOverrides) {
            blockOverrides.SetValue(pair.Key.ToString(CultureInfo.InvariantCulture), pair.Value);
        }
        valuesDictionary6.SetValue("BlocksManager", blockOverrides);
        valuesDictionary6.SetValue("GameInfo", valuesDictionary);
        valuesDictionary6.SetValue("Views", valuesDictionary2);
        valuesDictionary6.SetValue("TimeOfDay", valuesDictionary3);
        valuesDictionary6.SetValue("Players", valuesDictionary4);
        valuesDictionary6.SetValue("MagnetBlockBehavior", valuesDictionary5);
        return valuesDictionary6;
    }
}
