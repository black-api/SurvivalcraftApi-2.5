using System;

namespace Game;

internal readonly struct AdminPlayer(Guid guid, string name, int? pingMs, double lastSeenTime = 0.0, PlayerReports reports = null, int playerIndex = -1, PlayerClass playerClass = PlayerClass.Male, string skinName = null, float level = 1f) {
    public readonly int PlayerIndex = playerIndex;
    public readonly PlayerClass PlayerClass = playerClass;
    public readonly string SkinName = skinName;
    public readonly float Level = level;

    public readonly PlayerReports Reports = reports;

    public readonly string Name = name;

    public readonly double LastSeenTime = lastSeenTime;

    public readonly int PingMs = pingMs ?? (-1);

    public readonly Guid Guid = guid;
}
