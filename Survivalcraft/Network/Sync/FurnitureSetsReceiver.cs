using System;
using System.Collections.Generic;

namespace Game;

public sealed class FurnitureSetsReceiver {
    private readonly Action<List<FurnitureSetRecord>> m_apply;

    private readonly Action<string> m_violation;

    private readonly List<FurnitureSetRecord> m_sets = new List<FurnitureSetRecord>();

    private int m_nextPart;

    private int m_partsCount;

    public long TablesApplied { get; private set; }

    public bool IsIncomplete => m_nextPart > 0;

    public FurnitureSetsReceiver(Action<List<FurnitureSetRecord>> apply, Action<string> violation) {
        if (apply == null) {
            throw new ArgumentNullException("apply");
        }
        if (violation == null) {
            throw new ArgumentNullException("violation");
        }
        m_apply = apply;
        m_violation = violation;
    }

    public void Handle(FurnitureSetsMessage message) {
        if (message == null) {
            throw new ArgumentNullException("message");
        }
        if (message.PartIndex != m_nextPart || (m_nextPart > 0 && message.PartsCount != m_partsCount)) {
            string text = ((m_nextPart > 0) ? (" of " + m_partsCount) : string.Empty);
            Fail($"Furniture sets part {message.PartIndex} of {message.PartsCount}, expected part {m_nextPart}{text}");
            return;
        }
        if (m_nextPart == 0) {
            m_partsCount = message.PartsCount;
            m_sets.Clear();
        }
        m_sets.AddRange(message.Sets);
        string text2 = FurnitureSetRecord.CheckTable(m_sets);
        if (text2 != null) {
            Fail("Furniture sets: " + text2);
            return;
        }
        m_nextPart++;
        if (m_nextPart >= m_partsCount) {
            List<FurnitureSetRecord> obj = new List<FurnitureSetRecord>(m_sets);
            m_sets.Clear();
            m_nextPart = 0;
            TablesApplied++;
            m_apply(obj);
        }
    }

    private void Fail(string reason) {
        m_sets.Clear();
        m_nextPart = 0;
        m_violation(reason);
    }
}
