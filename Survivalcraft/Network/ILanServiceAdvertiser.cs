using System;

namespace Game;

public interface ILanServiceAdvertiser : IDisposable {
    bool IsDenied { get; }

    void Update();

    void RetryNow();
}
