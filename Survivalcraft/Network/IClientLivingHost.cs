using GameEntitySystem;

namespace Game;

public interface IClientLivingHost {
    Project Project { get; }

    GameProjectileSink CreateProjectileSink();

    GameMovingBlockSink CreateMovingBlockSink();

    GameWeatherHost CreateWeatherHost();

    GameSimulationRate CreateSimulationRate();

    IDisplayStateSink CreateDisplayStateSink();

    IExplosionSink CreateExplosionSink();
}
