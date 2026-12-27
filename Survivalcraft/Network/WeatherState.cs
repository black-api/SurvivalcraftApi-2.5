using System;
using Comms;
using Engine;

namespace Game;

public struct WeatherState {
    public double PrecipitationStartTime;

    public double PrecipitationEndTime;

    public float PrecipitationRampTime;

    public float LightningIntensity;

    public double FogStartTime;

    public double FogEndTime;

    public float FogRampTime;

    public float PrecipitationIntensity;

    public float FogIntensity;

    public float FogProgress;

    private const double MaxTime = 1000000000.0;

    public static bool IsTime(double time) {
        if (!double.IsNaN(time) && time >= 0.0) {
            return time <= 1000000000.0;
        }
        return false;
    }

    public static bool IsRamp(float value) {
        if (!float.IsNaN(value) && value >= 0.001f) {
            return value <= 1000000f;
        }
        return false;
    }

    public static bool IsIntensity(float value) {
        if (!float.IsNaN(value) && value >= 0f) {
            return value <= 1f;
        }
        return false;
    }

    public static float ClampRamp(float value) {
        if (!float.IsNaN(value)) {
            return MathUtils.Clamp(value, 0.001f, 1000000f);
        }
        return 0.001f;
    }

    public static float ClampIntensity(float value) {
        if (!float.IsNaN(value)) {
            return MathUtils.Clamp(value, 0f, 1f);
        }
        return 0f;
    }

    private static float Snap(float local, float remote) {
        if (!(Math.Abs(local - remote) > 0.05f)) {
            return local;
        }
        return remote;
    }

    public static WeatherState Merge(WeatherState local, WeatherState remote) {
        WeatherState result = remote;
        result.PrecipitationIntensity = Snap(local.PrecipitationIntensity, remote.PrecipitationIntensity);
        result.FogIntensity = Snap(local.FogIntensity, remote.FogIntensity);
        result.FogProgress = Snap(local.FogProgress, remote.FogProgress);
        return result;
    }

    public bool IsValid() {
        if (IsTime(PrecipitationStartTime) && IsTime(PrecipitationEndTime) && IsRamp(PrecipitationRampTime) && IsTime(FogStartTime) && IsTime(FogEndTime) && IsRamp(FogRampTime) && IsIntensity(LightningIntensity) && IsIntensity(PrecipitationIntensity) && IsIntensity(FogIntensity)) {
            return IsIntensity(FogProgress);
        }
        return false;
    }

    public WeatherState ToWire() {
        return new WeatherState {
            PrecipitationStartTime = NetSerialization.ClampTime(PrecipitationStartTime),
            PrecipitationEndTime = NetSerialization.ClampTime(PrecipitationEndTime),
            PrecipitationRampTime = ClampRamp(PrecipitationRampTime),
            LightningIntensity = ClampIntensity(LightningIntensity),
            FogStartTime = NetSerialization.ClampTime(FogStartTime),
            FogEndTime = NetSerialization.ClampTime(FogEndTime),
            FogRampTime = ClampRamp(FogRampTime),
            PrecipitationIntensity = ClampIntensity(PrecipitationIntensity),
            FogIntensity = ClampIntensity(FogIntensity),
            FogProgress = ClampIntensity(FogProgress)
        };
    }

    public static bool SameSchedule(WeatherState a, WeatherState b) {
        if (a.PrecipitationStartTime == b.PrecipitationStartTime && a.PrecipitationEndTime == b.PrecipitationEndTime && a.PrecipitationRampTime == b.PrecipitationRampTime && a.LightningIntensity == b.LightningIntensity && a.FogStartTime == b.FogStartTime && a.FogEndTime == b.FogEndTime) {
            return a.FogRampTime == b.FogRampTime;
        }
        return false;
    }

    public bool SameSchedule(WeatherState other) {
        return SameSchedule(this, other);
    }

    public void Write(Writer w) {
        w.WriteDouble(NetSerialization.ClampTime(PrecipitationStartTime));
        w.WriteDouble(NetSerialization.ClampTime(PrecipitationEndTime));
        w.WriteSingle(ClampRamp(PrecipitationRampTime));
        w.WriteSingle(ClampIntensity(LightningIntensity));
        w.WriteDouble(NetSerialization.ClampTime(FogStartTime));
        w.WriteDouble(NetSerialization.ClampTime(FogEndTime));
        w.WriteSingle(ClampRamp(FogRampTime));
        w.WriteSingle(ClampIntensity(PrecipitationIntensity));
        w.WriteSingle(ClampIntensity(FogIntensity));
        w.WriteSingle(ClampIntensity(FogProgress));
    }

    public static WeatherState Read(Reader r) {
        return new WeatherState {
            PrecipitationStartTime = NetSerialization.ReadFiniteDouble(r, 0.0, 1000000000.0),
            PrecipitationEndTime = NetSerialization.ReadFiniteDouble(r, 0.0, 1000000000.0),
            PrecipitationRampTime = NetSerialization.ReadFinite(r, 0.001f, 1000000f),
            LightningIntensity = NetSerialization.ReadFinite(r, 0f, 1f),
            FogStartTime = NetSerialization.ReadFiniteDouble(r, 0.0, 1000000000.0),
            FogEndTime = NetSerialization.ReadFiniteDouble(r, 0.0, 1000000000.0),
            FogRampTime = NetSerialization.ReadFinite(r, 0.001f, 1000000f),
            PrecipitationIntensity = NetSerialization.ReadFinite(r, 0f, 1f),
            FogIntensity = NetSerialization.ReadFinite(r, 0f, 1f),
            FogProgress = NetSerialization.ReadFinite(r, 0f, 1f)
        };
    }
}
