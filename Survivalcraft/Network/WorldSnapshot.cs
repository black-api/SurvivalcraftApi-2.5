using System;
using System.Collections.Generic;
using System.IO;
using Comms;
using Engine;

namespace Game;

public sealed class WorldSnapshot {
    public const int MaxInflatedBytes = 25165824;

    public const double MaxGameTime = 1000000000.0;

    public const double MaxTimeOfDayOffset = 1000000000.0;

    public WorldSettings WorldSettings = new WorldSettings();

    public int WorldSeed;

    public double TotalElapsedGameTime;

    public double TimeOfDayOffset;

    public double ServerGameTime;

    public float StartsTimeOfYear;

    public Vector3 GlobalSpawnPosition;

    public List<FurnitureDesignRecord> Designs = new List<FurnitureDesignRecord>();

    public List<Vector3> Magnets = new List<Vector3>();

    public List<FurnitureSetRecord> FurnitureSets = new List<FurnitureSetRecord>();

    /// <summary>房主当前世界的动态方块映射（动态索引 -> 类名）。客户端据此建表，避免旧存档索引顺序不同导致方块错位。</summary>
    public Dictionary<int, string> BlockOverrides = new Dictionary<int, string>();

    public int UnknownContentsCount;

    internal const byte FormatVersion = 3;

    internal const byte LegacyFormatVersion = 2;

    private const int FirstDynamicBlockIndex = BlocksManager.SurvivalCraftBlockCount + 1;

    private const int MaxDynamicBlockOverrideNameLength = 128;

    private static readonly byte[] Magic = "SCWS"u8.ToArray();

    private static bool IsFinite(float value) {
        if (!float.IsNaN(value)) {
            return !float.IsInfinity(value);
        }
        return false;
    }

    private static bool IsKnownBlock(int index, bool[] knownBlocks) {
        if ((uint)index < 1024u) {
            if (knownBlocks != null) {
                if (index < knownBlocks.Length) {
                    return knownBlocks[index];
                }
                return false;
            }
            return true;
        }
        return false;
    }

    private static float ClampFinite(float value, float min, float max, float fallback) {
        if (!IsFinite(value)) {
            return fallback;
        }
        if (value < min) {
            return min;
        }
        if (value > max) {
            return max;
        }
        return value;
    }

    private static void WriteBool(Writer writer, bool value) {
        writer.WriteByte(value ? ((byte)1) : ((byte)0));
    }

    public WorldSnapshot() {
    }

    internal WorldSnapshot(WorldSettings settings, int seed, Vector3 spawn) {
        WorldSettings = settings ?? throw new ArgumentNullException("settings");
        WorldSeed = seed;
        GlobalSpawnPosition = spawn;
    }

    public static float WrapTimeOfYear(float value) {
        if (!IsFinite(value)) {
            return 0f;
        }
        value -= (float)Math.Floor(value);
        if (!(value >= 0f) || !(value < 1f)) {
            return 0f;
        }
        return value;
    }

    public static void ClampSettings(WorldSettings settings, bool[] knownBlocks = null) {
        ArgumentNullException.ThrowIfNull(settings, "s");
        WorldSettings worldSettings = new WorldSettings();
        settings.YearDays = ClampFinite(settings.YearDays, 1f, 1000f, 24f);
        settings.TimeOfYear = WrapTimeOfYear(IsFinite(settings.TimeOfYear) ? settings.TimeOfYear : worldSettings.TimeOfYear);
        settings.IslandSize = new Vector2(ClampFinite(settings.IslandSize.X, 10f, 100000f, 400f), ClampFinite(settings.IslandSize.Y, 10f, 100000f, 400f));
        settings.BiomeSize = ClampFinite(settings.BiomeSize, 0.1f, 10f, 1f);
        settings.TerrainLevel = Math.Clamp(settings.TerrainLevel, 1, 254);
        settings.ShoreRoughness = ClampFinite(settings.ShoreRoughness, 0f, 1f, 0.5f);
        settings.TemperatureOffset = ClampFinite(settings.TemperatureOffset, -16f, 16f, 0f);
        settings.HumidityOffset = ClampFinite(settings.HumidityOffset, -16f, 16f, 0f);
        settings.SeaLevelOffset = Math.Clamp(settings.SeaLevelOffset, -64, 64);
        if (!IsKnownBlock(settings.TerrainBlockIndex, knownBlocks)) {
            settings.TerrainBlockIndex = 8;
        }
        if (!IsKnownBlock(settings.TerrainOceanBlockIndex, knownBlocks)) {
            settings.TerrainOceanBlockIndex = 18;
        }
        settings.BlocksTextureName = string.Empty;
    }

    public static byte[] Deflate(byte[] bytes) {
        return NetSerialization.Deflate(bytes);
    }

    public static byte[] Inflate(byte[] bytes, int offset, int count, int expectedSize) {
        if (bytes == null) {
            throw new ArgumentNullException("deflated");
        }
        if ((uint)expectedSize > 25165824u) {
            throw new InvalidOperationException($"Inflated length {expectedSize} outside 0..{25165824}.");
        }
        return NetSerialization.InflateExact(bytes, offset, count, expectedSize, "World snapshot");
    }

    public byte[] Write() {
        string text = Validate();
        if (text != null) {
            throw new InvalidOperationException(text);
        }
        Writer writer = new Writer();
        writer.WriteFixedBytes(Magic, 0, Magic.Length);
        writer.WriteByte(FormatVersion);
        WriteBlockOverrides(writer, BlockOverrides);
        WriteSettings(writer, WorldSettings);
        writer.WriteInt32(WorldSeed);
        writer.WriteDouble(TotalElapsedGameTime);
        writer.WriteDouble(TimeOfDayOffset);
        writer.WriteDouble(ServerGameTime);
        writer.WriteSingle(StartsTimeOfYear);
        NetSerialization.WritePosition(writer, GlobalSpawnPosition);
        writer.WritePackedInt32(Designs.Count);
        foreach (FurnitureDesignRecord design in Designs) {
            design.Write(writer);
        }
        writer.WritePackedInt32(Magnets.Count);
        foreach (Vector3 magnet in Magnets) {
            NetSerialization.WritePosition(writer, magnet);
        }
        writer.WritePackedInt32(FurnitureSets.Count);
        foreach (FurnitureSetRecord furnitureSet in FurnitureSets) {
            furnitureSet.Write(writer);
        }
        byte[] bytes = writer.GetBytes();
        if (bytes.Length > 25165824) {
            int num = bytes.Length;
            throw new InvalidOperationException($"World snapshot of {num} bytes is larger than {25165824}.");
        }
        return bytes;
    }

    public static WorldSnapshot Read(byte[] inflated, bool[] knownBlocks = null) {
        ArgumentNullException.ThrowIfNull(inflated, "inflated");
        if (inflated.Length > 25165824) {
            throw new InvalidOperationException($"World snapshot of {inflated.Length} bytes is larger than {25165824}.");
        }
        Reader reader = new Reader(inflated);
        if (!PayloadMagic.Read(reader, Magic)) {
            throw new InvalidOperationException("Not a world snapshot.");
        }
        byte format = reader.ReadByte();
        if (format != FormatVersion && format != LegacyFormatVersion) {
            throw new InvalidOperationException($"World snapshot format {format}, expected {FormatVersion} or {LegacyFormatVersion}.");
        }
        bool legacy = format == LegacyFormatVersion;
        Dictionary<int, string> blockOverrides = legacy ? NetworkModProfile.CreateBlockMapping() : ReadBlockOverrides(reader);
        if (!legacy) {
            NetworkModProfile.ValidateSnapshotBlockOverrides(blockOverrides);
        }
        // 先用宿主方块表校验世界设置和家具，再解析；否则旧存档里位于客户端初始分配范围外的动态方块会被误判为未知内容。
        bool[] effectiveKnownBlocks = BuildKnownBlocks(knownBlocks, blockOverrides);
        WorldSnapshot worldSnapshot = new WorldSnapshot {
            BlockOverrides = blockOverrides,
            WorldSettings = ReadSettings(reader)
        };
        ClampSettings(worldSnapshot.WorldSettings, effectiveKnownBlocks);
        worldSnapshot.WorldSeed = reader.ReadInt32();
        worldSnapshot.TotalElapsedGameTime = Math.Clamp(NetSerialization.ReadFiniteDouble(reader), 0.0, 1000000000.0);
        worldSnapshot.TimeOfDayOffset = Math.Clamp(NetSerialization.ReadFiniteDouble(reader), -1000000000.0, 1000000000.0);
        worldSnapshot.ServerGameTime = Math.Clamp(NetSerialization.ReadFiniteDouble(reader), 0.0, 1000000000.0);
        worldSnapshot.StartsTimeOfYear = WrapTimeOfYear(NetSerialization.ReadFinite(reader, float.MinValue, float.MaxValue));
        worldSnapshot.GlobalSpawnPosition = NetSerialization.ReadPosition(reader);
        WorldSnapshot worldSnapshot2 = worldSnapshot;
        int num = reader.ReadPackedInt32(0, 1024);
        bool[] array = new bool[1024];
        for (int i = 0; i < num; i++)
        {
            FurnitureDesignRecord item = FurnitureDesignRecord.Read(reader, effectiveKnownBlocks, ref worldSnapshot2.UnknownContentsCount);
            if (array[item.Index]) {
                throw new InvalidOperationException($"Furniture design index {item.Index} twice.");
            }
            array[item.Index] = true;
            worldSnapshot2.Designs.Add(item);
        }
        num = reader.ReadPackedInt32(0, 64);
        for (int j = 0; j < num; j++)
        {
            worldSnapshot2.Magnets.Add(NetSerialization.ReadPosition(reader));
        }
        num = reader.ReadPackedInt32(0, 256);
        for (int k = 0; k < num; k++)
        {
            worldSnapshot2.FurnitureSets.Add(FurnitureSetRecord.Read(reader));
        }
        string text = FurnitureSetRecord.CheckTable(worldSnapshot2.FurnitureSets);
        if (text != null) {
            throw new InvalidOperationException(text);
        }
        if (reader.Position != reader.Length) {
            throw new InvalidOperationException($"{reader.Length - reader.Position} bytes after the world snapshot.");
        }
        return worldSnapshot2;
    }

    private static void WriteBlockOverrides(Writer writer, Dictionary<int, string> blockOverrides) {
        writer.WritePackedInt32(blockOverrides.Count);
        foreach (KeyValuePair<int, string> pair in blockOverrides.OrderBy(pair => pair.Key)) {
            writer.WritePackedInt32(pair.Key);
            NetSerialization.WriteString(writer, pair.Value ?? string.Empty, MaxDynamicBlockOverrideNameLength);
        }
    }

    private static Dictionary<int, string> ReadBlockOverrides(Reader reader) {
        int count = reader.ReadPackedInt32(0, 1024 - FirstDynamicBlockIndex);
        Dictionary<int, string> blockOverrides = new Dictionary<int, string>(count);
        for (int i = 0; i < count; i++) {
            int index = reader.ReadPackedInt32(FirstDynamicBlockIndex, 1023);
            string name = NetSerialization.ReadString(reader, MaxDynamicBlockOverrideNameLength);
            if (string.IsNullOrEmpty(name)) {
                throw new InvalidOperationException($"World snapshot dynamic block at {index} has an empty name.");
            }
            if (!blockOverrides.TryAdd(index, name)) {
                throw new InvalidOperationException($"World snapshot dynamic block index {index} twice.");
            }
        }
        return blockOverrides;
    }

    private static bool[] BuildKnownBlocks(bool[] knownBlocks, Dictionary<int, string> blockOverrides) {
        if (knownBlocks == null && blockOverrides.Count == 0) {
            return null;
        }
        bool[] result = new bool[1024];
        for (int i = 0; i < FirstDynamicBlockIndex && i < result.Length; i++) {
            result[i] = knownBlocks == null || (i < knownBlocks.Length && knownBlocks[i]);
        }
        foreach (int index in blockOverrides.Keys) {
            if ((uint)index < 1024u) {
                result[index] = true;
            }
        }
        return result;
    }

    private static void WriteSettings(Writer writer, WorldSettings s) {
        NetSerialization.WriteString(writer, s.Name ?? string.Empty, 128);
        NetSerialization.WriteString(writer, s.Seed ?? string.Empty, 16);
        writer.WriteByte((byte)s.GameMode);
        writer.WriteByte((byte)s.EnvironmentBehaviorMode);
        writer.WriteByte((byte)s.TimeOfDayMode);
        WriteBool(writer, s.AreSeasonsChanging);
        writer.WriteSingle(s.YearDays);
        writer.WriteSingle(s.TimeOfYear);
        WriteBool(writer, s.AreWeatherEffectsEnabled);
        WriteBool(writer, s.IsAdventureRespawnAllowed);
        WriteBool(writer, s.AreAdventureSurvivalMechanicsEnabled);
        WriteBool(writer, s.AreSupernaturalCreaturesEnabled);
        WriteBool(writer, s.IsFriendlyFireEnabled);
        NetSerialization.WriteString(writer, s.OriginalSerializationVersion ?? string.Empty, 64);
        writer.WriteByte((byte)s.TerrainGenerationMode);
        writer.WriteSingle(s.IslandSize.X);
        writer.WriteSingle(s.IslandSize.Y);
        NetSerialization.WriteZigZag(writer, s.TerrainLevel);
        writer.WriteSingle(s.ShoreRoughness);
        writer.WritePackedInt32(s.TerrainBlockIndex);
        writer.WritePackedInt32(s.TerrainOceanBlockIndex);
        writer.WriteSingle(s.TemperatureOffset);
        writer.WriteSingle(s.HumidityOffset);
        NetSerialization.WriteZigZag(writer, s.SeaLevelOffset);
        writer.WriteSingle(s.BiomeSize);
        writer.WriteByte((byte)s.StartingPositionMode);
        writer.WritePackedInt32(s.Palette.Colors.Length);
        for (int i = 0; i < s.Palette.Colors.Length; i++)
        {
            writer.WriteUInt32(s.Palette.Colors[i].PackedValue);
            NetSerialization.WriteString(writer, s.Palette.Names[i] ?? string.Empty, 16);
        }
    }

    private static WorldSettings ReadSettings(Reader reader) {
        WorldSettings worldSettings = new WorldSettings {
            Name = NetSerialization.ReadString(reader, 128),
            Seed = NetSerialization.ReadString(reader, 16),
            GameMode = ReadEnum<GameMode>(reader),
            EnvironmentBehaviorMode = ReadEnum<EnvironmentBehaviorMode>(reader),
            TimeOfDayMode = ReadEnum<TimeOfDayMode>(reader),
            AreSeasonsChanging = ReadBool(reader),
            YearDays = NetSerialization.ReadFinite(reader, float.MinValue, float.MaxValue),
            TimeOfYear = NetSerialization.ReadFinite(reader, float.MinValue, float.MaxValue),
            AreWeatherEffectsEnabled = ReadBool(reader),
            IsAdventureRespawnAllowed = ReadBool(reader),
            AreAdventureSurvivalMechanicsEnabled = ReadBool(reader),
            AreSupernaturalCreaturesEnabled = ReadBool(reader),
            IsFriendlyFireEnabled = ReadBool(reader),
            OriginalSerializationVersion = NetSerialization.ReadString(reader, 64),
            TerrainGenerationMode = ReadEnum<TerrainGenerationMode>(reader),
            IslandSize = new Vector2(NetSerialization.ReadFinite(reader, float.MinValue, float.MaxValue), NetSerialization.ReadFinite(reader, float.MinValue, float.MaxValue)),
            TerrainLevel = NetSerialization.ReadZigZag(reader, int.MinValue, int.MaxValue),
            ShoreRoughness = NetSerialization.ReadFinite(reader, float.MinValue, float.MaxValue),
            TerrainBlockIndex = reader.ReadPackedInt32(0, 1023),
            TerrainOceanBlockIndex = reader.ReadPackedInt32(0, 1023),
            TemperatureOffset = NetSerialization.ReadFinite(reader, float.MinValue, float.MaxValue),
            HumidityOffset = NetSerialization.ReadFinite(reader, float.MinValue, float.MaxValue),
            SeaLevelOffset = NetSerialization.ReadZigZag(reader, int.MinValue, int.MaxValue),
            BiomeSize = NetSerialization.ReadFinite(reader, float.MinValue, float.MaxValue),
            StartingPositionMode = ReadEnum<StartingPositionMode>(reader)
        };
        int num = reader.ReadPackedInt32(0, 16);
        for (int i = 0; i < num; i++)
        {
            worldSettings.Palette.Colors[i] = new Color(reader.ReadUInt32());
            string text = NetSerialization.ReadString(reader, 16);
            if (WorldPalette.VerifyColorName(text)) {
                worldSettings.Palette.Names[i] = text;
            }
        }
        return worldSettings;
    }

    private static bool ReadBool(Reader reader) {
        byte b = reader.ReadByte();
        if (b > 1) {
            throw new InvalidOperationException("Invalid bool " + b + ".");
        }
        return b != 0;
    }

    private static T ReadEnum<T>(Reader reader) where T : struct, Enum {
        byte value = reader.ReadByte();
        T val = (T)Enum.ToObject(typeof(T), value);
        if (!Enum.IsDefined(val)) {
            throw new InvalidDataException($"Invalid {typeof(T).Name} value {value}.");
        }
        return val;
    }

    private string Validate() {
        WorldSettings worldSettings = WorldSettings;
        if (worldSettings == null || Designs == null || Magnets == null || FurnitureSets == null || BlockOverrides == null) {
            return "Incomplete world snapshot.";
        }
        if (BlockOverrides.Count > 1024 - FirstDynamicBlockIndex) {
            return $"{BlockOverrides.Count} dynamic block overrides, at most {1024 - FirstDynamicBlockIndex}.";
        }
        HashSet<string> blockOverrideNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (KeyValuePair<int, string> pair in BlockOverrides) {
            if (pair.Key < FirstDynamicBlockIndex || pair.Key >= 1024) {
                return $"Dynamic block override index {pair.Key} out of range.";
            }
            if (string.IsNullOrEmpty(pair.Value) || pair.Value.Length > MaxDynamicBlockOverrideNameLength) {
                return $"Dynamic block override name at {pair.Key} is empty or too long.";
            }
            if (!blockOverrideNames.Add(pair.Value)) {
                return $"Dynamic block <{pair.Value}> mapped more than once.";
            }
        }
        if (!string.IsNullOrEmpty(worldSettings.BlocksTextureName)) {
            return "BlocksTextureName is never sent (D95).";
        }
        if (!Enum.IsDefined(worldSettings.GameMode) || !Enum.IsDefined(worldSettings.EnvironmentBehaviorMode) || !Enum.IsDefined(worldSettings.TimeOfDayMode) || !Enum.IsDefined(worldSettings.StartingPositionMode) || !Enum.IsDefined(worldSettings.TerrainGenerationMode)) {
            return "Undefined world settings enum value.";
        }
        if (IsFinite(worldSettings.YearDays) && IsFinite(worldSettings.TimeOfYear) && IsFinite(worldSettings.IslandSize.X) && IsFinite(worldSettings.IslandSize.Y) && IsFinite(worldSettings.ShoreRoughness) && IsFinite(worldSettings.TemperatureOffset) && IsFinite(worldSettings.HumidityOffset) && IsFinite(worldSettings.BiomeSize)) {
            if ((uint)worldSettings.TerrainBlockIndex >= 1024u || (uint)worldSettings.TerrainOceanBlockIndex >= 1024u) {
                return "Terrain block index out of range.";
            }
            if (worldSettings.Palette?.Colors != null && worldSettings.Palette.Names != null && worldSettings.Palette.Colors.Length == worldSettings.Palette.Names.Length && worldSettings.Palette.Colors.Length <= 16) {
                if (!double.IsFinite(TotalElapsedGameTime) || !double.IsFinite(TimeOfDayOffset) || !double.IsFinite(ServerGameTime) || !IsFinite(StartsTimeOfYear)) {
                    return "Clock value not finite.";
                }
                if (!NetSerialization.IsReadablePosition(GlobalSpawnPosition)) {
                    return "Spawn position outside the readable range.";
                }
                if (Designs.Count > 1024) {
                    return $"{Designs.Count} furniture designs, at most {1024}.";
                }
                bool[] array = new bool[1024];
                foreach (FurnitureDesignRecord design in Designs) {
                    if ((uint)design.Index >= 1024u || array[design.Index]) {
                        return $"Furniture design index {design.Index} out of range or twice.";
                    }
                    array[design.Index] = true;
                }
                if (Magnets.Count > 64) {
                    return $"{Magnets.Count} magnets, at most {64}.";
                }
                foreach (Vector3 magnet in Magnets) {
                    if (!NetSerialization.IsReadablePosition(magnet)) {
                        return "Magnet position outside the readable range.";
                    }
                }
                return FurnitureSetRecord.CheckTable(FurnitureSets);
            }
            return "Invalid palette.";
        }
        return "World settings value not finite.";
    }
}
