using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public interface IMovingBlockHost {
    IEnumerable<IMovingBlockSet> Sets { get; }

    event Action<IMovingBlockSet> Added;

    event Action<IMovingBlockSet> Removed;

    event Action<IMovingBlockSet, Point3, int> BlockChanged;

    MovingBlockSetAddMessage Capture(IMovingBlockSet set, int netId);
}
