namespace Game;

public interface IActionWorld {
    double GameTime { get; }

    double AimClock { get; }

    double RealTime { get; }

    float ResendPeriod { get; }

    float Ping(NetworkClient client);

    double MaxReceiveGap(NetworkClient client);

    double MaxReceiveGapAfter(NetworkClient client, double time, out double atTime);

    int Register(IReplicatedEntity entity);

    void Recheck(IReplicatedEntity entity);

    void ProtocolError(NetworkClient client, string reason);
}
