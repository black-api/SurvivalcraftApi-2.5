using System;

namespace Game;

public static class ElectricDisplays {
    public const int MaxLevel = 15;

    public static bool IsDisplay(int contents) {
        if (contents != 152 && contents != 254 && contents != 253 && contents != 182) {
            return contents == 185;
        }
        return true;
    }

    public static int GetFace(int value) {
        int num = Terrain.ExtractContents(value);
        int data = Terrain.ExtractData(value);
        return num switch {
            152 => LedBlock.GetMountingFace(data),
            254 => MulticoloredLedBlock.GetMountingFace(data),
            253 => FourLedBlock.GetMountingFace(data),
            182 => FourLedBlock.GetMountingFace(data),
            185 => SevenSegmentDisplayBlock.GetMountingFace(data),
            _ => throw new ArgumentException("Not a display block."),
        };
    }

    public static GlowPoint[] CreateGlowPoints(SubsystemGlow subsystemGlow, CellFace cellFace, int value) {
        return Terrain.ExtractContents(value) switch {
            152 => LedElectricElement.CreateGlowPoints(subsystemGlow, cellFace, value),
            254 => MulticoloredLedElectricElement.CreateGlowPoints(subsystemGlow, cellFace, value),
            253 => OneLedElectricElement.CreateGlowPoints(subsystemGlow, cellFace, value),
            182 => FourLedElectricElement.CreateGlowPoints(subsystemGlow, cellFace, value),
            185 => SevenSegmentDisplayElectricElement.CreateGlowPoints(subsystemGlow, cellFace, value),
            _ => throw new ArgumentException("Not a display block."),
        };
    }

    public static void ApplyLevel(GlowPoint[] glowPoints, int value, int level) {
        switch (Terrain.ExtractContents(value)) {
        case 152:
            LedElectricElement.ApplyLevel(glowPoints, value, level);
            break;
        case 254:
            MulticoloredLedElectricElement.ApplyLevel(glowPoints, value, level);
            break;
        case 253:
            OneLedElectricElement.ApplyLevel(glowPoints, value, level);
            break;
        case 182:
            FourLedElectricElement.ApplyLevel(glowPoints, value, level);
            break;
        case 185:
            SevenSegmentDisplayElectricElement.ApplyLevel(glowPoints, value, level);
            break;
        default:
            throw new ArgumentOutOfRangeException("value");
        }
    }

    public static void RemoveGlowPoints(SubsystemGlow subsystemGlow, GlowPoint[] glowPoints) {
        for (int i = 0; i < glowPoints.Length; i++) {
            subsystemGlow.RemoveGlowPoint(glowPoints[i]);
        }
    }
}
