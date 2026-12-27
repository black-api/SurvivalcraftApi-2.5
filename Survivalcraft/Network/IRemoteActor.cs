using System.Collections.Generic;
using Engine;

namespace Game;

public interface IRemoteActor {
    bool Exists { get; }

    int NetId { get; }

    bool IsAbleToAct { get; }

    bool CanKeepPanel { get; }

    Vector3 EyePosition { get; }

    Vector3 Velocity { get; }

    float RunSpeed { get; }

    int ActiveSlotIndex { get; set; }

    int VisibleSlotsCount { get; set; }

    int HeldContents { get; }

    bool IsCreative { get; }

    float Reach { get; }

    bool IsLevelSufficient { get; }

    bool IsHitGateOpen { get; }

    IInventory MinerInventory { get; }

    bool IsMounted { get; }

    int MountNetId { get; }

    bool IsHeldAimable { get; }

    void BeginContext(in ActionContext context);

    void BeginCapture();

    void EndContext(List<ActionSound> outSounds);

    ActionOutcome Interact(Ray3 ray);

    bool RaycastDig(Ray3 ray, out CellFace face, out int value);

    float CalculateDigTime(int cellValue);

    void SetRemoteDig(CellFace? face, float progress);

    void FinishDig(CellFace target, Ray3 ray);

    bool TryGetHitTarget(int netId, out HitTargetPose target);

    bool IsHitHidden(int netId, Vector3 origin, Vector3 direction, Vector3 point);

    HitResult Hit(int netId, Vector3 hitPosition, Vector3 hitDirection);

    void Drop(DropKind kind, int value, int count, Vector3 direction);

    bool PickBlockType(Ray3 ray);

    int GetCellValue(Point3 point);

    bool EditBlock(Point3 point, int expectedValue, BlockEdit edit);

    bool EditItem(IInventory inventory, int slotIndex, int expectedValue, BlockEdit edit);

    bool TryGetEditData(EditTarget target, Point3 point, IInventory inventory, int slot, int itemValue, out UiKind kind, out string text);

    bool BuildFurniture(object session, bool commit, List<FurnitureOpData> edits);

    bool ChangeWorld(CreativeWorldKind kind);

    bool EditFurnitureSets(FurnitureSetRequestKind op, int setIndex, int designIndex, int moveDelta, string name);

    bool Sleep();

    void RequestWakeUp();

    bool TryGetMountTarget(int netId, out MountTargetState target);

    bool Mount(int netId);

    bool Dismount();

    bool Aim(Ray3 ray, Quaternion eyeRotation, AimState state);

    IInventory Resolve(InventoryRef inventoryRef);

    bool IsCatalogSlot(InventoryRef inventoryRef, int slotIndex);

    IInventory ResolveCatalog(InventoryRef inventoryRef, int value, out int slotIndex);

    void SetInteracting(IInventory inventory, bool interacting);

    void Choke();
}
