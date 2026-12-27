using System;

namespace Game;

public static class InventorySlotHook {
    public static IInventorySlotRecorder Recorder;

    public static Func<IInventory, int, int, int, bool> ServerSlotFilter;

    public static void Before(IInventory inventory, int slotIndex) {
        Recorder?.Before(inventory, slotIndex);
    }

    public static bool DeferServerSlot(IInventory inventory, int slotIndex, int value, int count) {
        return ServerSlotFilter?.Invoke(inventory, slotIndex, value, count) ?? false;
    }
}
