namespace Game;

public struct SlotKey(InventoryRef inventory, int index) {
    public InventoryRef Inventory = inventory;

    public int Index = index;
}
