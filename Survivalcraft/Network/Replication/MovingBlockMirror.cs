using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public sealed class MovingBlockMirror : IDisposable {
    private readonly GameMovingBlockSink m_sink;

    private readonly Dictionary<int, IMovingBlockSet> m_sets = new Dictionary<int, IMovingBlockSet>();

    public MovingBlockMirror(GameMovingBlockSink sink) {
        m_sink = sink;
    }

    public void OnAdd(MovingBlockSetAddMessage message) {
        if (m_sets.Count < 64 && !m_sets.ContainsKey(message.NetId) && message.IsValid()) {
            IMovingBlockSet movingBlockSet = m_sink.Add(message);
            if (movingBlockSet != null) {
                m_sets.Add(message.NetId, movingBlockSet);
            }
        }
    }

    public void OnChange(MovingBlockSetChangeMessage message) {
        if (!m_sets.TryGetValue(message.NetId, out var value) || !MovingBlockSetChangeMessage.IsValidOffset(message.Offset)) {
            return;
        }
        if (Terrain.ExtractContents(message.Value) != 0) {
            int num = 1;
            Point3 point = message.Offset;
            Point3 point2 = message.Offset;
            List<MovingBlock> blocks = value.Blocks;
            for (int i = 0; i < blocks.Count; i++) {
                Point3 offset = blocks[i].Offset;
                if (offset != message.Offset) {
                    num++;
                    point = Point3.Min(point, offset);
                    point2 = Point3.Max(point2, offset);
                }
            }
            if (num > 512 || !MovingBlockSetAddMessage.FitsGeometry(point, point2)) {
                return;
            }
        }
        m_sink.Change(value, message.Offset, message.Value);
    }

    public void OnRemove(MovingBlockSetRemoveMessage message) {
        if (m_sets.TryGetValue(message.NetId, out var value) && NetSerialization.IsReadablePosition(message.Position)) {
            m_sets.Remove(message.NetId);
            m_sink.Remove(value, message.Position);
        }
    }

    public void Dispose() {
        foreach (IMovingBlockSet value in m_sets.Values) {
            m_sink.Clear(value);
        }
        m_sets.Clear();
    }
}
