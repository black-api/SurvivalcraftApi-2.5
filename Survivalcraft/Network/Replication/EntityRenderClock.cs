using System;
using Engine;

namespace Game;

public sealed class EntityRenderClock {
    private bool m_started;

    public double Latency { get; private set; }

    public double Update(double serverTime, double rtt, double dt) {
        double num = ((double.IsNaN(rtt) || double.IsInfinity(rtt) || rtt < 0.0) ? 0.0 : (rtt * 0.5));
        if (!m_started) {
            Latency = num;
            m_started = true;
        }
        else {
            double num2 = Math.Max(0.0, double.IsNaN(dt) ? 0.0 : dt) * 0.1;
            Latency += MathUtils.Clamp(num - Latency, 0.0 - num2, num2);
        }
        return serverTime - Latency - 0.1;
    }

    public void Reset() {
        m_started = false;
        Latency = 0.0;
    }
}
