using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 146, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 128)]
public sealed class AimEndMessage : Message {
    public ActionContext Context;

    public Ray3 Ray;

    public byte Kind;

    public override void Write(Writer writer) {
        Context.Write(writer);
        ActionSerialization.WriteRay(writer, Ray);
        writer.WriteEnum((AimEndKind)Kind);
    }

    public override void Read(Reader reader) {
        Context = ActionContext.Read(reader);
        Ray = ActionSerialization.ReadRay(reader);
        Kind = (byte)reader.ReadEnum<AimEndKind>();
    }

    public override void Reset() {
        Context = default;
        Ray = default;
        Kind = 0;
    }
}
