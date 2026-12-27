using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Engine;
using GameEntitySystem;

namespace Game;

internal static class WorldSnapshotBuilder {
    public static void CleanForOthers(WorldSnapshot snapshot, string hostName) {
        WorldSettings settings = snapshot.WorldSettings;
        settings.Name = WordList.GetShownWorldName(settings.Name, hostName);
        if (settings.Palette?.Names is { } names) {
            for (int i = 0; i < Math.Min(names.Length, WorldPalette.MaxColors); i++) {
                names[i] = WordList.CleanName(names[i], LanguageControl.GetWorldPalette(i));
            }
        }
    }

    public static WorldSnapshot Build(Project project) {
        if (project == null) {
            throw new ArgumentNullException("project");
        }
        SubsystemGameInfo subsystemGameInfo = project.FindSubsystem<SubsystemGameInfo>(throwOnError: true);
        SubsystemTimeOfDay subsystemTimeOfDay = project.FindSubsystem<SubsystemTimeOfDay>(throwOnError: true);
        SubsystemTime subsystemTime = project.FindSubsystem<SubsystemTime>(throwOnError: true);
        SubsystemPlayers subsystemPlayers = project.FindSubsystem<SubsystemPlayers>(throwOnError: true);
        SubsystemFurnitureBlockBehavior subsystemFurnitureBlockBehavior = project.FindSubsystem<SubsystemFurnitureBlockBehavior>(throwOnError: true);
        if (subsystemFurnitureBlockBehavior.HasUnsupportedNetworkDesigns) {
            throw new InvalidOperationException("Protocol 7 only supports furniture designs with indices 0–1023 and resolution up to 16.");
        }
        SubsystemMagnetBlockBehavior subsystemMagnetBlockBehavior = project.FindSubsystem<SubsystemMagnetBlockBehavior>(throwOnError: false);
        WorldSnapshot worldSnapshot = new WorldSnapshot {
            WorldSettings = CopySettings(subsystemGameInfo.WorldSettings),
            // 房主按当前项目（可能带有旧存档的动态方块映射）建表，客户端必须使用同一份索引顺序。
            BlockOverrides = NetworkModProfile.CreateBlockMapping(),
            WorldSeed = subsystemGameInfo.WorldSeed,
            TotalElapsedGameTime = subsystemGameInfo.TotalElapsedGameTime,
            TimeOfDayOffset = subsystemTimeOfDay.TimeOfDayOffset,
            ServerGameTime = subsystemTime.GameTime,
            StartsTimeOfYear = subsystemTimeOfDay.StartsTimeOfYear,
            GlobalSpawnPosition = GetSpawnPosition(project, subsystemPlayers)
        };
        for (int i = 0; i < subsystemFurnitureBlockBehavior.FurnitureDesigns.Count; i++) {
            if (subsystemFurnitureBlockBehavior.TryGetDesignRecord(i, out var record)) {
                worldSnapshot.Designs.Add(record);
            }
        }
        if (subsystemMagnetBlockBehavior != null) {
            worldSnapshot.Magnets.AddRange(subsystemMagnetBlockBehavior.GetMagnets());
        }
        worldSnapshot.FurnitureSets = subsystemFurnitureBlockBehavior.GetFurnitureSetRecords();
        return Sanitize(worldSnapshot);
    }

    public static WorldSnapshot Sanitize(WorldSnapshot snapshot) {
        if (snapshot == null) {
            throw new ArgumentNullException("snapshot");
        }
        if (snapshot.WorldSettings == null) {
            snapshot.WorldSettings = new WorldSettings();
        }
        SanitizeSettings(snapshot.WorldSettings);
        if (double.IsNaN(snapshot.TotalElapsedGameTime) || double.IsInfinity(snapshot.TotalElapsedGameTime) || snapshot.TotalElapsedGameTime < 0.0) {
            snapshot.TotalElapsedGameTime = 0.0;
        }
        snapshot.TotalElapsedGameTime = Math.Min(snapshot.TotalElapsedGameTime, 1000000000.0);
        if (double.IsNaN(snapshot.TimeOfDayOffset) || double.IsInfinity(snapshot.TimeOfDayOffset)) {
            snapshot.TimeOfDayOffset = 0.0;
        }
        snapshot.TimeOfDayOffset = Math.Clamp(snapshot.TimeOfDayOffset, -1000000000.0, 1000000000.0);
        if (double.IsNaN(snapshot.ServerGameTime) || double.IsInfinity(snapshot.ServerGameTime) || snapshot.ServerGameTime < 0.0) {
            snapshot.ServerGameTime = 0.0;
        }
        snapshot.ServerGameTime = Math.Min(snapshot.ServerGameTime, 1000000000.0);
        snapshot.StartsTimeOfYear = WorldSnapshot.WrapTimeOfYear(snapshot.StartsTimeOfYear);
        snapshot.GlobalSpawnPosition = NetSerialization.ClampPosition(snapshot.GlobalSpawnPosition);
        List<FurnitureDesignRecord> list = new List<FurnitureDesignRecord>();
        bool[] array = new bool[1024];
        foreach (FurnitureDesignRecord item in snapshot.Designs ?? new List<FurnitureDesignRecord>()) {
            if ((uint)item.Index < 1024u && !array[item.Index] && item.Values != null) {
                int num = item.LinkedIndex;
                if (num < -1 || num > 1023) {
                    num = -1;
                }
                string name = SanitizeString(item.Name, 20).Trim();
                if (!FurnitureDesign.IsValidName(name)) {
                    name = string.Empty;
                }
                array[item.Index] = true;
                list.Add(new FurnitureDesignRecord {
                    Index = item.Index,
                    LinkedIndex = num,
                    Name = name,
                    Resolution = item.Resolution,
                    InteractionMode = item.InteractionMode,
                    Values = item.Values
                });
            }
        }
        snapshot.Designs = list;
        List<Vector3> list2 = new List<Vector3>();
        foreach (Vector3 item2 in snapshot.Magnets ?? new List<Vector3>()) {
            if (list2.Count >= 64) {
                break;
            }
            if (!float.IsNaN(item2.X) && !float.IsNaN(item2.Y) && !float.IsNaN(item2.Z) && !float.IsInfinity(item2.X) && !float.IsInfinity(item2.Y) && !float.IsInfinity(item2.Z)) {
                list2.Add(NetSerialization.ClampPosition(item2));
            }
        }
        snapshot.Magnets = list2;
        snapshot.FurnitureSets = FurnitureSetRecord.SanitizeTable(snapshot.FurnitureSets);
        return snapshot;
    }

    public static void SanitizeSettings(WorldSettings settings) {
        if (settings == null) {
            throw new ArgumentNullException("s");
        }
        WorldSettings worldSettings = new WorldSettings();
        settings.Name = SanitizeString(settings.Name, 128);
        settings.Seed = SanitizeString(settings.Seed, 16);
        settings.OriginalSerializationVersion = SanitizeString(settings.OriginalSerializationVersion, 64);
        if (!Enum.IsDefined(settings.GameMode)) {
            settings.GameMode = worldSettings.GameMode;
        }
        if (!Enum.IsDefined(settings.EnvironmentBehaviorMode)) {
            settings.EnvironmentBehaviorMode = worldSettings.EnvironmentBehaviorMode;
        }
        if (!Enum.IsDefined(settings.TimeOfDayMode)) {
            settings.TimeOfDayMode = worldSettings.TimeOfDayMode;
        }
        if (!Enum.IsDefined(settings.TerrainGenerationMode)) {
            settings.TerrainGenerationMode = worldSettings.TerrainGenerationMode;
        }
        if (!Enum.IsDefined(settings.StartingPositionMode)) {
            settings.StartingPositionMode = worldSettings.StartingPositionMode;
        }
        WorldSnapshot.ClampSettings(settings);
        WorldPalette worldPalette = new WorldPalette();
        if (settings.Palette != null) {
            for (int i = 0; i < 16; i++) {
                if (settings.Palette.Colors != null && i < settings.Palette.Colors.Length) {
                    worldPalette.Colors[i] = settings.Palette.Colors[i];
                }
                string text = ((settings.Palette.Names != null && i < settings.Palette.Names.Length) ? SanitizeString(settings.Palette.Names[i], 16) : null);
                if (text != null && WorldPalette.VerifyColorName(text)) {
                    worldPalette.Names[i] = text;
                }
            }
        }
        settings.Palette = worldPalette;
    }

    public static string SanitizeString(string value, int maxLength) {
        if (string.IsNullOrEmpty(value)) {
            return string.Empty;
        }
        StringBuilder stringBuilder = new StringBuilder(Math.Min(value.Length, maxLength));
        for (int i = 0; i < value.Length; i++) {
            if (stringBuilder.Length >= maxLength) {
                break;
            }
            char c = value[i];
            if (char.IsHighSurrogate(c)) {
                if (i + 1 < value.Length && char.IsLowSurrogate(value[i + 1])) {
                    if (stringBuilder.Length + 2 > maxLength) {
                        break;
                    }
                    stringBuilder.Append(c);
                    stringBuilder.Append(value[i + 1]);
                    i++;
                }
            }
            else if (!char.IsLowSurrogate(c) && !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format) {
                stringBuilder.Append(c);
            }
        }
        return stringBuilder.ToString();
    }

    private static Vector3 GetSpawnPosition(Project project, SubsystemPlayers subsystemPlayers) {
        Vector3 globalSpawnPosition = subsystemPlayers.GlobalSpawnPosition;
        if (globalSpawnPosition != Vector3.Zero) {
            return globalSpawnPosition;
        }
        return subsystemPlayers.PlayersData.FirstOrDefault()?.SpawnPosition ?? project.FindSubsystem<SubsystemTerrain>(throwOnError: true).TerrainContentsGenerator.FindCoarseSpawnPosition();
    }

    private static WorldSettings CopySettings(WorldSettings source) {
        WorldSettings worldSettings = new WorldSettings {
            Name = source.Name,
            Seed = source.Seed,
            OriginalSerializationVersion = source.OriginalSerializationVersion,
            GameMode = source.GameMode,
            EnvironmentBehaviorMode = source.EnvironmentBehaviorMode,
            TimeOfDayMode = source.TimeOfDayMode,
            AreSeasonsChanging = source.AreSeasonsChanging,
            YearDays = source.YearDays,
            TimeOfYear = source.TimeOfYear,
            StartingPositionMode = source.StartingPositionMode,
            AreWeatherEffectsEnabled = source.AreWeatherEffectsEnabled,
            IsAdventureRespawnAllowed = source.IsAdventureRespawnAllowed,
            AreAdventureSurvivalMechanicsEnabled = source.AreAdventureSurvivalMechanicsEnabled,
            AreSupernaturalCreaturesEnabled = source.AreSupernaturalCreaturesEnabled,
            IsFriendlyFireEnabled = source.IsFriendlyFireEnabled,
            TerrainGenerationMode = source.TerrainGenerationMode,
            IslandSize = source.IslandSize,
            BiomeSize = source.BiomeSize,
            TerrainLevel = source.TerrainLevel,
            ShoreRoughness = source.ShoreRoughness,
            TerrainBlockIndex = source.TerrainBlockIndex,
            TerrainOceanBlockIndex = source.TerrainOceanBlockIndex,
            TemperatureOffset = source.TemperatureOffset,
            HumidityOffset = source.HumidityOffset,
            SeaLevelOffset = source.SeaLevelOffset,
            BlocksTextureName = string.Empty,
            Palette = new WorldPalette()
        };
        if (source.Palette != null) {
            if (source.Palette.Colors != null) {
                worldSettings.Palette.Colors = (Color[])source.Palette.Colors.Clone();
            }
            if (source.Palette.Names != null) {
                worldSettings.Palette.Names = (string[])source.Palette.Names.Clone();
            }
        }
        return worldSettings;
    }
}
