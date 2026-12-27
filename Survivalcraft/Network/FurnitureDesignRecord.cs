using System;
using Comms;

namespace Game;

public struct FurnitureDesignRecord {
    public int Index;

    public int LinkedIndex;

    public string Name;

    public int Resolution;

    public FurnitureInteractionMode InteractionMode;

    public int[] Values;

    public void Write(Writer writer) {
        if (writer == null) {
            throw new ArgumentNullException("writer");
        }
        string text = Validate();
        if (text != null) {
            throw new InvalidOperationException(text);
        }
        writer.WritePackedInt32(Index);
        NetSerialization.WriteZigZag(writer, LinkedIndex);
        NetSerialization.WriteString(writer, Name ?? string.Empty, 20);
        writer.WritePackedInt32(Resolution);
        writer.WriteEnum(InteractionMode);
        int num = Resolution * Resolution * Resolution;
        int j;
        for (int i = 0; i < num; i += j) {
            int num2 = Values[i] & -15361;
            for (j = 1; i + j < num && (Values[i + j] & -15361) == num2; j++) {
            }
            writer.WritePackedInt32(j);
            NetSerialization.WriteCellValue(writer, num2);
        }
    }

    public static FurnitureDesignRecord Read(Reader reader) {
        return Read(reader, null);
    }

    public static FurnitureDesignRecord Read(Reader reader, bool[] knownContents) {
        int invalidCount = 0;
        return Read(reader, knownContents, ref invalidCount);
    }

    private string Validate() {
        if ((uint)Index > 1023u) {
            return $"Furniture design index {Index} out of range.";
        }
        if (LinkedIndex < -1 || LinkedIndex >= 1024) {
            return $"Furniture design linked index {LinkedIndex} out of range.";
        }
        if (Name != null && (Name.Length > 20 || !FurnitureDesign.IsValidName(Name))) {
            return "Invalid furniture design name.";
        }
        if (Resolution < 2 || Resolution > 16) {
            return $"Furniture design resolution {Resolution} out of range.";
        }
        if (!Enum.IsDefined(typeof(FurnitureInteractionMode), InteractionMode)) {
            return $"Undefined furniture interaction mode {InteractionMode}.";
        }
        if (Values == null || Values.Length != Resolution * Resolution * Resolution) {
            return "Furniture design values do not match the resolution.";
        }
        return null;
    }

    public static FurnitureDesignRecord Read(Reader reader, bool[] validContents, ref int invalidCount) {
        if (reader == null) {
            throw new ArgumentNullException("reader");
        }
        int index = reader.ReadPackedInt32(0, 1023);
        int linkedIndex = NetSerialization.ReadZigZag(reader, -1, 1023);
        string name = NetSerialization.ReadString(reader, 20);
        if (!FurnitureDesign.IsValidName(name)) {
            throw new InvalidOperationException("Invalid furniture design name.");
        }
        int num = reader.ReadPackedInt32(2, 16);
        byte interactionMode = (byte)reader.ReadEnum<FurnitureInteractionMode>();
        int num2 = num * num * num;
        int[] array = new int[num2];
        int num3 = 0;
        while (num3 < num2) {
            int num4 = reader.ReadPackedInt32(1, num2 - num3);
            int num5 = NetSerialization.ReadCellValue(reader, validContents, ref invalidCount);
            for (int i = 0; i < num4; i++) {
                array[num3++] = num5;
            }
        }
        return new FurnitureDesignRecord {
            Index = index,
            LinkedIndex = linkedIndex,
            Name = name,
            Resolution = num,
            InteractionMode = (FurnitureInteractionMode)interactionMode,
            Values = array
        };
    }
}
