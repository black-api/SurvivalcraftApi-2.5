using System;
using Engine;

namespace Game;

public static class WeatherControls {
    public static bool IsWeatherKind(CreativeWorldKind kind) {
        if (kind != CreativeWorldKind.Lightning && kind != CreativeWorldKind.Precipitation) {
            return kind == CreativeWorldKind.Fog;
        }
        return true;
    }

    public static string Apply(IWeatherControls weather, CreativeWorldKind kind, Vector3 eyePosition, Vector3 direction) {
        switch (kind) {
        case CreativeWorldKind.Lightning:
            weather.ManualLightingStrike(eyePosition, direction);
            return null;
        case CreativeWorldKind.Precipitation:
            if (!weather.IsPrecipitationStarted) {
                weather.ManualPrecipitationStart();
                return "Precipitation On";
            }
            weather.ManualPrecipitationEnd();
            return "Precipitation Off";
        case CreativeWorldKind.Fog:
            if (!weather.IsFogStarted) {
                weather.ManualFogStart();
                return "Fog On";
            }
            weather.ManualFogEnd();
            return "Fog Off";
        default:
            throw new ArgumentOutOfRangeException("kind");
        }
    }

    public static bool IsWeatherKind(byte kind) {
        return IsWeatherKind((CreativeWorldKind)kind);
    }

    public static string Apply(SubsystemWeather weather, byte kind, Vector3 position, Vector3 direction) {
        return Apply(weather, (CreativeWorldKind)kind, position, direction);
    }
}
