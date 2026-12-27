using System;
using System.Collections.Generic;

namespace Game;

public interface IPickableHost {
    IEnumerable<Pickable> Pickables { get; }

    event Action<Pickable> Added;

    event Action<Pickable> Removed;

    int GetCollectorNetId(Pickable pickable);
}
