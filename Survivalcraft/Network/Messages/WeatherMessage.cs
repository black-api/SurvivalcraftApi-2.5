using System;
using Comms;

namespace Game;

[NetMessage(Id = 27, Area = NetArea.Simulation, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 64)]
public sealed class WeatherMessage : Message {
    public WeatherState State;

    public override void Write(Writer writer) {
        if (!State.IsValid()) {
            throw new ArgumentException("Invalid weather state.");
        }
        State.Write(writer);
    }

    public override void Read(Reader reader) {
        State = new WeatherState {
            PrecipitationStartTime = NetSerialization.ReadFiniteDouble(reader, 0.0, 1000000000.0),
            PrecipitationEndTime = NetSerialization.ReadFiniteDouble(reader, 0.0, 1000000000.0),
            PrecipitationRampTime = NetSerialization.ReadFinite(reader, 0.001f, 1000000f),
            LightningIntensity = NetSerialization.ReadFinite(reader, 0f, 1f),
            FogStartTime = NetSerialization.ReadFiniteDouble(reader, 0.0, 1000000000.0),
            FogEndTime = NetSerialization.ReadFiniteDouble(reader, 0.0, 1000000000.0),
            FogRampTime = NetSerialization.ReadFinite(reader, 0.001f, 1000000f),
            PrecipitationIntensity = NetSerialization.ReadFinite(reader, 0f, 1f),
            FogIntensity = NetSerialization.ReadFinite(reader, 0f, 1f),
            FogProgress = NetSerialization.ReadFinite(reader, 0f, 1f)
        };
    }

    public override void Reset() {
        State = default;
    }
}
