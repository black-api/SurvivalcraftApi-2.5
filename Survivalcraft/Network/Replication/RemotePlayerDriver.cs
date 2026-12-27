using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public sealed class RemotePlayerDriver {
    private struct TimedValue {
        public double Time;

        public float Value;

        public Vector3 Motion;

        public float Distance;
    }

    private readonly IRemoteBody m_body;

    private readonly List<PlayerBodyState> m_queue = new List<PlayerBodyState>(8);

    private readonly List<TimedValue> m_speedSamples = new List<TimedValue>();

    private readonly List<TimedValue> m_platformSpeeds = new List<TimedValue>();

    private readonly List<TimedValue> m_verticalVelocities = new List<TimedValue>();

    private double m_graceEnd = double.MinValue;

    private double m_stallStart = double.MinValue;

    private double m_airborneSince = double.MinValue;

    private bool m_recovered;

    private Vector3 m_target;

    private Vector3 m_lastGroundedPosition;

    private float m_apexBase;

    private float m_unwrappedYaw;

    private float m_currentYaw;

    private float m_previousYaw;

    private bool m_isStalled;

    private double m_platformTime = double.NaN;

    private float m_stallSpeed;

    private double m_nextConsume;

    private double m_lastConsumeTime;

    private double m_divergentSince;

    private double m_yawStart;

    private double m_yawEnd = double.MinValue;

    private double m_lastCorrectionTime = double.MinValue;

    private double m_impulseTime = double.MinValue;

    private float m_impulseAllowance;

    private float m_yawFrom;

    private float m_yawDelta;

    private float m_yawDuration;

    private Vector2 m_lookAngles;

    private int m_divergentStates;

    private int m_toldMountNetId;

    private bool m_hasTarget;

    private bool m_hasYaw;

    private bool m_isFrozen;

    public bool ChecksEnabled = true;

    public int StatesReceived;

    public int StatesDiscarded;

    public int StatesDropped;

    public int StatesReplaced;

    public int StatesConsumed;

    public int Stalls;

    public int Corrections;

    public int Teleports;

    public int Mounts;

    public int Dismounts;

    public int MountedStates;

    public int Jumps;

    public int JumpSounds;

    private PlayerBodyFlags m_flags;

    private float m_platformPing;

    private bool m_chaseLimited;

    private double m_chaseStarted;

    private float m_chaseDuration;

    private int m_pendingCause;

    private double m_violationWindow = double.MinValue;

    private int m_repeatViolations;

    private int m_violationCount;

    private double m_frameBase;

    private bool m_waitingInput;

    private bool m_protectedWhileFrozen;

    private bool m_resetAfterHold = true;

    private bool m_bodyUnavailable;

    private bool m_serverMoved;

    private int m_impulsePhase;

    private bool m_wasAirborne;

    private bool m_insideGrace;

    private bool m_bufferedJump;

    private bool m_countedJump;

    private bool m_playedBufferedJump;

    private float m_jumpProbe;

    private float m_lastTargetDeltaY;

    private Vector3 m_jumpOrigin;

    private double m_divergenceGraceEnd = double.MinValue;

    private double m_spawnCapEnd = double.MinValue;

    private double m_lastQueueTrimGrace = double.MinValue;

    private bool m_awaitingFirstState;

    public int StatesFastForwarded;

    public int FrameStalls;

    private bool m_jumpOriginPending;

    public int InferredJumps;

    public string m_controllerName;

    public MovementViolation LastViolation { get; private set; }

    public byte Epoch { get; private set; }

    public Vector3? Target {
        get {
            if (!m_hasTarget) {
                return null;
            }
            return m_target;
        }
    }

    public Vector3 LastGroundedPosition => m_lastGroundedPosition;

    public float ApexBase => m_apexBase;

    public int QueuedStates => m_queue.Count;

    public bool IsStalled => m_isStalled;

    public bool IsFrozen {
        get {
            return m_isFrozen;
        }
        set {
            if (value == m_isFrozen) {
                return;
            }
            m_isFrozen = value;
            if (!value) {
                if (m_protectedWhileFrozen) {
                    m_body.IsInvulnerable = false;
                    m_protectedWhileFrozen = false;
                }
                m_resetAfterHold = true;
            }
        }
    }

    private static float DownCap => 39.5f;

    public RemotePlayerDriver(IRemoteBody body) {
        m_body = body ?? throw new ArgumentNullException("body");
    }

    public static float ClampStoredInterval(float interval) {
        if (!float.IsNaN(interval) && !(interval <= 0f)) {
            return Math.Min(interval, 60f);
        }
        return 0.025f;
    }

    public static float ClampChaseInterval(float interval) {
        return MathUtils.Clamp(interval, 0.025f, 0.25f);
    }

    public static float WrapAngle(float angle) {
        if (float.IsNaN(angle) || float.IsInfinity(angle)) {
            return 0f;
        }
        double num = Math.IEEERemainder(angle, Math.PI * 2.0);
        return (float)((num <= -Math.PI) ? (num + Math.PI * 2.0) : num);
    }

    internal static void Absorb(ref PlayerBodyState current, PlayerBodyState previous) {
        current.Interval = ClampStoredInterval(current.Interval + previous.Interval);
        current.Flags |= (byte)(previous.Flags & 4);
    }

    public void OnState(in PlayerBodyState incoming, bool allow) {
        PlayerBodyState current = incoming;
        StatesReceived++;
        if (current.Epoch != Epoch || IsFrozen || !m_body.Exists || !m_body.IsAlive) {
            StatesDiscarded++;
            return;
        }
        current.Interval = ClampStoredInterval(current.Interval);
        if (!allow && m_queue.Count > 0) {
            List<PlayerBodyState> queue = m_queue;
            Absorb(ref current, queue[queue.Count - 1]);
            List<PlayerBodyState> queue2 = m_queue;
            queue2[queue2.Count - 1] = current;
            StatesReplaced++;
            return;
        }
        if (m_queue.Count >= 8) {
            PlayerBodyState current2 = m_queue[1];
            Absorb(ref current2, m_queue[0]);
            m_queue[1] = current2;
            m_queue.RemoveAt(0);
            StatesDropped++;
        }
        m_queue.Add(current);
    }

    public void OnSpawned(double now) {
        m_queue.Clear();
        m_bodyUnavailable = false;
        m_body.TakeServerMove();
        m_serverMoved = false;
        m_resetAfterHold = false;
        m_jumpOriginPending = false;
        m_pendingCause = 0;
        m_waitingInput = false;
        m_bufferedJump = false;
        m_playedBufferedJump = false;
        m_countedJump = false;
        m_bodyUnavailable = false;
        m_chaseLimited = false;
        m_lastTargetDeltaY = 0f;
        m_verticalVelocities.Clear();
        m_platformSpeeds.Clear();
        m_nextConsume = (m_lastConsumeTime = now);
        m_hasTarget = (m_hasYaw = (m_isStalled = false));
        m_divergentStates = (m_toldMountNetId = 0);
        m_stallStart = double.MinValue;
        ResetGround(now);
        m_awaitingFirstState = true;
        m_spawnCapEnd = now + 2.0;
        StartCheckGrace(now);
    }

    public void OnImpulse(double now, Vector3 impulse, float shaking) {
        float num = (impulse.Length() + Math.Max(shaking, 0f) * 0.04f) * 2f;
        if (float.IsNaN(num)) {
            num = 0f;
        }
        m_impulseAllowance = ImpulseAllowance(now) + num;
        m_impulseTime = now;
        if (m_impulsePhase == 0) {
            m_impulsePhase = 1;
        }
        StartCheckGrace(now);
    }

    private float ImpulseAllowance(double now) {
        if (m_impulseTime == double.MinValue) {
            return 0f;
        }
        if (m_impulsePhase == 2) {
            return m_impulseAllowance;
        }
        double num = 1.0 - (now - m_impulseTime) / 2.0;
        if (!(num > 0.0)) {
            return 0f;
        }
        return (float)((double)m_impulseAllowance * Math.Min(num, 1.0));
    }

    public bool IsInGrace(double now) {
        return now < m_graceEnd;
    }

    public bool IsInStallGrace(double now) {
        if (m_stallStart != double.MinValue) {
            if (!(now < m_stallStart + 0.5)) {
                if (!m_recovered) {
                    return now < m_stallStart + 3.0;
                }
                return false;
            }
            return true;
        }
        return false;
    }

    private void StartCheckGrace(double now) {
        m_graceEnd = Math.Max(m_graceEnd, now + 2.0);
        m_insideGrace = true;
    }

    private void StartStallGrace(double now, float speed) {
        if (IsInStallGrace(now)) {
            speed = Math.Max(speed, m_stallSpeed);
        }
        m_stallStart = now;
        m_recovered = false;
        m_stallSpeed = speed;
    }

    private static double SpeedWindow(float ping) {
        return (double)(float.IsNaN(ping) ? 0f : MathUtils.Clamp(ping, 0f, 10f)) + 0.2;
    }

    private static void AddSample(List<TimedValue> samples, double time, float value, int limit, bool replace) {
        TimedValue timedValue = new TimedValue {
            Time = time,
            Value = value
        };
        if (replace && samples.Count > 0) {
            if (samples[samples.Count - 1].Time >= time) {
                timedValue.Time = samples[samples.Count - 1].Time;
                samples[samples.Count - 1] = timedValue;
                return;
            }
        }
        if (samples.Count >= limit) {
            samples.RemoveAt(0);
        }
        samples.Add(timedValue);
    }

    private void SampleSpeedFactor(double now) {
        float num = m_body.SpeedFactor;
        if (float.IsNaN(num)) {
            num = 0f;
        }
        if (m_speedSamples.Count != 0) {
            List<TimedValue> speedSamples = m_speedSamples;
            if (speedSamples[speedSamples.Count - 1].Value == num) {
                goto IL_006f;
            }
        }
        AddSample(m_speedSamples, now, num, 256, replace: false);
        goto IL_006f;
        IL_006f:
        while (m_speedSamples.Count > 1 && m_speedSamples[1].Time <= now - SpeedWindow(float.MaxValue)) {
            m_speedSamples.RemoveAt(0);
        }
    }

    public float GetWindowSpeedFactor(double now, float ping) {
        double num = now - SpeedWindow(ping);
        bool flag = false;
        float num3 = default;
        for (int i = 0; i < m_speedSamples.Count; i++) {
            if (((i + 1 >= m_speedSamples.Count) ? double.MaxValue : m_speedSamples[i + 1].Time) > num) {
                float num2;
                if (flag) {
                    num2 = Math.Max(num3, m_speedSamples[i].Value);
                }
                else {
                    num2 = m_speedSamples[i].Value;
                    flag = true;
                }
                num3 = num2;
            }
        }
        if (flag) {
            return num3;
        }
        return m_body.SpeedFactor;
    }

    private void SampleMovingBlocks(double now, Vector3 motion, float speed) {
        if (!float.IsFinite(speed) || !(speed >= 0f)) {
            speed = 0f;
        }
        if (motion != Vector3.Zero || speed > 0f) {
            if (m_platformSpeeds.Count >= 1024) {
                m_platformSpeeds.RemoveAt(0);
            }
            TimedValue item = new TimedValue {
                Time = now,
                Motion = motion,
                Value = speed,
                Distance = Math.Max(motion.Length(), (float)(now - m_frameBase) * speed)
            };
            m_platformSpeeds.Add(item);
        }
        while (m_platformSpeeds.Count > 0 && m_platformSpeeds[0].Time <= now - SpeedWindow(float.MaxValue) - 0.25) {
            m_platformSpeeds.RemoveAt(0);
        }
    }

    private Vector3 MovingBlockLead(double now) {
        Vector3 zero = Vector3.Zero;
        int num = m_platformSpeeds.Count;
        while (--num >= 0) {
            TimedValue timedValue = m_platformSpeeds[num];
            if (!(timedValue.Time > now - (double)m_platformPing)) {
                break;
            }
            zero += timedValue.Motion;
        }
        return zero;
    }

    private float MovingBlockSpeed(double now) {
        float num = 0f;
        int num2 = m_platformSpeeds.Count - 1;
        while (num2 >= 0 && m_platformSpeeds[num2].Time > now - (double)m_platformPing - 0.25) {
            num = Math.Max(num, m_platformSpeeds[num2].Value);
            num2--;
        }
        return num;
    }

    private float MovingBlockAllowance(double now) {
        float num = 0f;
        int num2 = m_platformSpeeds.Count;
        while (--num2 >= 0) {
            TimedValue timedValue = m_platformSpeeds[num2];
            if (!(timedValue.Time > now - (double)m_platformPing - 0.25)) {
                break;
            }
            num += timedValue.Distance;
        }
        return num;
    }

    private void TakeYaw(float yaw) {
        float num = WrapAngle(yaw);
        if (!m_hasYaw) {
            m_hasYaw = true;
            m_unwrappedYaw = num;
            m_currentYaw = num;
        }
        else {
            m_unwrappedYaw += WrapAngle(num - m_previousYaw);
        }
        m_previousYaw = num;
    }

    private void StartYawChase(bool snap, float interval) {
        if (snap) {
            m_currentYaw = m_unwrappedYaw;
        }
        if (Math.Abs(m_unwrappedYaw - m_currentYaw) > MathF.PI * 2f) {
            m_currentYaw = m_unwrappedYaw - WrapAngle(m_unwrappedYaw - m_currentYaw);
        }
        if (Math.Abs(m_unwrappedYaw) > MathF.PI * 32f) {
            float num = (float)Math.Round(m_unwrappedYaw / (MathF.PI * 2f)) * (MathF.PI * 2f);
            m_unwrappedYaw -= num;
            m_currentYaw -= num;
        }
        m_yawFrom = m_currentYaw;
        m_yawDelta = m_unwrappedYaw - m_currentYaw;
        m_yawStart = m_frameBase;
        m_yawEnd = (snap ? m_yawStart : (Math.Max(m_yawStart, Math.Min(m_yawEnd, m_yawStart + (double)interval)) + (double)interval));
        m_yawDuration = (float)(m_yawEnd - m_yawStart);
    }

    private void UpdateYaw(double now) {
        if (m_hasYaw) {
            float yawDuration = m_yawDuration;
            double num = ((yawDuration > 0f) ? Math.Min(Math.Max((now - m_yawStart) / (double)yawDuration, 0.0), 1.0) : 1.0);
            m_currentYaw = m_yawFrom + m_yawDelta * (float)num;
            IRemoteBody body = m_body;
            float yaw = WrapAngle(m_currentYaw);
            yawDuration = m_yawDuration;
            body.SetLook(yaw, (yawDuration > 0f) ? (m_yawDelta / yawDuration) : 0f, m_lookAngles);
        }
    }

    private void SnapYaw() {
        if (m_hasYaw) {
            m_currentYaw = m_unwrappedYaw;
            m_yawDelta = 0f;
            m_yawFrom = m_currentYaw;
            m_yawEnd = m_frameBase;
            m_body.SetLook(WrapAngle(m_currentYaw), 0f, m_lookAngles);
        }
    }

    private static Vector3 CapHorizontal(Vector3 velocity, float cap) {
        float f = velocity.X + velocity.Y + velocity.Z;
        if (float.IsNaN(f) || float.IsInfinity(f)) {
            return Vector3.Zero;
        }
        float num = MathF.Sqrt(velocity.X * velocity.X + velocity.Z * velocity.Z);
        if (num > cap && num > 0f) {
            float num2 = MathUtils.Max(cap, 0f) / num;
            velocity.X *= num2;
            velocity.Z *= num2;
        }
        return velocity;
    }

    private float GetJumpSpeed(float speedFactor) {
        return m_body.JumpSpeed * (1f + (speedFactor - 1f) * 0.25f);
    }

    private bool IsCreativeFlight(PlayerBodyFlags flags) {
        if (m_body.IsCreative) {
            return (flags & PlayerBodyFlags.CreativeFly) != 0;
        }
        return false;
    }

    private void GetCaps(double now, float speedFactor, PlayerBodyFlags flags, out float horizontal, out float up) {
        if (!ChecksEnabled) {
            horizontal = (up = 25f);
            return;
        }
        if (IsCreativeFlight(flags)) {
            horizontal = m_body.CreativeFlySpeed * 1.5f + 2f;
            up = 25f;
        }
        else {
            bool isImmersed = m_body.IsImmersed;
            horizontal = m_body.BaseWalkCap * speedFactor * 1.5f + 2f + (isImmersed ? 2f : 0f);
            up = ((isImmersed || m_body.IsOnLadder) ? 25f : (GetJumpSpeed(speedFactor) * 1.5f + 2f));
        }
        if (now < m_spawnCapEnd) {
            horizontal = Math.Max(horizontal, 25f);
            up = Math.Max(up, 25f);
            return;
        }
        float num = ImpulseAllowance(now);
        horizontal = Math.Min(horizontal + num, Math.Max(horizontal, 25f));
        up = Math.Min(up + num, Math.Max(up, 25f));
        float num2 = MovingBlockSpeed(now);
        horizontal += num2;
        up += num2;
    }

    private static Vector2 WalkIntent(Vector3 move, float yaw) {
        if (move.X == 0f && move.Z == 0f) {
            return Vector2.Zero;
        }
        float num = MathF.Cos(yaw);
        float num2 = MathF.Sin(yaw);
        return new Vector2(move.X * num - move.Z * num2, (0f - move.X) * num2 - move.Z * num);
    }

    private static Vector3 DeriveMove(Vector3 velocity, float yaw, float speed) {
        float num = MathF.Cos(yaw);
        float num2 = MathF.Sin(yaw);
        Vector3 vector = new Vector3(num * velocity.X - num2 * velocity.Z, 0f, num2 * (0f - velocity.X) - velocity.Z * num);
        float num3 = vector.Length();
        if (num3 < 0.0001f) {
            return Vector3.Zero;
        }
        vector /= ((speed > 1E-06f) ? speed : num3);
        if (!(vector.LengthSquared() > 1f)) {
            return vector;
        }
        return Vector3.Normalize(vector);
    }

    private bool DeriveJump(double now, bool requested, bool flying, Vector3 velocity, float speedFactor, Vector3 position, out bool grounded, out bool rising) {
        rising = false;
        bool flag = default;
        if ((requested | flying) && position.Y > velocity.Y) {
            if (!m_body.IsAirborne) {
                flag = true;
            }
            else {
                float num = 1f + MathF.Min(15f, MathF.Abs(m_body.VerticalVelocity)) * MathF.Min(0.1f, speedFactor);
                float? num2 = m_body.FloorHeightWithin(num);
                if (num2.HasValue) {
                    rising = true;
                    m_jumpOrigin = m_body.Position;
                    m_jumpOrigin.Y = num2.GetValueOrDefault();
                    m_jumpProbe = num;
                    m_jumpOriginPending = true;
                    flag = true;
                }
            }
        }
        grounded = flag;
        m_bufferedJump = requested & !flag;
        if (!flag) {
            if (m_countedJump || !(now >= m_graceEnd) || IsCreativeFlight(m_flags) || m_body.IsImmersed || m_body.IsOnLadder || !(position.Y - m_apexBase > 0.6f)) {
                return false;
            }
            InferredJumps++;
        }
        m_countedJump = true;
        Jumps++;
        return true;
    }

    private static bool IsAudibleJump(bool jump, bool rising, float verticalSpeed, bool grounded, bool onLadder, bool requested, bool previousGrounded, bool flying) {
        if ((requested & previousGrounded) && !flying) {
            return true;
        }
        if (jump && !onLadder) {
            if (!rising) {
                return true;
            }
            if (verticalSpeed <= 0f) {
                return !grounded;
            }
        }
        return false;
    }

    private void ResetGround(double now) {
        m_lastGroundedPosition = m_body.Position;
        m_apexBase = m_body.Position.Y;
        m_airborneSince = now;
    }

    private void PruneVelocities(double now) {
        while (m_verticalVelocities.Count > 2 && now - 0.5 >= m_verticalVelocities[1].Time) {
            m_verticalVelocities.RemoveAt(0);
        }
    }

    private float AverageVerticalVelocity(double now) {
        double val = now - 0.5;
        double num = 0.0;
        double num2 = 0.0;
        int count = m_verticalVelocities.Count;
        for (int i = 1; i < count; i++) {
            TimedValue timedValue = m_verticalVelocities[i];
            double num3 = timedValue.Time - Math.Max(m_verticalVelocities[i - 1].Time, val);
            if (num3 > 0.0) {
                num += (double)timedValue.Value * num3;
                num2 += num3;
            }
        }
        if (!(num2 > 0.0)) {
            if (count != 0) {
                return m_verticalVelocities[count - 1].Value;
            }
            return 0f;
        }
        return (float)(num / num2);
    }

    private void Violate(double now, MovementViolation violation, float amount) {
        LastViolation = violation;
        if (m_pendingCause == 0) {
            m_violationCount++;
        }
        else if (violation != MovementViolation.Flying && violation != MovementViolation.Apex) {
            goto IL_003a;
        }
        m_pendingCause = (int)violation;
        goto IL_003a;
        IL_003a:
        if (!(now - m_violationWindow >= 1.0)) {
            m_repeatViolations++;
            return;
        }
        m_violationWindow = now;
        m_repeatViolations = 0;
    }

    private void CheckDivergence(double now) {
        Vector3 vector = m_body.Position - m_target;
        float num = 0f + MovingBlockAllowance(now);
        float num2 = vector.Length();
        if (!ChecksEnabled) {
            if (num2 > num + 4f) {
                m_body.PutAt(m_target, Vector3.Zero);
                SnapYaw();
            }
            return;
        }
        bool flag = IsInStallGrace(now);
        float num3 = num + 4f;
        if (flag) {
            num3 += m_stallSpeed;
        }
        RemotePlayerDriver remotePlayerDriver;
        double now2;
        int violation;
        if (num2 > num3) {
            m_divergentStates = 0;
            remotePlayerDriver = this;
            now2 = now;
            violation = 2;
            goto IL_0181;
        }
        if (vector.XZ.Length() <= num + 0.5f && Math.Abs(vector.Y) <= 1f + num) {
            if (flag) {
                m_recovered = true;
                return;
            }
            if (!(now < m_divergenceGraceEnd)) {
                m_chaseLimited = false;
            }
        }
        else {
            if (flag) {
                return;
            }
            if (!(now < m_divergenceGraceEnd) && !m_chaseLimited) {
                if (m_divergentStates++ == 0) {
                    m_divergentSince = now;
                }
                if (m_divergentStates >= 3 && now - m_divergentSince >= (double)m_platformPing + 0.25) {
                    m_divergentStates = 0;
                    remotePlayerDriver = this;
                    now2 = now;
                    violation = 1;
                    goto IL_0181;
                }
                return;
            }
        }
        m_divergentStates = 0;
        return;
        IL_0181:
        remotePlayerDriver.Violate(now2, (MovementViolation)violation, num2);
    }

    private void CheckFlight(double now, float speedFactor) {
        Vector3 position = m_body.Position;
        bool isAirborne = m_body.IsAirborne;
        AddSample(m_verticalVelocities, now, m_body.VerticalVelocity, 512, replace: true);
        PruneVelocities(now);
        bool flag = IsCreativeFlight(m_flags);
        if (m_jumpOriginPending) {
            m_jumpOriginPending = false;
            if (isAirborne) {
                m_lastGroundedPosition = m_jumpOrigin;
                m_apexBase = m_jumpOrigin.Y;
                m_airborneSince = now;
            }
        }
        if (!isAirborne) {
            m_lastGroundedPosition = position;
        }
        else if (!flag && !(MovingBlockSpeed(now) > 0f)) {
            goto IL_0128;
        }
        m_apexBase = position.Y;
        m_airborneSince = now;
        goto IL_0128;
        IL_01a5:
        m_impulsePhase = 0;
        goto IL_01ac;
        IL_0128:
        if (!isAirborne && m_wasAirborne) {
            m_countedJump = false;
        }
        m_wasAirborne = isAirborne;
        if (m_impulsePhase == 1) {
            if (isAirborne) {
                m_impulsePhase = 2;
            }
            else if (now - m_impulseTime >= 2.0) {
                goto IL_01a5;
            }
        }
        else if (m_impulsePhase == 2 && !isAirborne) {
            m_impulseTime = now;
            goto IL_01a5;
        }
        goto IL_01ac;
        IL_01ac:
        bool flag2 = IsInGrace(now);
        if (m_insideGrace && !flag2 && isAirborne) {
            m_apexBase = position.Y;
            m_airborneSince = now;
        }
        if (!flag2) {
            m_insideGrace = false;
        }
        if (m_awaitingFirstState & isAirborne) {
            m_airborneSince = now;
            m_verticalVelocities.Clear();
        }
        if (!isAirborne || flag || flag2 || m_awaitingFirstState || !ChecksEnabled) {
            return;
        }
        float num = position.Y - m_apexBase;
        float jumpSpeed = GetJumpSpeed(speedFactor);
        if (num > jumpSpeed * jumpSpeed / 20f + 1f) {
            Violate(now, MovementViolation.Apex, num);
            return;
        }
        double num2 = now - m_airborneSince;
        float num3 = (float)num2;
        if (num2 > 1.0) {
            float num4 = AverageVerticalVelocity(now);
            float num5 = Math.Max(m_body.JumpSpeed - 5f * num3, -15f);
            if (num4 > num5) {
                Violate(now, MovementViolation.Flying, num4);
            }
        }
    }

    private PlayerCorrection MakeCorrection(double now, float speedFactor, CorrectionKind kind) {
        Vector3 vector = ((kind != CorrectionKind.Correction || (uint)(m_pendingCause - 3) > 1u) ? m_body.Position : m_lastGroundedPosition);
        Vector3 velocity;
        if (kind != CorrectionKind.Dismount) {
            velocity = default;
        }
        else {
            velocity = m_body.Velocity;
            velocity.X = NetSerialization.ClampFinite(velocity.X, -50f, 50f);
            velocity.Y = NetSerialization.ClampFinite(velocity.Y, -50f, 50f);
            velocity.Z = NetSerialization.ClampFinite(velocity.Z, -50f, 50f);
        }
        Epoch++;
        Corrections++;
        if (kind == CorrectionKind.Teleport) {
            Teleports++;
        }
        m_queue.Clear();
        m_body.PutAt(vector, velocity);
        if (kind == CorrectionKind.Correction) {
            SnapYaw();
        }
        else {
            m_previousYaw = WrapAngle(m_body.Yaw);
            m_hasYaw = false;
        }
        m_lastCorrectionTime = now;
        m_lastConsumeTime = now;
        m_nextConsume = now;
        m_chaseLimited = false;
        m_hasTarget = true;
        m_waitingInput = false;
        m_isStalled = false;
        m_stallStart = double.MinValue;
        m_bufferedJump = false;
        m_lastTargetDeltaY = 0f;
        m_divergentStates = 0;
        m_pendingCause = 0;
        m_chaseStarted = now;
        m_chaseDuration = 0.05f;
        m_target = vector;
        m_divergenceGraceEnd = now + 0.2 + 0.1 + (double)NetSerialization.ClampFinite(speedFactor, 0f, 10f);
        m_apexBase = Math.Min(m_apexBase, vector.Y);
        m_airborneSince = now;
        m_verticalVelocities.Clear();
        m_awaitingFirstState = true;
        if (kind != CorrectionKind.Correction) {
            ResetGround(now);
        }
        return new PlayerCorrection {
            Kind = (byte)kind,
            Epoch = Epoch,
            Position = vector,
            Velocity = velocity,
            Yaw = m_previousYaw,
            MountNetId = 0
        };
    }

    private void Consume(double now, float speedFactor) {
        bool snap = !m_hasYaw;
        bool flag = false;
        int num = 0;
        int num2 = 0;
        float num3 = 0f;
        if (m_queue.Count == 0) {
            if (now >= m_nextConsume - 0.01) {
                m_waitingInput = true;
            }
            return;
        }
        if (m_waitingInput) {
            m_waitingInput = false;
            if (now > m_nextConsume) {
                m_nextConsume = now;
            }
        }
        PlayerBodyState playerBodyState = default;
        while (now >= m_nextConsume - 0.01 && m_queue.Count != 0) {
            playerBodyState = m_queue[0];
            m_queue.RemoveAt(0);
            num++;
            float interval = playerBodyState.Interval;
            num3 += interval;
            m_nextConsume += ClampChaseInterval(interval);
            TakeYaw(playerBodyState.Yaw);
            num2 |= playerBodyState.Flags & 4;
        }
        if (num == 0) {
            return;
        }
        bool bufferedJump = m_bufferedJump;
        m_bufferedJump = false;
        if (m_awaitingFirstState) {
            m_awaitingFirstState = false;
            m_airborneSince = now;
            m_verticalVelocities.Clear();
        }
        while (m_queue.Count > 3) {
            playerBodyState = m_queue[0];
            m_queue.RemoveAt(0);
            num3 += playerBodyState.Interval;
            num2 |= playerBodyState.Flags & 4;
            TakeYaw(playerBodyState.Yaw);
            StatesFastForwarded++;
            num++;
            flag = true;
        }
        if (flag) {
            m_nextConsume = now;
        }
        StatesConsumed += num;
        float num4 = ClampChaseInterval(num3);
        float num5 = ((!(num3 < 0.025f)) ? num3 : 0.025f);
        GetCaps(now, speedFactor, (PlayerBodyFlags)playerBodyState.Flags, out var horizontal, out var up);
        if (m_isStalled) {
            m_isStalled = false;
            StartStallGrace(now, (float)Math.Min(now - m_lastConsumeTime, 3.0) * horizontal);
        }
        else if (flag && now - m_lastQueueTrimGrace >= 3.0) {
            m_lastQueueTrimGrace = now;
            StartStallGrace(now, 0f);
        }
        m_lastConsumeTime = now;
        if (m_hasTarget && now - m_chaseStarted >= (double)m_chaseDuration - 0.01) {
            CheckDivergence(now);
        }
        Vector3 vector = m_body.Position;
        float speedFactor2;
        if (m_hasTarget) {
            vector = m_target;
            speedFactor2 = m_chaseDuration;
        }
        else {
            speedFactor2 = 0.05f;
        }
        Vector3 vector2 = playerBodyState.Position + MovingBlockLead(now);
        m_flags = (PlayerBodyFlags)playerBodyState.Flags;
        m_lookAngles = playerBodyState.LookAngles;
        StartYawChase(snap, num4);
        Vector3 velocity = vector2 - vector;
        float speed = m_body.BaseWalkCap * speedFactor * num5;
        Vector3 move = DeriveMove(velocity, m_previousYaw, speed);
        bool flag2 = (num2 & 4) != 0;
        bool flag3 = DeriveJump(now, flag2, bufferedJump, vector, speedFactor2, vector2, out var grounded, out var rising);
        bool isOnLadder = m_body.IsOnLadder;
        bool onLadder = m_playedBufferedJump & !flag2;
        m_playedBufferedJump = false;
        if (IsAudibleJump(grounded, rising, m_lastTargetDeltaY, IsCreativeFlight(m_flags), onLadder, flag2, isOnLadder, (playerBodyState.Flags & 8) != 0)) {
            bool silent = ((isOnLadder && (!grounded || rising || !m_body.FloorHeightWithin(0.02f).HasValue)) ? true : false);
            if (m_body.PlayJump((!rising) ? 0f : m_jumpProbe, silent)) {
                JumpSounds++;
            }
            m_playedBufferedJump = m_bufferedJump;
        }
        m_lastTargetDeltaY = velocity.Y;
        m_body.SetInput(move, flag3, (PlayerBodyFlags)playerBodyState.Flags);
        m_body.SetModelMove(playerBodyState.Move);
        m_body.SetContactDirection(WalkIntent(playerBodyState.Move, m_previousYaw));
        m_body.SetLandingSpeedHint(MathF.Max((0f - velocity.Y) / num5, 0f));
        float num6 = 1.01f / num4;
        if (!(velocity.XZ.Length() * num6 <= horizontal) || !(velocity.Y * num6 <= up) || !((0f - velocity.Y) * num6 <= 39.5f)) {
            m_chaseLimited = true;
        }
        Vector3 reportedVelocity = CapHorizontal(playerBodyState.Velocity, horizontal);
        m_body.SetReportedVelocity(reportedVelocity);
        m_body.Chase(vector2, num4, horizontal, up, DownCap);
        m_hasTarget = true;
        m_target = vector2;
        m_chaseStarted = now;
        m_chaseDuration = num4;
    }

    private bool UpdateMount(double now, float speedFactor, out PlayerCorrection correction) {
        int mountNetId = m_body.MountNetId;
        if (mountNetId != 0 && (!m_body.IsAlive || m_isFrozen)) {
            m_body.Detach();
            mountNetId = m_body.MountNetId;
        }
        if (mountNetId == m_toldMountNetId) {
            correction = default;
            return false;
        }
        m_toldMountNetId = mountNetId;
        if (mountNetId > 0) {
            Mounts++;
            Epoch++;
            Corrections++;
            m_queue.Clear();
            m_body.StopChase();
            m_lastConsumeTime = now;
            m_nextConsume = now;
            m_lastCorrectionTime = now;
            m_hasTarget = false;
            m_waitingInput = false;
            m_playedBufferedJump = false;
            m_chaseLimited = false;
            m_serverMoved = false;
            m_lastTargetDeltaY = 0f;
            m_isStalled = false;
            m_bufferedJump = false;
            m_divergentStates = 0;
            m_pendingCause = 0;
            correction = default;
            correction.Epoch = Epoch;
            correction.Kind = 2;
            correction.Position = m_body.Position;
            correction.Yaw = WrapAngle(m_body.Yaw);
            correction.MountNetId = mountNetId;
            return true;
        }
        Dismounts++;
        correction = MakeCorrection(now, speedFactor, CorrectionKind.Dismount);
        return true;
    }

    private void UpdateMounted(double now) {
        int count = m_queue.Count;
        if (count == 0) {
            if (!m_isStalled && now - m_lastConsumeTime >= 0.25) {
                m_body.StopChase();
                m_isStalled = true;
                Stalls++;
            }
            return;
        }
        PlayerBodyState playerBodyState;
        int num = default;
        bool flag = default;
        do {
            playerBodyState = m_queue[num];
            flag |= (playerBodyState.Flags & 4) != 0;
        }
        while (++num < count);
        StatesConsumed += count;
        MountedStates += count;
        m_queue.Clear();
        m_lastConsumeTime = now;
        m_isStalled = false;
        m_flags = (PlayerBodyFlags)playerBodyState.Flags;
        m_body.SetMountedInput(playerBodyState.Move, flag, playerBodyState.MountTurn, playerBodyState.LookAngles.Y);
    }

    /// <summary>
    ///     服务端发起的传送：把远端玩家身体放到指定位置，清空队列并递增 Epoch，立即生成 Teleport 校正（供 RemotePlayerController 下发）。
    /// </summary>
    public PlayerCorrection Teleport(double now, float ping, Vector3 position) {
        m_serverMoved = false;
        m_body.PutAt(position, Vector3.Zero);
        return MakeCorrection(now, ping, CorrectionKind.Teleport);
    }

    public bool Update(double now, float ping, out PlayerCorrection correction) {
        double platformTime = m_platformTime;
        m_frameBase = ((platformTime < now) ? Math.Max(platformTime, now - 0.25) : now);
        m_platformTime = now;
        correction = default;
        Vector3 vector = default;
        float speed = default;
        if (m_body.Exists) {
            vector = m_body.TakeMovingBlockMotion(out speed);
        }
        if (!float.IsFinite(vector.LengthSquared())) {
            vector = Vector3.Zero;
        }
        if (m_body.Exists && !m_isFrozen && UpdateMount(now, ping, out correction)) {
            return true;
        }
        if (!m_body.Exists || !m_body.IsAlive) {
            m_queue.Clear();
            if (!m_bodyUnavailable && m_body.Exists) {
                m_body.StopChase();
            }
            m_bodyUnavailable = true;
        }
        else {
            m_bodyUnavailable = false;
            if (m_body.TakeServerMove()) {
                m_serverMoved = true;
            }
            if (!m_isFrozen) {
                if (m_resetAfterHold) {
                    m_resetAfterHold = false;
                    m_nextConsume = now;
                    m_lastConsumeTime = now;
                    m_waitingInput = false;
                    m_isStalled = false;
                    m_hasYaw = false;
                    ResetGround(now);
                    m_awaitingFirstState = true;
                }
                if (m_toldMountNetId != 0) {
                    UpdateMounted(now);
                    return false;
                }
                m_platformPing = ((!float.IsNaN(ping)) ? Math.Clamp(ping, 0f, 10f) : 0f);
                SampleMovingBlocks(now, vector, speed);
                if (m_hasTarget && vector != Vector3.Zero) {
                    m_target += vector;
                    m_body.ShiftChaseTarget(vector);
                }
                if (m_serverMoved) {
                    m_serverMoved = false;
                    correction = MakeCorrection(now, ping, CorrectionKind.Teleport);
                    return true;
                }
                SampleSpeedFactor(now);
                float windowSpeedFactor = GetWindowSpeedFactor(now, ping);
                double num = now - platformTime;
                if (m_hasTarget && num > 0.10000000149011612) {
                    GetCaps(now, windowSpeedFactor, m_flags, out var horizontal, out var _);
                    StartStallGrace(now, (float)Math.Min(num - 0.10000000149011612, 3.0) * horizontal);
                    m_airborneSince += System.Math.Min(num - 0.10000000149011612, 3.0);
                    FrameStalls++;
                }
                Consume(now, windowSpeedFactor);
                if (!IsStalled && now - m_lastConsumeTime >= 0.25) {
                    m_body.StopChase();
                    m_isStalled = true;
                    m_hasTarget = false;
                    Stalls++;
                }
                if (!m_isStalled) {
                    UpdateYaw(now);
                }
                CheckFlight(now, windowSpeedFactor);
                if (!ChecksEnabled || m_pendingCause == 0 || !(now - m_lastCorrectionTime >= 0.25)) {
                    return false;
                }
                correction = MakeCorrection(now, ping, CorrectionKind.Correction);
                return true;
            }
            m_queue.Clear();
            m_body.Hold();
            if (!m_protectedWhileFrozen) {
                m_body.IsInvulnerable = true;
                m_protectedWhileFrozen = true;
            }
        }
        m_hasTarget = false;
        m_divergentStates = 0;
        m_pendingCause = 0;
        m_resetAfterHold = true;
        return false;
    }
}
