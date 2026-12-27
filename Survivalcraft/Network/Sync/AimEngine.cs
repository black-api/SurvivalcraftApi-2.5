using System;
using Engine;

namespace Game;

public sealed class AimEngine {
    private int m_startSeq;

    private double m_startTime;

    private double m_limit;

    private Vector3 m_direction;

    private int m_frames;

    public long RaysApplied;

    public long RaysDropped;

    public bool IsAiming => m_startSeq != 0;

    public int StartSeq => m_startSeq;

    public double StartTime => m_startTime;

    public double Limit => m_limit;

    public Vector3 Direction => m_direction;

    public int Frames => m_frames;

    public void Start(int startSeq, Vector3 direction, double startTime, double limit) {
        if (startSeq < 1) {
            throw new ArgumentOutOfRangeException("seq");
        }
        if (!IsDirection(direction)) {
            throw new ArgumentException("Aim direction " + direction.ToString() + " is not a direction.");
        }
        m_startSeq = startSeq;
        m_startTime = startTime;
        m_limit = limit;
        m_direction = direction;
        m_frames = 0;
    }

    public bool OnRay(int startSeq, Vector3 direction) {
        if (m_startSeq != 0 && startSeq == m_startSeq && IsDirection(direction)) {
            m_direction = direction;
            RaysApplied++;
            return true;
        }
        RaysDropped++;
        return false;
    }

    public void SetDirection(Vector3 direction) {
        if (m_startSeq != 0 && IsDirection(direction)) {
            m_direction = direction;
        }
    }

    public void CountFrame() {
        if (m_startSeq != 0) {
            m_frames++;
        }
    }

    public bool IsOverLimit(double time) {
        if (m_startSeq != 0) {
            return !(time - m_startTime < m_limit);
        }
        return false;
    }

    public void End() {
        m_startSeq = 0;
        m_frames = 0;
    }

    public static bool IsDirection(Vector3 direction) {
        float num = direction.Length();
        if (num > 0f) {
            return !float.IsInfinity(num);
        }
        return false;
    }
}
