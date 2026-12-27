using System;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 161, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 2048)]
public sealed class OpenUiMessage : Message {
    public byte Kind;

    public int NetId;

    public Point3 Point;

    public string Url;

    public byte Target;

    public InventoryRef Inventory;

    public int Slot;

    public int ExpectedValue;

    public string Text;

    public override void Write(Writer writer) {
        writer.WriteEnum((UiKind)Kind);
        switch (Kind) {
        case 1:
        case 2:
        case 3:
        case 4:
        case var _ when CustomBlockEntityPanelRegistry.IsRegisteredPanel(Kind):
            ActionSerialization.WriteNetId(writer, NetId);
            break;
        case 9:
            break;
        case 5:
            ActionSerialization.WriteCellPoint(writer, Point);
            break;
        case 6:
            NetSerialization.WriteString(writer, Url ?? string.Empty, 256);
            break;
        case 7:
        case 8:
            writer.WriteEnum((EditTarget)Target);
            if (Target == 0) {
                ActionSerialization.WriteCellPoint(writer, Point);
            }
            else {
                Inventory.Write(writer);
                ActionSerialization.WriteSlot(writer, Slot);
            }
            NetSerialization.WriteCellValue(writer, ExpectedValue);
            NetSerialization.WriteString(writer, Text ?? string.Empty, 512);
            break;
        default:
            throw new ArgumentException("Undefined UI kind " + Kind + ".");
        }
    }

    public override void Read(Reader reader) {
        byte b = reader.ReadByte();
        if ((uint)(b - 1) > 8u && !CustomBlockEntityPanelRegistry.IsRegisteredPanel(b)) {
            int num = b;
            throw new InvalidOperationException("Undefined UiKind value " + num);
        }
        Kind = b;
        switch (Kind) {
        case 1:
        case 2:
        case 3:
        case 4:
        case var _ when CustomBlockEntityPanelRegistry.IsRegisteredPanel(Kind):
            NetId = ActionSerialization.ReadNetId(reader);
            break;
        case 5:
            Point = ActionSerialization.ReadCellPoint(reader);
            break;
        case 6:
            Url = NetSerialization.ReadString(reader, 256);
            break;
        case 7:
        case 8: {
            Target = (byte)reader.ReadEnum<EditTarget>();
            if (Target == 0) {
                Point = ActionSerialization.ReadCellPoint(reader);
            }
            else {
                Inventory = InventoryRef.Read(reader);
                Slot = ActionSerialization.ReadSlot(reader);
            }
            int num = reader.ReadPackedInt32(0, 268435455);
            ExpectedValue = Terrain.MakeBlockValue(num & 0x3FF, 0, num >> 10);
            Text = NetSerialization.ReadString(reader, 512);
            break;
        }
        }
    }

    public override void Reset() {
        Kind = 1;
        NetId = 0;
        Point = Point3.Zero;
        Url = null;
        Target = 0;
        Inventory = default;
        Slot = 0;
        ExpectedValue = 0;
        Text = null;
    }
}
