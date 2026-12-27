namespace Game;

public sealed class UpdateGapWatch {
    public const double WarningSeconds = 1.0;

    private bool m_isWatching;

    private bool m_hasWarned;

    private int m_updatesCount;

    private double m_updateTime;

    public bool Observe(bool attached, bool foreground, int updatesCount, double time) {
        if (!attached || !foreground) {
            m_isWatching = false;
            return false;
        }
        if (!m_isWatching || updatesCount != m_updatesCount) {
            m_isWatching = true;
            m_hasWarned = false;
            m_updatesCount = updatesCount;
            m_updateTime = time;
            return false;
        }
        if (m_hasWarned || time - m_updateTime <= 1.0) {
            return false;
        }
        m_hasWarned = true;
        return true;
    }

    public bool Observe(double now, bool isActive, bool hasPending, int updatesCount) {
        return Observe(isActive, hasPending, updatesCount, now);
    }

    public double GapTime(double now) {
        if (!m_isWatching) {
            return 0.0;
        }
        return now - m_updateTime;
    }
}
