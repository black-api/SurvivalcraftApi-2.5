using System;

namespace Game;

[Flags]
public enum NetworkChanges {
    None = 0,
    Public = 1,
    Privileged = 2
}
