using System;
using Comms;
using Engine;

namespace Game;

public struct InventoryNetState : IEquatable<InventoryNetState> {
    public const byte NoActiveSlot = byte.MaxValue;

    public int[] Values;

    public int[] Counts;

    public int ActiveSlotIndex;

    public int SlotsCount {
        get {
            if (Values == null) {
                return 0;
            }
            return Values.Length;
        }
    }

    public static InventoryNetState Create(int slotsCount) {
        if (slotsCount < 0) {
            throw new ArgumentOutOfRangeException("slotsCount");
        }
        return new InventoryNetState {
            Values = new int[slotsCount],
            Counts = new int[slotsCount],
            ActiveSlotIndex = -1
        };
    }

    public static int NormalizeValue(int value) {
        return value & -15361;
    }

    public static void Write(Writer writer, InventoryNetState state) {
        int num = state.Values?.Length ?? 0;
        if (num < 1 || num > 32 || state.Counts == null || state.Counts.Length != num) {
            throw new ArgumentException($"Inventory state of {num} slots, not 1..{32}.");
        }
        writer.WriteByte((byte)num);
        WriteActiveSlot(writer, state.ActiveSlotIndex, num);
        for (int i = 0; i < num; i++) {
            int num2 = Math.Clamp(state.Counts[i], 0, 9999);
            writer.WritePackedInt32(num2);
            if (num2 > 0) {
                uint num3 = (uint)state.Values[i];
                writer.WritePackedInt32((int)((num3 & 0x3FF) | (num3 >> 14 << 10)));
            }
        }
    }

    public static InventoryNetState Read(Reader reader, Func<int, bool> isAllowed, ref int rejectedCount) {
        if (isAllowed == null) {
            throw new ArgumentNullException("isValid");
        }
        int num = ReadSlotsCount(reader);
        InventoryNetState result = Create(num);
        result.ActiveSlotIndex = ReadActiveSlot(reader, num);
        for (int i = 0; i < num; i++) {
            int num2 = reader.ReadPackedInt32(0, 9999);
            if (num2 != 0) {
                int num3 = reader.ReadPackedInt32(0, 268435455);
                int num4 = Terrain.MakeBlockValue(num3 & 0x3FF, 0, num3 >> 10);
                if (isAllowed(num4)) {
                    result.Values[i] = num4;
                    result.Counts[i] = num2;
                }
                else {
                    rejectedCount++;
                }
            }
        }
        return result;
    }

    public static int ReadSlotsCount(Reader reader) {
        int num = reader.ReadByte();
        if (num < 1 || num > 32) {
            throw new InvalidOperationException($"Inventory state of {num} slots, not 1..{32}.");
        }
        return num;
    }

    public static void WriteActiveSlot(Writer writer, int activeSlotIndex, int slotsCount) {
        if (activeSlotIndex >= slotsCount) {
            throw new ArgumentException($"Active slot {activeSlotIndex} of {slotsCount} slots.");
        }
        writer.WriteByte((activeSlotIndex < 0) ? byte.MaxValue : ((byte)activeSlotIndex));
    }

    public static int ReadActiveSlot(Reader reader, int slotsCount) {
        int num = reader.ReadByte();
        if (num == 255) {
            return -1;
        }
        if (num >= slotsCount) {
            throw new InvalidOperationException($"Active slot {num} of {slotsCount} slots.");
        }
        return num;
    }

    public bool Equals(InventoryNetState other) {
        int slotsCount = SlotsCount;
        if (slotsCount != other.SlotsCount || ActiveSlotIndex != other.ActiveSlotIndex) {
            return false;
        }
        for (int i = 0; i < slotsCount; i++) {
            if (Values[i] != other.Values[i] || Counts[i] != other.Counts[i]) {
                return false;
            }
        }
        return true;
    }

    public override bool Equals(object obj) {
        if (obj is InventoryNetState other) {
            return Equals(other);
        }
        return false;
    }

    public override int GetHashCode() {
        int num = 527 + ActiveSlotIndex;
        for (int i = 0; i < SlotsCount; i++) {
            num = num * 31 + Values[i];
            num = num * 31 + Counts[i];
        }
        return num;
    }

    public void SetSlot(int slot, int value, int count) {
        count = MathUtils.Clamp(count, 0, 9999);
        Counts[slot] = count;
        Values[slot] = ((count > 0) ? NormalizeValue(value) : 0);
    }
}
