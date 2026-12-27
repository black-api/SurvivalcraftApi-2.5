using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 134, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 128)]
public sealed class PickBlockRequestMessage : Message {
    public ActionContext Context;

    public Ray3 Ray;

    public override void Write(Writer writer) {
        Context.Write(writer);
        ActionSerialization.WriteRay(writer, Ray);
    }

    public override void Read(Reader reader) {
        Context = ActionContext.Read(reader);
        Ray = ActionSerialization.ReadRay(reader);
    }

    public override void Reset() {
        Context = default;
        Ray = default;
    }
}
