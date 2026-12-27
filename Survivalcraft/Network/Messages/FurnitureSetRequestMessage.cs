using System;
using System.IO;
using Comms;

namespace Game;

[NetMessage(Id = 150, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 80)]
public sealed class FurnitureSetRequestMessage : Message {
    public int Seq;

    public byte Kind;

    public int SetIndex = -1;

    public int DesignIndex = -1;

    public int Delta;

    public string Name = string.Empty;

    public static string Validate(int seq, FurnitureSetRequestKind requestKind, int setIndex, int designIndex, int delta, string name) {
        byte b = (byte)requestKind;
        if (seq < 1) {
            return $"Furniture set request Seq {seq} below 1.";
        }
        if (b > 4) {
            return $"Undefined furniture set request kind {requestKind}.";
        }
        if (setIndex < -1 || setIndex > 255) {
            return $"Furniture set index {setIndex} out of range.";
        }
        if (designIndex < -1 || designIndex > 1023) {
            return $"Furniture design index {designIndex} out of range.";
        }
        if (name == null || name.Length > 20) {
            return "Furniture set name missing or too long.";
        }
        if (b != 0 && b != 1 && name.Length != 0) {
            return $"{requestKind} with a name.";
        }
        if (b == 0 != setIndex < 0 && b != 4) {
            return $"{requestKind} with set index {setIndex}.";
        }
        if (b == 4 != designIndex >= 0) {
            return $"{requestKind} with design index {designIndex}.";
        }
        if (b == 3) {
            if (delta != -1 && delta != 1) {
                goto IL_0133;
            }
        }
        else if (delta != 0) {
            goto IL_0133;
        }
        return null;
        IL_0133:
        return $"{requestKind} with delta {delta}.";
    }

    public override void Write(Writer writer) {
        string text = Validate(Seq, (FurnitureSetRequestKind)Kind, SetIndex, DesignIndex, Delta, Name ?? string.Empty);
        if (text != null) {
            throw new InvalidOperationException(text);
        }
        writer.WritePackedInt32(Seq);
        writer.WriteEnum((FurnitureSetRequestKind)Kind);
        writer.WritePackedInt32(SetIndex + 1);
        writer.WritePackedInt32(DesignIndex + 1);
        NetSerialization.WriteZigZag(writer, Delta);
        NetSerialization.WriteString(writer, Name ?? string.Empty, 20);
    }

    public override void Read(Reader reader) {
        Seq = reader.ReadPackedInt32(1, int.MaxValue);
        Kind = (byte)reader.ReadEnum<FurnitureSetRequestKind>();
        SetIndex = reader.ReadPackedInt32(0, 256) - 1;
        DesignIndex = reader.ReadPackedInt32(0, 1024) - 1;
        Delta = NetSerialization.ReadZigZag(reader, -1, 1);
        Name = NetSerialization.ReadString(reader, 20);
        string text = Validate(Seq, (FurnitureSetRequestKind)Kind, SetIndex, DesignIndex, Delta, Name);
        if (text != null) {
            throw new InvalidDataException(text);
        }
    }

    public override void Reset() {
        Seq = 0;
        Kind = 0;
        SetIndex = -1;
        DesignIndex = -1;
        Delta = 0;
        Name = string.Empty;
    }
}
