using System;
using Comms;

namespace Game;

[NetMessage(Id = 13, Area = NetArea.Session, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 16)]
public sealed class PlayerLeftMessage : Message {
    public int PlayerIndex;

    public byte Reason;

    public override void Write(Writer writer) {
        if (PlayerIndex < 0) {
            throw new ArgumentException("Negative player index " + PlayerIndex + ".");
        }
        writer.WritePackedInt32(PlayerIndex);
        writer.WriteEnum((DisconnectReason)Reason);
    }

    public override void Read(Reader reader) {
        PlayerIndex = reader.ReadPackedInt32(0, int.MaxValue);
        Reason = (byte)reader.ReadEnum<DisconnectReason>();
    }

    public override void Reset() {
        PlayerIndex = 0;
        Reason = 0;
    }
}
