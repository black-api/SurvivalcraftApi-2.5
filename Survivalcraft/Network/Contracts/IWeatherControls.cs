using Engine;

namespace Game;

public interface IWeatherControls {
    bool IsPrecipitationStarted { get; }

    bool IsFogStarted { get; }

    void ManualLightingStrike(Vector3 position, Vector3 direction);

    void ManualPrecipitationStart();

    void ManualPrecipitationEnd();

    void ManualFogStart();

    void ManualFogEnd();
}
