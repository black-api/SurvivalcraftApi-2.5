namespace Game;

public readonly struct PlayerListEntry(int playerIndex, int level, int pingMs) {
    public readonly int PlayerIndex = playerIndex;

    public readonly int Level = level;

    public readonly int PingMs = pingMs;
}
