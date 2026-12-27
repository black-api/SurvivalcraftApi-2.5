using System;

namespace Game;

[Flags]
public enum ActionResultFlags : byte {
    None = 0,
    UiClick = 1
}
