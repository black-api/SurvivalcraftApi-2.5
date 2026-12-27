using System;
using System.Collections.Generic;

namespace Game;

public interface IServerWorld {
    string WorldName { get; }

    string HostName { get; }

    GameMode GameMode { get; }

    IEnumerable<Guid> LocalPlayerGuids { get; }

    IEnumerable<string> LocalPlayerNames { get; }

    int LocalPlayersCount { get; }

    int FindReturningPlayerIndex(Guid playerGuid);
}
