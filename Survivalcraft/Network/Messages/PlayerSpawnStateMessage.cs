using System;
using Comms;

namespace Game;

[NetMessage(Id = 93, Area = NetArea.Players, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 256)]
public sealed class PlayerSpawnStateMessage : Message {
    public PlayerSpawnState State;

    public override void Write(Writer writer) {
        writer.WriteByte(State.Mode);
        switch (State.Mode) {
        case 0:
            writer.WriteByte(State.Reason);
            writer.WriteByte(NetSerialization.QuantizeUnit(State.Health));
            writer.WriteInt16((short)Math.Clamp(State.RespawnTicks, 1, 1000));
            NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(State.Position));
            break;
        case 2: {
            writer.WriteByte(State.DeathKind);
            string value = PlayerTextMessage.SanitizeText(State.CauseOfDeath, 64, allowNewline: false);
            NetSerialization.WriteString(writer, value, 64);
            break;
        }
        default: {
            byte mode = State.Mode;
            throw new ArgumentException("Undefined spawn phase " + mode + ".");
        }
        case 1:
            break;
        }
    }

    public override void Read(Reader reader) {
        PlayerSpawnState state = new PlayerSpawnState {
            Mode = reader.ReadByte()
        };
        if (state.Mode == 0) {
            state.Reason = reader.ReadByte();
            state.Health = (float)(int)reader.ReadByte() / 255f;
            int num = (ushort)reader.ReadInt16();
            if (num < 1 || num > 1000) {
                throw new InvalidOperationException($"Spawn state level {num} outside {1}..{1000}.");
            }
            state.RespawnTicks = num;
            state.Position = NetSerialization.ReadPosition(reader);
        }
        else if (state.Mode == 2) {
            state.DeathKind = reader.ReadByte();
            state.CauseOfDeath = NetSerialization.ReadString(reader, 64);
        }
        State = state;
    }

    public override void Reset() {
        State = default;
    }
}
