using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public sealed class LocalActionRequests : IPlayerActionRequests {
    public const float DragToWorldSpeed = 12f;

    private readonly ComponentPlayer m_componentPlayer;

    public LocalActionRequests(ComponentPlayer componentPlayer) {
        m_componentPlayer = componentPlayer ?? throw new ArgumentNullException("componentPlayer");
    }

    public bool MoveItems(IInventory source, int sourceSlotIndex, IInventory target, int targetSlotIndex, int maxCount) {
        return InventoryOperations.MoveItems(source, sourceSlotIndex, target, targetSlotIndex, maxCount);
    }

    public bool DragDrop(IInventory source, int sourceSlot, DragMode mode, IInventory target, int targetSlot, bool processingOnly) {
        return InventoryOperations.DragDrop(source, sourceSlot, (int)mode, target, targetSlot, processingOnly);
    }

    public void DropToWorld(IInventory inventory, int slotIndex, int count, Vector3 position, Vector3 direction) {
        SubsystemPickables subsystemPickables = m_componentPlayer.Project.FindSubsystem<SubsystemPickables>(throwOnError: true);
        int slotValue = inventory.GetSlotValue(slotIndex);
        int num = inventory.RemoveSlotItems(slotIndex, count);
        if (num > 0) {
            subsystemPickables.AddPickable(slotValue, num, position, direction * DragToWorldSpeed, null, m_componentPlayer.Entity);
        }
    }

    public void Sleep() {
        if (m_componentPlayer.ComponentSleep.CanSleep(out var reason)) {
            m_componentPlayer.ComponentSleep.Sleep(allowManualWakeup: true);
        }
        else {
            m_componentPlayer.ComponentGui.DisplaySmallMessage(reason, Color.White, blinking: false, playNotificationSound: false);
        }
    }

    public void EditBlock(SubsystemBlockBehavior behavior, int x, int y, int z, int value, BlockEdit edit) {
        behavior.ApplyBlockEdit(x, y, z, value, edit, m_componentPlayer);
    }

    public void EditItem(SubsystemBlockBehavior behavior, IInventory inventory, int slotIndex, int value, BlockEdit edit) {
        behavior.ApplyItemEdit(inventory, slotIndex, value, edit, m_componentPlayer);
    }

    public void RequestEditData(SubsystemBlockBehavior behavior, Point3? point, IInventory inventory, int slot, int value) {
        Log.Warning("Ignored network edit data request for a local player (Net/Actions)");
    }

    public void BuildFurniture(int sessionId, bool build, List<FurnitureOpData> ops, Action<bool> localHandler) {
        localHandler(build);
    }

    public void ChangeWorld(CreativeWorldKind kind) {
        string text;
        switch ((byte)kind) {
        case 1:
            text = m_componentPlayer.ComponentGui.AdvanceTimeOfDay();
            if (text == null) {
                return;
            }
            break;
        default:
            throw new ArgumentOutOfRangeException("kind");
        case 2:
        case 3:
        case 4:
            text = m_componentPlayer.ComponentGui.ChangeWeather(kind);
            if (text == null) {
                return;
            }
            break;
        }
        m_componentPlayer.ComponentGui.DisplaySmallMessage(text, Color.White, blinking: false, playNotificationSound: false);
    }

    public void EditFurnitureSet(FurnitureSetRequestKind kind, int setIndex, int designIndex, int delta, string name, Action localHandler) {
        localHandler();
    }

    public void ToggleMount(ComponentRider componentRider) {
        bool flag = componentRider.Mount != null;
        if (flag) {
            componentRider.StartDismounting();
        }
        else {
            ComponentMount componentMount = componentRider.FindNearestMount();
            if (componentMount != null) {
                componentRider.StartMounting(componentMount);
            }
        }
        if (componentRider.Mount != null != flag) {
            string text = LanguageControl.Get(ComponentGui.fName, componentRider.Mount != null ? 5 : 6);
            m_componentPlayer.ComponentGui.DisplaySmallMessage(text, Color.White, blinking: false, playNotificationSound: false);
        }
    }

    public void SetCrossbowDraw(IInventory inventory, int slotIndex, int draw) {
        InventoryOperations.SetCrossbowDraw(inventory, slotIndex, draw);
    }

    public void Choke() => m_componentPlayer.ComponentHealth.Injure(new SuicideInjury(0.1f));
}
