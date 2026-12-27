namespace Game;

public interface IInventorySlotRecorder {
    void Before(IInventory inventory, int slotIndex);
}
