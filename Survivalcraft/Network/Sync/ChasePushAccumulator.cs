using Engine;

namespace Game;

public struct ChasePushAccumulator {
    public Vector3 Pending;

    public Vector3 Offset;

    public double LastForwardTime;

    public bool HasForwarded;

    public void Add(Vector3 impulse) {
        if (IsUsable(impulse.X)) {
            Pending.X += impulse.X;
            Offset.X += impulse.X;
        }
        if (IsUsable(impulse.Z)) {
            Pending.Z += impulse.Z;
            Offset.Z += impulse.Z;
        }
    }

    public void Decay(float friction) {
        float num = 1f - MathUtils.Saturate(IsUsable(friction) ? friction : 1f);
        Offset.X *= num;
        Offset.Z *= num;
    }

    public void Clear() {
        Pending = Vector3.Zero;
        Offset = Vector3.Zero;
    }

    public bool TryForward(double now, out Vector3 impulse) {
        impulse = Vector3.Zero;
        if (Pending == Vector3.Zero || (HasForwarded && now - LastForwardTime < 0.1)) {
            return false;
        }
        impulse = Pending;
        Pending = Vector3.Zero;
        LastForwardTime = now;
        HasForwarded = true;
        return true;
    }

    public static bool IsUsable(float value) {
        if (!float.IsNaN(value)) {
            return !float.IsInfinity(value);
        }
        return false;
    }

    public bool Take(double time, out Vector3 push) {
        return TryForward(time, out push);
    }
}
