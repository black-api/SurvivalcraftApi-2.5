using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public interface IPlayerActionRequests {
    bool MoveItems(IInventory source, int sourceSlot, IInventory target, int targetSlot, int count);

    bool DragDrop(IInventory source, int sourceSlot, DragMode mode, IInventory target, int targetSlot, bool processingOnly);

    void DropToWorld(IInventory inventory, int slot, int count, Vector3 position, Vector3 direction);

    void Sleep();

    void EditBlock(SubsystemBlockBehavior behavior, int x, int y, int z, int value, BlockEdit edit);

    void EditItem(SubsystemBlockBehavior behavior, IInventory inventory, int slot, int value, BlockEdit edit);

    void RequestEditData(SubsystemBlockBehavior behavior, Point3? point, IInventory inventory, int slot, int value);

    void BuildFurniture(int sessionId, bool build, List<FurnitureOpData> ops, Action<bool> localHandler);

    void ChangeWorld(CreativeWorldKind kind);

    void EditFurnitureSet(FurnitureSetRequestKind kind, int setIndex, int designIndex, int delta, string name, Action localHandler);

    void SetCrossbowDraw(IInventory inventory, int slot, int draw);

    void ToggleMount(ComponentRider componentRider);

    void Choke();
}
