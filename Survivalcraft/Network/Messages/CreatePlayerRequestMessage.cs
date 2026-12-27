using System;
using Comms;

namespace Game;

[NetMessage(Id = 95, Area = NetArea.Players, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 64)]
public sealed class CreatePlayerRequestMessage : Message {
    public PlayerClass PlayerClass;

    public string SkinName;

    public string Name;

    public override void Write(Writer writer) {
        writer.WriteEnum(PlayerClass);
        NetSerialization.WriteString(writer, SkinName ?? string.Empty, 16);
        NetSerialization.WriteString(writer, Name ?? string.Empty, 14);
    }

    public override void Read(Reader reader) {
        PlayerClass = reader.ReadEnum<PlayerClass>();
        string text = NetSerialization.ReadString(reader, 16);
        if (!NetworkSkins.IsBuiltInFor(PlayerClass, text)) {
            throw new InvalidOperationException($"Skin \"{text}\" is not built-in for {PlayerClass}.");
        }
        SkinName = text;
        string text2 = NetSerialization.ReadString(reader, 14);
        if (!PlayerData.VerifyName(text2)) {
            throw new InvalidOperationException($"Invalid player name \"{text2}\".");
        }
        Name = text2;
    }

    public override void Reset() {
        PlayerClass = PlayerClass.Male;
        SkinName = null;
        Name = null;
    }
}
