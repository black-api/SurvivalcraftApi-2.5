using System;
using Comms;
using Engine;

namespace Game;

public struct FurnaceNetState : IEquatable<FurnaceNetState> {
    public float HeatLevel;

    public int ProgressSteps;

    public InventoryNetState Slots;

    public float SmeltingProgress => (float)ProgressSteps / 64f;

    public static FurnaceNetState FromValues(InventoryNetState slots, float heatLevel, float smeltingProgress) {
        return new FurnaceNetState {
            HeatLevel = ClampHeatLevel(heatLevel),
            ProgressSteps = QuantizeProgress(smeltingProgress),
            Slots = slots
        };
    }

    public static float ClampHeatLevel(float heatLevel) {
        if (!float.IsNaN(heatLevel)) {
            return MathUtils.Clamp(heatLevel, 0f, 1000f);
        }
        return 0f;
    }

    public static int QuantizeProgress(float smeltingProgress) {
        if (!(smeltingProgress > 0f)) {
            return 0;
        }
        return (int)Math.Round(Math.Min(1f, smeltingProgress) * 64f, MidpointRounding.AwayFromZero);
    }

    public static void Write(Writer writer, FurnaceNetState state) {
        InventoryNetState.Write(writer, state.Slots);
        writer.WriteSingle(ClampHeatLevel(state.HeatLevel));
        int num = ((state.ProgressSteps >= 0) ? ((state.ProgressSteps > 64) ? 64 : state.ProgressSteps) : 0);
        writer.WriteByte((byte)num);
    }

    public static FurnaceNetState Read(Reader reader, Func<int, bool> isAllowed, ref int rejectedCount) {
        FurnaceNetState result = new FurnaceNetState {
            Slots = InventoryNetState.Read(reader, isAllowed, ref rejectedCount)
        };
        result.HeatLevel = NetSerialization.ReadFinite(reader, 0f, 1000f);
        result.ProgressSteps = reader.ReadByte();
        if (result.ProgressSteps > 64) {
            throw new InvalidOperationException($"Smelting progress {result.ProgressSteps} above {64}.");
        }
        return result;
    }

    public bool Equals(FurnaceNetState other) {
        if (Slots.Equals(other.Slots) && HeatLevel == other.HeatLevel) {
            return ProgressSteps == other.ProgressSteps;
        }
        return false;
    }

    public override bool Equals(object obj) {
        if (obj is FurnaceNetState other) {
            return Equals(other);
        }
        return false;
    }

    public override int GetHashCode() {
        return (Slots.GetHashCode() * 31 + HeatLevel.GetHashCode()) * 31 + ProgressSteps;
    }
}
