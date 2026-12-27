using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Engine;
using TemplatesDatabase;

namespace Game {
    // Only affect the wire identity when external mods are active. The vanilla protocol stays unchanged.
    internal static class NetworkModProfile {
        private const string Prefix = "API-";
        private static byte[] m_modDigest;
        // Plain protocol 7 has no way to negotiate extra templates, even between two unmodded API builds.
        internal static bool SupportsExtendedTemplates => m_modDigest != null;

        private static string[] m_defaultBlocks;
        private static Dictionary<string, string> m_dynamicBlocks = new(StringComparer.Ordinal);

        internal static void Capture() {
            m_modDigest = null;
            m_defaultBlocks = GetBlocks();
            m_dynamicBlocks = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (BlockAllocateData allocation in BlocksManager.BlocksAllocateData) {
                if (allocation.Allocated && !allocation.StaticBlockIndex && allocation.Block != null) {
                    m_dynamicBlocks.TryAdd(allocation.Block.GetType().Name, allocation.Block.GetType().FullName);
                }
            }
            using MemoryStream buffer = new();
            using BinaryWriter writer = new(buffer, Encoding.UTF8, leaveOpen: true);
            foreach (ModEntity mod in ModsManager.ModList) {
                if (mod is SurvivalCraftModEntity || mod is FastDebugModEntity { FModFiles.Count: 0 }) continue;
                writer.Write(mod.modInfo.PackageName ?? "");
                writer.Write(mod.modInfo.Version ?? "");
                if (mod is FastDebugModEntity debug) {
                    writer.Write(debug.FModFiles.Count);
                    foreach ((string path, FileInfo file) in debug.FModFiles.OrderBy(pair => pair.Key, StringComparer.Ordinal)) {
                        writer.Write(path);
                        try {
                            using FileStream stream = file.OpenRead();
                            writer.Write(SHA256.HashData(stream));
                        }
                        catch (Exception e) {
                            // A missing debug file must not break single player or match a different installation.
                            Log.Warning($"Cannot fingerprint {path}: {e.Message}");
                            writer.Write(Guid.NewGuid().ToByteArray());
                        }
                    }
                }
                else {
                    writer.Write(mod.ModFiles.Count);
                    foreach ((string path, ZipArchiveEntry entry) in mod.ModFiles.OrderBy(pair => pair.Key, StringComparer.Ordinal)) {
                        writer.Write(path);
                        writer.Write(entry.FileSize);
                        writer.Write(entry.Crc32);
                    }
                }
            }
            if (buffer.Length == 0) return;
            writer.Write(ModsManager.APIVersionString);
            writer.Write(ModsManager.GameVersion);
            m_modDigest = SHA256.HashData(buffer.ToArray());
        }

        private static string[] GetBlocks() => BlocksManager.Blocks.Select(b => b?.GetType().FullName ?? "").ToArray();

        /// <summary>当前已加载项目中动态方块的"索引 -> 类名"映射。宿主用它生成快照里的方块表。</summary>
        internal static Dictionary<int, string> CreateBlockMapping() {
            Dictionary<int, string> mapping = new();
            foreach (BlockAllocateData allocation in BlocksManager.BlocksAllocateData) {
                if (allocation.Allocated && !allocation.StaticBlockIndex && allocation.Block != null) {
                    mapping[allocation.Index] = allocation.Block.GetType().Name;
                }
            }
            return mapping;
        }

        internal static ValuesDictionary CreateBlockOverrides() {
            ValuesDictionary overrides = new();
            foreach (KeyValuePair<int, string> pair in CreateBlockMapping()) {
                overrides.SetValue(pair.Key.ToString(CultureInfo.InvariantCulture), pair.Value);
            }
            return overrides;
        }

        /// <summary>校验快照下发的方块映射是否完整且只包含当前已加载的动态方块。</summary>
        internal static void ValidateSnapshotBlockOverrides(Dictionary<int, string> blockOverrides) {
            HashSet<string> expected = new(StringComparer.Ordinal);
            foreach (BlockAllocateData allocation in BlocksManager.BlocksAllocateData) {
                if (allocation.Allocated && !allocation.StaticBlockIndex && allocation.Block != null) {
                    expected.Add(allocation.Block.GetType().Name);
                }
            }
            if (blockOverrides.Count != expected.Count) {
                throw new InvalidOperationException("World snapshot dynamic block mapping does not match the installed blocks.");
            }
            HashSet<string> seen = new(StringComparer.Ordinal);
            foreach (KeyValuePair<int, string> pair in blockOverrides) {
                if (!expected.Contains(pair.Value) || !seen.Add(pair.Value)) {
                    throw new InvalidOperationException($"World snapshot contains an unknown or duplicate dynamic block <{pair.Value}> at {pair.Key}.");
                }
            }
        }

        internal static void ValidateClientBlocks() {
            if (m_defaultBlocks != null && !m_defaultBlocks.SequenceEqual(GetBlocks())) {
                throw new InvalidOperationException("The client block IDs changed while opening the network world.");
            }
        }

        /// <summary>校验客户端按快照方块表建完项目后，实际方块索引与宿主世界一致。</summary>
        internal static void ValidateClientBlocks(Dictionary<int, string> blockOverrides) {
            ArgumentNullException.ThrowIfNull(blockOverrides);
            const int staticBlockCount = BlocksManager.SurvivalCraftBlockCount + 1;
            string[] actualBlocks = GetBlocks();
            if (m_defaultBlocks != null) {
                for (int i = 0; i < staticBlockCount && i < actualBlocks.Length && i < m_defaultBlocks.Length; i++) {
                    if (actualBlocks[i] != m_defaultBlocks[i]) {
                        throw new InvalidOperationException("The client static block IDs changed while opening the network world.");
                    }
                }
            }
            Dictionary<int, string> actualMapping = CreateBlockMapping();
            bool matches = actualMapping.Count == blockOverrides.Count;
            if (matches) {
                foreach (KeyValuePair<int, string> pair in blockOverrides) {
                    bool validName = m_dynamicBlocks.TryGetValue(pair.Value, out string expectedFullName)
                        && pair.Key < actualBlocks.Length
                        && actualBlocks[pair.Key] == expectedFullName;
                    if (!validName || !actualMapping.TryGetValue(pair.Key, out string name) || name != pair.Value) {
                        matches = false;
                        break;
                    }
                }
            }
            if (!matches) {
                throw new InvalidOperationException("The client dynamic block mapping does not match the host world.");
            }
        }

        internal static void Apply(LocalIdentity identity, bool hosting) {
            if (m_modDigest == null) return;
            using MemoryStream buffer = new();
            using BinaryWriter writer = new(buffer, Encoding.UTF8, leaveOpen: true);
            writer.Write(m_modDigest);
            writer.Write(identity.RegistryHash);
            // 宿主动态方块顺序取决于世界存档里的旧映射，客户端则是全新分配；两边集合相同但顺序可能不同。
            // 握手只要求方块集合与类型一致，顺序由世界快照的 BlockOverrides 下发，因此按名称排序后再参与摘要。
            foreach (string name in (hosting ? GetBlocks() : m_defaultBlocks).OrderBy(name => name, StringComparer.Ordinal)) writer.Write(name);
            // A matching mod list does not guarantee identical runtime template insertion or removal.
            if (DatabaseManager.m_gameDatabase != null) {
                var templates = NetNameTable.EntityTemplates;
                writer.Write(templates.Count);
                foreach (string name in templates) writer.Write(name ?? "");
            }
            byte[] digest = SHA256.HashData(buffer.ToArray());
            // GameVersion has a 16-byte limit. RegistryHash also prevents a vanilla peer accepting a modded connection.
            identity.GameVersion = Prefix + Convert.ToHexString(digest, 0, 6);
            identity.RegistryHash ^= BinaryPrimitives.ReadUInt32LittleEndian(digest.AsSpan(6)) | 1u;
        }

        internal static bool Mismatch(string left, string right) =>
            (left?.StartsWith(Prefix, StringComparison.Ordinal) == true || right?.StartsWith(Prefix, StringComparison.Ordinal) == true)
            && !string.Equals(left, right, StringComparison.Ordinal);
    }
}
