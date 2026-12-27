using Comms;

namespace Game;

[NetMessage(Id = 94, Area = NetArea.Players, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 8)]
public sealed class RespawnRequestMessage : Message {
    public override void Write(Writer writer) {
    }

    public override void Read(Reader reader) {
    }
}
