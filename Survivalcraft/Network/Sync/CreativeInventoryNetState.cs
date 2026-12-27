using System;
using Comms;

namespace Game;

public struct CreativeInventoryNetState : IEquatable<CreativeInventoryNetState> {
    public int[] Values;

    public int ActiveSlotIndex;

    public int SlotsCount {
        get {
            if (Values == null) {
                return 0;
            }
            return Values.Length;
        }
    }

    public static CreativeInventoryNetState Create(int slotsCount) {
        if (slotsCount < 0) {
            throw new ArgumentOutOfRangeException("openSlotsCount");
        }
        return new CreativeInventoryNetState {
            Values = new int[slotsCount],
            ActiveSlotIndex = -1
        };
    }

    public static void Write(Writer writer, int[] values, int activeSlotIndex) {
        int num = values?.Length ?? 0;
        if (num < 1 || num > 32) {
            throw new ArgumentException($"Creative inventory state of {num} slots, not 1..{32}.");
        }
        InventoryNetState.WriteActiveSlot(writer, activeSlotIndex, num);
        writer.WriteByte((byte)num);
        for (int i = 0; i < num; i++) {
            uint num2 = (uint)values[i];
            writer.WritePackedInt32((int)((num2 & 0x3FF) | (num2 >> 14 << 10)));
        }
    }

    public static CreativeInventoryNetState Read(Reader reader, Func<int, bool> isAllowed, ref int rejectedCount) {
        if (isAllowed == null) {
            throw new ArgumentNullException("isValid");
        }
        int num = reader.ReadByte();
        int num2 = InventoryNetState.ReadSlotsCount(reader);
        if (num != 255 && num >= num2) {
            throw new InvalidOperationException($"Active slot {num} of {num2} open slots.");
        }
        CreativeInventoryNetState result = Create(num2);
        result.ActiveSlotIndex = ((num == 255) ? (-1) : num);
        for (int i = 0; i < num2; i++) {
            int num3 = reader.ReadPackedInt32(0, 268435455);
            int num4 = Terrain.MakeBlockValue(num3 & 0x3FF, 0, num3 >> 10);
            if (num4 != 0) {
                if (isAllowed(num4)) {
                    result.Values[i] = num4;
                }
                else {
                    rejectedCount++;
                }
            }
        }
        return result;
    }

    public bool Equals(CreativeInventoryNetState other) {
        int slotsCount = SlotsCount;
        if (slotsCount != other.SlotsCount || ActiveSlotIndex != other.ActiveSlotIndex) {
            return false;
        }
        for (int i = 0; i < slotsCount; i++) {
            if (Values[i] != other.Values[i]) {
                return false;
            }
        }
        return true;
    }

    public override bool Equals(object obj) {
        if (obj is CreativeInventoryNetState other) {
            return Equals(other);
        }
        return false;
    }

    public override int GetHashCode() {
        int num = 527 + ActiveSlotIndex;
        for (int i = 0; i < SlotsCount; i++) {
            num = num * 31 + Values[i];
        }
        return num;
    }

    public void SetSlot(int slot, int value) {
        Values[slot] = InventoryNetState.NormalizeValue(value);
    }

    public static void Write(Writer writer, CreativeInventoryNetState state) {
        Write(writer, state.Values, state.ActiveSlotIndex);
    }
}
