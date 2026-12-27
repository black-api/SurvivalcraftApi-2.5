using System;
using Comms;

namespace Game;

[NetMessage(Id = 25, Area = NetArea.Simulation, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 16)]
public sealed class SimulationRateMessage : Message {
    public byte Mode;

    public float GameTimeFactor;

    public float FastForwardRate;

    public static bool IsValid(SimulationMode mode, float gameTimeFactor, float fastForwardRate) {
        if (Enum.IsDefined(typeof(SimulationMode), mode) && !float.IsNaN(gameTimeFactor) && gameTimeFactor >= 0f && gameTimeFactor <= 1024f && !float.IsNaN(fastForwardRate) && fastForwardRate >= 0f) {
            return fastForwardRate <= 60f;
        }
        return false;
    }

    public override void Write(Writer writer) {
        if (!IsValid((SimulationMode)Mode, GameTimeFactor, FastForwardRate)) {
            throw new ArgumentException($"Invalid simulation rate {Mode}, {GameTimeFactor}, {FastForwardRate}.");
        }
        writer.WriteEnum((SimulationMode)Mode);
        writer.WriteSingle(GameTimeFactor);
        writer.WriteSingle(FastForwardRate);
    }

    public override void Read(Reader reader) {
        Mode = (byte)reader.ReadEnum<SimulationMode>();
        GameTimeFactor = NetSerialization.ReadFinite(reader, 0f, 1024f);
        FastForwardRate = NetSerialization.ReadFinite(reader, 0f, 60f);
    }

    public override void Reset() {
        Mode = 0;
        GameTimeFactor = 0f;
        FastForwardRate = 0f;
    }
}
