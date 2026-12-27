using System;
using Comms;
using Engine;

namespace Game;

public struct ActionSound {
    public string Name;

    public float Volume;

    public float Pitch;

    public float MinDistance;

    public bool IsRandom;

    public Vector3 Position;

    public static float ClampFinite(float value, float min, float max) {
        if (!float.IsNaN(value)) {
            return MathUtils.Clamp(value, min, max);
        }
        return min;
    }

    internal void Play(SubsystemAudio audio, float delay) {
        if (IsRandom) {
            audio.PlayRandomSound(Name, Volume, Pitch, Position, MinDistance, delay);
        }
        else {
            audio.PlaySound(Name, Volume, Pitch, Position, MinDistance, delay);
        }
    }

    public void Write(Writer writer) {
        if (!SoundNames.IsValid(Name)) {
            throw new InvalidOperationException("Invalid sound name.");
        }
        NetSerialization.WriteString(writer, Name, 64);
        writer.WriteByte(IsRandom ? ((byte)1) : ((byte)0));
        NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(Position));
        writer.WriteSingle(ClampFinite(Volume, 0f, 2f));
        writer.WriteSingle(ClampFinite(Pitch, -1f, 1f));
        writer.WriteSingle(ClampFinite(MinDistance, 0f, 100f));
    }

    public static ActionSound Read(Reader reader) {
        ActionSound result = new ActionSound {
            Name = NetSerialization.ReadString(reader, 64)
        };
        if (!SoundNames.IsValid(result.Name)) {
            throw new InvalidOperationException("Invalid sound name.");
        }
        byte b = reader.ReadByte();
        if (b > 1) {
            throw new InvalidOperationException($"Undefined sound flags 0x{b:X2}.");
        }
        result.IsRandom = b != 0;
        result.Position = NetSerialization.ReadPosition(reader);
        result.Volume = NetSerialization.ReadFinite(reader, 0f, 2f);
        result.Pitch = NetSerialization.ReadFinite(reader, -1f, 1f);
        result.MinDistance = NetSerialization.ReadFinite(reader, 0f, 100f);
        return result;
    }
}
