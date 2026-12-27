namespace Game;

public interface ISimulationRate {
    bool IsFastForward { get; }

    float GameTimeFactor { get; }

    double GameTime { get; }

    float FrameDuration { get; }

    void ApplyServerRate(byte mode, float gameTimeFactor, float fastForwardRate);
}
