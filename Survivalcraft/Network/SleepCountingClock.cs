using System;
using Comms;

namespace Game;

internal sealed class SleepCountingClock {
    private readonly Func<double> m_monotonic;

    private readonly Func<double> m_wall;

    private readonly object m_lock = new object();

    private bool m_hasReading;

    private double m_lastMonotonic;

    private double m_lastWall;

    private double m_time;

    public static bool CountsDeepSleep => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

    public SleepCountingClock(Func<double> monotonic, Func<double> wall) {
        if (monotonic == null) {
            throw new ArgumentNullException("monotonic");
        }
        if (wall == null) {
            throw new ArgumentNullException("wall");
        }
        m_monotonic = monotonic;
        m_wall = wall;
    }

    public static Func<double> CreateDefault() {
        return CreateBackgroundClock(CountsDeepSleep, Comm.GetTime, () => (double)DateTime.UtcNow.Ticks / 10000000.0);
    }

    public static Func<double> CreateBackgroundClock(bool countsDeepSleep, Func<double> monotonic, Func<double> wall) {
        if (monotonic == null) {
            throw new ArgumentNullException("monotonic");
        }
        if (countsDeepSleep) {
            return new SleepCountingClock(monotonic, wall).GetTime;
        }
        return monotonic;
    }

    public double GetTime() {
        lock (m_lock) {
            double num = m_monotonic();
            double num2 = m_wall();
            if (!m_hasReading) {
                m_hasReading = true;
                m_time = num;
            }
            else {
                double num3 = Math.Max(num - m_lastMonotonic, num2 - m_lastWall);
                if (num3 > 0.0) {
                    m_time += num3;
                }
            }
            m_lastMonotonic = num;
            m_lastWall = num2;
            return m_time;
        }
    }
}
