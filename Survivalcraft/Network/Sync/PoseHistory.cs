using System;
using Engine;

namespace Game;

public sealed class PoseHistory {
    private readonly double[] m_times = new double[24];

    private readonly Vector3[] m_positions = new Vector3[24];

    private readonly bool[] m_snaps = new bool[24];

    private int m_newest = -1;

    private int m_count;

    public int Count => m_count;

    public void Add(double time, Vector3 position, bool snap) {
        if (m_count > 0 && !(time > m_times[m_newest])) {
            m_positions[m_newest] = position;
            m_snaps[m_newest] |= snap;
            return;
        }
        m_newest = (m_newest + 1) % m_times.Length;
        m_times[m_newest] = time;
        m_positions[m_newest] = position;
        m_snaps[m_newest] = snap;
        if (m_count < m_times.Length) {
            m_count++;
        }
    }

    public void Get(int ageIndex, out double time, out Vector3 position, out bool snap) {
        if (ageIndex < 0 || ageIndex >= m_count) {
            throw new ArgumentOutOfRangeException("age");
        }
        int num = (m_newest - ageIndex + m_times.Length) % m_times.Length;
        time = m_times[num];
        position = m_positions[num];
        snap = m_snaps[num];
    }
}
