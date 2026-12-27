using System;

namespace Game;

[Flags]
public enum PickableUpdateMask : byte {
    Position = 1,
    Velocity = 2,
    Count = 4,
    FlyToSet = 8,
    FlyToCleared = 0x10,
    StuckCleared = 0x20,
    None = 0,
    All = Position | Velocity | Count | FlyToSet | FlyToCleared | StuckCleared
}
