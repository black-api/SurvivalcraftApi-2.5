using System;
using System.Collections.Generic;
using Comms;

namespace Game;

[NetMessage(Id = 113, Area = NetArea.Events, Delivery = DeliveryMode.Unreliable, Direction = NetDirection.ServerToClient, MaxSize = 959)]
public sealed class EffectsMessage : Message {
    public const int MaxBodySize = 959;

    public const double OffsetUnit = 0.01;

    public double BaseGameTime;

    public readonly List<EffectEvent> Events = new List<EffectEvent>();

    public bool IsStale(double currentGameTime) {
        return currentGameTime - BaseGameTime > 1.0;
    }

    public override void Write(Writer writer) {
        if (Events.Count > 128) {
            throw new ArgumentException("Too many effects.");
        }
        writer.WriteDouble(NetSerialization.ClampTime(BaseGameTime));
        writer.WritePackedInt32(Events.Count);
        List<EffectEvent>.Enumerator enumerator = Events.GetEnumerator();
        while (enumerator.MoveNext()) {
            enumerator.Current.Write(writer);
        }
    }

    public override void Read(Reader reader) {
        Reset();
        BaseGameTime = NetSerialization.ReadFiniteDouble(reader, 0.0, 1000000000.0);
        int num = reader.ReadPackedInt32(0, 128);
        for (int i = 0; i < num; i++)
        {
            if (!EffectEvent.TryRead(reader, out var ev)) {
                reader.Position = reader.Length;
                break;
            }
            Events.Add(ev);
        }
    }

    public override void Reset() {
        BaseGameTime = 0.0;
        Events.Clear();
    }
}
