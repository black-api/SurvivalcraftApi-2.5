using System;

namespace Game;

[Flags]
public enum PlayerHudFlags : byte {
    None = 0,
    IsSleeping = 1,
    AllowManualWakeUp = 2,
    IsSick = 4,
    HasFlu = 8,
    IsPuking = 0x10,
    IsInvulnerable = 0x20,
    IsCoughing = 0x40
}
