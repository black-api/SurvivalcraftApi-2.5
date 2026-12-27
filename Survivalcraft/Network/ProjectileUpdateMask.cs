using System;

namespace Game;

[Flags]
public enum ProjectileUpdateMask : byte {
    Position = 1,
    Velocity = 2,
    AngularVelocity = 4,
    WaterState = 8,
    All = Position | Velocity | AngularVelocity | WaterState
}
