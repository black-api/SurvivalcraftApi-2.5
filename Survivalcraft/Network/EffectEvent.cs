using System;
using Comms;
using Engine;

namespace Game;

public struct EffectEvent {
    public const int MaxHitTextChars = 16;

    public const float MaxParticleParameter = 256f;

    public EffectType Type;

    public byte TimeOffset;

    public byte Priority;

    public ActionSound Sound;

    public bool AutoDelay;

    public byte Delay;

    public Vector3 Position;

    public Vector3 Direction;

    public Point3 Cell;

    public CellFace CellFace;

    public Color Color;

    public string Text;

    public int Value;

    public int NetId;

    public byte Count;

    public byte TextureSlot;

    public byte Tone;

    public byte NotePitch;

    public byte Octave;

    public byte NoteVolume;

    public byte Orders;

    public bool Big;

    public bool Magma;

    public bool Falling;

    public bool Shaken;

    public bool Started;

    public byte EmitterKind;

    public float Scale;

    public float Strength;

    public byte Face {
        get {
            return (byte)CellFace.Face;
        }
        set {
            CellFace.Face = value;
            CellFace.Point = Cell;
        }
    }

    public static short EncodeDistance(float distance) {
        return BitConverter.HalfToInt16Bits((Half)(NetSerialization.ClampFinite(distance, 0f, 100f) + 0f));
    }

    public static float DecodeDistance(short encoded) {
        float num = (float)BitConverter.Int16BitsToHalf(encoded);
        if (encoded >= 0 && float.IsFinite(num)) {
            if (!(num <= 100f)) {
                throw new InvalidOperationException("Effect sound distance outside its range.");
            }
            return num;
        }
        throw new InvalidOperationException("Invalid effect sound distance.");
    }

    public void Write(Writer writer) {
        writer.WriteByte((byte)Type);
        writer.WriteByte(TimeOffset);
        switch (Type) {
        case EffectType.Sound:
        case EffectType.UiSound:
            NetSerialization.WriteString(writer, Sound.Name ?? string.Empty, 64);
            if (Type == EffectType.Sound) {
                writer.WriteByte((byte)((Sound.IsRandom ? 1u : 0u) | (uint)(AutoDelay ? 2 : 0)));
            }
            writer.WriteByte(NetSerialization.QuantizeUnit(Sound.Volume / 2f));
            writer.WriteByte((byte)(sbyte)NetSerialization.RoundToInt(Sound.Pitch * 64f, -64, 64));
            if (Type == EffectType.Sound) {
                NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(Sound.Position));
                writer.WriteInt16(EncodeDistance(Sound.MinDistance));
                writer.WriteByte(Delay);
            }
            break;
        case EffectType.BlockDebris:
            NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(Position));
            writer.WriteInt32(Value);
            writer.WriteByte((byte)NetSerialization.RoundToInt(Scale * 32f, 0, 255));
            break;
        case EffectType.RawDebris:
            NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(Position));
            writer.WriteSingle(NetSerialization.ClampFinite(Scale, 0f, 256f));
            writer.WriteSingle(NetSerialization.ClampFinite(Strength, 0f, 256f));
            writer.WriteUInt32(Color.PackedValue);
            writer.WriteByte(TextureSlot);
            break;
        case EffectType.BurntDebris:
            NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(Position));
            break;
        case EffectType.Splash:
            NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(Position));
            writer.WriteByte((byte)((Magma ? 1u : 0u) | (uint)(Big ? 2 : 0)));
            break;
        case EffectType.HitValue:
            NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(Position));
            NetSerialization.WriteVector3(writer, Direction);
            writer.WriteUInt32(Color.PackedValue);
            NetSerialization.WriteString(writer, Text ?? string.Empty, 16);
            break;
        case EffectType.Lightning:
        case EffectType.Fireworks:
            NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(Position));
            writer.WriteInt32(Value);
            break;
        case EffectType.Leaves:
            NetSerialization.WritePoint3(writer, Cell);
            writer.WriteByte(Count);
            writer.WriteByte((byte)((Falling ? 1u : 0u) | (uint)(Shaken ? 2 : 0)));
            writer.WriteInt32(Value);
            break;
        case EffectType.Paint:
            NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(Position));
            NetSerialization.WriteVector3(writer, Direction);
            writer.WriteUInt32(Color.PackedValue);
            break;
        case EffectType.GunSmoke:
            NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(Position));
            NetSerialization.WriteVector3(writer, Direction);
            break;
        case EffectType.Fuse:
            NetSerialization.WritePoint3(writer, Cell);
            writer.WriteByte(Started ? ((byte)1) : ((byte)0));
            break;
        case EffectType.EntityEmitter:
            ActionSerialization.WriteNetId(writer, NetId);
            writer.WriteByte(EmitterKind);
            writer.WriteSingle(NetSerialization.ClampFinite(Scale, -256f, 256f));
            writer.WriteSingle(NetSerialization.ClampFinite(Strength, -256f, 256f));
            writer.WriteByte(Started ? ((byte)1) : ((byte)0));
            break;
        case EffectType.SoundGeneratorNote:
            ActionSerialization.WriteCellFace(writer, CellFace);
            writer.WriteByte((byte)((Tone & 0xF) | ((NotePitch & 0xF) << 4)));
            writer.WriteByte((byte)((Octave & 0xF) | ((NoteVolume & 0xF) << 4)));
            break;
        case EffectType.CreatureOrder:
            ActionSerialization.WriteNetId(writer, NetId);
            writer.WriteByte(Orders);
            break;
        }
    }

    public static bool TryRead(Reader reader, out EffectEvent ev) {
        EffectType effectType = (EffectType)reader.ReadByte();
        ev = default;
        ev.Type = effectType;
        if ((int)effectType < 1 || (int)effectType > 16) {
            return false;
        }
        ev.TimeOffset = reader.ReadByte();
        switch (ev.Type) {
        case EffectType.Sound:
        case EffectType.UiSound: {
            ev.Sound.Name = NetSerialization.ReadString(reader, 64);
            if (!SoundNames.IsValid(ev.Sound.Name)) {
                throw new InvalidOperationException("Invalid effect sound name.");
            }
            byte b5 = (byte)((effectType == EffectType.Sound) ? ReadByte(reader, 3) : 0);
            ev.Sound.IsRandom = (b5 & 1) != 0;
            ev.AutoDelay = (b5 & 2) != 0;
            ev.Sound.Volume = (float)(int)reader.ReadByte() * (2f / 255f);
            int num = (sbyte)reader.ReadByte();
            if (num < -64 || num > 64) {
                throw new InvalidOperationException("Invalid effect sound pitch.");
            }
            ev.Sound.Pitch = (float)num / 64f;
            if (effectType == EffectType.Sound) {
                ev.Sound.Position = NetSerialization.ReadPosition(reader);
                ev.Sound.MinDistance = DecodeDistance(reader.ReadInt16());
                ev.Delay = reader.ReadByte();
            }
            break;
        }
        case EffectType.BlockDebris:
            ev.Position = NetSerialization.ReadPosition(reader);
            ev.Value = reader.ReadInt32();
            ev.Scale = (float)(int)reader.ReadByte() / 32f;
            break;
        case EffectType.RawDebris:
            ev.Position = NetSerialization.ReadPosition(reader);
            ev.Scale = NetSerialization.ReadFinite(reader, 0f, 256f);
            ev.Strength = NetSerialization.ReadFinite(reader, 0f, 256f);
            ev.Color = new Color(reader.ReadUInt32());
            ev.TextureSlot = reader.ReadByte();
            break;
        case EffectType.BurntDebris:
            ev.Position = NetSerialization.ReadPosition(reader);
            break;
        case EffectType.Splash: {
            ev.Position = NetSerialization.ReadPosition(reader);
            byte b4 = ReadByte(reader, 3);
            ev.Magma = (b4 & 1) != 0;
            ev.Big = (b4 & 2) != 0;
            break;
        }
        case EffectType.HitValue:
            ev.Position = NetSerialization.ReadPosition(reader);
            ev.Direction = NetSerialization.ReadVector3(reader, 256f);
            ev.Color = new Color(reader.ReadUInt32());
            ev.Text = NetSerialization.ReadString(reader, 16);
            break;
        case EffectType.Lightning:
        case EffectType.Fireworks:
            ev.Position = NetSerialization.ReadPosition(reader);
            ev.Value = reader.ReadInt32();
            break;
        case EffectType.Leaves: {
            ev.Cell = NetSerialization.ReadPoint3(reader);
            ev.Count = ReadByte(reader, 16);
            byte b3 = ReadByte(reader, 3);
            ev.Falling = (b3 & 1) != 0;
            ev.Shaken = (b3 & 2) != 0;
            ev.Value = reader.ReadInt32();
            break;
        }
        case EffectType.Paint:
            ev.Position = NetSerialization.ReadPosition(reader);
            ev.Direction = NetSerialization.ReadVector3(reader, 2f);
            ev.Color = new Color(reader.ReadUInt32());
            break;
        case EffectType.GunSmoke:
            ev.Position = NetSerialization.ReadPosition(reader);
            ev.Direction = NetSerialization.ReadVector3(reader, 2f);
            break;
        case EffectType.Fuse:
            ev.Cell = NetSerialization.ReadPoint3(reader);
            ev.Started = ReadByte(reader, 1) != 0;
            break;
        case EffectType.EntityEmitter:
            ev.NetId = ActionSerialization.ReadNetId(reader);
            ev.EmitterKind = ReadByte(reader, 2);
            ev.Scale = NetSerialization.ReadFinite(reader, -256f, 256f);
            ev.Strength = NetSerialization.ReadFinite(reader, -256f, 256f);
            ev.Started = ReadByte(reader, 1) != 0;
            break;
        case EffectType.SoundGeneratorNote: {
            ev.CellFace = ActionSerialization.ReadCellFace(reader);
            byte b = reader.ReadByte();
            byte b2 = reader.ReadByte();
            ev.Tone = (byte)(b & 0xF);
            ev.NotePitch = (byte)(b >> 4);
            ev.Octave = (byte)(b2 & 0xF);
            ev.NoteVolume = (byte)(b2 >> 4);
            break;
        }
        case EffectType.CreatureOrder:
            ev.NetId = ActionSerialization.ReadNetId(reader);
            ev.Orders = ReadByte(reader, 7);
            break;
        }
        return true;
    }

    private static byte ReadByte(Reader reader, byte max) {
        byte b = reader.ReadByte();
        if (b > max) {
            throw new InvalidOperationException("Effect byte outside its range.");
        }
        return b;
    }
}
