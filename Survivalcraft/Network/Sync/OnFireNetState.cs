using System;
using Comms;

namespace Game;

public struct OnFireNetState : IEquatable<OnFireNetState> {
    public bool IsOnFire;

    public byte DurationByte;

    public float Duration {
        get {
            if (!IsOnFire) {
                return 0f;
            }
            return (int)DurationByte;
        }
    }

    public static OnFireNetState FromDuration(float duration) {
        if (duration > 0f) {
            double val = Math.Ceiling(Math.Min(255f, duration));
            return new OnFireNetState {
                IsOnFire = true,
                DurationByte = (byte)Math.Max(1.0, val)
            };
        }
        return default;
    }

    public static bool IsChange(bool committedOnFire, double committedEnd, float duration, double time) {
        OnFireNetState onFireNetState = FromDuration(duration);
        if (onFireNetState.IsOnFire != committedOnFire) {
            return true;
        }
        if (onFireNetState.IsOnFire) {
            return (double)duration + time > committedEnd + 1.0;
        }
        return false;
    }

    public static bool IsChange(double sentEndTime, float duration, double time, bool sentIsOnFire) {
        return IsChange(sentIsOnFire, sentEndTime, duration, time);
    }

    public static void Write(Writer writer, OnFireNetState state) {
        if (state.IsOnFire != state.DurationByte > 0) {
            throw new ArgumentException($"OnFire state {state.IsOnFire} with duration {state.DurationByte}.");
        }
        writer.WriteByte(state.IsOnFire ? ((byte)1) : ((byte)0));
        writer.WriteByte(state.DurationByte);
    }

    public static OnFireNetState Read(Reader reader) {
        int num = reader.ReadByte();
        if (num > 1) {
            throw new InvalidOperationException("OnFire flag " + num + " out of range.");
        }
        OnFireNetState result = new OnFireNetState {
            IsOnFire = (num == 1),
            DurationByte = reader.ReadByte()
        };
        if (result.IsOnFire != result.DurationByte > 0) {
            throw new InvalidOperationException($"OnFire state {result.IsOnFire} with duration {result.DurationByte}.");
        }
        return result;
    }

    public bool Equals(OnFireNetState other) {
        if (IsOnFire == other.IsOnFire) {
            return DurationByte == other.DurationByte;
        }
        return false;
    }

    public override bool Equals(object obj) {
        if (obj is OnFireNetState other) {
            return Equals(other);
        }
        return false;
    }

    public override int GetHashCode() {
        return DurationByte;
    }
}
