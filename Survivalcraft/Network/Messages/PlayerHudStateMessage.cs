using System;
using System.IO;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 92, Area = NetArea.Players, Delivery = DeliveryMode.UnreliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 64)]
public sealed class PlayerHudStateMessage : Message {
    public const float MaxTemperature = 100f;

    public const float MinLevel = 1f;

    public const float MaxLevel = 1000f;

    public const byte AllFlags = 127;

    public const int WireSize = 26;

    public PlayerHudState State;

    public override void Write(Writer writer) {
        writer.WriteByte(NetSerialization.QuantizeUnit(State.Food));
        writer.WriteByte(NetSerialization.QuantizeUnit(State.Stamina));
        writer.WriteByte(NetSerialization.QuantizeUnit(State.Sleep));
        writer.WriteByte(NetSerialization.QuantizeUnit(State.Wetness));
        writer.WriteByte(NetSerialization.QuantizeUnit(State.SleepFactor));
        writer.WriteSingle(ClampFinite(State.Temperature, 0f, 100f));
        writer.WriteSingle(ClampFinite(State.TargetTemperature, 0f, 100f));
        writer.WriteSingle(ClampFinite(State.Level, 1f, 1000f));
        writer.WriteByte((byte)(State.Flags & 0x7F));
        writer.WriteByte(NetSerialization.QuantizeUnit(State.Blackout));
        writer.WriteByte(NetSerialization.QuantizeUnit(State.Redout));
        writer.WriteByte(NetSerialization.QuantizeUnit(State.Greenout));
        writer.WriteByte(NetSerialization.QuantizeUnit(State.Ice));
        writer.WriteByte((byte)((State.FloatingMessageIndex < PlayerHudState.FloatingMessages.Length) ? State.FloatingMessageIndex : 0));
        writer.WriteByte(NetSerialization.QuantizeUnit(State.FloatingMessageFactor));
        writer.WriteByte((byte)((State.MessageIndex < PlayerHudState.Messages.Length) ? State.MessageIndex : 0));
        writer.WriteByte(NetSerialization.QuantizeUnit(State.MessageFactor));
    }

    public override void Read(Reader reader) {
        PlayerHudState state = new PlayerHudState {
            Food = (float)(int)reader.ReadByte() / 255f,
            Stamina = (float)(int)reader.ReadByte() / 255f,
            Sleep = (float)(int)reader.ReadByte() / 255f,
            Wetness = (float)(int)reader.ReadByte() / 255f,
            SleepFactor = (float)(int)reader.ReadByte() / 255f,
            Temperature = NetSerialization.ReadFinite(reader, 0f, 100f),
            TargetTemperature = NetSerialization.ReadFinite(reader, 0f, 100f),
            Level = NetSerialization.ReadFinite(reader, 1f, 1000f)
        };
        byte b = reader.ReadByte();
        if ((b & -128) != 0) {
            throw new InvalidOperationException($"Undefined HUD flags 0x{b:X2}.");
        }
        state.Flags = b;
        state.Blackout = (float)(int)reader.ReadByte() / 255f;
        state.Redout = (float)(int)reader.ReadByte() / 255f;
        state.Greenout = (float)(int)reader.ReadByte() / 255f;
        state.Ice = (float)(int)reader.ReadByte() / 255f;
        state.FloatingMessageIndex = ReadIndex(reader, PlayerHudState.FloatingMessages.Length);
        state.FloatingMessageFactor = (float)(int)reader.ReadByte() / 255f;
        state.MessageIndex = ReadIndex(reader, PlayerHudState.Messages.Length);
        state.MessageFactor = (float)(int)reader.ReadByte() / 255f;
        State = state;
    }

    public override void Reset() {
        State = default;
    }

    private static byte ReadIndex(Reader reader, int count) {
        byte b = reader.ReadByte();
        if (b >= count) {
            throw new InvalidDataException($"HUD message index {b} is outside a table of size {count}.");
        }
        return b;
    }

    private static float ClampFinite(float value, float min, float max) {
        if (!float.IsNaN(value)) {
            return MathUtils.Clamp(value, min, max);
        }
        return min;
    }
}
