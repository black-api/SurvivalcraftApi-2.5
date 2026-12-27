using System.Globalization;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game {
    public class SubsystemPlayers : Subsystem, IUpdateable, IPlayerRecordStore {
        private bool m_isAuthority = true;

        private SubsystemGameInfo m_subsystemGameInfo;

        public SubsystemTime m_subsystemTime;

        public List<PlayerData> m_playersData = [];

        public List<ComponentPlayer> m_componentPlayers = [];

        public int m_nextPlayerIndex;

        // 旧 API 的 MaxPlayers 控制本地分屏，不用于限制远端名册。
        public static int MaxPlayers = MaxLocalPlayers;

        public bool PlayerStartedPlaying;

        public const int MaxLocalPlayers = 4;

        private readonly Dictionary<Guid, ValuesDictionary> m_remoteRecords = [];

        private readonly ParkedPlayers m_parkedPlayers = new();

        public IEnumerable<PlayerData> LocalPlayersData => m_playersData.Where((PlayerData p) => p.IsLocal);

        public int LocalPlayersCount {
            get {
                int num = 0;
                foreach (PlayerData playersDatum in m_playersData) {
                    if (playersDatum.IsLocal) {
                        num++;
                    }
                }
                return num;
            }
        }

        public int RemoteRecordsCount => m_remoteRecords.Count;

        public IEnumerable<ValuesDictionary> StoredRemoteRecords => m_remoteRecords.Values;

        public ParkedPlayers ParkedPlayers => m_parkedPlayers;

        public IEnumerable<ValuesDictionary> ParkedRecords => ParkedPlayers.MakeScanRecords(ParkedPlayers.Snapshot()).ToList();

        public ReadOnlyList<PlayerData> PlayersData => new(m_playersData);

        public ReadOnlyList<ComponentPlayer> ComponentPlayers => new(m_componentPlayers);

        public Vector3 GlobalSpawnPosition { get; set; }

        public UpdateOrder UpdateOrder => UpdateOrder.SubsystemPlayers;

        public virtual Action<PlayerData> PlayerAdded { get; set; }

        public virtual Action<PlayerData> PlayerRemoved { get; set; }

        public PlayerReports GetReports(Guid target) =>
            target == Guid.Empty ? null : m_playersData.FirstOrDefault(p => !p.IsLocal && p.PlayerGuid == target)?.Reports
            ?? (m_remoteRecords.TryGetValue(target, out ValuesDictionary record) ? PlayerReports.ReadFrom(record) : null);

        public bool AddReport(Guid target, Guid reporter, ReportCategory category) =>
            target != Guid.Empty && target != reporter &&
            m_playersData.FirstOrDefault(p => !p.IsLocal && p.PlayerGuid == target)?.Reports.Add(reporter, category) == true;

        IEnumerable<AdminPlayer> IPlayerRecordStore.GetOfflineRecords() {
            return GetOfflineRecords();
        }

        internal IEnumerable<AdminPlayer> GetOfflineRecords() {
            List<AdminPlayer> list = new List<AdminPlayer>();
            foreach (KeyValuePair<Guid, ValuesDictionary> remoteRecord in m_remoteRecords) {
                string name = (remoteRecord.Value.GetValue<object>("Name", null) as string) ?? "";
                ValuesDictionary data = remoteRecord.Value;
                list.Add(new AdminPlayer(remoteRecord.Key, name, null, PlayerRecords.LastSeenTimeOf(data),
                    PlayerReports.ReadFrom(data), data.GetValue<object>("PlayerIndex", null) is int index ? index : -1,
                    data.GetValue<object>("PlayerClass", null) is PlayerClass pc ? pc : PlayerClass.Male,
                    data.GetValue<object>("CharacterSkinName", null) as string,
                    data.GetValue<object>("Level", null) is float level ? level : 1f));
            }
            return list;
        }

        public bool IsPlayer(Entity entity) {
            foreach (ComponentPlayer componentPlayer in m_componentPlayers) {
                if (entity == componentPlayer.Entity) {
                    return true;
                }
            }
            return false;
        }

        public ComponentPlayer FindNearestPlayer(Vector3 position) {
            ComponentPlayer result = null;
            float num = float.MaxValue;
            foreach (ComponentPlayer componentPlayer in ComponentPlayers) {
                float num2 = Vector3.DistanceSquared(componentPlayer.ComponentBody.Position, position);
                if (num2 < num) {
                    num = num2;
                    result = componentPlayer;
                }
            }
            return result;
        }

        internal static string CheckAddPlayer(int localCount, int total, bool local, bool hosting) {
            if ((!local || localCount < MaxPlayers) && total < ((local && hosting) ? NetworkTuning.MaxPlayersDesktopHost : 64)) {
                return null;
            }
            return "Too many players.";
        }

        internal static bool ShouldShowSetupPlayer(bool authority, int count, bool hostOnly) {
            return authority && count == 0 && !hostOnly;
        }

        internal static int NextPlayerIndexAfter(int next, int index) {
            return Math.Max(next, index + 1);
        }

        private bool IsPlayerIndexInUse(int index) {
            foreach (PlayerData playersDatum in m_playersData) {
                if (playersDatum.PlayerIndex == index) {
                    return true;
                }
            }
            return false;
        }

        private bool AddRestoredPlayerData(PlayerData player, int index) {
            if (index < 0 || index == int.MaxValue || IsPlayerIndexInUse(index)) {
                AddPlayerData(player, fromRoster: false);
                return false;
            }
            player.PlayerIndex = index;
            AddPlayerData(player, fromRoster: true);
            return true;
        }

        public void AddPlayerData(PlayerData playerData) {
            AddPlayerData(playerData, fromRoster: false);
        }

        internal void AddPlayerData(PlayerData playerData, bool fromRoster) {
            ArgumentNullException.ThrowIfNull(playerData);
            if (m_playersData.Contains(playerData)) {
                throw new InvalidOperationException("Player already added.");
            }
            string error = CheckAddPlayer(LocalPlayersCount, m_playersData.Count, playerData.IsLocal, NetworkManager.Server != null);
            if (error != null) {
                throw new InvalidOperationException(error);
            }
            if (fromRoster) {
                if (playerData.PlayerIndex < 0 || IsPlayerIndexInUse(playerData.PlayerIndex)) {
                    throw new InvalidOperationException($"Invalid or duplicate PlayerIndex {playerData.PlayerIndex}.");
                }
                m_nextPlayerIndex = NextPlayerIndexAfter(m_nextPlayerIndex, playerData.PlayerIndex);
            }
            else {
                playerData.PlayerIndex = m_nextPlayerIndex++;
            }
            m_playersData.Add(playerData);
            PlayerAdded?.Invoke(playerData);
        }

        public int FindRemoteRecordIndex(Guid guid) {
            if (!m_remoteRecords.TryGetValue(guid, out ValuesDictionary value) || !PlayerRecords.ReadRecord(value, out PlayerRecordInfo info, out _)) {
                return -1;
            }
            return info.PlayerIndex;
        }

        public bool ForgetRecord(Guid guid) {
            return m_remoteRecords.Remove(guid);
        }

        private void ValidateRemotePlayer(Guid guid, NetworkClient client, IRemotePlayerController controller) {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(controller);
            if (guid == Guid.Empty || client.PlayerGuid != guid || m_playersData.Any(player => player.PlayerGuid == guid)) {
                throw new InvalidOperationException("Invalid or duplicate remote player identity.");
            }
        }

        public PlayerData CreateRemotePlayer(
            Guid guid,
            NetworkClient client,
            string name,
            PlayerClass playerClass,
            string skinName,
            IRemotePlayerController controller
        ) {
            ValidateRemotePlayer(guid, client, controller);
            PlayerData playerData = new PlayerData(Project, isLocal: false) {
                Owner = client,
                PlayerGuid = guid,
                RemoteController = controller
            };
            playerData.PlayerClass = playerClass;
            playerData.CharacterSkinName = NetworkSkins.Sanitize(playerClass, skinName);
            if (!string.IsNullOrEmpty(name)) {
                playerData.Name = name;
            }
            AddPlayerData(playerData);
            if (m_remoteRecords.Remove(guid)) {
                Log.Warning($"Record of {guid:N} discarded: a new player was created for the GUID (Net/Players)");
            }
            return playerData;
        }

        public PlayerData RestoreRemotePlayer(Guid guid, NetworkClient client, string name, IRemotePlayerController controller) {
            ValidateRemotePlayer(guid, client, controller);
            string text = guid.ToString("N");
            if (!m_remoteRecords.TryGetValue(guid, out ValuesDictionary value)) {
                throw new InvalidOperationException("No record for player " + text + ".");
            }
            if (!PlayerRecords.ReadRecord(value, out PlayerRecordInfo info, out string problem)) {
                throw new InvalidOperationException("The record of player " + text + " is unusable: " + problem);
            }
            if (problem != null) {
                Log.Warning($"Record of {text}: {problem} (Net/Players)");
            }
            PlayerData playerData = new PlayerData(Project, isLocal: false) {
                Owner = client,
                PlayerGuid = guid,
                RemoteController = controller
            };
            playerData.Load(value);
            if (!string.IsNullOrEmpty(name)) {
                playerData.Name = name;
            }
            playerData.InputDevice = WidgetInputDevice.None;
            if (!NetworkSkins.IsBuiltInFor(playerData.PlayerClass, playerData.CharacterSkinName)) {
                playerData.CharacterSkinName = NetworkSkins.DefaultFor(playerData.PlayerClass);
            }
            try {
                bool restoredIndex = AddRestoredPlayerData(playerData, info.PlayerIndex);
                if (!restoredIndex) {
                    Log.Warning($"Record of {text}: PlayerIndex {info.PlayerIndex} is in use, restored as {playerData.PlayerIndex} without its entity (Net/Players)");
                }
                else if (info.EntityTemplate != null) {
                    LoadPlayerEntity(playerData, info.EntityTemplate, info.EntityComponents, "Record of " + text);
                }
                m_remoteRecords.Remove(guid);
                return playerData;
            }
            catch {
                if (m_playersData.Contains(playerData)) {
                    RemovePlayerData(playerData);
                }
                else {
                    playerData.Dispose();
                }
                throw;
            }
        }

        private void LoadPlayerEntity(PlayerData player, string template, ValuesDictionary components, string label) {
            if (template == null) {
                return;
            }
            if (player.GetEntityTemplateName() != template) {
                Log.Warning($"{label}: entity template {template} does not match class {player.PlayerClass}, dropped (Net/Players)");
                return;
            }
            try {
                ValuesDictionary valuesDictionary = DatabaseManager.FindEntityValuesDictionary(template, throwIfNotFound: true).Copy();
                valuesDictionary.ApplyOverrides(components);
                Project.AddEntity(Project.CreateEntity(valuesDictionary));
            }
            catch (Exception ex) {
                Log.Warning($"{label}: entity dropped: {ex.Message} (Net/Players)");
            }
        }

        private static bool HasSpawned(PlayerData player) {
            return player.FirstSpawnTime >= 0.0;
        }

        private static bool HasOnlineRecord(PlayerData player) {
            if (!player.IsLocal && player.PlayerGuid != Guid.Empty) {
                return HasSpawned(player);
            }
            return false;
        }

        private bool IsDeadWithRespawn(ComponentPlayer player) {
            if (player.ComponentHealth.Health <= 0f) {
                WorldSettings worldSettings = m_subsystemGameInfo.WorldSettings;
                return PlayerData.ChooseDeathRule(worldSettings.GameMode, worldSettings.IsAdventureRespawnAllowed) == DeathRule.Respawn;
            }
            return false;
        }

        private double CurrentGameTime() {
            return m_subsystemGameInfo?.TotalElapsedGameTime ?? 0.0;
        }

        private void CaptureEntity(PlayerData player, out string template, out ValuesDictionary components) {
            template = null;
            components = null;
            if (player.ComponentPlayer != null && !IsDeadWithRespawn(player.ComponentPlayer)) {
                components = Project.SaveEntities([player.ComponentPlayer.Entity]).EntitiesData.Single().ValuesDictionary;
                template = components.DatabaseObject.Name;
            }
        }

        private ParkedPlayer CaptureParkedPlayer(PlayerData player) {
            ValuesDictionary valuesDictionary = new ValuesDictionary();
            player.Save(valuesDictionary);
            CaptureEntity(player, out string template, out ValuesDictionary components);
            return new ParkedPlayer(player.PlayerIndex, valuesDictionary, template, components);
        }

        public int ParkLocalPlayers() {
            SubsystemTerrain subsystemTerrain = Project.FindSubsystem<SubsystemTerrain>(throwOnError: true);
            return ParkLocalPlayers(CaptureParkedPlayer, subsystemTerrain.TerrainUpdater.RemoveUpdateLocation);
        }

        internal int ParkLocalPlayers(Func<PlayerData, ParkedPlayer> capture, Action<int> removeLocation) {
            if (!m_isAuthority)
                throw new InvalidOperationException("Only the authority parks its players.");
            lock (ParkedPlayers.SyncRoot) {
                int parked = 0;
                foreach (PlayerData player in LocalPlayersData.ToList()) {
                    ParkedPlayer record = capture(player);
                    RemovePlayerData(player);
                    if (m_playersData.Contains(player))
                        continue;
                    ParkedPlayers.Park(new[] { record });
                    parked++;
                    removeLocation(player.PlayerIndex);
                }
                return parked;
            }
        }

        private ValuesDictionary MakeRemoteRecord(PlayerData player, double time) {
            ValuesDictionary valuesDictionary = new ValuesDictionary();
            player.Save(valuesDictionary);
            CaptureEntity(player, out string template, out ValuesDictionary components);
            return PlayerRecords.MakeRecord(valuesDictionary, player.PlayerIndex, time, template, components);
        }

        public bool StoreRemotePlayer(PlayerData player) {
            ArgumentNullException.ThrowIfNull(player);
            if (m_playersData.Contains(player)) {
                if (player.IsLocal || player.PlayerGuid == Guid.Empty) {
                    throw new InvalidOperationException("Only a remote player with a PlayerGuid has a record.");
                }
                bool flag = HasSpawned(player);
                try {
                    if (flag) {
                        m_remoteRecords[player.PlayerGuid] = MakeRemoteRecord(player, CurrentGameTime());
                    }
                }
                finally {
                    RemovePlayerData(player);
                }
                return flag;
            }
            throw new InvalidOperationException("Player does not exist.");
        }

        public ProjectData SaveProjectData() {
            return SaveProjectData(Project.Save);
        }

        internal ProjectData SaveProjectData(Func<ProjectData> save) {
            lock (ParkedPlayers.SyncRoot) {
                ProjectData projectData = save();
                RemoveRemotePlayerEntities(projectData);
                WriteParked(projectData);
                return projectData;
            }
        }

        public void WriteParked(ProjectData projectData) {
            ArgumentNullException.ThrowIfNull(projectData, "projectData");
            IReadOnlyCollection<ParkedPlayer> readOnlyCollection = ParkedPlayers.Snapshot();
            if (readOnlyCollection.Count != 0) {
                if (projectData.EntityDataList == null) {
                    projectData.EntityDataList = new EntityDataList();
                }
                ParkedPlayers.WriteEntities(readOnlyCollection, projectData.EntityDataList);
                // API 持久化实体编号。停放玩家写在普通实体之后，也要更新存档中的下一编号。
                foreach (EntityData entity in projectData.EntityDataList.EntitiesData) {
                    if (entity != null && entity.Id >= projectData.NextEntityID) {
                        projectData.NextEntityID = checked(entity.Id + 1);
                    }
                }
            }
        }

        private void RemoveRemotePlayerEntities(ProjectData data) {
            ArgumentNullException.ThrowIfNull(data);
            HashSet<int> hashSet = new HashSet<int>();
            foreach (PlayerData playersDatum in m_playersData) {
                if (!playersDatum.IsLocal && !playersDatum.IsReplicated && playersDatum.PlayerGuid != Guid.Empty) {
                    hashSet.Add(playersDatum.PlayerIndex);
                }
            }
            if (hashSet.Count > 0) {
                PlayerRecords.RemoveEntities(data.EntityDataList, hashSet);
            }
        }

        public void RemovePlayerData(PlayerData playerData) {
            if (!m_playersData.Contains(playerData)) {
                throw new InvalidOperationException("Player does not exist.");
            }
            m_playersData.Remove(playerData);
            if (playerData.ComponentPlayer != null) {
                Project.RemoveEntity(playerData.ComponentPlayer.Entity, disposeEntity: true);
            }
            PlayerRemoved?.Invoke(playerData);
            playerData.Dispose();
        }

        public virtual void Update(float dt) {
            if (ShouldShowSetupPlayer(m_isAuthority, m_playersData.Count, NetworkManager.IsHostOnlyOrEnding)) {
                PlayerDialog.ShowInitial(Project);
            }
            foreach (PlayerData playersDatum in m_playersData) {
                playersDatum.Update();
            }
        }

        public override void Dispose() {
            foreach (PlayerData playersDatum in m_playersData) {
                playersDatum.Dispose();
            }
        }

        public override void Load(ValuesDictionary valuesDictionary) {
            m_subsystemTime = Project.FindSubsystem<SubsystemTime>(throwOnError: true);
            m_subsystemGameInfo = Project.FindSubsystem<SubsystemGameInfo>(throwOnError: true);
            m_isAuthority = NetworkManager.Role != NetworkRole.Client;
            LoadValues(valuesDictionary);
        }

        private void LoadValues(ValuesDictionary valuesDictionary) {
            m_nextPlayerIndex = valuesDictionary.GetValue<int>("NextPlayerIndex");
            GlobalSpawnPosition = valuesDictionary.GetValue<Vector3>("GlobalSpawnPosition");
            m_remoteRecords.Clear();
            if (valuesDictionary.GetValue<object>("RemotePlayers", null) is ValuesDictionary remotePlayers) {
                PlayerRecords.ReadRecords(remotePlayers, m_remoteRecords, (string warning) => {
                    Log.Warning("{0} (Net/Players)", warning);
                });
                foreach (ValuesDictionary value in m_remoteRecords.Values) {
                    if (PlayerRecords.ReadRecord(value, out PlayerRecordInfo info, out _)) {
                        m_nextPlayerIndex = NextPlayerIndexAfter(m_nextPlayerIndex, info.PlayerIndex);
                    }
                }
            }
            foreach (KeyValuePair<string, object> item in valuesDictionary.GetValue<ValuesDictionary>("Players")) {
                PlayerData playerData = new PlayerData(Project);
                playerData.Load((ValuesDictionary)item.Value);
                playerData.PlayerIndex = int.Parse(item.Key, CultureInfo.InvariantCulture);
                // 旧 API 使用前置递增，NextPlayerIndex 可能等于已载入的最大索引。
                m_nextPlayerIndex = NextPlayerIndexAfter(m_nextPlayerIndex, playerData.PlayerIndex);
                m_playersData.Add(playerData);
            }
        }

        public override void Save(ValuesDictionary valuesDictionary) {
            valuesDictionary.SetValue("NextPlayerIndex", m_nextPlayerIndex);
            valuesDictionary.SetValue("GlobalSpawnPosition", GlobalSpawnPosition);
            ValuesDictionary valuesDictionary2 = new ValuesDictionary();
            valuesDictionary.SetValue("Players", valuesDictionary2);
            foreach (PlayerData playersDatum in m_playersData) {
                if (playersDatum.IsLocal) {
                    ValuesDictionary valuesDictionary3 = new ValuesDictionary();
                    valuesDictionary2.SetValue(playersDatum.PlayerIndex.ToString(CultureInfo.InvariantCulture), valuesDictionary3);
                    playersDatum.Save(valuesDictionary3);
                }
            }
            ParkedPlayers.WritePlayers(ParkedPlayers.Snapshot(), valuesDictionary2);
            SaveRecords(valuesDictionary);
        }

        private void SaveRecords(ValuesDictionary valuesDictionary) {
            if (m_remoteRecords.Count == 0 && !m_playersData.Any(HasOnlineRecord)) {
                return;
            }
            Dictionary<Guid, ValuesDictionary> dictionary = new(m_remoteRecords);
            double time = CurrentGameTime();
            foreach (PlayerData player in m_playersData) {
                if (HasOnlineRecord(player)) {
                    dictionary[player.PlayerGuid] = MakeRemoteRecord(player, time);
                }
            }
            foreach (Guid item in PlayerRecords.Prune(dictionary, 1024)) {
                m_remoteRecords.Remove(item);
            }
            valuesDictionary.SetValue("RemotePlayers", PlayerRecords.WriteRecords(dictionary));
        }

        public override void OnEntityAdded(Entity entity) {
            foreach (PlayerData playersDatum in m_playersData) {
                playersDatum.OnEntityAdded(entity);
            }
            UpdateComponentPlayers();
        }

        public override void OnEntityRemoved(Entity entity) {
            foreach (PlayerData playersDatum in m_playersData) {
                playersDatum.OnEntityRemoved(entity);
            }
            UpdateComponentPlayers();
        }

        public virtual void UpdateComponentPlayers() {
            m_componentPlayers.Clear();
            foreach (PlayerData playersDatum in m_playersData) {
                if (playersDatum.ComponentPlayer != null) {
                    m_componentPlayers.Add(playersDatum.ComponentPlayer);
                }
            }
        }
    }
}
