using System;
using Engine;

namespace Game;

public static class ActionChecks {
    public static ActionRefusal CheckMount(Vector3 eyePosition, Vector3 serverEye, Vector3 velocity, float maxSpeed, MountTargetState context, float dt, double now, double window) {
        if (context.IsSelfOrChild || !context.IsAlive) {
            return ActionRefusal.NoTarget;
        }
        if (context.IsOccupiedByOther) {
            return ActionRefusal.Taken;
        }
        if (!(context.BodyVelocity.LengthSquared() < 1f)) {
            return ActionRefusal.GameRule;
        }
        float num = ClampPing(dt);
        float eyeSlack = Math.Min(velocity.XZ.Length(), maxSpeed) * num;
        float maxReach = context.BodyVelocity.Length() * (float)((double)num + 0.1);
        if (IsSeatInReach(eyePosition, serverEye, context.MountPosition, maxReach, eyeSlack)) {
            return ActionRefusal.None;
        }
        PoseHistory history = context.History;
        if (history != null && IsSeatInReach(eyePosition, serverEye, context.MountPosition, (float)window, eyeSlack)) {
            double num2 = now - window;
            Vector3 to = context.BodyPosition;
            bool snap = false;
            for (int i = 0; i < history.Count; i++) {
                history.Get(i, out var time, out var position, out var snap2);
                GetStep(position, to, snap, out var steps, out var stepSlack);
                for (int j = 0; j < steps; j++) {
                    Vector3 stepPart = GetStepPart(position, to, steps, stepSlack, j);
                    Vector3 seatPosition = context.MountPosition + (stepPart - context.BodyPosition);
                    if (IsSeatInReach(eyePosition, serverEye, seatPosition, stepSlack, eyeSlack)) {
                        return ActionRefusal.None;
                    }
                }
                if (!(time >= num2)) {
                    break;
                }
                to = position;
                snap = snap2;
            }
        }
        return ActionRefusal.OutOfReach;
    }

    public static bool IsSeatInReach(Vector3 bodyPosition, Vector3 eyePosition, Vector3 seatPosition, float maxReach, float eyeSlack) {
        float num = maxReach + 2.5f;
        float num2 = num + eyeSlack;
        if (num >= 0f && !float.IsInfinity(num) && num2 >= 0f && !float.IsInfinity(num2)) {
            float num3 = bodyPosition.X - seatPosition.X;
            float num4 = bodyPosition.Y - seatPosition.Y;
            float num5 = bodyPosition.Z - seatPosition.Z;
            if (num3 * num3 + num4 * num4 + num5 * num5 <= num * num) {
                float num6 = eyePosition.X - seatPosition.X;
                float num7 = eyePosition.Y - seatPosition.Y;
                float num8 = eyePosition.Z - seatPosition.Z;
                return num6 * num6 + num7 * num7 + num8 * num8 <= num2 * num2;
            }
        }
        return false;
    }

    public static double GetTargetHistoryWindow(float ping, double clientLag, double extra) {
        double num = (double)ClampPing(ping) + 0.1 + Math.Max(0.0, clientLag) + Math.Max(0.0, extra);
        if (!(num > 0.0)) {
            return 0.0;
        }
        return Math.Min(num, 1.0);
    }

    public static void GetStep(Vector3 from, Vector3 to, bool snap, out int steps, out float stepSlack) {
        float num = Vector3.Distance(from, to);
        if (snap || !(num <= 4f)) {
            steps = 1;
            stepSlack = 0f;
        }
        else {
            steps = Math.Max(1, (int)Math.Ceiling(num * 2f));
            stepSlack = num / (float)(steps * 2);
        }
    }

    public static Vector3 GetStepPart(Vector3 from, Vector3 to, int steps, float stepSlack, int index) {
        if (stepSlack == 0f) {
            return from;
        }
        return from + (to - from) * ((float)(index * 2 + 1) / ((float)steps * 2f));
    }

    public static float ClampPing(float ping) {
        return Math.Min(Math.Max(0f, ping), 0.5f);
    }

    public static bool IsEyeNear(Vector3 a, Vector3 b) {
        float num = a.X - b.X;
        float num2 = a.Y - b.Y;
        float num3 = a.Z - b.Z;
        return num * num + num2 * num2 + num3 * num3 <= 16f;
    }

    public static bool IsHitInRange(Vector3 eyePosition, BoundingBox targetBox, Vector3 targetVelocity, float ping, float maxRange, float extraSlack) {
        float boxSlack = targetVelocity.Length() * (float)((double)ClampPing(ping) + 0.1) + extraSlack;
        return IsBoxInRange(eyePosition, targetBox, boxSlack, maxRange);
    }

    public static bool IsHitInRange(Vector3 eyePosition, HitTargetPose context, float ping, double historyCutoffTime, float maxRange, float extraSlack) {
        if (IsHitInRange(eyePosition, context.BoundingBox, context.Velocity, ping, maxRange, extraSlack)) {
            return true;
        }
        PoseHistory history = context.History;
        if (history != null) {
            Vector3 to = context.Position;
            bool snap = false;
            for (int i = 0; i < history.Count; i++) {
                history.Get(i, out var time, out var position, out var snap2);
                GetStep(position, to, snap, out var steps, out var stepSlack);
                for (int j = 0; j < steps; j++) {
                    Vector3 stepPart = GetStepPart(position, to, steps, stepSlack, j);
                    if (IsBoxInRange(eyePosition - (stepPart - context.Position), context.BoundingBox, extraSlack + stepSlack, maxRange)) {
                        return true;
                    }
                }
                if (time < historyCutoffTime) {
                    break;
                }
                to = position;
                snap = snap2;
            }
        }
        return false;
    }

    public static bool IsBoxInRange(Vector3 point, BoundingBox box, float boxSlack, float maxRange) {
        if (boxSlack >= 0f && !float.IsInfinity(boxSlack)) {
            float num = Math.Max(0f, Math.Max(box.Min.X - boxSlack - point.X, point.X - box.Max.X - boxSlack));
            float num2 = Math.Max(0f, Math.Max(box.Min.Y - boxSlack - point.Y, point.Y - box.Max.Y - boxSlack));
            float num3 = Math.Max(0f, Math.Max(box.Min.Z - boxSlack - point.Z, point.Z - box.Max.Z - boxSlack));
            return num * num + num2 * num2 + num3 * num3 <= maxRange * maxRange;
        }
        return false;
    }

    public static bool IsHitTarget(HitTargetState target) {
        if (target.IsSelfOrMountChain || target.IsDisconnecting) {
            return false;
        }
        if (!target.HasHealth) {
            if (target.HasDamage) {
                return target.Hitpoints > 0f;
            }
            return false;
        }
        return target.Health > 0f;
    }

    public static bool IsDigTimeMet(double now, double grace, double ping, double startTime, double requiredTime) {
        if (!(requiredTime >= 0.0) || double.IsInfinity(requiredTime)) {
            return false;
        }
        if (requiredTime == 0.0) {
            return true;
        }
        return requiredTime <= now + grace + ping + startTime;
    }

    public static bool IsAimDelayMet(double a, double b, double c, double d, double target) {
        return target < a + b + c + d;
    }

    public static bool IsReachable(Vector3 a, Vector3 b, float maxDistance) {
        float num = a.X - b.X;
        float num2 = a.Y - b.Y;
        float num3 = a.Z - b.Z;
        return num * num + num2 * num2 + num3 * num3 <= maxDistance * maxDistance;
    }

    public static double GetAimLimit(int contents) {
        switch (contents) {
        case 191:
            return 9.5;
        case 200:
        case 212:
            return 10.5;
        default:
            return 10.0;
        }
    }

    public static int FindCatalogSlot(IInventory inventory, int startIndex, int value) {
        if (inventory == null) {
            throw new ArgumentNullException("catalog");
        }
        int i = Math.Max(0, startIndex);
        int slotsCount = inventory.SlotsCount;
        for (; i < inventory.SlotsCount; i++) {
            if (inventory.GetSlotCount(i) > 0 && inventory.GetSlotValue(i) == value) {
                return i;
            }
        }
        return -1;
    }
}
