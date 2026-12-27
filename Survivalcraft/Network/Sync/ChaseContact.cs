using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public static class ChaseContact {
    private const float Gravity = 10f;

    private const float MaxFreeFallSpeed = 25f;

    private const float MaxLandingSpeed = 25f;

    private const float MinStepDt = 0.025f;

    private const float MaxStepDt = 0.25f;

    private const float FloorProbeDepth = 0.02f;

    private const float SideProbeDepth = 0.02f;

    private const float BoxShrink = 0.04f;

    private const float ForwardThresholdSq = 0.0001f;

    private const float ForwardMinPush = 0.01f;

    public static Vector3 ComputeChaseVelocity(Vector3 currentPos, Vector3 targetPos, float dt, float maxSpeed, float upCap, float downCap) {
        if (!IsFinite(currentPos) || !IsFinite(targetPos) || float.IsNaN(dt)) {
            return Vector3.Zero;
        }
        float num = MathUtils.Clamp(dt, 0.025f, 0.25f);
        Vector3 result = (targetPos - currentPos) * (1f / num);
        float num2 = MathF.Sqrt(result.X * result.X + result.Z * result.Z);
        float num3 = MathUtils.Max(maxSpeed, 0f);
        if (num2 > num3) {
            float num4 = num3 / num2;
            result.X *= num4;
            result.Z *= num4;
        }
        result.Y = MathUtils.Clamp(result.Y, 0f - MathUtils.Max(downCap, 0f), MathUtils.Max(upCap, 0f));
        return result;
    }

    public static Vector3 ClampChaseStep(Vector3 from, Vector3 to, Vector3 velocity, float dt, out bool reached) {
        reached = false;
        if (!(dt > 0f)) {
            return Vector3.Zero;
        }
        float x = ClampAxis(to.X - from.X, velocity.X, dt, out var reached2);
        float y = ClampAxis(to.Y - from.Y, velocity.Y, dt, out var reached3);
        float z = ClampAxis(to.Z - from.Z, velocity.Z, dt, out var reached4);
        reached = reached2 & reached3 & reached4;
        return new Vector3(x, y, z);
    }

    private static float ClampAxis(float delta, float velocity, float dt, out bool reached) {
        reached = MathF.Abs(delta) <= MathF.Abs(velocity) * dt;
        if (!reached) {
            return velocity;
        }
        return delta / dt;
    }

    public static float WalkPushSpeed(float factor, float moveSpeed, float scale, float a, float b) {
        return MathUtils.Saturate(factor * 6f * a * b) * moveSpeed * scale;
    }

    public static float FreeFallSpeed(float fallDistance, float drag) {
        if (!(fallDistance > 0f)) {
            return 0f;
        }
        if (!(drag > 0f)) {
            drag = 0f;
        }
        double num = drag;
        double num2 = fallDistance;
        if (num == 0.0) {
            return (float)Math.Min(Math.Sqrt(num2 * 20.0), 25.0);
        }
        double num3 = Math.Min(10.0 / num, 25.0);
        if (FallDistance(num3, 10.0, num) <= num2) {
            return (float)num3;
        }
        double num4 = 0.0;
        double num5 = num3;
        for (int i = 0; i < 64; i++) {
            double num6 = (num4 + num5) * 0.5;
            if (FallDistance(num6, 10.0, num) < num2) {
                num4 = num6;
            }
            else {
                num5 = num6;
            }
        }
        return (float)((num4 + num5) * 0.5);
    }

    public static float LandingSpeed(float currentSpeed, float fallDistance, bool wasImmersed, float drag) {
        float speed = FreeFallSpeed(fallDistance, drag);
        if (wasImmersed)
            speed = System.Math.Min(speed, currentSpeed > 0f ? currentSpeed : 0f);
        return speed < 25f ? speed : 25f;
    }

    public static bool ShouldForward(Vector3 offset, float distance) {
        if (!(offset.LengthSquared() >= 0.0001f)) {
            return distance >= 0.01f;
        }
        return true;
    }

    public static void Probe(BoundingBox box, Vector2 moveDirection, float smoothRise, ContactBoxQuery terrainQuery, ContactBoxQuery bodiesQuery, List<ContactBox> scratch, out ContactProbeResult probe) {
        probe = default;
        FindFloor(box, 0.02f, terrainQuery, bodiesQuery, scratch, out probe.Floor);
        float num = moveDirection.LengthSquared();
        if (num > 0f && !float.IsInfinity(num) && !float.IsNaN(num)) {
            float num2 = 1f / MathF.Sqrt(num);
            float num3 = moveDirection.X * num2;
            float num4 = moveDirection.Y * num2;
            probe.DirectionX = num3;
            probe.DirectionZ = num4;
            if (num3 != 0f) {
                probe.SideX = FindSide(box, 0, num3 > 0f, smoothRise, terrainQuery, scratch);
            }
            if (num4 != 0f) {
                probe.SideZ = FindSide(box, 2, num4 > 0f, smoothRise, terrainQuery, scratch);
            }
        }
    }

    public static void ContactVelocities(in ContactProbeResult probe, Vector3 velocity, float dt, float? landingSpeed, float pushSpeed, List<ContactCall> calls) {
        calls.Clear();
        if (probe.Floor.Found && probe.Floor.Box.Body == null) {
            float num = MathUtils.Max(dt, 0f) * 10f;
            if (landingSpeed.HasValue && !(num > landingSpeed.Value)) {
                num = landingSpeed.Value;
            }
            if (num > 0f) {
                calls.Add(MakeCall(1, in probe.Floor.Box, 0f - num, new Vector3(velocity.X, 0f - num, velocity.Z)));
            }
        }
        float num2 = ((pushSpeed > 0f) ? pushSpeed : 0f);
        float num3 = probe.DirectionX * num2;
        float num4 = probe.DirectionZ * num2;
        float y = 0f * num2;
        if (probe.SideX.Found && num3 != 0f) {
            calls.Add(MakeCall(0, in probe.SideX.Box, num3, new Vector3(num3, y, num4)));
        }
        if (probe.SideZ.Found && num4 != 0f) {
            calls.Add(MakeCall(2, in probe.SideZ.Box, num4, new Vector3(num3, y, num4)));
        }
    }

    public static void InvokeContacts(List<ContactCall> calls, ref Vector3 bodyVelocity, Action<ContactCall> callback) {
        if (calls.Count != 0) {
            Vector3 vector = bodyVelocity;
            for (int i = 0; i < calls.Count; i++) {
                bodyVelocity = calls[i].BodyVelocity;
                callback(calls[i]);
            }
            bodyVelocity = vector;
        }
    }

    private static ContactCall MakeCall(int axis, in ContactBox box, float speed, Vector3 velocity) {
        Vector3 vector = (box.Box.Min + box.Box.Max) * 0.5f;
        CellFace cellFace = CellFace.FromAxisAndDirection((int)MathF.Floor(vector.X), (int)MathF.Floor(vector.Y), (int)MathF.Floor(vector.Z), axis, 0f - speed);
        return new ContactCall {
            Axis = axis,
            BlockValue = box.BlockValue,
            Velocity = speed,
            CellFace = cellFace,
            BodyVelocity = velocity
        };
    }

    public static void FindFloor(BoundingBox box, float depth, ContactBoxQuery terrainQuery, ContactBoxQuery bodiesQuery, List<ContactBox> scratch, out ContactHit surface) {
        depth = Math.Max(0f, depth);
        BoundingBox queryBox = new BoundingBox(new Vector3(box.Min.X + 0.04f, box.Min.Y - depth, box.Min.Z + 0.04f), new Vector3(box.Max.X - 0.04f, box.Min.Y + 0.02f, box.Max.Z - 0.04f));
        ContactHit contactHit = FindFloor(queryBox, box.Min.Y, depth, terrainQuery, scratch);
        ContactHit contactHit2 = ((bodiesQuery != null) ? FindFloor(queryBox, box.Min.Y, depth, bodiesQuery, scratch) : default(ContactHit));
        if (!contactHit.Found || (contactHit2.Found && contactHit.Overlap <= contactHit2.Overlap)) {
            surface = (contactHit2.Found ? contactHit2 : default(ContactHit));
        }
        else {
            surface = contactHit;
        }
    }

    private static ContactHit FindFloor(BoundingBox queryBox, float footY, float depth, ContactBoxQuery query, List<ContactBox> scratch) {
        ContactHit result = default;
        scratch.Clear();
        query(queryBox, scratch);
        float num = 0f;
        bool flag = false;
        for (int i = 0; i < scratch.Count; i++) {
            ContactBox box = scratch[i];
            float y = box.Box.Max.Y;
            if (queryBox.Min.X < box.Box.Max.X && box.Box.Min.X < queryBox.Max.X && queryBox.Min.Z < box.Box.Max.Z && box.Box.Min.Z < queryBox.Max.Z && footY - depth <= y && y <= footY + 0.02f && box.Box.Min.Y < y) {
                float num2 = y - (footY - depth);
                if (!flag || num < num2) {
                    flag = true;
                    num = num2;
                    result.Box = box;
                }
            }
        }
        result.Overlap = num;
        result.Found = flag;
        return result;
    }

    private static ContactHit FindSide(BoundingBox box, int axis, bool positive, float smoothRise, ContactBoxQuery query, List<ContactBox> scratch) {
        ContactHit result = default;
        float num;
        if (axis != 0) {
            num = (positive ? box.Max.Z : box.Min.Z);
        }
        else {
            num = (positive ? box.Max.X : box.Min.X);
        }
        float num2 = box.Min.X + 0.04f;
        float num3 = box.Min.Y + 0.04f;
        float num4 = box.Min.Z + 0.04f;
        float num5 = box.Max.X - 0.04f;
        float num6 = box.Max.Y - 0.04f;
        float num7 = box.Max.Z - 0.04f;
        if (axis == 0) {
            num2 = num - 0.02f;
            num5 = num + 0.02f;
        }
        else {
            num4 = num - 0.02f;
            num7 = num + 0.02f;
        }
        float num8 = num - 0.02f;
        float num9 = num + 0.02f;
        scratch.Clear();
        query(new BoundingBox(new Vector3(num2, num3, num4), new Vector3(num5, num6, num7)), scratch);
        float num10 = 0f;
        bool flag = false;
        for (int i = 0; i < scratch.Count; i++) {
            ContactBox box2 = scratch[i];
            float num11 = ((box2.NoSmoothRise || !(smoothRise > 0f)) ? 0f : smoothRise);
            if (!(num3 + num11 < box2.Box.Max.Y) || !(box2.Box.Min.Y < num6)) {
                continue;
            }
            float num12;
            bool flag2;
            if (axis == 0) {
                num12 = (positive ? box2.Box.Min.X : box2.Box.Max.X);
                flag2 = num4 < box2.Box.Max.Z && box2.Box.Min.Z < num7;
            }
            else {
                num12 = (positive ? box2.Box.Min.Z : box2.Box.Max.Z);
                flag2 = num2 < box2.Box.Max.X && box2.Box.Min.X < num5;
            }
            if (flag2 && num8 <= num12 && num12 <= num9) {
                float num13 = (positive ? (num9 - num12) : (num12 - num8));
                if (!flag || num10 < num13) {
                    flag = true;
                    num10 = num13;
                    result.Box = box2;
                }
            }
        }
        result.Overlap = num10;
        result.Found = flag;
        return result;
    }

    public static void FindPushedBodies(BoundingBox box, Vector2 move, ContactBoxQuery bodiesQuery, List<ContactBox> scratch, List<PushedBody> result) {
        result.Clear();
        float num = move.LengthSquared();
        if (bodiesQuery == null || !(num > 0f) || float.IsInfinity(num)) {
            return;
        }
        for (int i = 0; i < 2; i++) {
            float num2 = ((i == 0) ? move.X : move.Y);
            if (num2 == 0f) {
                continue;
            }
            float num3;
            if (i != 0) {
                num3 = ((num2 > 0f) ? box.Max.Z : box.Min.Z);
            }
            else {
                num3 = ((num2 > 0f) ? box.Max.X : box.Min.X);
            }
            float num4 = ((i == 0) ? ((box.Min.X + box.Max.X) * 0.5f) : ((box.Min.Z + box.Max.Z) * 0.5f));
            float num5 = ((num2 > 0f) ? (num3 + 0.1f) : (num3 - 0.1f));
            float num6 = box.Min.X + 0.04f;
            float num7 = box.Min.Z + 0.04f;
            float num8 = box.Max.X - 0.04f;
            float num9 = box.Max.Y - 0.04f;
            float num10 = box.Max.Z - 0.04f;
            float num11 = box.Min.Y + 0.02f;
            if (i == 0) {
                num6 = Math.Min(num5, num4);
                num8 = Math.Max(num5, num4);
            }
            else {
                num7 = Math.Min(num5, num4);
                num10 = Math.Max(num5, num4);
            }
            scratch.Clear();
            bodiesQuery(new BoundingBox(new Vector3(num6, num11, num7), new Vector3(num8, num9, num10)), scratch);
            for (int j = 0; j < scratch.Count; j++) {
                ContactBox box2 = scratch[j];
                if (!(num11 < box2.Box.Max.Y) || !(box2.Box.Min.Y < num9)) {
                    continue;
                }
                bool num12;
                if (i != 0) {
                    if (!(num6 < box2.Box.Max.X)) {
                        continue;
                    }
                    num12 = box2.Box.Min.X < num8;
                }
                else {
                    if (!(num7 < box2.Box.Max.Z)) {
                        continue;
                    }
                    num12 = box2.Box.Min.Z < num10;
                }
                if (!num12) {
                    continue;
                }
                float num13;
                if (i != 0) {
                    num13 = ((num2 > 0f) ? box2.Box.Min.Z : box2.Box.Max.Z);
                }
                else {
                    num13 = ((num2 > 0f) ? box2.Box.Min.X : box2.Box.Max.X);
                }
                bool num14;
                if (!(num2 > 0f)) {
                    if (!(num5 <= num13)) {
                        continue;
                    }
                    num14 = num13 <= num4;
                }
                else {
                    if (!(num4 <= num13)) {
                        continue;
                    }
                    num14 = num13 <= num5;
                }
                if (num14) {
                    result.Add(new PushedBody {
                        Axis = i,
                        Box = box2
                    });
                }
            }
        }
    }

    public static float PushedVelocity(float pusherVel, float pushFactor, float pusherMass, float targetVel, float targetMass) {
        if (pusherVel != 0f && !float.IsInfinity(pusherVel) && pusherMass > 0f && targetMass > 0f && !float.IsNaN(targetVel) && !float.IsInfinity(targetVel)) {
            float num = pusherVel - targetVel;
            if ((float)Math.Sign(pusherVel) * num > 0f) {
                ComponentBody.InelasticCollision(MathUtils.Saturate(pushFactor) * num + targetVel, targetVel, pusherMass, targetMass, 0.5f, out var _, out var result2);
                return result2;
            }
        }
        return targetVel;
    }

    private static double FallDistance(double speed, double gravity, double drag) {
        double num = 1.0 - drag * speed / gravity;
        if (num <= 0.0) {
            return double.PositiveInfinity;
        }
        return (0.0 - speed) / drag - gravity / (drag * drag) * Math.Log(num);
    }

    private static bool IsFinite(Vector3 v) {
        if (!float.IsNaN(v.X) && !float.IsInfinity(v.X) && !float.IsNaN(v.Y) && !float.IsInfinity(v.Y) && !float.IsNaN(v.Z)) {
            return !float.IsInfinity(v.Z);
        }
        return false;
    }
}
