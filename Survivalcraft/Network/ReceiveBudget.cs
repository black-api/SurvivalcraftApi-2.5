using System;

namespace Game;

public sealed class ReceiveBudget {
    private readonly double m_perSecond;

    private readonly double m_capacity;

    private double m_tokens;

    private double m_time;

    public ReceiveBudget(double perSecond, double capacity) {
        m_perSecond = perSecond;
        m_capacity = capacity;
        Reset();
    }

    public static ReceiveBudget PerTick(int perTick, int burstTicks) {
        return new ReceiveBudget((double)perTick * 20.0, perTick * burstTicks);
    }

    public void Reset() {
        m_tokens = m_capacity;
        m_time = double.NaN;
    }

    public double Available(double now) {
        if (double.IsNaN(m_time) || now > m_time) {
            if (!double.IsNaN(m_time)) {
                m_tokens = Math.Min(m_capacity, m_tokens + (now - m_time) * m_perSecond);
            }
            m_time = now;
        }
        return m_tokens;
    }

    public void Spend(double amount) {
        m_tokens = Math.Max(0.0, m_tokens - amount);
    }

    public bool TryTake(double time) {
        if (Available(time) < 1.0) {
            return false;
        }
        m_tokens--;
        return true;
    }
}
