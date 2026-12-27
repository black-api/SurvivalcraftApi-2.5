namespace Game;

public sealed class ReceiveGaps {
    private readonly double[] m_ends = new double[64];

    private readonly double[] m_lengths = new double[64];

    private int m_first;

    private int m_count;

    private double m_lastTime;

    private bool m_hasTime;

    public double LastTime => m_lastTime;

    public double MaxGap {
        get {
            if (m_count <= 0) {
                return 0.0;
            }
            return m_lengths[m_first];
        }
    }

    public int Count => m_count;

    public double MaxGapAfter(double time, out double endTime) {
        for (int i = 0; i < m_count; i++)
        {
            int num = (m_first + i) % m_ends.Length;
            double num2 = m_ends[num];
            if (num2 > time) {
                endTime = num2;
                return m_lengths[num];
            }
        }
        endTime = time;
        return 0.0;
    }

    public void Add(double now) {
        if (!m_hasTime) {
            m_hasTime = true;
            m_lastTime = now;
            return;
        }
        if (now < m_lastTime) {
            now = m_lastTime;
        }
        double num = now - m_lastTime;
        m_lastTime = now;
        while (m_count > 0 && m_ends[m_first] < now - 1.0) {
            m_first = (m_first + 1) % m_ends.Length;
            m_count--;
        }
        while (m_count > 0 && m_lengths[(m_first + m_count - 1) % m_ends.Length] <= num) {
            m_count--;
        }
        if (m_count == m_ends.Length) {
            m_count--;
        }
        int num2 = (m_first + m_count) % m_ends.Length;
        m_ends[num2] = now;
        m_lengths[num2] = num;
        m_count++;
    }
}
