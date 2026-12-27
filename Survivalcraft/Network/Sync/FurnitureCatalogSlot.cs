using Engine;
using GameEntitySystem;

namespace Game;

public sealed class FurnitureCatalogSlot : IInventory {
    private const int m_largeNumber = 9999;

    private readonly int m_value;

    private readonly Project m_project;

    public Project Project => m_project;

    public int ActiveSlotIndex {
        get {
            return -1;
        }
        set {
        }
    }

    public int SlotsCount => 1;

    public int VisibleSlotsCount {
        get {
            return 1;
        }
        set {
        }
    }

    public FurnitureCatalogSlot(int value, Project project) {
        m_value = value;
        m_project = project;
    }

    public int GetSlotValue(int slotIndex) {
        if (slotIndex != 0) {
            return 0;
        }
        return m_value;
    }

    public int GetSlotCount(int slotIndex) {
        if (slotIndex != 0 || m_value == 0) {
            return 0;
        }
        return 9999;
    }

    public int GetSlotCapacity(int slotIndex, int value) {
        return 99980001;
    }

    public int GetSlotProcessCapacity(int slotIndex, int value) {
        int slotCount = GetSlotCount(slotIndex);
        int slotValue = GetSlotValue(slotIndex);
        if (slotCount > 0 && slotValue != 0 && m_project != null) {
            SubsystemBlockBehavior[] blockBehaviors = m_project.FindSubsystem<SubsystemBlockBehaviors>(throwOnError: true).GetBlockBehaviors(Terrain.ExtractContents(slotValue));
            for (int i = 0; i < blockBehaviors.Length; i++) {
                int processInventoryItemCapacity = blockBehaviors[i].GetProcessInventoryItemCapacity(this, slotIndex, value);
                if (processInventoryItemCapacity > 0) {
                    return processInventoryItemCapacity;
                }
            }
        }
        return 9999;
    }

    public void AddSlotItems(int slotIndex, int value, int count) {
    }

    public int RemoveSlotItems(int slotIndex, int count) {
        return 1;
    }

    public void ProcessSlotItems(int slotIndex, int value, int count, int processCount, out int processedValue, out int processedCount) {
        int slotCount = GetSlotCount(slotIndex);
        int slotValue = GetSlotValue(slotIndex);
        if (slotCount > 0 && slotValue != 0 && m_project != null) {
            SubsystemBlockBehavior[] blockBehaviors = m_project.FindSubsystem<SubsystemBlockBehaviors>(throwOnError: true).GetBlockBehaviors(Terrain.ExtractContents(slotValue));
            for (int i = 0; i < blockBehaviors.Length; i++) {
                int processInventoryItemCapacity = blockBehaviors[i].GetProcessInventoryItemCapacity(this, slotIndex, value);
                if (processInventoryItemCapacity > 0) {
                    int processCount2 = ((processCount <= processInventoryItemCapacity) ? processCount : processInventoryItemCapacity);
                    blockBehaviors[i].ProcessInventoryItem(this, slotIndex, value, count, processCount2, out processedValue, out processedCount);
                    return;
                }
            }
        }
        processedValue = 0;
        processedCount = 0;
    }

    public void DropAllItems(Vector3 position) {
    }
}
