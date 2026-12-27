using System.Reflection;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using Engine;
using XmlUtilities;

namespace Game {
    public static class VersionsManager {
        public static List<VersionConverter> m_versionConverters;

        public enum Platform {
            Windows = 0, Android = 1, Linux = 2, Other = 3, Browser = 4, IOS = 5
        }

        public static string PlatformString => CurrentPlatform.ToString();

        public static Platform CurrentPlatform {
            get {
#if WINDOWS
                return Platform.Windows;
#elif ANDROID
                return Platform.Android;
#elif LINUX
                return Platform.Linux;
#elif BROWSER
                return Platform.Browser;
#elif IOS
                return Platform.IOS;
#else
                return Platform.Other;
#endif
            }
        }

        /// <summary>
        ///     Win32NT:Windows
        ///     Unix:Linux
        /// </summary>
        public static PlatformID PlatformID = Environment.OSVersion.Platform;

        public static string PlatformTag = RuntimeInformation.OSDescription;
        public static BuildConfiguration BuildConfiguration => BuildConfiguration.Release;

        public static string Version { get; set; }

        public static string SerializationVersion { get; set; }

        public static string LastLaunchedVersion { get; set; }

        static VersionsManager() {
            m_versionConverters = []; //List
            Assembly assembly = typeof(VersionsManager).GetTypeInfo().Assembly;
            AssemblyName assemblyName = new(assembly.FullName!);
            Version = $"{assemblyName.Version!.Major}.{assemblyName.Version.Minor}.{assemblyName.Version.Build}.{assemblyName.Version.Revision}";
            SerializationVersion = $"{assemblyName.Version.Major}.{assemblyName.Version.Minor}";
#pragma warning disable IL2026
            foreach (TypeInfo definedType in assembly.DefinedTypes) {
#pragma warning restore IL2026
                if (!definedType.IsAbstract
                    && !definedType.IsInterface
                    && typeof(VersionConverter).GetTypeInfo().IsAssignableFrom(definedType)) {
#pragma warning disable IL2072
                    VersionConverter item = (VersionConverter)Activator.CreateInstance(definedType.AsType());
#pragma warning restore IL2072
                    m_versionConverters.Add(item);
                }
            }
        }

        public static void Initialize() {
            LastLaunchedVersion = SettingsManager.LastLaunchedVersion;
            SettingsManager.LastLaunchedVersion = Version;
            if (Version != LastLaunchedVersion) { }
        }

        public static void UpgradeProjectXml(XElement projectNode) {
            string attributeValue = XmlUtils.GetAttributeValue(projectNode, "Version", "1.0");
            if (attributeValue != SerializationVersion) {
                foreach (VersionConverter item in FindTransform(attributeValue, SerializationVersion, m_versionConverters, 0)
                    ?? throw new InvalidOperationException(
                        $"Cannot find conversion path from version \"{attributeValue}\" to version \"{SerializationVersion}\""
                    )) {
                    Log.Information($"Upgrading world version \"{item.SourceVersion}\" to \"{item.TargetVersion}\".");
                    item.ConvertProjectXml(projectNode);
                }
                string attributeValue2 = XmlUtils.GetAttributeValue(projectNode, "Version", "1.0");
                if (attributeValue2 != SerializationVersion) {
                    throw new InvalidOperationException(
                        $"Upgrade produced invalid project version. Expected \"{SerializationVersion}\", found \"{attributeValue2}\"."
                    );
                }
            }
        }

        public static void UpgradeWorld(string directoryName) {
            // 直接读版本。GetWorldInfo 会遍历全部区块文件并吞掉部分 XML 错误，不适合作为切换副本的校验。
            string sourceVersion = ReadWorldVersion(directoryName);
            if (sourceVersion == SerializationVersion) {
                return;
            }
            List<VersionConverter> converters = FindTransform(sourceVersion, SerializationVersion, m_versionConverters, 0)
                ?? throw new InvalidOperationException($"Cannot find conversion path from version \"{sourceVersion}\" to version \"{SerializationVersion}\".");
            ProgressManager.UpdateProgress($"Upgrading World To {SerializationVersion}", 0f);

            // 工作副本与备份均放在世界列表之外。整目录复制以保留模组文件、动态 ID、服务器设置和玩家记录。
            directoryName = directoryName.TrimEnd('/', '\\');
            string parent = Storage.GetDirectoryName(directoryName);
            string backups = string.IsNullOrEmpty(parent) || parent.EndsWith(':')
                ? Storage.CombinePaths(parent, "WorldBackups")
                : parent + ".backups";
            string backupName = $"{Storage.GetFileName(directoryName)}-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
            string backup = Storage.CombinePaths(backups, backupName);
            string staging = backup + ".upgrading";
            Log.Information($"Preparing world upgrade from {sourceVersion} to {SerializationVersion} in {staging}.");
            DirectoryInfo source = Storage.GetDirectoryInfo(directoryName);
            DirectoryInfo destination = Storage.GetDirectoryInfo(staging);
            string relative = Path.GetRelativePath(source.FullName, destination.FullName);
            if (!relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)) {
                throw new IOException("The upgrade copy must be outside the world directory and on the same volume.");
            }
            CopyWorld(source, destination);
            foreach (VersionConverter item in converters) {
                Log.Information($"Upgrading world version \"{item.SourceVersion}\" to \"{item.TargetVersion}\".");
                item.ConvertWorld(staging);
            }
            string convertedVersion = ReadWorldVersion(staging);
            if (convertedVersion != SerializationVersion) {
                throw new InvalidOperationException(
                    $"Upgrade produced invalid project version. Expected \"{SerializationVersion}\", found \"{convertedVersion}\"."
                );
            }
            Storage.MoveDirectory(directoryName, backup);
            try {
                Storage.MoveDirectory(staging, directoryName);
            }
            catch {
                Storage.MoveDirectory(backup, directoryName);
                throw;
            }
            Log.Information($"World upgraded to {SerializationVersion}. Original world retained at {backup}.");
        }

        static string ReadWorldVersion(string directoryName) {
            using Stream stream = Storage.OpenFile(Storage.CombinePaths(directoryName, "Project.xml"), OpenFileMode.Read);
            XElement project = XmlUtils.LoadXmlFromStream(stream, null, true);
            if (project.Name != "Project") {
                throw new InvalidDataException($"Invalid project file in \"{directoryName}\".");
            }
            return XmlUtils.GetAttributeValue(project, "Version", "1.0");
        }

        internal static void CopyWorld(DirectoryInfo source, DirectoryInfo destination, Func<FileInfo, bool> include = null) {
            if ((source.Attributes & FileAttributes.ReparsePoint) != 0) {
                throw new IOException($"Cannot safely upgrade linked world folder \"{source.FullName}\".");
            }
            destination.Create();
            foreach (FileInfo file in source.EnumerateFiles()) {
                if (include != null && !include(file)) {
                    continue;
                }
                if ((file.Attributes & FileAttributes.ReparsePoint) != 0) {
                    throw new IOException($"Cannot safely upgrade linked world file \"{file.FullName}\".");
                }
                file.CopyTo(Path.Combine(destination.FullName, file.Name));
            }
            foreach (DirectoryInfo child in source.EnumerateDirectories()) {
                CopyWorld(child, new DirectoryInfo(Path.Combine(destination.FullName, child.Name)), include);
            }
        }

        public static int CompareVersions(string v1, string v2) {
            string[] array = v1.Split('.');
            string[] array2 = v2.Split('.');
            for (int i = 0; i < MathUtils.Min(array.Length, array2.Length); i++) {
                int num = !int.TryParse(array[i], out int result) || !int.TryParse(array2[i], out int result2)
                    ? string.CompareOrdinal(array[i], array2[i])
                    : result - result2;
                if (num != 0) {
                    return num;
                }
            }
            return array.Length - array2.Length;
        }

        public static List<VersionConverter> FindTransform(string sourceVersion,
            string targetVersion,
            IEnumerable<VersionConverter> converters,
            int depth) {
            if (depth > 100) {
                throw new InvalidOperationException(
                    "Too deep recursion when searching for version converters. Check for possible loops in transforms."
                );
            }
            if (sourceVersion == targetVersion) {
                return [];
            }
            List<VersionConverter> result = null;
            int num = 2147483647;
            IEnumerable<VersionConverter> versionConverters = converters as List<VersionConverter> ?? converters.ToList();
            foreach (VersionConverter converter in versionConverters) {
                if (converter.SourceVersion == sourceVersion) {
                    List<VersionConverter> list = FindTransform(converter.TargetVersion, targetVersion, versionConverters, depth + 1);
                    if (list != null
                        && list.Count < num) {
                        num = list.Count;
                        list.Insert(0, converter);
                        result = list;
                    }
                }
            }
            return result;
        }
    }
}
