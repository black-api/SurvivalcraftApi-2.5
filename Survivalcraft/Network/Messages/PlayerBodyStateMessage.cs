using Comms;

namespace Game;

[NetMessage(Id = 89, Area = NetArea.Players, Delivery = DeliveryMode.UnreliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 64)]
public sealed class PlayerBodyStateMessage : Message {
    public PlayerBodyState State;

    public override void Write(Writer writer) {
        State.Write(writer);
    }

    public override void Read(Reader reader) {
        State.Read(reader);
    }

    public override void Reset() {
        State = default;
    }
}
