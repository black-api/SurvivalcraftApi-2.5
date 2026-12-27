using System;
using Comms;

namespace Game;

public struct SleepNetState : IEquatable<SleepNetState> {
    public bool IsSleeping;

    public static void Write(Writer writer, bool isSleeping) {
        writer.WriteByte(isSleeping ? ((byte)1) : ((byte)0));
    }

    public static bool Read(Reader reader) {
        int num = reader.ReadByte();
        if (num > 1) {
            throw new InvalidOperationException($"Sleep state {num}.");
        }
        return num == 1;
    }

    public bool Equals(SleepNetState other) {
        return IsSleeping == other.IsSleeping;
    }

    public override bool Equals(object obj) {
        if (obj is SleepNetState other) {
            return Equals(other);
        }
        return false;
    }

    public override int GetHashCode() {
        return IsSleeping ? 1 : 0;
    }

    public static void Write(Writer writer, SleepNetState state) {
        Write(writer, state.IsSleeping);
    }
}
