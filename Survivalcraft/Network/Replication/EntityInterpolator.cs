using System;
using Engine;

namespace Game;

public sealed class EntityInterpolator {
    private struct Entry {
        public double Time;

        public EntityPose State;
    }

    private const float TurnDirectionOrder = 0.5f;

    private readonly Entry[] m_entries = new Entry[24];

    private int m_count;

    public int Count => m_count;

    public double NewestTime {
        get {
            if (m_count <= 0) {
                return double.NaN;
            }
            return m_entries[m_count - 1].Time;
        }
    }

    public double OldestTime {
        get {
            if (m_count <= 0) {
                return double.NaN;
            }
            return m_entries[0].Time;
        }
    }

    public int Jumps { get; set; }

    public void Clear() {
        m_count = 0;
    }

    public void Add(double time, in EntityPose state) {
        if (double.IsNaN(time) || double.IsInfinity(time)) {
            return;
        }
        if (m_count == 0 || m_entries[m_count - 1].Time < time) {
            if (m_count > 0) {
                ref Entry reference = ref m_entries[m_count - 1];
                float num = (float)(time - reference.Time);
                Vector3 v = reference.State.Position + reference.State.Velocity * num;
                if ((state.Flags & 0x20) != 0 || !(Vector3.Distance(v, state.Position) <= 4f)) {
                    m_count = 0;
                    Jumps++;
                }
            }
            if (m_count == m_entries.Length) {
                RemoveOldest();
            }
            m_entries[m_count++] = new Entry {
                Time = time,
                State = state
            };
        }
        else {
            int num2 = m_count - 1;
            while (num2 >= 0 && m_entries[num2].Time > time) {
                num2--;
            }
            if (num2 > 0 && m_entries[num2].Time == time) {
                return;
            }
            int num3 = num2 + 1;
            if (m_count == m_entries.Length) {
                if (num3 == 0) {
                    return;
                }
                RemoveOldest();
                num3--;
            }
            Array.Copy(m_entries, num3, m_entries, num3 + 1, m_count - num3);
            m_entries[num3] = new Entry {
                Time = time,
                State = state
            };
            m_count++;
        }
        double num4 = m_entries[m_count - 1].Time - 1.0;
        int i = 0;
        for (int num5 = m_count - 1; i < num5 && m_entries[i].Time < num4; i++) {
        }
        if (i > 0) {
            Array.Copy(m_entries, i, m_entries, 0, m_count - i);
            m_count -= i;
        }
    }

    public bool Sample(double time, out EntityPose state) {
        if (m_count == 0) {
            state = default;
            return false;
        }
        if (!(time > m_entries[0].Time)) {
            state = m_entries[0].State;
            return true;
        }
        if (time >= m_entries[m_count - 1].Time) {
            state = m_entries[m_count - 1].State;
            double num = Math.Min(time - m_entries[m_count - 1].Time, 0.25);
            state.Position += state.Velocity * (float)num;
            return true;
        }
        int i;
        for (i = 0; m_entries[i + 1].Time <= time; i++) {
        }
        Entry entry = m_entries[i];
        Entry entry2 = m_entries[i + 1];
        float t = (float)((time - entry.Time) / (entry2.Time - entry.Time));
        state = Lerp(in entry.State, in entry2.State, t);
        return true;
    }

    private static EntityPose Lerp(in EntityPose a, in EntityPose b, float t) {
        float pokingPhase = LerpPokingPhase(a.PokingPhase, b.PokingPhase, t);
        float num = MathUtils.NormalizeAngle(b.Yaw - a.Yaw);
        int num2 = TurnDirection(a.LastTurnOrderX, b.LastTurnOrderX);
        if (num2 != 0 && (float)num2 * num < -MathF.PI / 2f) {
            num += (float)num2 * 2f * MathF.PI;
        }
        float yaw = MathUtils.NormalizeAngle(a.Yaw + num * t);
        byte flags = (byte)((a.Flags & 0xEF) | ((a.Flags | b.Flags) & 0x10));
        return new EntityPose {
            Position = Vector3.Lerp(a.Position, b.Position, t),
            Yaw = yaw,
            Velocity = Vector3.Lerp(a.Velocity, b.Velocity, t),
            LookAngles = Vector2.Lerp(a.LookAngles, b.LookAngles, t),
            LastWalkOrder = Vector2.Lerp(a.LastWalkOrder, b.LastWalkOrder, t),
            LastTurnOrderX = (b.LastTurnOrderX - a.LastTurnOrderX) * t + a.LastTurnOrderX,
            CrouchFactor = (b.CrouchFactor - a.CrouchFactor) * t + a.CrouchFactor,
            PokingPhase = pokingPhase,
            Flags = flags
        };
    }

    private static float LerpPokingPhase(float a, float b, float t) {
        if (a <= b) {
            return (b - a) * t + a;
        }
        float num = (b + 1f - a) * t + a;
        if (!(num >= 1f)) {
            return num;
        }
        return num - 1f;
    }

    public static int TurnDirection(float a, float b) {
        if (a <= -0.5f && b <= -0.5f) {
            return 1;
        }
        if (a >= 0.5f && b >= 0.5f) {
            return -1;
        }
        return 0;
    }

    private void RemoveOldest() {
        Array.Copy(m_entries, 1, m_entries, 0, m_count - 1);
        m_count--;
    }
}
