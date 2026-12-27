using Comms;

namespace Game;

[NetMessage(Id = 148, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 128)]
public sealed class MountRequestMessage : Message {
    public ActionContext Context;

    public int SteedNetId;

    public override void Write(Writer writer) {
        Context.Write(writer);
        ActionSerialization.WriteNetId(writer, SteedNetId);
    }

    public override void Read(Reader reader) {
        Context = ActionContext.Read(reader);
        SteedNetId = ActionSerialization.ReadNetId(reader);
    }

    public override void Reset() {
        Context = default;
        SteedNetId = 0;
    }
}
