using System;
using System.Collections.Generic;
using Comms;

namespace Game;

public struct ClothingNetState {
    public int[][] Slots;

    public const int SlotsCount = 4;

    public static ClothingNetState FromClothes(IList<int>[] clothes, out int truncatedCount) {
        if (clothes == null || clothes.Length != 4) {
            throw new ArgumentException("Four slots expected.", "clothes");
        }
        truncatedCount = 0;
        int[][] array = new int[4][];
        for (int i = 0; i < 4; i++) {
            IList<int> list = clothes[i];
            int num = list?.Count ?? 0;
            if (num > 8) {
                truncatedCount += num - 8;
                num = 8;
            }
            int[] array2 = new int[num];
            for (int j = 0; j < num; j++) {
                array2[j] = Normalize(list[j]);
            }
            array[i] = array2;
        }
        return new ClothingNetState {
            Slots = array
        };
    }

    public static int Normalize(int value) {
        return value & -15361;
    }

    public bool Matches(ClothingSlot slot, IList<int> clothes) {
        int[][] slots = Slots;
        int[] array = ((slots != null) ? slots[(int)slot] : null);
        int num = Math.Min(clothes?.Count ?? 0, 8);
        if ((array?.Length ?? 0) != num) {
            return false;
        }
        for (int i = 0; i < num; i++) {
            if (array[i] != Normalize(clothes[i])) {
                return false;
            }
        }
        return true;
    }

    public static void Write(Writer writer, ClothingNetState state) {
        int[][] slots = state.Slots;
        for (int i = 0; i < 4; i++) {
            int[] array = ((slots != null && i < slots.Length) ? slots[i] : null);
            int num = ((array != null) ? Math.Min(array.Length, 8) : 0);
            writer.WritePackedInt32(num);
            for (int j = 0; j < num; j++) {
                uint num2 = (uint)array[j];
                writer.WritePackedInt32((int)((num2 & 0x3FF) | (num2 >> 14 << 10)));
            }
        }
    }

    public static ClothingNetState Read(Reader reader, Func<ClothingSlot, int, bool> isAllowed, ref int rejectedCount) {
        if (isAllowed == null) {
            throw new ArgumentNullException("isValid");
        }
        int[][] array = new int[4][];
        List<int> list = new List<int>(8);
        for (int i = 0; i < 4; i++) {
            list.Clear();
            int num = reader.ReadPackedInt32(0, 8);
            for (int j = 0; j < num; j++) {
                uint num2 = (uint)reader.ReadPackedInt32(0, 268435455);
                int num3 = (int)(num2 & 0x3FF) | (((int)num2 >> 10 << 14) & -16384);
                if (!isAllowed((ClothingSlot)i, num3)) {
                    rejectedCount++;
                }
                else {
                    list.Add(num3);
                }
            }
            array[i] = list.ToArray();
        }
        return new ClothingNetState {
            Slots = array
        };
    }
}
