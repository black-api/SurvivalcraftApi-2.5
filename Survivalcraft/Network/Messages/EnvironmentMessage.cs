using System;
using Comms;

namespace Game;

[NetMessage(Id = 26, Area = NetArea.Simulation, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 32)]
public sealed class EnvironmentMessage : Message {
    public const double MaxTimeOfDayOffset = 1000000000.0;

    public float TimeOfYear;

    public double TimeOfDayOffset;

    public float StartsTimeOfYear;

    public static bool IsTimeOfYear(float value) {
        if (!float.IsNaN(value) && value >= 0f) {
            return value < 1f;
        }
        return false;
    }

    private static float ReadTimeOfYear(Reader reader) {
        float num = NetSerialization.ReadFinite(reader, 0f, 1f);
        if (num < 1f) {
            return num;
        }
        throw new InvalidOperationException("TimeOfYear 1 is outside [0, 1).");
    }

    public override void Write(Writer writer) {
        if (!IsTimeOfYear(TimeOfYear) || !IsTimeOfYear(StartsTimeOfYear) || double.IsNaN(TimeOfDayOffset) || Math.Abs(TimeOfDayOffset) > 1000000000.0) {
            throw new ArgumentException($"Invalid environment {TimeOfYear}, {TimeOfDayOffset}, {StartsTimeOfYear}.");
        }
        writer.WriteSingle(TimeOfYear);
        writer.WriteDouble(TimeOfDayOffset);
        writer.WriteSingle(StartsTimeOfYear);
    }

    public override void Read(Reader reader) {
        TimeOfYear = ReadTimeOfYear(reader);
        TimeOfDayOffset = NetSerialization.ReadFiniteDouble(reader, -1000000000.0, 1000000000.0);
        StartsTimeOfYear = ReadTimeOfYear(reader);
    }

    public override void Reset() {
        TimeOfYear = 0f;
        TimeOfDayOffset = 0.0;
        StartsTimeOfYear = 0f;
    }
}
