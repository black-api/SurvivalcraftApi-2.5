using System;
using Engine;

namespace Game;

public static class InventoryOperations {
    public static bool MoveItems(IInventory source, int sourceSlotIndex, IInventory target, int targetSlotIndex, int maxCount) {
        int slotValue = source.GetSlotValue(sourceSlotIndex);
        int slotValue2 = target.GetSlotValue(targetSlotIndex);
        int slotCount = source.GetSlotCount(sourceSlotIndex);
        int slotCount2 = target.GetSlotCount(targetSlotIndex);
        if (slotCount2 == 0 || slotValue == slotValue2) {
            int num = Math.Min(Math.Min(target.GetSlotCapacity(targetSlotIndex, slotValue) - slotCount2, slotCount), maxCount);
            if (num > 0) {
                // 整组请求由发起方选择，预测和服务端均按物品上限及目标余量结算。
                int count = source is ComponentCreativeInventory creative && NetworkManager.Role != NetworkRole.None
                    && maxCount == ComponentCreativeInventory.UnlimitedCount && num < maxCount
                    ? creative.RemoveSlotItemsCore(sourceSlotIndex, num, allowStack: true)
                    : source.RemoveSlotItems(sourceSlotIndex, num);
                target.AddSlotItems(targetSlotIndex, slotValue, count);
                return true;
            }
        }
        return false;
    }

    public static bool DragDrop(IInventory source, int sourceSlotIndex, int dragMode, IInventory target, int targetSlotIndex, bool processOnly) {
        int slotValue = source.GetSlotValue(sourceSlotIndex);
        int slotValue2 = target.GetSlotValue(targetSlotIndex);
        int slotCount = source.GetSlotCount(sourceSlotIndex);
        int slotCount2 = target.GetSlotCount(targetSlotIndex);
        int slotCapacity = target.GetSlotCapacity(targetSlotIndex, slotValue);
        int slotProcessCapacity = target.GetSlotProcessCapacity(targetSlotIndex, slotValue);
        if (slotCount <= 0 || (source == target && sourceSlotIndex == targetSlotIndex)) {
            return false;
        }
        int dragCount = (DragMode)dragMode switch {
            DragMode.AllItems => slotCount,
            DragMode.SingleItem => 1,
            DragMode.HalfItems => slotCount - slotCount / 2,
            _ => 0
        };
        if (dragCount == 0) {
            return false;
        }
        if (slotProcessCapacity > 0) {
            int count = Math.Min(slotProcessCapacity, dragCount);
            int processCount = source.RemoveSlotItems(sourceSlotIndex, count);
            if (processCount <= 0) {
                return false;
            }
            target.ProcessSlotItems(targetSlotIndex, slotValue, dragCount, processCount, out int processedValue, out int processedCount);
            if (processedValue == 0 || processedCount == 0) {
                return true;
            }
            // 和 InventorySlotWidget 一致，只归还实际移出且未被消费的物品。模组可能在处理时改写了源格。
            if (processedCount < 0 || processedCount > processCount) {
                Log.Warning($"Invalid process result for slot {sourceSlotIndex}: {processedCount} returned after removing {processCount}.");
                return true;
            }
            int remaining = source.GetSlotCount(sourceSlotIndex);
            if (remaining > 0 && source.GetSlotValue(sourceSlotIndex) != processedValue) {
                Log.Warning($"Cannot return processed items to slot {sourceSlotIndex} holding a different value.");
                return true;
            }
            int capacity = source.GetSlotCapacity(sourceSlotIndex, processedValue);
            if (remaining < capacity) {
                source.AddSlotItems(sourceSlotIndex, processedValue, Math.Min(capacity - remaining, processedCount));
            }
            return true;
        }
        if (processOnly) {
            return false;
        }
        if ((slotCount2 == 0 || slotValue == slotValue2) && slotCount2 < slotCapacity) {
            int num2 = Math.Min(slotCapacity - slotCount2, dragCount);
            if (num2 < 1) {
                return false;
            }
            int count3 = source.RemoveSlotItems(sourceSlotIndex, num2);
            target.AddSlotItems(targetSlotIndex, slotValue, count3);
            return true;
        }
        if (target.GetSlotCapacity(targetSlotIndex, slotValue) < dragCount) {
            return false;
        }
        if (source.GetSlotCapacity(sourceSlotIndex, slotValue2) < slotCount2) {
            return false;
        }
        if (source.GetSlotCount(sourceSlotIndex) != dragCount) {
            return false;
        }
        int count4 = target.RemoveSlotItems(targetSlotIndex, slotCount2);
        int count5 = source.RemoveSlotItems(sourceSlotIndex, dragCount);
        target.AddSlotItems(targetSlotIndex, slotValue, count5);
        source.AddSlotItems(sourceSlotIndex, slotValue2, count4);
        return true;
    }

    public static bool CanPullCrossbow(int value) {
        if (Terrain.ExtractContents(value) != CrossbowBlock.Index) {
            return false;
        }
        int num = Terrain.ExtractData(value);
        if (CrossbowBlock.GetDraw(num) >= 15) {
            return !CrossbowBlock.GetArrowType(num).HasValue;
        }
        return true;
    }

    public static void SetCrossbowDraw(IInventory inventory, int slotIndex, int draw) {
        int current = inventory.GetSlotValue(slotIndex);
        if (Terrain.ExtractContents(current) == CrossbowBlock.Index && inventory.RemoveSlotItems(slotIndex, 1) == 1) {
            int data = CrossbowBlock.SetDraw(Terrain.ExtractData(current), draw);
            inventory.AddSlotItems(slotIndex, Terrain.MakeBlockValue(CrossbowBlock.Index, 0, data), 1);
        }
    }

    public static bool IsProcessing(IInventory source, int sourceSlotIndex, IInventory target, int targetSlotIndex) {
        int slotValue = source.GetSlotValue(sourceSlotIndex);
        return target.GetSlotProcessCapacity(targetSlotIndex, slotValue) > 0;
    }
}
