using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public sealed class ElectricDisplayLevels {
    private readonly Dictionary<Point2, Dictionary<CellFace, int>> m_chunks = new Dictionary<Point2, Dictionary<CellFace, int>>();

    private int m_count;

    public int Count => m_count;

    public ICollection<Point2> Chunks => m_chunks.Keys;

    public event Action<CellFace> Changed;

    public static Point2 GetChunk(CellFace face) {
        return new Point2(face.X >> 4, face.Z >> 4);
    }

    public void Set(CellFace face, int level) {
        level = MathUtils.Clamp(level, 0, 15);
        Point2 chunk = GetChunk(face);
        if (!m_chunks.TryGetValue(chunk, out var value)) {
            value = new Dictionary<CellFace, int>();
            m_chunks.Add(chunk, value);
        }
        if (value.TryGetValue(face, out var value2)) {
            if (value2 == level) {
                return;
            }
        }
        else {
            m_count++;
        }
        value[face] = level;
        Changed?.Invoke(face);
    }

    public void Remove(CellFace face) {
        Point2 chunk = GetChunk(face);
        if (m_chunks.TryGetValue(chunk, out var value) && value.Remove(face)) {
            m_count--;
            if (value.Count == 0) {
                m_chunks.Remove(chunk);
            }
            Changed?.Invoke(face);
        }
    }

    public bool TryGetLevel(CellFace face, out int level) {
        if (m_chunks.TryGetValue(GetChunk(face), out var value)) {
            return value.TryGetValue(face, out level);
        }
        level = 0;
        return false;
    }

    public void GetChunkFaces(Point2 chunk, List<CellFace> faces) {
        if (m_chunks.TryGetValue(chunk, out var value)) {
            faces.AddRange(value.Keys);
        }
    }
}
