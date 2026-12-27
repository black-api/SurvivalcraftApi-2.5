using System;

namespace Game;

public static class EffectRanges {
    private const float MinAudibleVolume = 0.05f;

    private const float MaxAudibleRange = 256f;

    private const float MinExplosionRange = 64f;

    private const float MaxExplosionRange = 300f;

    public static float Audible(float volume, float minDistance) {
        if (volume >= 0.05f && minDistance > 0f) {
            return MathF.Min((minDistance * volume / 0.05f - minDistance) * 0.5f + minDistance, 256f);
        }
        return 0f;
    }

    public static float Explosion(float volume, float minDistance) {
        return MathF.Max(64f, MathF.Min(300f, Audible(volume, minDistance)));
    }

    public static float For(EffectEvent ev) {
        switch (ev.Type) {
        case EffectType.Sound:
            return Audible(ev.Sound.Volume, ev.Sound.MinDistance);
        case EffectType.BlockDebris:
        case EffectType.RawDebris:
        case EffectType.Paint:
            return 16f;
        case EffectType.BurntDebris:
            return 24f;
        case EffectType.Splash:
        case EffectType.Fuse:
        case EffectType.EntityEmitter:
            return 48f;
        case EffectType.HitValue:
        case EffectType.Leaves:
            return 32f;
        case EffectType.Lightning:
            return float.PositiveInfinity;
        case EffectType.Fireworks:
            return 300f;
        case EffectType.GunSmoke:
            return 512f;
        case EffectType.CreatureOrder:
            return 64f;
        default:
            throw new InvalidOperationException("Effect has no fixed positional range.");
        }
    }
}
