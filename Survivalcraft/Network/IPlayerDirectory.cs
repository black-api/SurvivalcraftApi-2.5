using System.Collections.Generic;

namespace Game;

public interface IPlayerDirectory {
    void GetPlayers(List<RosterEntry> entries);

    void GetReservedNames(List<string> names);
}
