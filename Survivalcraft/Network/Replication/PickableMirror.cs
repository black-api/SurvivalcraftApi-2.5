using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public sealed class PickableMirror {
    private readonly GamePickableSink m_sink;

    private readonly bool[] m_knownContents;

    private readonly Action<string> m_protocolViolation;

    private readonly HashSet<int> m_netIds;

    public int IgnoredUpdates;

    public int IgnoredRemoves;

    public int UnknownContentsCount;

    private bool m_failed;

    public int Count => m_netIds.Count;

    public bool HasFailed => m_failed;

    public string FailureDetail { get; private set; }

    public PickableMirror(GamePickableSink sink, bool[] knownContents, Action<string> protocolViolation) {
        m_netIds = new HashSet<int>();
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

    public bool Contains(int netId) {
        return m_netIds.Contains(netId);
    }

    public void OnAdd(PickableAddMessage message) {
        if (m_failed || message == null) {
            return;
        }
        for (int i = 0; i < message.Entries.Count; i++) {
            PickableAddEntry entry = message.Entries[i];
            if ((uint)(entry.NetId - 1) > 268435454u) {
                Violation($"Pickable add NetId {entry.NetId} outside 1..{268435455}");
                break;
            }
            if (m_netIds.Contains(entry.NetId)) {
                Violation($"Pickable add of NetId {entry.NetId}, already present");
                break;
            }
            if (m_netIds.Count >= 1024) {
                Violation($"More than {1024} pickables (add of NetId {entry.NetId})");
                break;
            }
            if ((uint)(entry.Count - 1) > 9998u) {
                Violation($"Pickable add of NetId {entry.NetId} with count {entry.Count}");
                break;
            }
            int num = entry.Value & 0x3FF;
            if (m_knownContents != null && ((uint)num >= (uint)m_knownContents.Length || !m_knownContents[num])) {
                UnknownContentsCount++;
                entry.Value = 0;
            }
            try {
                m_sink.Add(entry.NetId, ref entry);
            }
            catch (Exception ex) {
                Violation($"Pickable add of NetId {entry.NetId} failed: {ex.Message}");
                break;
            }
            m_netIds.Add(entry.NetId);
        }
    }

    public void OnUpdate(PickableUpdateMessage message) {
        if (m_failed || message == null) {
            return;
        }
        for (int i = 0; i < message.Entries.Count; i++) {
            PickableUpdateEntry entry = message.Entries[i];
            if (!m_netIds.Contains(entry.NetId)) {
                IgnoredUpdates++;
                continue;
            }
            string text = PickableUpdateMessage.CheckMask((PickableUpdateMask)entry.Mask);
            if (text == null && (entry.Mask & 4) != 0 && (uint)(entry.Count - 1) > 9998u) {
                text = "count " + entry.Count;
            }
            if (text != null) {
                Violation($"Pickable update of NetId {entry.NetId}: {text}");
                break;
            }
            try {
                m_sink.Update(entry.NetId, ref entry);
            }
            catch (Exception ex) {
                Violation($"Pickable update of NetId {entry.NetId} failed: {ex.Message}");
                break;
            }
        }
    }

    public void OnRemove(PickableRemoveMessage message) {
        if (m_failed || message == null) {
            return;
        }
        foreach (PickableRemoveEntry entry in message.Entries) {
            if (!m_netIds.Remove(entry.NetId)) {
                IgnoredRemoves++;
                continue;
            }
            try {
                m_sink.Remove(entry.NetId, (PickableRemoveReason)entry.Reason, entry.PickerNetId);
            }
            catch (Exception ex) {
                Violation($"Pickable remove of NetId {entry.NetId} failed: {ex.Message}");
                break;
            }
        }
    }

    private void Violation(string detail) {
        if (!m_failed) {
            m_failed = true;
            FailureDetail = detail;
            Log.Warning($"Pickable violation from the server: {detail} (Net/Security)");
            m_protocolViolation(detail);
        }
    }
}
