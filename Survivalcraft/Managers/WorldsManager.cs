using System.Xml.Linq;
using Engine;
using Engine.Serialization;
using TemplatesDatabase;
using XmlUtilities;
using WorldArchive = System.IO.Compression.ZipArchive;
using WorldArchiveEntry = System.IO.Compression.ZipArchiveEntry;

namespace Game {
    public static class WorldsManager {
        public static List<WorldInfo> m_worldInfos = [];

        public static ReadOnlyList<string> m_newWorldNames;

        public static string WorldsDirectoryName = ModsManager.WorldsDirectoryName;

        public const int MaxAllowedWorlds = 30;

        internal const string ServerDataDirectoryName = "Server";

        static readonly object m_worldDirectoryLock = new();

        public static ReadOnlyList<string> NewWorldNames => m_newWorldNames;

        public static ReadOnlyList<WorldInfo> WorldInfos => new(m_worldInfos);

        public static event Action<string> WorldDeleted;
        public static bool Loaded;

        public static void Initialize() {
            if (Loaded) {
                return;
            }
            Storage.CreateDirectory(WorldsDirectoryName);
            string text = ContentManager.Get<string>("NewWorldNames");
            m_newWorldNames = new ReadOnlyList<string>(text.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries));
            Loaded = true;
        }

        public static string ImportWorld(Stream sourceStream) {
            if (MarketplaceManager.IsTrialMode) {
                throw new InvalidOperationException("Cannot import worlds in trial mode.");
            }
            string unusedWorldDirectoryName = ReserveWorldDirectory();
            try {
                UnpackWorld(unusedWorldDirectoryName, sourceStream, true);
                if (!TestXmlFile(Storage.CombinePaths(unusedWorldDirectoryName, "Project.xml"), "Project")) {
                    throw new InvalidOperationException("Cannot import world because it does not contain valid world data.");
                }
                return unusedWorldDirectoryName;
            }
            catch {
                try {
                    DeleteWorld(unusedWorldDirectoryName);
                }
                catch (Exception ex) {
                    Log.Warning($"Cannot clean up failed import at \"{unusedWorldDirectoryName}\": {ex.Message}");
                }
                throw;
            }
        }

        public static void ExportWorld(string directoryName, Stream targetStream) {
            PackWorld(directoryName, targetStream, null, true);
        }

        public static void DeleteWorld(string directoryName) {
            if (Storage.DirectoryExists(directoryName)) {
                DeleteWorldContents(directoryName, null);
                Storage.DeleteDirectory(directoryName);
            }
            WorldDeleted?.Invoke(directoryName);
        }

        public static void RepairWorldIfNeeded(string directoryName) {
            try {
                string text = Storage.CombinePaths(directoryName, "Project.xml");
                if (!TestXmlFile(text, "Project")) {
                    Log.Warning(
                        $"Project file at \"{text}\" is corrupt or nonexistent. Will try copying data from the backup file. If that fails, will try making a recovery project file."
                    );
                    string text2 = Storage.CombinePaths(directoryName, "Project.bak");
                    if (TestXmlFile(text2, "Project")) {
                        Storage.CopyFile(text2, text);
                    }
                    else {
                        string path = Storage.CombinePaths(directoryName, "Chunks.dat");
                        if (!Storage.FileExists(path)) {
                            throw new InvalidOperationException("Recovery project file could not be generated because chunks file does not exist.");
                        }
                        XElement xElement = ContentManager.Get<XElement>("RecoveryProject");
                        using (Stream stream = Storage.OpenFile(path, OpenFileMode.Read)) {
                            TerrainSerializer14.ReadTOCEntry(stream, out int cx, out int cz, out int _);
                            Vector3 vector = new(16 * cx, 255f, 16 * cz);
                            xElement?.Element("Subsystems")
                                ?.Element("Values")
                                ?.Element("Value")
                                ?.Attribute("Value")
                                ?.SetValue(HumanReadableConverter.ConvertToString(vector));
                        }
                        using (Stream stream2 = Storage.OpenFile(text, OpenFileMode.Create)) {
                            XmlUtils.SaveXmlToStream(xElement, stream2, null, true);
                        }
                    }
                }
            }
            catch (Exception ex) {
                Log.Error(ex);
                throw new InvalidOperationException("The world files are corrupt and could not be repaired.");
            }
        }

        public static void MakeQuickWorldBackup(string directoryName) {
            string text = Storage.CombinePaths(directoryName, "Project.xml");
            if (Storage.FileExists(text)) {
                string destinationPath = Storage.CombinePaths(directoryName, "Project.bak");
                Storage.CopyFile(text, destinationPath);
            }
        }

        public static bool SnapshotExists(string directoryName, string snapshotName) =>
            Storage.FileExists(MakeSnapshotFilename(directoryName, snapshotName));

        public static void TakeWorldSnapshot(string directoryName, string snapshotName) {
            string path = MakeSnapshotFilename(directoryName, snapshotName);
            string temporaryPath = $"{path}.{Guid.NewGuid():N}.snapshot";
            try {
                using (Stream targetStream = Storage.OpenFile(temporaryPath, OpenFileMode.Create)) {
                    PackWorld(directoryName, targetStream, fn => IsSnapshotContentFile(directoryName, fn), false);
                }
                Storage.MoveFileSafely(temporaryPath, path);
            }
            finally {
                if (Storage.FileExists(temporaryPath)) {
                    Storage.DeleteFile(temporaryPath);
                }
            }
        }

        public static void RestoreWorldFromSnapshot(string directoryName, string snapshotName) {
            if (!SnapshotExists(directoryName, snapshotName)) {
                return;
            }
            // 先在同卷副本中完整解包。旧世界、服务器配置及其他快照在验证完成前保持不变。
            directoryName = directoryName.TrimEnd('/', '\\');
            string staging = $"{directoryName}.{Guid.NewGuid():N}.restoring";
            string previous = staging + ".previous";
            DirectoryInfo source = Storage.GetDirectoryInfo(directoryName);
            DirectoryInfo destination = Storage.GetDirectoryInfo(staging);
            if (source.Parent == null || source.Parent.FullName != destination.Parent?.FullName || destination.Exists) {
                throw new IOException("Invalid snapshot restore directory.");
            }
            try {
                VersionsManager.CopyWorld(source, destination, file => !IsSnapshotContentFile(source.FullName, file.FullName));
                using (Stream sourceStream = Storage.OpenFile(MakeSnapshotFilename(directoryName, snapshotName), OpenFileMode.Read)) {
                    using WorldArchive archive = new(sourceStream, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true);
                    UnpackWorldArchive(staging, archive, false, true);
                }
                if (!TestXmlFile(Storage.CombinePaths(staging, "Project.xml"), "Project")) {
                    throw new InvalidDataException("Invalid snapshot project.");
                }
                Storage.MoveDirectory(directoryName, previous);
                try {
                    Storage.MoveDirectory(staging, directoryName);
                }
                catch {
                    Storage.MoveDirectory(previous, directoryName);
                    throw;
                }
            }
            finally {
                if (!Storage.TryDeleteDirectory(staging, true)) {
                    Log.Warning($"Could not remove snapshot staging directory \"{staging}\".");
                }
            }
            if (!Storage.TryDeleteDirectory(previous, true)) {
                Log.Warning($"Could not remove superseded world \"{previous}\".");
            }
        }

        public static void DeleteWorldSnapshot(string directoryName, string snapshotName) {
            string path = MakeSnapshotFilename(directoryName, snapshotName);
            if (Storage.FileExists(path)) {
                Storage.DeleteFile(path);
            }
        }

        public static void UpdateWorldsList() {
            m_worldInfos.Clear();
            foreach (string item in Storage.ListDirectoryNames(WorldsDirectoryName)) {
                WorldInfo worldInfo = GetWorldInfo(Storage.CombinePaths(WorldsDirectoryName, item));
                if (worldInfo != null) {
                    m_worldInfos.Add(worldInfo);
                }
            }
        }

        public static bool ValidateWorldName(string name) {
            if (string.IsNullOrEmpty(name)
                || name.Contains('\\')
                || name.Contains('\n')
                || name.Length > 128) {
                return false;
            }
            return true;
        }

        public static WorldInfo GetWorldInfo(string directoryName) {
            WorldInfo worldInfo = new() { DirectoryName = directoryName, LastSaveTime = DateTime.MinValue };
            List<string> list = new();
            RecursiveEnumerateDirectory(directoryName, list, null, null);
            if (list.Count > 0) {
                foreach (string item in list) {
                    DateTime fileLastWriteTime = Storage.GetFileLastWriteTime(item);
                    if (fileLastWriteTime > worldInfo.LastSaveTime) {
                        worldInfo.LastSaveTime = fileLastWriteTime;
                    }
                    try {
                        worldInfo.Size += Storage.GetFileSize(item);
                    }
                    catch (Exception e2) {
                        Log.Error(ExceptionManager.MakeFullErrorMessage($"Error getting size of file \"{item}\".", e2));
                    }
                }
                string text = Storage.CombinePaths(directoryName, "Project.xml");
                try {
                    if (Storage.FileExists(text)) {
                        using (Stream stream = Storage.OpenFile(text, OpenFileMode.Read)) {
                            XElement xElement = XmlUtils.LoadXmlFromStream(stream, null, true);
                            worldInfo.SerializationVersion = XmlUtils.GetAttributeValue(xElement, "Version", "1.0");
                            worldInfo.APIVersion = XmlUtils.GetAttributeValue(xElement, "APIVersion", string.Empty);
                            VersionsManager.UpgradeProjectXml(xElement);
                            XElement gameInfoNode = GetGameInfoNode(xElement);
                            ValuesDictionary valuesDictionary = new();
                            valuesDictionary.ApplyOverrides(gameInfoNode);
                            worldInfo.WorldSettings.Load(valuesDictionary);
                            foreach (XElement item2 in (from e in GetPlayersNode(xElement).Elements()
                                    where XmlUtils.GetAttributeValue<string>(e, "Name") == "Players"
                                    select e).First()
                                .Elements()) {
                                PlayerInfo playerInfo = new();
                                worldInfo.PlayerInfos.Add(playerInfo);
                                XElement xElement2 = (from e in item2.Elements()
                                    where XmlUtils.GetAttributeValue(e, "Name", string.Empty) == "CharacterSkinName"
                                    select e).FirstOrDefault();
                                if (xElement2 != null) {
                                    playerInfo.CharacterSkinName = XmlUtils.GetAttributeValue(xElement2, "Value", string.Empty);
                                }
                            }
                        }
                    }
                }
                catch (Exception e3) {
                    Log.Error(ExceptionManager.MakeFullErrorMessage($"Error getting data from project file \"{text}\".", e3));
                }
                worldInfo.ServerSettings = ServerSettings.LoadFromWorld(directoryName);
                return worldInfo;
            }
            return null;
        }

        public static WorldInfo CreateWorld(WorldSettings worldSettings) {
            if (!ValidateWorldName(worldSettings.Name)) {
                throw new InvalidOperationException($"World name \"{worldSettings.Name}\" is invalid.");
            }
            string unusedWorldDirectoryName = ReserveWorldDirectory();
            int worldSeed;
            if (worldSettings.CustomWorldSeed) {
                worldSeed = worldSettings.WorldSeed;
            }
            else if (string.IsNullOrEmpty(worldSettings.Seed)) {
                worldSeed = (int)(long)(Time.RealTime * 1000.0);
            }
            else if (worldSettings.Seed == "0") {
                worldSeed = 0;
            }
            else {
                worldSeed = 0;
                int num2 = 1;
                string seed = worldSettings.Seed;
                foreach (char c in seed) {
                    worldSeed += c * num2;
                    num2 += 29;
                }
            }
            ValuesDictionary valuesDictionary = new();
            worldSettings.Save(valuesDictionary, false);
            valuesDictionary.SetValue("WorldDirectoryName", unusedWorldDirectoryName);
            valuesDictionary.SetValue("WorldSeed", worldSeed);
            ValuesDictionary valuesDictionary2 = new();
            valuesDictionary2.SetValue("Players", new ValuesDictionary());
            DatabaseObject databaseObject = DatabaseManager.GameDatabase.Database.FindDatabaseObject(
                "GameProject",
                DatabaseManager.GameDatabase.ProjectTemplateType,
                true
            );
            XElement xElement = new("Project");
            XmlUtils.SetAttributeValue(xElement, "Guid", databaseObject.Guid);
            XmlUtils.SetAttributeValue(xElement, "Name", "GameProject");
            XmlUtils.SetAttributeValue(xElement, "Version", VersionsManager.SerializationVersion);
            XmlUtils.SetAttributeValue(xElement, "APIVersion", ModsManager.APIVersionString);
            XElement xElement2 = new("Subsystems");
            xElement.Add(xElement2);
            XElement xElement3 = new("Values");
            XmlUtils.SetAttributeValue(xElement3, "Name", "GameInfo");
            valuesDictionary.Save(xElement3);
            xElement2.Add(xElement3);
            XElement xElement4 = new("Values");
            XmlUtils.SetAttributeValue(xElement4, "Name", "Players");
            valuesDictionary2.Save(xElement4);
            xElement2.Add(xElement4);
            using (Stream stream = Storage.OpenFile(Storage.CombinePaths(unusedWorldDirectoryName, "Project.xml"), OpenFileMode.Create)) {
                XmlUtils.SaveXmlToStream(xElement, stream, null, true);
            }
            return GetWorldInfo(unusedWorldDirectoryName);
        }

        public static void ChangeWorld(string directoryName, WorldSettings worldSettings) {
            string path = Storage.CombinePaths(directoryName, "Project.xml");
            if (!Storage.FileExists(path)) {
                return;
            }
            XElement xElement;
            using (Stream stream = Storage.OpenFile(path, OpenFileMode.Read)) {
                xElement = XmlUtils.LoadXmlFromStream(stream, null, true);
            }
            XElement gameInfoNode = GetGameInfoNode(xElement);
            ValuesDictionary valuesDictionary = new();
            valuesDictionary.ApplyOverrides(gameInfoNode);
            GameMode value = valuesDictionary.GetValue<GameMode>("GameMode");
            worldSettings.Save(valuesDictionary, true);
            gameInfoNode.RemoveNodes();
            valuesDictionary.Save(gameInfoNode);
            using (Stream stream2 = Storage.OpenFile(path, OpenFileMode.Create)) {
                XmlUtils.SaveXmlToStream(xElement, stream2, null, true);
            }
            if (worldSettings.GameMode != value) {
                if (worldSettings.GameMode == GameMode.Adventure) {
                    TakeWorldSnapshot(directoryName, "AdventureRestart");
                }
                else {
                    DeleteWorldSnapshot(directoryName, "AdventureRestart");
                }
            }
        }

        static string ReserveWorldDirectory() {
            lock (m_worldDirectoryLock) {
                string directory = GetUnusedWorldDirectoryName();
                Storage.CreateDirectory(directory);
                return directory;
            }
        }

        public static string GetUnusedWorldDirectoryName() {
            string text = Storage.CombinePaths(WorldsDirectoryName, "World");
            for (int i = 0; i < 1000; i++) {
                string arg = Storage.CombinePaths(Storage.GetDirectoryName(text), Storage.GetFileNameWithoutExtension(text));
                string extension = Storage.GetExtension(text);
                string text2 = $"{arg}{(i > 0 ? i.ToString() : string.Empty)}{extension}";
                if (!Storage.DirectoryExists(text2)
                    && !Storage.FileExists(text2)) {
                    return text2;
                }
            }
            throw new InvalidOperationException($"Out of filenames for root \"{text}\".");
        }

        public static void RecursiveEnumerateDirectory(string directoryName,
            List<string> files,
            List<string> directories,
            Func<string, bool> filesFilter) {
            try {
                foreach (string item in Storage.ListDirectoryNames(directoryName)) {
                    string text = Storage.CombinePaths(directoryName, item);
                    RecursiveEnumerateDirectory(text, files, directories, filesFilter);
                    directories?.Add(text);
                }
                if (files != null) {
                    foreach (string item2 in Storage.ListFileNames(directoryName)) {
                        string text2 = Storage.CombinePaths(directoryName, item2);
                        if (filesFilter == null
                            || filesFilter(text2)) {
                            files.Add(text2);
                        }
                    }
                }
            }
            catch (Exception ex) {
                Log.Error($"Error enumerating files/directories. Reason: {ex.Message}");
            }
        }

        public static XElement GetGameInfoNode(XElement projectNode) {
            XElement xElement = (from n in projectNode.Element("Subsystems")?.Elements("Values")
                where XmlUtils.GetAttributeValue(n, "Name", string.Empty) == "GameInfo"
                select n).FirstOrDefault();
            if (xElement != null) {
                return xElement;
            }
            throw new InvalidOperationException("GameInfo node not found in project.");
        }

        public static XElement GetSubsystemNode(XElement projectNode, string subsystemName) => GetSubsystemNode(projectNode, subsystemName, true);

        /// <summary>
        ///     保证和旧引用的兼容性，这里不使用默认参数
        /// </summary>
        public static XElement GetSubsystemNode(XElement projectNode, string subsystemName, bool throwOnError) {
            XElement xElement = (from n in projectNode.Element("Subsystems")?.Elements("Values")
                where XmlUtils.GetAttributeValue(n, "Name", string.Empty) == subsystemName
                select n).FirstOrDefault();
            if (xElement != null) {
                return xElement;
            }
            if (throwOnError) {
                throw new InvalidOperationException($"{subsystemName} node not found in project.");
            }
            return null;
        }

        public static XElement GetPlayersNode(XElement projectNode) {
            XElement xElement = (from n in projectNode.Element("Subsystems")?.Elements("Values")
                where XmlUtils.GetAttributeValue(n, "Name", string.Empty) == "Players"
                select n).FirstOrDefault();
            if (xElement != null) {
                return xElement;
            }
            throw new InvalidOperationException("Players node not found in project.");
        }

        public static XElement GetProjectNode(WorldInfo worldInfo) {
            string text = Storage.CombinePaths(worldInfo.DirectoryName, "Project.xml");
            try {
                if (Storage.FileExists(text)) {
                    using (Stream stream = Storage.OpenFile(text, OpenFileMode.Read)) {
                        XElement xElement = XmlUtils.LoadXmlFromStream(stream, null, true);
                        return xElement;
                    }
                }
                return null;
            }
            catch (Exception) {
                return null;
            }
        }

        public static void PackWorld(string directoryName, Stream targetStream, Func<string, bool> filter, bool embedExternalContent) {
            WorldInfo worldInfo = GetWorldInfo(directoryName);
            if (worldInfo == null) {
                throw new InvalidOperationException("Directory does not contain a world.");
            }
            List<string> list = new();
            // 模组与内置导出共用，避免发布世界时附带房主密码和管理数据。
            RecursiveEnumerateDirectory(directoryName, list, null, path => !IsServerDataFile(directoryName, path) && (filter?.Invoke(path) ?? true));
            using ZipArchive zipArchive = ZipArchive.Create(targetStream, true);
            foreach (string item in list) {
                string fileName = GetRelativeWorldPath(directoryName, item);
                if (GetSafeWorldEntryName(fileName) != fileName) {
                    throw new InvalidDataException($"Invalid filename \"{item}\" when packing world.");
                }
                using Stream source = Storage.OpenFile(item, OpenFileMode.Read);
                zipArchive.AddStream(fileName, source);
            }
            if (embedExternalContent) {
                if (!BlocksTexturesManager.IsBuiltIn(worldInfo.WorldSettings.BlocksTextureName)
                    && IsSafeWorldEntrySegment(worldInfo.WorldSettings.BlocksTextureName)) {
                    try {
                        using Stream source2 = Storage.OpenFile(
                            BlocksTexturesManager.GetFileName(worldInfo.WorldSettings.BlocksTextureName),
                            OpenFileMode.Read
                        );
                        string filenameInZip = Storage.CombinePaths(
                            "EmbeddedContent",
                            $"{Storage.GetFileNameWithoutExtension(worldInfo.WorldSettings.BlocksTextureName)}.scbtex"
                        );
                        zipArchive.AddStream(filenameInZip, source2);
                    }
                    catch (Exception ex) {
                        Log.Warning($"Failed to embed blocks texture \"{worldInfo.WorldSettings.BlocksTextureName}\". Reason: {ex.Message}");
                    }
                }
                foreach (PlayerInfo playerInfo in worldInfo.PlayerInfos) {
                    if (IsSafeWorldEntrySegment(playerInfo.CharacterSkinName) && !CharacterSkinsManager.IsBuiltIn(playerInfo.CharacterSkinName)) {
                        try {
                            using Stream source3 = Storage.OpenFile(
                                CharacterSkinsManager.GetFileName(playerInfo.CharacterSkinName),
                                OpenFileMode.Read
                            );
                            string filenameInZip2 = Storage.CombinePaths(
                                "EmbeddedContent",
                                $"{Storage.GetFileNameWithoutExtension(playerInfo.CharacterSkinName)}.scskin"
                            );
                            zipArchive.AddStream(filenameInZip2, source3);
                        }
                        catch (Exception ex2) {
                            Log.Warning($"Failed to embed character skin \"{playerInfo.CharacterSkinName}\". Reason: {ex2.Message}");
                        }
                    }
                }
            }
        }

        static string GetRelativeWorldPath(string directoryName, string path) {
            string root = directoryName.TrimEnd('/', '\\').Replace('\\', '/') + "/";
            string normalized = path.Replace('\\', '/');
            return normalized.StartsWith(root, StringComparison.Ordinal) ? normalized[root.Length..] : normalized;
        }

        static bool IsServerDataDirectoryEntry(string entryName) =>
            string.Equals(entryName, ServerDataDirectoryName, StringComparison.OrdinalIgnoreCase)
            || entryName?.StartsWith(ServerDataDirectoryName + "/", StringComparison.OrdinalIgnoreCase) == true;

        static bool IsServerDataFile(string directoryName, string path) =>
            IsServerDataDirectoryEntry(GetRelativeWorldPath(directoryName, path));

        static bool IsSnapshotContentFile(string directoryName, string path) =>
            !IsServerDataFile(directoryName, path) && !path.EndsWith(".snapshot", StringComparison.OrdinalIgnoreCase);

        static bool IsEmbeddableContentType(ExternalContentType type) =>
            type is ExternalContentType.BlocksTexture or ExternalContentType.CharacterSkin;

        static bool IsReservedDeviceName(string segment) {
            string name = segment.Split('.')[0].TrimEnd().ToUpperInvariant();
            return name is "AUX" or "CON" or "NUL" or "PRN" or "CONIN$" or "CONOUT$"
                || name.Length == 4 && (name[..3] is "COM" or "LPT") && "0123456789¹²³".Contains(name[3]);
        }

        static bool IsSafeWorldEntrySegment(string segment) =>
            !string.IsNullOrEmpty(segment)
            && segment[^1] is not (' ' or '.')
            && !segment.Any(c => char.IsControl(c) || "<>:\"/\\|?*".Contains(c))
            && !IsReservedDeviceName(segment);

        internal static string GetSafeWorldEntryName(string name) {
            if (string.IsNullOrEmpty(name)) {
                return null;
            }
            List<string> parts = [];
            foreach (string segment in name.Replace('\\', '/').Split('/')) {
                if (segment is "" or ".") {
                    continue;
                }
                if (!IsSafeWorldEntrySegment(segment)) {
                    return null;
                }
                parts.Add(segment);
            }
            return parts.Count > 0 ? string.Join('/', parts) : null;
        }

        public static void UnpackWorld(string directoryName, Stream sourceStream, bool importEmbeddedExternalContent) {
            if (!Storage.DirectoryExists(directoryName)) {
                throw new InvalidOperationException($"Cannot import world into \"{directoryName}\" because this directory does not exist.");
            }
            // 读取未经 Game.ZipArchive 剥除盘符和目录尾斜杠的原始条目名。
            using WorldArchive archive = new(sourceStream, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true);
            UnpackWorldArchive(directoryName, archive, importEmbeddedExternalContent, false);
        }

        static void UnpackWorldArchive(string directoryName, WorldArchive archive, bool importEmbeddedExternalContent, bool snapshot) {
            foreach (WorldArchiveEntry item in archive.Entries) {
                if (item.FullName.EndsWith('/') || item.FullName.EndsWith('\\')) {
                    continue;
                }
                string name = GetSafeWorldEntryName(item.FullName);
                if (name == null) {
                    string printable = new(item.FullName.Select(c => char.IsControl(c) ? '?' : c).ToArray());
                    Log.Warning($"Skipped invalid world archive path \"{printable}\".");
                    continue;
                }
                if (IsServerDataDirectoryEntry(name) || snapshot && !IsSnapshotContentFile(directoryName, name)) {
                    continue;
                }
                if (Storage.GetDirectoryName(name) == "EmbeddedContent") {
                    if (!importEmbeddedExternalContent) {
                        continue;
                    }
                    try {
                        ExternalContentType type = ExternalContentManager.ExtensionToType(Storage.GetExtension(name));
                        if (!IsEmbeddableContentType(type)) {
                            Log.Warning($"Skipped unsupported embedded content \"{name}\".");
                            continue;
                        }
                        using MemoryStream memoryStream = new();
                        using Stream source = item.Open();
                        source.CopyTo(memoryStream);
                        memoryStream.Position = 0L;
                        ExternalContentManager.ImportExternalContentSync(memoryStream, type, Storage.GetFileNameWithoutExtension(name));
                    }
                    catch (Exception ex) {
                        Log.Warning($"Failed to import embedded content \"{name}\". Reason: {ex.Message}");
                    }
                }
                else {
                    // 兼容旧版平铺的区块文件，同时保留模组的子目录。
                    if (!name.Contains('/')
                        && name.StartsWith("Region ", StringComparison.Ordinal)
                        && name.EndsWith(".dat", StringComparison.Ordinal)) {
                        name = Storage.CombinePaths("Regions", name);
                    }
                    string path = Storage.CombinePaths(directoryName, name);
                    Storage.CreateDirectory(Storage.GetDirectoryName(path));
                    using Stream source = item.Open();
                    using Stream stream = Storage.OpenFile(path, OpenFileMode.Create);
                    source.CopyTo(stream);
                    if (stream.CanSeek && stream.Length != item.Length) {
                        throw new InvalidDataException($"Incomplete world archive entry \"{name}\".");
                    }
                }
            }
        }

        public static void DeleteWorldContents(string directoryName, Func<string, bool> filter) {
            List<string> list = new();
            List<string> list2 = new();
            RecursiveEnumerateDirectory(directoryName, list, list2, filter);
            foreach (string item in list) {
                Storage.DeleteFile(item);
            }
            foreach (string item2 in list2) {
                if (filter == null || !Storage.ListFileNames(item2).Any() && !Storage.ListDirectoryNames(item2).Any()) {
                    Storage.DeleteDirectory(item2);
                }
            }
        }

        public static string MakeSnapshotFilename(string directoryName, string snapshotName) =>
            Storage.CombinePaths(directoryName, $"{snapshotName}.snapshot");

        public static bool TestXmlFile(string fileName, string rootNodeName) {
            try {
                if (Storage.FileExists(fileName)) {
                    using Stream stream = Storage.OpenFile(fileName, OpenFileMode.Read);
                    XElement xElement = XmlUtils.LoadXmlFromStream(stream, null, false);
                    return xElement != null && xElement.Name == rootNodeName;
                }
                return false;
            }
            catch (Exception) {
                return false;
            }
        }
    }
}