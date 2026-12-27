using System;
using System.Collections.Generic;
using GameEntitySystem;

namespace Game;

public class GamePickableSink : IPickableSink {
    private readonly SubsystemPickables m_subsystemPickables;

    private readonly Dictionary<int, Pickable> m_pickables = new Dictionary<int, Pickable>();

    public int Count => m_pickables.Count;

    public GamePickableSink(Project project) {
        if (project == null) {
            throw new ArgumentNullException("project");
        }
        m_subsystemPickables = project.FindSubsystem<SubsystemPickables>(throwOnError: true);
    }

    public void Add(int netId, ref PickableAddEntry entry) {
        if (m_pickables.ContainsKey(netId)) {
            throw new InvalidOperationException("Pickable " + netId + " added twice.");
        }
        Pickable value = m_subsystemPickables.AddNetworkPickable(entry);
        m_pickables.Add(netId, value);
    }

    public void Update(int netId, ref PickableUpdateEntry entry) {
        if (!m_pickables.TryGetValue(netId, out var value)) {
            throw new InvalidOperationException("Update of pickable " + netId + ", which is not present.");
        }
        m_subsystemPickables.UpdateNetworkPickable(value, entry);
    }

    public void Remove(int netId, PickableRemoveReason reason, int pickerNetId) {
        if (!m_pickables.TryGetValue(netId, out var value)) {
            throw new InvalidOperationException("Removal of pickable " + netId + ", which is not present.");
        }
        m_pickables.Remove(netId);
        m_subsystemPickables.RemoveNetworkPickable(value, (byte)reason);
    }
}
