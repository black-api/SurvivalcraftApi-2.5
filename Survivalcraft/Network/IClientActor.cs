using Engine;

namespace Game;

public interface IClientActor {
    int GetCell(Point3 point);

    void WritePredictedCell(Point3 point, int value);

    bool TryResolve(IInventory inventory, out InventoryRef inventoryRef);

    void SetSlot(InventoryRef inventoryRef, int slotIndex, int value, int count);

    void PlaySound(ActionSound sound);

    void PlayUiClick();

    bool TryGetNetId(ComponentBody body, out int id);

    void Poke();

    void PlayPlaceSound(Vector3 position);

    void ShowHit(Vector3 position, Vector3 velocity, int damage);

    void ShowMiss(Vector3 position, Vector3 velocity);

    void StartDismounting();
}
