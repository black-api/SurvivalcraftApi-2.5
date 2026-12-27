using System;
using Engine;
using Game;

internal static class InventoryWireTests {
    // Use real slot mutation and prediction hooks without constructing a world.
    sealed class TestInventory : ComponentInventoryBase, IClientActor {
        public bool CanProcess;
        public override int GetSlotCapacity(int slotIndex, int value) => 40;
        public override int GetSlotProcessCapacity(int slotIndex, int value) => CanProcess ? 1 : 0;

        public bool TryResolve(IInventory inventory, out InventoryRef reference) {
            reference = new InventoryRef { NetId = 1, Kind = (byte)NetComponentKind.Inventory };
            return inventory == this;
        }

        public void SetSlot(InventoryRef reference, int index, int value, int count) {
            m_slots[index].Value = value;
            m_slots[index].Count = count;
        }

        public int GetCell(Point3 point) => throw new NotSupportedException();
        public void WritePredictedCell(Point3 point, int value) => throw new NotSupportedException();
        public void PlaySound(ActionSound sound) => throw new NotSupportedException();
        public void PlayUiClick() => throw new NotSupportedException();
        public bool TryGetNetId(ComponentBody body, out int id) => throw new NotSupportedException();
        public void Poke() => throw new NotSupportedException();
        public void PlayPlaceSound(Vector3 position) => throw new NotSupportedException();
        public void ShowHit(Vector3 position, Vector3 velocity, int damage) => throw new NotSupportedException();
        public void ShowMiss(Vector3 position, Vector3 velocity) => throw new NotSupportedException();
        public void StartDismounting() => throw new NotSupportedException();
    }

    static void CheckCreativeTransfers(Action<bool, string> check) {
        const int value = 977;
        Block previous = BlocksManager.Blocks[value];
        NetworkRole role = NetworkManager.Role;
        bool stacking = SettingsManager.CreativeDragMaxStacking;
        try {
            Block block = BlocksManager.Blocks[value] = new DirtBlock { MaxStacking = 32 };
            ComponentCreativeInventory source = new() { OpenSlotsCount = 1, m_slots = [value] };
            TestInventory target = new() { m_slots = [new()] };
            foreach (NetworkRole sender in new[] { NetworkRole.None, NetworkRole.Server, NetworkRole.Client }) {
                foreach (bool enabled in new[] { true, false }) {
                    NetworkManager.Role = sender;
                    SettingsManager.CreativeDragMaxStacking = enabled;
                    int request = source.GetQuickTransferCount(0);
                    if (sender == NetworkRole.Client) {
                        InventoryOperations.MoveItems(source, 0, target, 0, request);
                        check(target.GetSlotCount(0) == (enabled ? 32 : 1), "creative client prediction");
                        target.SetSlot(default, 0, 0, 0);
                        NetworkManager.Role = NetworkRole.Server;
                        SettingsManager.CreativeDragMaxStacking = !enabled;
                    }
                    InventoryOperations.MoveItems(source, 0, target, 0, request);
                    check(target.GetSlotCount(0) == (enabled ? 32 : 1) && source.GetSlotValue(0) == value,
                        $"creative quick transfer {sender} stacking={enabled}");
                    target.SetSlot(default, 0, 0, 0);
                }
            }
            int full = ComponentCreativeInventory.UnlimitedCount;
            target.SetSlot(default, 0, value, 37);
            InventoryOperations.MoveItems(source, 0, target, 0, full);
            check(target.GetSlotCount(0) == 40, "creative transfer respects remaining space");
            check(source.RemoveSlotItems(0, 32) == 1, "ordinary network removal stays single");
            target.SetSlot(default, 0, 0, 0);
            block.IsNonDuplicable = true;
            InventoryOperations.MoveItems(source, 0, target, 0, full);
            check(target.GetSlotCount(0) == 1 && source.GetSlotValue(0) == 0, "unique item is moved once");
        }
        finally {
            NetworkManager.Role = role;
            SettingsManager.CreativeDragMaxStacking = stacking;
            BlocksManager.Blocks[value] = previous;
        }
    }

    public static void Run(Action<bool, string> check) {
        CheckCreativeTransfers(check);
        TestInventory slots = new() { m_slots = [new() { Value = 3, Count = 5 }, new()] };
        InventoryOpRequestMessage received = new();
        int sent = 0;
        ClientActions actions = new(slots, message => {
            Comms.Writer writer = new();
            message.Write(writer);
            received.Read(new Comms.Reader(writer.GetBytes()));
            sent++;
        }, () => 0);
        IPlayerActionRequests requests = new ClientActionRequests(new ComponentPlayer(), actions, slots, () => 1, null);

        check(requests.DragDrop(slots, 0, DragMode.HalfItems, slots, 1, false)
            && received.Op == (byte)InventoryOp.Move && received.DragMode == 0 && received.Count == 3
            && slots.GetSlotCount(0) == 2 && slots.GetSlotCount(1) == 3, "half stack uses protocol 7 move and predicts the same count");
        actions.OnResult(new ActionResultMessage {
            Seq = received.Seq, Outcome = (byte)ActionOutcome.Refused, Refusal = (byte)ActionRefusal.StaleSlots
        });
        check(slots.GetSlotCount(0) == 5 && slots.GetSlotCount(1) == 0 && actions.PredictedSlotsCount == 0, "refused split restores both slots");
        check(!requests.DragDrop(slots, 0, DragMode.HalfItems, slots, 1, true) && sent == 1, "processing-only split cannot move items");
        slots.CanProcess = true;
        check(requests.DragDrop(slots, 0, DragMode.HalfItems, slots, 1, true)
            && received.Op == (byte)InventoryOp.DragDrop && received.DragMode == 1 && received.ProcessingOnly
            && slots.GetSlotCount(0) == 5 && actions.PredictedSlotsCount == 0, "split processing uses a single item without prediction");
        check(!requests.DragDrop(slots, 0, (DragMode)255, slots, 1, false) && actions.LastSeq == 2, "invalid drag rejected before prediction");
        foreach (int mode in new[] { 2, -1, 255, 256 }) {
            check(!actions.SendInventoryOp(actions.NextSeq(), InventoryOp.DragDrop, received.Source, 0, received.Target, 1,
                    (DragMode)mode, 1, false, default, default) && sent == 2, $"sender rejects drag mode {mode}");
            received.DragMode = mode;
            bool rejected = false;
            try {
                received.Write(new Comms.Writer());
            }
            catch (ArgumentException) {
                rejected = true;
            }
            check(rejected, $"message writer rejects drag mode {mode}");
        }
        received.DragMode = 1;
        Comms.Writer valid = new();
        received.Write(valid);
        byte[] data = valid.GetBytes();
        // Seq, op and two (net id, kind, slot) triples in this fixture occupy one byte each.
        data[8] = 2;
        try {
            received.Read(new Comms.Reader(data));
        }
        catch (InvalidOperationException) {
            check(true, "protocol 7 reader rejects API-only split mode");
            return;
        }
        check(false, "protocol 7 reader accepted API-only split mode");
    }
}
