using System;
using System.Collections.Generic;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 160, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 1024)]
public sealed class ActionResultMessage : Message {
    public const byte AllFlags = 1;

    public int Seq;

    public byte Outcome;

    public byte Refusal;

    public byte Flags;

    public short HitValue;

    public Vector3 HitPoint;

    public Vector3 HitDirection;

    public readonly List<ActionSound> Sounds = new List<ActionSound>();

    public static short ToHitValue(float value) {
        if (float.IsNaN(value)) {
            return 0;
        }
        return (short)Math.Max(-32768.0, Math.Min(32767.0, Math.Round(value, MidpointRounding.AwayFromZero)));
    }

    public static string Validate(int seq, byte outcome, byte refusal, byte flags) {
        if (seq < 1) {
            return "Action Seq " + seq + " below 1.";
        }
        if (outcome == 0 || !Enum.IsDefined(typeof(ActionOutcome), outcome)) {
            return "Undefined action outcome " + outcome + ".";
        }
        if (!Enum.IsDefined(typeof(ActionRefusal), refusal)) {
            return "Undefined action refusal " + refusal + ".";
        }
        if (outcome == 14 != (refusal != 0)) {
            return $"Outcome {(ActionOutcome)outcome} with refusal {(ActionRefusal)refusal}.";
        }
        if ((flags & -2) != 0) {
            return $"Undefined action result flags 0x{flags:X2}.";
        }
        return null;
    }

    public override void Write(Writer writer) {
        string text = Validate(Seq, Outcome, Refusal, Flags);
        if (text != null) {
            throw new ArgumentException(text);
        }
        if (Sounds.Count > 8) {
            throw new ArgumentException("Action sounds " + Sounds.Count + " above MaxActionSounds.");
        }
        writer.WritePackedInt32(Seq);
        writer.WriteByte(Outcome);
        writer.WriteByte(Refusal);
        writer.WriteByte(Flags);
        if (Outcome == 5) {
            writer.WriteInt16(HitValue);
            NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(HitPoint));
            Vector3 value = HitDirection;
            float num = value.Length();
            if (!(num > 0f) || float.IsInfinity(num)) {
                value = default;
            }
            else {
                value /= num;
            }
            NetSerialization.WriteVector3(writer, value);
        }
        writer.WritePackedInt32(Sounds.Count);
        List<ActionSound>.Enumerator enumerator = Sounds.GetEnumerator();
        while (enumerator.MoveNext()) {
            enumerator.Current.Write(writer);
        }
    }

    public override void Read(Reader reader) {
        Seq = reader.ReadPackedInt32(1, int.MaxValue);
        byte outcome = reader.ReadByte();
        byte refusal = reader.ReadByte();
        byte flags = reader.ReadByte();
        string text = Validate(Seq, outcome, refusal, flags);
        if (text != null) {
            throw new InvalidOperationException(text);
        }
        Outcome = outcome;
        Refusal = refusal;
        Flags = flags;
        if (Outcome == 5) {
            HitValue = reader.ReadInt16();
            HitPoint = NetSerialization.ReadPosition(reader);
            HitDirection = NetSerialization.ReadVector3(reader, 2f);
        }
        int num = reader.ReadPackedInt32(0, 8);
        for (int i = 0; i < num; i++)
        {
            Sounds.Add(ActionSound.Read(reader));
        }
    }

    public override void Reset() {
        Seq = 0;
        Outcome = 0;
        Refusal = 0;
        Flags = 0;
        HitValue = 0;
        HitPoint = Vector3.Zero;
        HitDirection = Vector3.Zero;
        Sounds.Clear();
    }
}
