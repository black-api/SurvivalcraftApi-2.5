namespace Game;

public interface INetworkInventory : IInventory {
    void SetNetworkSlot(int slotIndex, int value, int count);
}
