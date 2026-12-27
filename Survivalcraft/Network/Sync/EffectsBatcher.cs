using System;
using System.Collections.Generic;
using Comms;

namespace Game;

public sealed class EffectsBatcher {
    private struct PendingEffect {
        public double GameTime;

        public float DistanceSquared;

        public int ByteSize;

        public EffectEvent Event;
    }

    private readonly List<PendingEffect> m_pending = new List<PendingEffect>();

    private readonly Writer m_sizeWriter = new Writer();

    private int m_bytes;

    public void Add(double gameTime, float distanceSquared, EffectEvent ev) {
        m_sizeWriter.Length = 0;
        ev.Write(m_sizeWriter);
        int byteSize = Math.Max(m_sizeWriter.Length, m_sizeWriter.Position);
        Add(gameTime, distanceSquared, ev, byteSize);
    }

    public void Add(double gameTime, float distanceSquared, EffectEvent ev, int byteSize) {
        m_pending.Add(new PendingEffect {
            GameTime = gameTime,
            DistanceSquared = distanceSquared,
            ByteSize = byteSize,
            Event = ev
        });
        m_bytes += byteSize;
        while (m_bytes > 1200) {
            DropWorst();
        }
    }

    public void Flush(Action<EffectsMessage> send) {
        try {
            while (Pack(null) > 1200) {
                DropWorst();
            }
            Pack(send);
        }
        finally {
            m_pending.Clear();
            m_bytes = 0;
        }
    }

    public void Clear() {
        m_pending.Clear();
        m_bytes = 0;
    }

    private int Pack(Action<EffectsMessage> send) {
        int num = 0;
        int num2 = 0;
        while (num2 < m_pending.Count) {
            double gameTime = m_pending[num2].GameTime;
            int num3 = 0;
            int i;
            for (i = num2; i < m_pending.Count; i++) {
                double gameTime2 = m_pending[i].GameTime;
                int byteSize = m_pending[i].ByteSize;
                int num4 = i - num2 + 1;
                if (num4 > 128 || NetBundler.GetPackedSize(num4) + 8 + num3 + byteSize > 959 || gameTime2 - gameTime > 2.5500000000000003) {
                    break;
                }
                num3 += byteSize;
            }
            int num5 = BodySize(i - num2, num3);
            num += NetBundler.GetPackedSize(113) + num5 + NetBundler.GetPackedSize(num5) + 10;
            if (send != null) {
                EffectsMessage effectsMessage = new EffectsMessage();
                effectsMessage.BaseGameTime = gameTime;
                for (int j = num2; j < i; j++) {
                    EffectEvent item = m_pending[j].Event;
                    double value = Math.Round((m_pending[j].GameTime - gameTime) / 0.01);
                    item.TimeOffset = (byte)Math.Clamp(value, 0.0, 255.0);
                    effectsMessage.Events.Add(item);
                }
                send(effectsMessage);
            }
            num2 = i;
        }
        return num;
    }

    private static int BodySize(int count, int payloadBytes) {
        return NetBundler.GetPackedSize(count) + payloadBytes + 8;
    }

    private void DropWorst() {
        if (m_pending.Count == 0) {
            return;
        }
        int index = m_pending.Count - 1;
        for (int num = m_pending.Count - 2; num >= 0; num--) {
            byte priority = m_pending[num].Event.Priority;
            byte priority2 = m_pending[index].Event.Priority;
            if (priority < priority2 || (priority == priority2 && priority2 != 4 && m_pending[index].DistanceSquared < m_pending[num].DistanceSquared)) {
                index = num;
            }
        }
        m_bytes -= m_pending[index].ByteSize;
        m_pending.RemoveAt(index);
    }
}
