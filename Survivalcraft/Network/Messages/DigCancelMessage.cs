using Comms;

namespace Game;

[NetMessage(Id = 130, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 8)]
public sealed class DigCancelMessage : Message {
    public override void Write(Writer writer) {
    }

    public override void Read(Reader reader) {
    }
}
