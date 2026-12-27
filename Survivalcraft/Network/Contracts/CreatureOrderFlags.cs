using System;

namespace Game;

[Flags]
public enum CreatureOrderFlags : byte {
    Attack = 1,
    Feed = 2,
    HitMoment = 4
}
