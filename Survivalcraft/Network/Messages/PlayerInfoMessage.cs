using System;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 88, Area = NetArea.Players, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 128)]
public sealed class PlayerInfoMessage : Message {
    public const byte AllFlags = 7;

    public int PlayerIndex;

    public string Name;

    public PlayerClass PlayerClass;

    public string SkinName;

    public byte Flags;

    public Vector3 SpawnPosition;

    public override void Write(Writer writer) {
        if (PlayerIndex < 0) {
            throw new ArgumentException("Negative player index " + PlayerIndex + ".");
        }
        if (string.IsNullOrEmpty(Name)) {
            throw new ArgumentException("Empty player name.");
        }
        if ((Flags & -8) != 0) {
            throw new ArgumentException(string.Concat("Undefined roster flags ", (RosterFlags)Flags, "."));
        }
        writer.WritePackedInt32(PlayerIndex);
        NetSerialization.WriteString(writer, Name, 14);
        writer.WriteEnum(PlayerClass);
        NetSerialization.WriteString(writer, NetworkSkins.Sanitize(PlayerClass, SkinName), 16);
        writer.WriteByte(Flags);
        NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(SpawnPosition));
    }

    public override void Read(Reader reader) {
        PlayerIndex = reader.ReadPackedInt32(0, int.MaxValue);
        string text = NetSerialization.ReadString(reader, 14);
        if (text.Length == 0) {
            throw new InvalidOperationException("Empty player name.");
        }
        Name = text;
        PlayerClass = reader.ReadEnum<PlayerClass>();
        SkinName = NetworkSkins.Sanitize(PlayerClass, NetSerialization.ReadString(reader, 16));
        byte b = reader.ReadByte();
        if ((b & -8) != 0) {
            throw new InvalidOperationException($"Undefined roster flags 0x{b:X2}.");
        }
        Flags = b;
        SpawnPosition = NetSerialization.ReadPosition(reader);
    }

    public override void Reset() {
        PlayerIndex = 0;
        Name = null;
        PlayerClass = PlayerClass.Male;
        SkinName = null;
        Flags = 0;
        SpawnPosition = Vector3.Zero;
    }
}
