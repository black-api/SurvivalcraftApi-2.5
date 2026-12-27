using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public sealed class ProjectileMirror : IDisposable {
    private readonly GameProjectileSink m_sink;

    private readonly bool[] m_knownContents;

    private readonly Action<string> m_protocolViolation;

    private readonly HashSet<int> m_ids = new HashSet<int>();

    public int Count => m_ids.Count;

    public bool HasFailed { get; private set; }

    public ProjectileMirror(GameProjectileSink sink, bool[] knownContents, Action<string> protocolViolation) {
        if (sink == null) {
            throw new ArgumentNullException("sink");
        }
        if (protocolViolation == null) {
            throw new ArgumentNullException("protocolViolation");
        }
        m_sink = sink;
        m_knownContents = knownContents;
        m_protocolViolation = protocolViolation;
    }

    public void OnAdd(ProjectileAddMessage message) {
        if (HasFailed) {
            return;
        }
        foreach (ProjectileAddEntry entry2 in message.Entries) {
            if ((uint)(entry2.NetId - 1) > 268435454u || m_ids.Contains(entry2.NetId) || m_ids.Count >= 256) {
                Fail("Invalid projectile add: " + entry2.NetId);
                break;
            }
            ProjectileAddEntry entry = entry2;
            int num = Terrain.ExtractContents(entry.Value);
            if (m_knownContents != null && (num >= m_knownContents.Length || !m_knownContents[num])) {
                entry.Value = 0;
            }
            try {
                m_sink.Add(entry);
            }
            catch (Exception ex) {
                Fail("Projectile add failed: " + ex.Message);
                break;
            }
            m_ids.Add(entry2.NetId);
        }
    }

    public void OnUpdate(ProjectileUpdateMessage message) {
        if (HasFailed) {
            return;
        }
        foreach (ProjectileUpdateEntry entry in message.Entries) {
            if (m_ids.Contains(entry.NetId)) {
                try {
                    m_sink.Update(entry);
                }
                catch (Exception ex) {
                    Fail("Projectile update failed: " + ex.Message);
                    break;
                }
            }
        }
    }

    public void OnRemove(ProjectileRemoveMessage message) {
        if (HasFailed) {
            return;
        }
        foreach (ProjectileRemoveEntry entry in message.Entries) {
            if (m_ids.Contains(entry.NetId)) {
                try {
                    m_sink.Remove(entry.NetId, (ProjectileRemoveReason)entry.Reason);
                }
                catch (Exception ex) {
                    Fail("Projectile remove failed: " + ex.Message);
                    break;
                }
                m_ids.Remove(entry.NetId);
            }
        }
    }

    public void Dispose() {
        HasFailed = true;
        try {
            int count = m_ids.Count;
            int[] array = new int[count];
            m_ids.CopyTo(array, 0, count);
            m_ids.Clear();
            for (int i = 0; i < count; i++) {
                m_sink.Remove(array[i], ProjectileRemoveReason.Removed);
            }
        }
        finally {
            m_sink?.Dispose();
        }
    }

    private void Fail(string reason) {
        HasFailed = true;
        Log.Warning($"Projectile violation from the server: {reason} (Net/Security)");
        m_protocolViolation(reason);
    }
}
