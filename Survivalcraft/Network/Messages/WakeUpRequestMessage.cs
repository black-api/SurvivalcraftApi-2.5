using Comms;

namespace Game;

// The message ID carries the entire request. Neither action has a payload.
public abstract class PlayerSignalMessage : Message {
    public override void Write(Writer writer) {
    }

    public override void Read(Reader reader) {
    }
}

[NetMessage(Id = 96, Area = NetArea.Players, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 8)]
public sealed class WakeUpRequestMessage : PlayerSignalMessage { }
