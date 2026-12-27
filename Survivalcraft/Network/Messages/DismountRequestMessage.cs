using Comms;

namespace Game;

[NetMessage(Id = 149, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 128)]
public sealed class DismountRequestMessage : Message {
    public ActionContext Context;

    public override void Write(Writer writer) {
        Context.Write(writer);
    }

    public override void Read(Reader reader) {
        Context = ActionContext.Read(reader);
    }

    public override void Reset() {
        Context = default;
    }
}
