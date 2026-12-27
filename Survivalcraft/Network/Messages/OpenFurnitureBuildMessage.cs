using System;
using Comms;

namespace Game;

[NetMessage(Id = 162, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 32768)]
public sealed class OpenFurnitureBuildMessage : Message {
    public int SessionId;

    public int SourceDesignIndex = -1;

    public FurnitureDesignRecord Design;

    public override void Write(Writer writer) {
        if (SessionId < 0) {
            throw new ArgumentException($"Negative furniture session {SessionId}.");
        }
        if (SourceDesignIndex < -1 || SourceDesignIndex > 1023) {
            throw new ArgumentException($"Source design index {SourceDesignIndex} out of range.");
        }
        string text = Design.Name ?? string.Empty;
        if (text.Length > 20 || !FurnitureDesign.IsValidName(text)) {
            throw new ArgumentException("Invalid furniture design name.");
        }
        if (Design.Resolution < 2 || Design.Resolution > 16) {
            throw new ArgumentException($"Furniture design resolution {Design.Resolution} out of range.");
        }
        if ((uint)Design.InteractionMode > 4u) {
            throw new ArgumentException($"Undefined furniture interaction mode {Design.InteractionMode}.");
        }
        int num = Design.Resolution * Design.Resolution * Design.Resolution;
        if (Design.Values == null || Design.Values.Length != num) {
            throw new ArgumentException("Furniture design values do not match the resolution.");
        }
        writer.WritePackedInt32(SessionId);
        NetSerialization.WriteZigZag(writer, SourceDesignIndex);
        NetSerialization.WriteString(writer, text, 20);
        writer.WritePackedInt32(Design.Resolution);
        writer.WriteEnum(Design.InteractionMode);
        int j;
        for (int i = 0; i < num; i += j)
        {
            int num2 = Design.Values[i] & -15361;
            for (j = 1; i + j < num && (Design.Values[i + j] & -15361) == num2; j++)
            {
            }
            writer.WritePackedInt32(j);
            NetSerialization.WriteCellValue(writer, num2);
        }
    }

    public override void Read(Reader reader) {
        SessionId = reader.ReadPackedInt32(0, int.MaxValue);
        SourceDesignIndex = NetSerialization.ReadZigZag(reader, -1, 1023);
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
            int num5 = reader.ReadPackedInt32(0, 268435455);
            int num6 = Terrain.MakeBlockValue(num5 & 0x3FF, 0, num5 >> 10);
            for (int i = 0; i < num4; i++)
            {
                array[num3++] = num6;
            }
        }
        Design = new FurnitureDesignRecord {
            Index = 0,
            LinkedIndex = -1,
            Name = name,
            Resolution = num,
            InteractionMode = (FurnitureInteractionMode)interactionMode,
            Values = array
        };
    }

    public override void Reset() {
        SessionId = 0;
        SourceDesignIndex = -1;
        Design = default;
    }
}
