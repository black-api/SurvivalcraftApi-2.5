using System;

namespace Game;

[Flags]
public enum RosterFlags : byte {
    None = 0,
    IsYou = 1,
    IsHost = 2,
    IsJoin = 4
}
