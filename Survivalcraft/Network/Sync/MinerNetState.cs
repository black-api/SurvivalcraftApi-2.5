using System;
using Comms;

namespace Game;

public struct MinerNetState : IEquatable<MinerNetState> {
    public int ActiveBlockValue;

    public CellFace? DigCellFace;

    public byte DigStage;

    public float DigProgress => (float)(int)DigStage / 8f;

    public static MinerNetState FromValue(int activeBlockValue) {
        return new MinerNetState {
            ActiveBlockValue = Terrain.ReplaceLight(activeBlockValue, 0)
        };
    }

    public static MinerNetState FromValues(int activeBlockValue, CellFace? digCellFace, float digProgress) {
        MinerNetState result = new MinerNetState {
            ActiveBlockValue = Terrain.ReplaceLight(activeBlockValue, 0)
        };
        if (digCellFace.HasValue && IsSendable(digCellFace.GetValueOrDefault())) {
            result.DigCellFace = digCellFace;
            result.DigStage = QuantizeDigProgress(digProgress);
        }
        return result;
    }

    public static bool IsSendable(CellFace face) {
        if (Math.Abs((long)face.X) <= 1000000 && Math.Abs((long)face.Z) <= 1000000 && face.Y >= 0 && face.Y < 256) {
            return (uint)face.Face <= 5u;
        }
        return false;
    }

    public static byte QuantizeDigProgress(float digProgress) {
        if (!(digProgress > 0f)) {
            return 0;
        }
        return (byte)Math.Min(8.0, Math.Floor(Math.Min(1f, digProgress) * 8f) + 1.0);
    }

    public static void Write(Writer writer, MinerNetState state) {
        NetSerialization.WriteCellValue(writer, state.ActiveBlockValue);
        writer.WriteByte(state.DigCellFace.HasValue ? ((byte)1) : ((byte)0));
        if (state.DigCellFace.HasValue) {
            if (state.DigStage > 8) {
                throw new ArgumentException("Dig stage " + state.DigStage + " out of range.");
            }
            ActionSerialization.WriteCellFace(writer, state.DigCellFace.GetValueOrDefault());
            writer.WriteByte(state.DigStage);
        }
    }

    public static MinerNetState Read(Reader reader, bool[] validContents, ref int invalidCount) {
        MinerNetState result = new MinerNetState {
            ActiveBlockValue = NetSerialization.ReadCellValue(reader, validContents, ref invalidCount)
        };
        int num = reader.ReadByte();
        if (num > 1) {
            throw new InvalidOperationException("Dig flag " + num + " out of range.");
        }
        if (num == 1) {
            result.DigCellFace = ActionSerialization.ReadCellFace(reader);
            result.DigStage = reader.ReadByte();
            if (result.DigStage > 8) {
                throw new InvalidOperationException("Dig stage " + result.DigStage + " out of range.");
            }
        }
        return result;
    }

    public bool Equals(MinerNetState other) {
        if (ActiveBlockValue == other.ActiveBlockValue && DigCellFace == other.DigCellFace) {
            return DigStage == other.DigStage;
        }
        return false;
    }

    public override bool Equals(object obj) {
        if (obj is MinerNetState other) {
            return Equals(other);
        }
        return false;
    }

    public override int GetHashCode() {
        return ActiveBlockValue ^ DigCellFace.GetHashCode() ^ (DigStage << 24);
    }
}
