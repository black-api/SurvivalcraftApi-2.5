using System;
using Comms;

namespace Game;

[NetMessage(Id = 24, Area = NetArea.Simulation, Delivery = DeliveryMode.UnreliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 32)]
public sealed class TimeSyncMessage : Message {
    public double GameTime;

    public double TotalElapsedGameTime;

    public static bool IsValid(double value) {
        if (!double.IsNaN(value) && value >= 0.0) {
            return value <= 1000000000.0;
        }
        return false;
    }

    public override void Write(Writer writer) {
        if (!IsValid(GameTime) || !IsValid(TotalElapsedGameTime)) {
            throw new ArgumentException($"Invalid clocks {GameTime}, {TotalElapsedGameTime}.");
        }
        writer.WriteDouble(GameTime);
        writer.WriteDouble(TotalElapsedGameTime);
    }

    public override void Read(Reader reader) {
        GameTime = NetSerialization.ReadFiniteDouble(reader, 0.0, 1000000000.0);
        TotalElapsedGameTime = NetSerialization.ReadFiniteDouble(reader, 0.0, 1000000000.0);
    }

    public override void Reset() {
        GameTime = 0.0;
        TotalElapsedGameTime = 0.0;
    }
}
