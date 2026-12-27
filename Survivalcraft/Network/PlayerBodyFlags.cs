using System;

namespace Game;

[Flags]
public enum PlayerBodyFlags : byte {
    None = 0,
    Crouch = 1,
    CreativeFly = 2,
    Jump = 4,
    OnLadder = 8
}
