using System;

namespace Game;

[Flags]
public enum EntityPoseFlags : byte {
    None = 0,
    OnGround = 1,
    OnLadder = 2,
    CreativeFly = 4,
    HasWalkOrder = 8,
    Attack = 0x10,
    Teleport = 0x20,
    Moving = 0x40
}
