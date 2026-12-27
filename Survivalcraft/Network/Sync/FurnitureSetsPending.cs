using System.Collections.Generic;
using Engine;

namespace Game;

public sealed class FurnitureSetsPending {
    private readonly ClientActions m_actions;

    private int m_createCount = -1;

    private int m_createSeq;

    private int m_moveIndex = -1;

    private string m_moveName;

    public bool IsCreatePending => m_createCount >= 0;

    public FurnitureSetsPending(ClientActions actions) {
        m_actions = actions;
    }

    public void CreateSent(int count) {
        m_createCount = count;
        m_createSeq = ((m_actions != null) ? m_actions.LastSeq : 0);
    }

    public void MoveSent(int index, string name) {
        m_moveIndex = index;
        m_moveName = name;
    }

    public FurnitureSet OnTableChanged(IReadOnlyList<FurnitureSet> sets, FurnitureSet current) {
        if (m_createCount >= 0 && sets.Count > m_createCount) {
            current = sets[sets.Count - 1];
        }
        if (m_moveIndex >= 0 && m_moveIndex < sets.Count && sets[m_moveIndex].Name == m_moveName) {
            current = sets[m_moveIndex];
        }
        m_createCount = -1;
        m_moveIndex = -1;
        m_moveName = null;
        return current;
    }

    public void Update() {
        if (m_createCount >= 0 && m_actions != null && !m_actions.IsPending(m_createSeq)) {
            m_createCount = -1;
        }
    }

    public FurnitureSet OnTableChanged(ReadOnlyList<FurnitureSet> sets, FurnitureSet selected) {
        return OnTableChanged((IReadOnlyList<FurnitureSet>)sets, selected);
    }
}
