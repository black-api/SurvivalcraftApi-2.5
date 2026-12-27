using System;
using System.Collections.Generic;

namespace Game;

public interface ILanServiceBrowser : IDisposable {
    IReadOnlyList<LanServiceAdvert> Adverts { get; }

    bool IsDenied { get; }

    void Update();

    void RetryNow();
}
