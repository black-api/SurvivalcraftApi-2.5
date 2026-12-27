namespace Game;

public static class NetComponentKinds {
    public static bool IsPrivileged(byte kind) {
        return (uint)(kind - 5) <= 5u;
    }

    public static bool IsPrivileged(NetComponentKind kind) {
        return IsPrivileged((byte)kind);
    }
}
