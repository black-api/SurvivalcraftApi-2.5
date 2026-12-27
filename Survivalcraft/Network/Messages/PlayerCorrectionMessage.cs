using Comms;

namespace Game;

[NetMessage(Id = 90, Area = NetArea.Players, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 48)]
public sealed class PlayerCorrectionMessage : Message {
    public PlayerCorrection Correction;

    public override void Write(Writer writer) {
        Correction.Write(writer);
    }

    public override void Read(Reader reader) {
        Correction.Read(reader);
    }

    public override void Reset() {
        Correction = default;
    }
}
