using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 145, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 128)]
public sealed class AimStartMessage : Message {
    public ActionContext Context;

    public Ray3 Ray;

    public int HeldValue;

    public override void Write(Writer writer) {
        Context.Write(writer);
        ActionSerialization.WriteRay(writer, Ray);
        NetSerialization.WriteCellValue(writer, HeldValue);
    }

    public override void Read(Reader reader) {
        Context = ActionContext.Read(reader);
        Ray = ActionSerialization.ReadRay(reader);
        int num = reader.ReadPackedInt32(0, 268435455);
        HeldValue = Terrain.MakeBlockValue(num & 0x3FF, 0, num >> 10);
    }

    public override void Reset() {
        Context = default;
        Ray = default;
        HeldValue = 0;
    }
}
