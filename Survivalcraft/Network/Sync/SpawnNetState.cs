using System;
using Comms;

namespace Game;

public struct SpawnNetState : IEquatable<SpawnNetState> {
    public double DespawnTime;

    public double? DespawnTimeOrNull {
        get {
            if (!(DespawnTime > 0.0)) {
                return null;
            }
            return DespawnTime;
        }
    }

    public static SpawnNetState FromValue(double? despawnTime) {
        return new SpawnNetState {
            DespawnTime = HealthNetState.ClampDeathTime(despawnTime)
        };
    }

    public static void Write(Writer writer, SpawnNetState state) {
        writer.WriteDouble(HealthNetState.ClampDeathTime(state.DespawnTime));
    }

    public static SpawnNetState Read(Reader reader) {
        return new SpawnNetState {
            DespawnTime = NetSerialization.ReadFiniteDouble(reader, 0.0, 1000000000.0)
        };
    }

    public bool Equals(SpawnNetState other) {
        return DespawnTime == other.DespawnTime;
    }

    public override bool Equals(object obj) {
        if (obj is SpawnNetState other) {
            return Equals(other);
        }
        return false;
    }

    public override int GetHashCode() {
        return DespawnTime.GetHashCode();
    }
}
