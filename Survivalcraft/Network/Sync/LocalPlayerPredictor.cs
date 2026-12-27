using System;
using Engine;

namespace Game;

public sealed class LocalPlayerPredictor {
    private const double DefaultSendPeriod = 0.05;

    private const double SmoothDuration = 0.15;

    private readonly GameLocalBody m_body;

    private bool m_hasTime;

    private double m_lastTime;

    private double m_accumulator = 0.05;

    private bool m_hasSent;

    private double m_lastSendTime;

    private bool m_jumpLatched;

    private Vector3 m_smoothOffset;

    private double m_smoothRemaining;

    private int m_mountNetId;

    public int StatesTaken;

    public int Snaps;

    public int Smooths;

    public int Impulses;

    public int Mounts;

    public int Dismounts;

    public byte Epoch { get; set; }

    public int MountNetId => m_mountNetId;

    public bool IsSmoothing => m_smoothRemaining > 0.0;

    public static double SendPeriod => 0.05;

    public LocalPlayerPredictor(GameLocalBody body) {
        m_body = body ?? throw new ArgumentNullException("body");
    }

    public bool TryTakeState(double time, out PlayerBodyState state) {
        state = default;
        double num = (m_hasTime ? Math.Max(0.0, time - m_lastTime) : 0.0);
        m_hasTime = true;
        m_lastTime = time;
        if (m_body.Player == null || !m_body.IsAlive) {
            m_jumpLatched = false;
            m_accumulator = 0.05;
            return false;
        }
        m_body.GetState(out var state2);
        if ((state2.Flags & 4) != 0) {
            m_jumpLatched = true;
        }
        m_accumulator += num;
        if (!(m_accumulator + 1E-09 < 0.05)) {
            m_accumulator = Math.Min(m_accumulator - 0.05, 0.05);
            state = state2;
            state.Epoch = Epoch;
            state.Interval = (m_hasSent ? ((float)(time - m_lastSendTime)) : 0.05f);
            state.Flags = (byte)((state.Flags & -5) | (m_jumpLatched ? 4 : 0));
            m_hasSent = true;
            m_jumpLatched = false;
            m_lastSendTime = time;
            StatesTaken++;
            return true;
        }
        return false;
    }

    public bool OnCorrection(in PlayerCorrection message) {
        Epoch = message.Epoch;
        m_jumpLatched = false;
        m_smoothOffset = Vector3.Zero;
        m_smoothRemaining = 0.0;
        if (message.Kind == 2) {
            Mounts++;
            m_mountNetId = message.MountNetId;
            TryMount();
            return false;
        }
        if (message.Kind == 3) {
            Dismounts++;
        }
        if (m_mountNetId != 0 || message.Kind == 3) {
            m_mountNetId = 0;
            if (m_body.Player != null) {
                m_body.Dismount();
            }
        }
        if (m_body.Player != null) {
            m_body.GetState(out var state);
            Vector3 smoothOffset = message.Position - state.Position;
            if (smoothOffset.Length() >= 2f || (message.Kind != 0 && message.Kind != 3)) {
                m_body.Snap(message.Position, message.Velocity, message.Yaw);
                m_smoothOffset = Vector3.Zero;
                m_smoothRemaining = 0.0;
                Snaps++;
                return true;
            }
            if (message.Kind == 3) {
                m_body.Snap(state.Position, message.Velocity, message.Yaw);
            }
            else {
                GameLocalBody body = m_body;
                Vector3 velocity = message.Velocity;
                ComponentPlayer player = body.Player;
                if (player != null) {
                    player.ComponentBody.Velocity = velocity;
                }
            }
            m_smoothOffset = smoothOffset;
            m_smoothRemaining = 0.2;
            Smooths++;
        }
        return false;
    }

    public void OnImpulse(Vector3 impulse, float shaking, float maxFallVelocity) {
        Impulses++;
        if (m_body.Player != null) {
            m_body.ApplyImpulse(impulse, shaking, maxFallVelocity);
        }
    }

    public void Update(float dt) {
        TryMount();
        if (!(m_smoothRemaining <= 0.0) && !(dt <= 0f)) {
            if (m_body.Player == null) {
                m_smoothRemaining = 0.0;
                return;
            }
            double num = Math.Min(dt, m_smoothRemaining);
            m_smoothRemaining -= num;
            float num2 = (float)(num / 0.2);
            Vector3 delta = m_smoothOffset * num2;
            m_body.DirectMove(delta);
        }
    }

    private void TryMount() {
        if (m_mountNetId != 0 && m_body.Player != null && !m_body.IsRiding(m_mountNetId)) {
            m_body.Mount(m_mountNetId);
        }
    }

    public void Reset() {
        m_mountNetId = 0;
        m_hasTime = false;
        m_accumulator = 0.05;
        m_hasSent = false;
        m_jumpLatched = false;
        m_smoothOffset = Vector3.Zero;
        m_smoothRemaining = 0.0;
    }
}
