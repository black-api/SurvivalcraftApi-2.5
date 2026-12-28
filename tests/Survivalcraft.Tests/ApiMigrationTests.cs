using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;

using Engine.Input;
using Engine.Serialization;
using Game;
using GameEntitySystem;
using Matrix = Engine.Matrix;
using Vector3 = Engine.Vector3;

internal static class ApiMigrationTests {
    [AuthorityOnly]
    class HostUpdate { }

    class ModdedHostUpdate : HostUpdate { }

    [AuthorityOnly, LocalPlayerOnly]
    class InvalidUpdate { }

    sealed class InvalidSettingsLoader : ModLoader {
        public override IEnumerable<KeyValuePair<string, object>> GetKeyboardMappings() => throw new InvalidDataException("Invalid test mapping");
    }

    sealed class SettingsLoader : ModLoader {
        public override IEnumerable<KeyValuePair<string, object>> GetKeyboardMappings() => [new("Open", Key.X)];
        public override IEnumerable<KeyValuePair<string, object>> GetGamepadMappings() => [new("Open", GamePadButton.A)];
        public override IEnumerable<KeyValuePair<string, int>> GetCameraList() => [new("TestCamera", 4)];
    }

    public static void LoadContent() {
        // Only install the headless readers. The normal loading screen needs a live graphics context.
        ContentManager.Initialize();
        ContentManager.AddContentReader(new Game.IContentReader.XmlReader());
        ContentManager.AddContentReader(new Game.IContentReader.StringReader());
        using System.IO.Compression.ZipArchive zip = ZipFile.OpenRead(Path.Combine(AppContext.BaseDirectory, "Content.zip"));
        foreach (System.IO.Compression.ZipArchiveEntry entry in zip.Entries) {
            string path = entry.FullName.Replace('\\', '/');
            if (!path.StartsWith("Assets/", StringComparison.Ordinal))
                continue;
            string name = path["Assets/".Length..];
            if (name == "Lang/en-US.json") {
                using Stream english = entry.Open();
                LanguageControl.LoadEnglishJson(english);
                continue;
            }
            if (Path.GetExtension(name) is not (".xml" or ".txt"))
                continue;
            using Stream source = entry.Open();
            MemoryStream data = new();
            source.CopyTo(data);
            ContentInfo info = new(name);
            info.SetContentStream(data);
            ContentManager.Add(info);
        }
        if (LanguageControl.englishJsonNode == null)
            throw new InvalidDataException("Missing English content dictionary.");
        LanguageControl.jsonNode = LanguageControl.englishJsonNode;
    }

    public static void Run(Action<bool, string> check) {
        // Check before reading any saved XML, which can populate the cache without skipping system assemblies.
        (string, Type)[] types = [("bool", typeof(bool)), ("int", typeof(int)), ("float", typeof(float)), ("string", typeof(string))];
        foreach ((string alias, Type type) in types) {
            check(TypeCache.FindType(type.FullName, true, false) == type, "mod setting type " + type.FullName);
            check(TypeCache.FindType(alias, true, false) == type, "mod setting alias " + alias);
        }
        foreach (Type type in new[] { typeof(decimal), typeof(DateTime), typeof(Guid), typeof(Version) }) {
            check(TypeCache.FindType(type.FullName, true, false) == type, "mod setting type " + type.FullName);
        }
        check(VersionsManager.Version == "2.5.45.0" && VersionsManager.SerializationVersion == "2.5", "API release and world versions");
        check((int)UpdateOrder.NetworkReceive == -90 && (int)UpdateOrder.NetworkSend == 1000, "network update order");
        check(NetScopes.GetScope(typeof(ModdedHostUpdate)) == NetScope.Authority, "inherited update scope for modded classes");
        check(NetScopes.GetScope(typeof(object)) == NetScope.Everywhere, "unannotated update scope");
        bool rejected = false;
        try {
            NetScopes.GetScope(typeof(InvalidUpdate));
        }
        catch (InvalidOperationException) {
            rejected = true;
        }
        check(rejected, "conflicting update scopes rejected");
        BlockPlacementData first = new();
        BlockPlacementData second = new();
        first.ValuesDictionaryForMods.SetValue("ModKey", 3);
        check(!second.ValuesDictionaryForMods.ContainsKey("ModKey"), "mod placement data is isolated");
        UpgradeWorld(check);
        CheckPickableDispatch(check);
        CheckEffects(check);
        CheckBlockOrder(check);
        CheckModCompatibility(check);
    }

    static void CheckBlockOrder(Action<bool, string> check) {
        static BlockAllocateData Entry(string package, Block block) => new() {
            ModEntity = new ModEntity { modInfo = new ModInfo { PackageName = package } }, Block = block
        };
        BlockAllocateData a = Entry("test.a", new SnowBlock { BlockIndex = 801 });
        BlockAllocateData b = Entry("test.b", new DirtBlock { BlockIndex = 300 });
        BlockAllocateData c = Entry("test.a", new SandBlock { BlockIndex = 303 });
        var compare = BlocksManager.BlockAllocateDataComparer.Instance;
        check(compare.Compare(a, b) < 0 && compare.Compare(b, a) > 0, "dynamic IDs use package order across processes");
        var original = BlocksManager.BlockTypeToOriginalIndex;
        try {
            BlocksManager.BlockTypeToOriginalIndex = new() { [a.Block.GetType()] = 10, [c.Block.GetType()] = 11 };
            check(compare.Compare(a, c) < 0, "declaration order independent of previous world IDs");
            BlocksManager.BlockTypeToOriginalIndex[c.Block.GetType()] = 10;
            check(compare.Compare(c, a) < 0, "equal declared IDs use ordinal class names");
        }
        finally {
            BlocksManager.BlockTypeToOriginalIndex = original;
        }
    }

    sealed class ModdedPickables : SubsystemPickables {
        public int FiveCalls, OwnerCalls, GenericCalls, CreateCalls;

        public override Pickable CreatePickable(int value, int count, Vector3 position, Vector3? velocity, Matrix? stuckMatrix, Entity owner) {
            CreateCalls++;
            return base.CreatePickable(value, count, position, velocity, stuckMatrix, owner);
        }

        public override Pickable AddPickable(int value, int count, Vector3 position, Vector3? velocity, Matrix? stuckMatrix) {
            FiveCalls++;
            return base.AddPickable(value, count, position, velocity, stuckMatrix);
        }

        public override Pickable AddPickable(int value, int count, Vector3 position, Vector3? velocity, Matrix? stuckMatrix, Entity owner) {
            OwnerCalls++;
            return base.AddPickable(value, count, position, velocity, stuckMatrix, owner);
        }

        public override T AddPickable<T>(int value, int count, Vector3 position, Vector3? velocity, Matrix? stuckMatrix, Entity owner) {
            GenericCalls++;
            return base.AddPickable<T>(value, count, position, velocity, stuckMatrix, owner);
        }

        public override T CreatePickable<T>(int value, int count, Vector3 position, Vector3? velocity, Matrix? stuckMatrix, Entity owner) =>
            new T { Value = value, Count = count, OwnerEntity = owner, CreationTime = 1 };
    }

    static void CheckPickableDispatch(Action<bool, string> check) {
        ModdedPickables drops = new() { m_subsystemTime = new SubsystemTime { m_gameTime = 12 } };
        List<double> times = [];
        drops.PickableAdded += item => {
            times.Add(item.FadeStartTime);
            if (times.Count == 1) {
                drops.AddPickable(2, 1, default, null, null);
            }
        };
        drops.AddPickable(1, 1, default, null, null, fadeIn: true);
        Entity owner = new();
        Pickable loot = drops.AddPickable(3, 1, default, null, null, owner, fadeIn: true);
        drops.AddPickable(4, 1, default, null, null, owner, fadeIn: false);
        check(drops.FiveCalls == 2 && drops.OwnerCalls == 4 && drops.GenericCalls == 4, "legacy pickable override chain");
        check(drops.CreateCalls == 2, "fade-in retains the virtual pickable factory");
        check(loot?.OwnerEntity == owner, "loot owner preserved");
        check(times.SequenceEqual([12d, double.MinValue, 12d, double.MinValue]), "fade before notification without nested drop leakage");
    }

    static void CheckEffects(Action<bool, string> check) {
        SubsystemNetworkEvents effects = new();
        int played = 0;
        float delay = 0f;
        effects.PlayEffect += (_, remaining) => {
            played++;
            delay = remaining;
        };
        EffectsMessage message = new() { BaseGameTime = 12 };
        message.Events.Add(new EffectEvent { Type = EffectType.Lightning, TimeOffset = 15 });
        effects.Receive(message, 13.01, 0);
        check(played == 0 && effects.EffectsDropped == 1, "stale effects dropped");
        effects.Receive(message, 12.05, 0);
        check(played == 1 && Math.Abs(delay - 0.1f) < 0.00001f, "effects use remaining playback delay");
    }

    static RefuseReason? Join(LocalIdentity client, LocalIdentity host) {
        HandshakeContext context = new() {
            ProtocolVersion = host.ProtocolVersion,
            GameVersion = host.GameVersion,
            SerializationVersion = host.SerializationVersion,
            RegistryHash = (int)host.RegistryHash,
            InstanceId = Guid.NewGuid(),
            MaxPlayers = 4,
            IsNonceValid = bytes => bytes.SequenceEqual(new byte[16])
        };
        ConnectRequestData request = new() {
            ProtocolVersion = client.ProtocolVersion,
            GameVersion = client.GameVersion,
            SerializationVersion = client.SerializationVersion,
            RegistryHash = (int)client.RegistryHash,
            InstanceId = context.InstanceId,
            PlayerGuid = Guid.NewGuid(),
            PlayerName = "Alice"
        };
        return HandshakeValidator.Validate(request.Write(), context, out _).Refusal;
    }

    static void CheckModCompatibility(Action<bool, string> check) {
        LoadContent();
        MessageRegistry.Initialize();
        NetworkModProfile.Capture();
        XElement database = VanillaEntityTests.CheckVanilla(check);
        LocalIdentity vanilla = LocalIdentity.Create();
        check(vanilla.GameVersion == VersionsManager.Version && vanilla.RegistryHash == MessageRegistry.Hash, "vanilla identity unchanged");
        check(Join(vanilla, vanilla) == null, "vanilla wire handshake accepted");

        ModEntity mod = new() { modInfo = new ModInfo { PackageName = "tests.Example", Version = "1.0" } };
        mod.ModFiles.Add("Example.dll", new Game.ZipArchiveEntry { FileSize = 10, Crc32 = 42 });
        ModsManager.ModList.Add(mod);
        BlocksManager.Blocks[977] = new DirtBlock();
        BlocksManager.BlocksAllocateData.Add(new BlockAllocateData { Block = BlocksManager.Blocks[977], Index = 977, Allocated = true });
        NetworkModProfile.Capture();
        LocalIdentity client = LocalIdentity.Create();
        LocalIdentity host = LocalIdentity.Create(hosting: true);
        check(NetworkModProfile.CreateBlockOverrides().GetValue<string>("977") == nameof(DirtBlock), "dynamic block mapping captured");
        check(NetworkModProfile.CreateBlockMapping().TryGetValue(977, out string mappedName) && mappedName == nameof(DirtBlock),
            "live block mapping follows current project IDs");
        WorldSnapshot mappedWorld = new() {
            WorldSettings = new WorldSettings { TerrainBlockIndex = 977 },
            BlockOverrides = new Dictionary<int, string> { [977] = nameof(DirtBlock) }
        };
        WorldSnapshot decodedWorld = WorldSnapshot.Read(mappedWorld.Write(), new bool[250]);
        check(decodedWorld.BlockOverrides.TryGetValue(977, out string decodedName) && decodedName == nameof(DirtBlock)
            && decodedWorld.WorldSettings.TerrainBlockIndex == 977,
            "snapshot carries host block mapping before terrain validation");
        byte[] modernWorld = new WorldSnapshot {
            WorldSettings = new WorldSettings { TerrainBlockIndex = 977 }
        }.Write();
        // Format 2 has no block override table; only the version byte and payload remain.
        byte[] legacyWorld = new byte[modernWorld.Length - 1];
        Array.Copy(modernWorld, 0, legacyWorld, 0, 5);
        legacyWorld[4] = 2;
        Array.Copy(modernWorld, 6, legacyWorld, 5, modernWorld.Length - 6);
        WorldSnapshot legacyDecoded = WorldSnapshot.Read(legacyWorld, null);
        check(legacyDecoded.WorldSettings.TerrainBlockIndex == 977
            && legacyDecoded.BlockOverrides.TryGetValue(977, out string legacyName) && legacyName == nameof(DirtBlock),
            "legacy format 2 snapshot accepted with local dynamic block mapping");
        bool rejectedStaticSlot = false;
        try {
            new WorldSnapshot { BlockOverrides = new Dictionary<int, string> { [299] = nameof(DirtBlock) } }.Write();
        }
        catch (InvalidOperationException) {
            rejectedStaticSlot = true;
        }
        check(rejectedStaticSlot, "snapshot block mapping cannot use a vanilla ID slot");
        bool rejectedUnknownBlock = false;
        try {
            WorldSnapshot.Read(new WorldSnapshot { BlockOverrides = new Dictionary<int, string> { [977] = "MissingBlock" } }.Write(), null);
        }
        catch (InvalidOperationException) {
            rejectedUnknownBlock = true;
        }
        check(rejectedUnknownBlock, "snapshot block mapping rejects unknown dynamic blocks");
        NetworkModProfile.ValidateClientBlocks(new Dictionary<int, string> { [977] = nameof(DirtBlock) });
        bool rejectedClientMapping = false;
        try {
            NetworkModProfile.ValidateClientBlocks(new Dictionary<int, string> { [977] = nameof(SandBlock) });
        }
        catch (InvalidOperationException) {
            rejectedClientMapping = true;
        }
        check(rejectedClientMapping, "client block mapping must match host snapshot");
        check(client.GameVersion.Length <= 16 && client.RegistryHash != vanilla.RegistryHash, "mod identity fits handshake");
        check(Join(client, host) == null, "matching mod wire handshake accepted");
        Block[] blocks = BlocksManager.Blocks;
        Block movedBlock = blocks[977];
        blocks[977] = blocks[0];
        blocks[0] = movedBlock;
        check(Join(client, LocalIdentity.Create(hosting: true)) == null, "same block set in a different order accepted");
        blocks[0] = blocks[977];
        blocks[977] = movedBlock;
        check(Join(vanilla, host) == RefuseReason.ContentMismatch && Join(client, vanilla) == RefuseReason.ContentMismatch,
            "unmatched vanilla and modded peers rejected in both directions");
        VanillaEntityTests.CheckModded(check, database, peer => Join(peer, host));
        BlocksManager.Blocks[977] = null;
        check(Join(client, LocalIdentity.Create(hosting: true)) == RefuseReason.ContentMismatch, "different host block mapping rejected");
        bool rejected = false;
        try {
            NetworkModProfile.ValidateClientBlocks();
        }
        catch (InvalidOperationException) {
            rejected = true;
        }
        check(rejected, "different client block mapping rejected");
        BlocksManager.Blocks[977] = BlocksManager.BlocksAllocateData.Single().Block;
        NetworkModProfile.ValidateClientBlocks();
        mod.ModFiles["Example.dll"].Crc32++;
        NetworkModProfile.Capture();
        check(Join(LocalIdentity.Create(), host) == RefuseReason.ContentMismatch, "changed mod content rejected");
        CheckModSettings(check, mod);
    }

    static void CheckModSettings(Action<bool, string> check, ModEntity mod) {
        string package = mod.modInfo.PackageName;
        using JsonDocument json = JsonDocument.Parse("""
            [{"Id":"General","Items":[{"Id":"Count","Type":"System.Int32","Default":3}]}]
            """);
        mod.modInfo.Settings = ModSettingsParser.ParseSettings(json.RootElement, package);
        mod.Loaders.Add(new SettingsLoader { Entity = mod });

        void CheckValues(Key keyboard, GamePadButton gamepad, int camera, int count, string stage) {
            check(ModSettingsManager.ModKeyboardMapSettings[package].GetValue<Key>("Open") == keyboard, stage + " keyboard mapping");
            check(ModSettingsManager.ModGamepadMapSettings[package].GetValue<GamePadButton>("Open") == gamepad, stage + " gamepad mapping");
            check(ModSettingsManager.ModCameraManageSettings[package].GetValue<int>("TestCamera") == camera, stage + " camera order");
            check(ModSettingsManager.Get<int>(package, "General", "Count") == count, stage + " data-driven setting");
        }

        DirectoryInfo temporary = Directory.CreateTempSubdirectory("Survivalcraft-ModSettings-");
        try {
            string path = Path.Combine(temporary.FullName, "ModSettings.xml");
            ModEntity invalid = new() { modInfo = new ModInfo { PackageName = "tests.InvalidMappings" } };
            invalid.Loaders.Add(new InvalidSettingsLoader { Entity = invalid });
            ModsManager.ModList.Insert(0, invalid);
            try {
                ModSettingsManager.LoadModSettings(path);
                check(ModSettingsManager.ModKeyboardMapSettings.ContainsKey(package), "bad mapping does not block the next mod");
                CheckValues(Key.X, GamePadButton.A, 4, 3, "first launch");
            }
            finally {
                ModsManager.ModList.Remove(invalid);
            }
            File.WriteAllText(path, $"""
                <ModSettings>
                    <Mod PackageName="{package}">
                        <KeyboardMapping><Value Name="Open" Type="Engine.Input.Key" Value="Z" /></KeyboardMapping>
                        <GamepadMapping><Value Name="Open" Type="Engine.Input.GamePadButton" Value="Y" /></GamepadMapping>
                        <CameraList><Value Name="TestCamera" Type="int" Value="7" /></CameraList>
                        <DataDrivenSettings><Item Path="General/Count" Type="System.Int32" Value="12" /></DataDrivenSettings>
                    </Mod>
                </ModSettings>
                """);
            ModSettingsManager.LoadModSettings(path);
            CheckValues(Key.Z, GamePadButton.Y, 7, 12, "saved overrides");
        }
        finally {
            temporary.Delete(recursive: true);
        }
    }

    static void UpgradeWorld(Action<bool, string> check) {
        DirectoryInfo temporary = Directory.CreateTempSubdirectory("Survivalcraft-Upgrade-");
        try {
            string world = Path.Combine(temporary.FullName, "Worlds", "World");
            string backups = Path.Combine(temporary.FullName, "Worlds.backups");
            string path = Path.Combine(world, "Project.xml");
            Directory.CreateDirectory(Path.Combine(world, "Chunks"));
            const string original = """
                <Project Version="2.4" APIVersion="1.9.5.1">
                    <Custom GUID="x" />
                    <Subsystems>
                        <Values Name="BlocksManager">
                            <Value Name="977" Type="string" Value="TestModBlock" />
                        </Values>
                    </Subsystems>
                </Project>
                """;
            File.WriteAllText(path, original);
            byte[] chunk = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Chunk-e33c77f.bin"));
            File.WriteAllBytes(Path.Combine(world, "Chunks", "world.dat"), chunk);
            VersionsManager.UpgradeWorld(world);
            XElement expected = XElement.Parse(original);
            expected.SetAttributeValue("Version", "2.5");
            check(XNode.DeepEquals(XElement.Load(path), expected), "upgrade preserves mod metadata and dynamic block ID 977");
            string backup = Directory.GetDirectories(backups).Single();
            check(File.ReadAllText(Path.Combine(backup, "Project.xml")) == original, "unchanged copy of old project XML");
            foreach (string directory in new[] { backup, world }) {
                check(chunk.SequenceEqual(File.ReadAllBytes(Path.Combine(directory, "Chunks", "world.dat"))),
                    "unmodified terrain in " + Path.GetFileName(directory));
            }
            VersionsManager.UpgradeWorld(world);
            check(Directory.GetDirectories(backups).Single() == backup, "second open does not repeat upgrade");
        }
        finally {
            temporary.Delete(recursive: true);
        }
    }
}
