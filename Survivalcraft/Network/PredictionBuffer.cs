using System;
using System.Collections.Generic;

namespace Game;

public sealed class PredictionBuffer<TKey, TValue> {
    private struct Entry {
        public TValue Value;

        public int Seq;
    }

    private readonly Dictionary<TKey, Entry> m_entries = new Dictionary<TKey, Entry>();

    private readonly List<TKey> m_released = new List<TKey>();

    public int Count => m_entries.Count;

    public int MaxSeq {
        get {
            int num = 0;
            foreach (Entry value in m_entries.Values) {
                num = Math.Max(num, value.Seq);
            }
            return num;
        }
    }

    public void Predict(int seq, TKey key, TValue value) {
        if (m_entries.TryGetValue(key, out var value2)) {
            if (seq > value2.Seq) {
                value2.Seq = seq;
                m_entries[key] = value2;
            }
        }
        else {
            m_entries.Add(key, new Entry {
                Value = value,
                Seq = seq
            });
        }
    }

    public bool IsPredicted(TKey key) {
        return m_entries.ContainsKey(key);
    }

    public bool TryGet(TKey key, out TValue value, out int seq) {
        if (m_entries.TryGetValue(key, out var value2)) {
            value = value2.Value;
            seq = value2.Seq;
            return true;
        }
        value = default;
        seq = 0;
        return false;
    }

    public bool TryDeferServerValue(TKey key, TValue value) {
        if (m_entries.TryGetValue(key, out var value2)) {
            value2.Value = value;
            m_entries[key] = value2;
            return true;
        }
        return false;
    }

    public void Resolve(int ackSeq, Action<TKey, TValue> onRelease) {
        m_released.Clear();
        foreach (KeyValuePair<TKey, Entry> entry in m_entries) {
            if (entry.Value.Seq <= ackSeq) {
                m_released.Add(entry.Key);
            }
        }
        foreach (TKey item in m_released) {
            TValue value = m_entries[item].Value;
            m_entries.Remove(item);
            onRelease?.Invoke(item, value);
        }
        m_released.Clear();
    }

    public void ResolveExact(int seq, Action<TKey, TValue> onRelease) {
        m_released.Clear();
        foreach (KeyValuePair<TKey, Entry> entry in m_entries) {
            if (entry.Value.Seq == seq) {
                m_released.Add(entry.Key);
            }
        }
        foreach (TKey item in m_released) {
            TValue value = m_entries[item].Value;
            m_entries.Remove(item);
            onRelease?.Invoke(item, value);
        }
        m_released.Clear();
    }

    public void Retag(int oldSeq, int newSeq) {
        m_released.Clear();
        foreach (KeyValuePair<TKey, Entry> entry in m_entries) {
            if (entry.Value.Seq == oldSeq) {
                m_released.Add(entry.Key);
            }
        }
        foreach (TKey item in m_released) {
            Entry value = m_entries[item];
            value.Seq = newSeq;
            m_entries[item] = value;
        }
        m_released.Clear();
    }

    public void Drop(Func<TKey, bool> predicate) {
        if (predicate == null) {
            throw new ArgumentNullException("predicate");
        }
        m_released.Clear();
        foreach (TKey key in m_entries.Keys) {
            if (predicate(key)) {
                m_released.Add(key);
            }
        }
        foreach (TKey item in m_released) {
            m_entries.Remove(item);
        }
        m_released.Clear();
    }

    public void Clear() {
        m_entries.Clear();
    }
}
