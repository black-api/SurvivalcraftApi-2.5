using System;
using System.Collections.Generic;
using Engine;
using GameEntitySystem;

namespace Game;

internal sealed class ClientActionRequests : IPlayerActionRequests {
    private sealed class ReadOnlyInventory : IInventory {
        private readonly IInventory m_source;

        public Project Project => m_source.Project;

        public int SlotsCount => m_source.SlotsCount;

        public int VisibleSlotsCount {
            get {
                return m_source.VisibleSlotsCount;
            }
            set {
            }
        }

        public int ActiveSlotIndex {
            get {
                return m_source.ActiveSlotIndex;
            }
            set {
            }
        }

        public ReadOnlyInventory(IInventory source) {
            ArgumentNullException.ThrowIfNull(source, "inventory");
            m_source = source;
        }

        public int GetSlotValue(int index) {
            return m_source.GetSlotValue(index);
        }

        public int GetSlotCount(int index) {
            return m_source.GetSlotCount(index);
        }

        public int GetSlotCapacity(int index, int value) {
            return m_source.GetSlotCapacity(index, value);
        }

        public int GetSlotProcessCapacity(int index, int value) {
            return m_source.GetSlotProcessCapacity(index, value);
        }

        public int RemoveSlotItems(int index, int count) {
            return Math.Min(count, m_source.GetSlotCount(index));
        }

        public void AddSlotItems(int index, int value, int count) {
        }

        public void DropAllItems(Vector3 position) {
        }

        public void ProcessSlotItems(int index, int value, int count, int process, out int processedValue, out int processedCount) {
            processedValue = (processedCount = 0);
        }
    }

    private readonly HashSet<Type> unresolved;

    private bool m_unresolvedLogged;

    private double drawRequestedAt;

    private int drawRequested;

    private int drawObserved;

    private SlotKey drawSlot;

    private readonly ComponentPlayer m_player;
    private readonly ClientActions m_actions;
    private readonly IClientActor m_actor;
    private readonly Func<int> m_getNetId;
    private readonly ClientPanels m_panels;

    public ClientActions Actions => m_actions;

    public ClientActionRequests(ComponentPlayer player, ClientActions actions, IClientActor actor, Func<int> getNetId, ClientPanels panels) {
        ArgumentNullException.ThrowIfNull(player, "player");
        ArgumentNullException.ThrowIfNull(actions, "actions");
        ArgumentNullException.ThrowIfNull(actor, "actor");
        ArgumentNullException.ThrowIfNull(getNetId, "ownNetId");
        m_player = player;
        m_actions = actions;
        m_actor = actor;
        m_getNetId = getNetId;
        m_panels = panels;
        unresolved = new HashSet<Type>();
        drawRequested = -1;
    }

    public static ActionContext BuildContext(ComponentPlayer player, int seq) {
        int value = player.ComponentMiner.Inventory?.ActiveSlotIndex ?? 0;
        return new ActionContext {
            Seq = seq,
            BodyPosition = player.ComponentBody.Position,
            EyePosition = player.ComponentCreatureModel.EyePosition,
            EyeRotation = player.ComponentCreatureModel.EyeRotation,
            ActiveSlotIndex = Math.Clamp(value, 0, 9),
            HeldContents = Terrain.ExtractContents(player.ComponentMiner.ActiveBlockValue)
        };
    }

    private bool TryGetRef(IInventory inventory, out InventoryRef reference) {
        if (inventory == null || !m_actor.TryResolve(inventory, out reference)) {
            ComponentFurnitureInventory componentFurnitureInventory = inventory as ComponentFurnitureInventory;
            int num = m_getNetId();
            if (componentFurnitureInventory == null || componentFurnitureInventory.Entity != m_player.Entity || num <= 0) {
                reference = default;
                LogUnresolved(inventory);
                return false;
            }
            reference.NetId = num;
            reference.Kind = 11;
        }
        return true;
    }

    private void LogUnresolved(IInventory inventory) {
        if (!m_unresolvedLogged) {
            m_unresolvedLogged = true;
            Log.Warning(string.Format("An operation on {0}, which the server does not replicate, was not sent (Net/Actions)", (inventory != null) ? inventory.GetType().Name : "no inventory"));
        }
    }

    private bool CanPredict(IInventory source, int src, IInventory target, int dst) {
        if (m_actions.CanPredict && !(source is ComponentClothing) && !(target is ComponentClothing)) {
            return !InventoryOperations.IsProcessing(source, src, target, dst);
        }
        return false;
    }

    public bool MoveItems(IInventory source, int src, IInventory target, int dst, int count) {
        if (!TryGetRefs(source, target, out var from, out var to)) {
            return false;
        }
        if (!InventoryOperations.MoveItems(new ReadOnlyInventory(source), src, new ReadOnlyInventory(target), dst, count)) {
            return false;
        }
        SlotValue slotValue = Seen(source, src);
        SlotValue to2 = Seen(target, dst);
        int seq = m_actions.NextSeq();
        if (CanPredict(source, src, target, dst)) {
            using (m_actions.BeginPrediction(seq)) {
                InventoryOperations.MoveItems(source, src, target, dst, count);
            }
        }
        return m_actions.SendInventoryOp(seq, InventoryOp.Move, from, src, to, dst, DragMode.AllItems, count, processingOnly: false, slotValue, to2);
    }

    public bool DragDrop(IInventory source, int src, int mode, IInventory target, int dst, bool processOnly) {
        // 模组也能直接调用此入口。协议 7 不支持半堆模式，预测必须使用实际发出的操作。
        if (source == null || target == null || (source == target && src == dst)) {
            return false;
        }
        if (mode == (int)DragMode.HalfItems) {
            if (!InventoryOperations.IsProcessing(source, src, target, dst)) {
                int count = source.GetSlotCount(src);
                return !processOnly && MoveItems(source, src, target, dst, count - count / 2);
            }
            mode = (int)DragMode.SingleItem;
        }
        if (!InventoryOpRequestMessage.IsWireDragMode(mode)) {
            return false;
        }
        if (!TryGetRefs(source, target, out var from, out var to)) {
            return false;
        }
        if (!InventoryOperations.DragDrop(new ReadOnlyInventory(source), src, mode, new ReadOnlyInventory(target), dst, processOnly)) {
            return false;
        }
        SlotValue slotValue = Seen(source, src);
        SlotValue to2 = Seen(target, dst);
        int seq = m_actions.NextSeq();
        if (CanPredict(source, src, target, dst)) {
            using (m_actions.BeginPrediction(seq)) {
                InventoryOperations.DragDrop(source, src, mode, target, dst, processOnly);
            }
        }
        return m_actions.SendInventoryOp(seq, InventoryOp.DragDrop, from, src, to, dst, (DragMode)mode, 1, processOnly, slotValue, to2);
    }

    private static SlotValue Seen(IInventory inventory, int slot) {
        return new SlotValue {
            Value = inventory.GetSlotValue(slot),
            Count = inventory.GetSlotCount(slot)
        };
    }

    private bool TryGetRefs(IInventory source, IInventory target, out InventoryRef from, out InventoryRef to) {
        to = default;
        if (TryGetRef(source, out from)) {
            return TryGetRef(target, out to);
        }
        return false;
    }

    public void SetCrossbowDraw(IInventory inventory, int slot, int draw) {
        if (!TryGetRef(inventory, out var reference)) {
            return;
        }
        int slotValue = inventory.GetSlotValue(slot);
        int num = Terrain.ExtractData(slotValue);
        if (!InventoryOperations.CanPullCrossbow(slotValue)) {
            return;
        }
        int num2 = num & 0xF;
        double realTime = Time.RealTime;
        bool flag = false;
        if (drawRequested >= 0 && drawSlot.Inventory.NetId == reference.NetId && drawSlot.Inventory.Kind == reference.Kind && drawSlot.Index == slot) {
            if (num2 == drawObserved && !(realTime - drawRequestedAt >= 10.0)) {
                if (draw != drawRequested) {
                    flag = true;
                    goto IL_00e7;
                }
                return;
            }
            drawRequested = -1;
        }
        if (draw == num2) {
            return;
        }
        goto IL_00e7;
        IL_00e7:
        SlotValue slotValue2 = Seen(inventory, slot);
        int seq = m_actions.NextSeq();
        if (!m_actions.CanPredict || flag) {
            if (!flag) {
                drawObserved = num2;
            }
            else {
                slotValue2.Value = Terrain.MakeBlockValue(200, 0, (num & -16) | (drawRequested & 0xF));
            }
            drawSlot = new SlotKey(reference, slot);
            drawRequested = draw;
            drawRequestedAt = realTime;
        }
        else {
            using (m_actions.BeginPrediction(seq)) {
                InventoryOperations.SetCrossbowDraw(inventory, slot, draw);
            }
        }
        m_actions.SendInventoryOp(seq, InventoryOp.CrossbowDraw, reference, slot, reference, slot, DragMode.AllItems, draw, processingOnly: false, slotValue2, slotValue2);
    }

    public void DropToWorld(IInventory inventory, int slot, int count, Vector3 position, Vector3 direction) {
        if (!TryGetRef(inventory, out var reference)) {
            return;
        }
        int slotValue = inventory.GetSlotValue(slot);
        int slotCount = inventory.GetSlotCount(slot);
        if (slotValue == 0 || slotCount <= 0 || count <= 0) {
            return;
        }
        ActionContext context = BuildContext(m_player, m_actions.NextSeq());
        if (m_actions.CanPredict) {
            using (m_actions.BeginPrediction(context.Seq)) {
                inventory.RemoveSlotItems(slot, count);
            }
        }
        m_actions.SendDrop(context, DropKind.DragToWorld, reference, slot, slotValue, slotCount, Math.Min(count, slotCount), direction);
    }

    public void Sleep() {
        ActionContext context = BuildContext(m_player, m_actions.NextSeq());
        SleepRequestMessage sleepRequestMessage = ClientActions.Rent<SleepRequestMessage>();
        sleepRequestMessage.Context = context;
        m_actions.SendWithResult(sleepRequestMessage, context.Seq, ClientActions.RequestKind.Sleep);
    }

    public void ChangeWorld(byte mode) {
        ActionContext context = BuildContext(m_player, m_actions.NextSeq());
        CreativeWorldRequestMessage creativeWorldRequestMessage = ClientActions.Rent<CreativeWorldRequestMessage>();
        creativeWorldRequestMessage.Context = context;
        creativeWorldRequestMessage.Kind = mode;
        m_actions.SendWithResult(creativeWorldRequestMessage, context.Seq, ClientActions.RequestKind.CreativeWorld);
    }

    public void ToggleMount(ComponentRider rider) {
        if (rider.Mount != null) {
            m_actions.SendDismount(BuildContext(m_player, m_actions.NextSeq()));
            return;
        }
        ComponentMount componentMount = rider.FindNearestMount();
        if (componentMount != null && m_actor.TryGetNetId(componentMount.ComponentBody, out var id)) {
            m_actions.SendMount(BuildContext(m_player, m_actions.NextSeq()), id);
        }
    }

    public void EditBlock(SubsystemBlockBehavior behavior, int x, int y, int z, int value, BlockEdit edit) {
        if (edit.Kind == BlockEditKind.Sign) {
            edit = SanitizeSign(edit);
        }
        ClientActions clientActions = m_actions;
        clientActions.SendBlockEdit(clientActions.NextSeq(), new Point3(x, y, z), value, m_player.ComponentCreatureModel.EyePosition, edit);
    }

    public void EditItem(SubsystemBlockBehavior behavior, IInventory inventory, int slot, int value, BlockEdit edit) {
        if (TryGetRef(inventory, out var reference)) {
            m_actions.SendItemEdit(reference, slot, value, edit);
        }
    }

    internal static BlockEdit SanitizeSign(BlockEdit edit) {
        SignCellData signCellData = SignCellData.Sanitize(edit.Lines, edit.Colors, null);
        edit.Lines = signCellData.Lines;
        edit.Colors = signCellData.Colors;
        edit.Url = signCellData.Url;
        return edit;
    }

    public void RequestEditData(Point3 point, int value, IInventory inventory = null, int slot = 0) {
        Vector3 eyePosition = m_player.ComponentCreatureModel.EyePosition;
        InventoryRef reference = default;
        if (inventory == null || TryGetRef(inventory, out reference)) {
            m_panels?.ExpectEditData();
            m_actions.SendEditData(m_actions.NextSeq(), (inventory != null) ? EditTarget.Item : EditTarget.Block, point, eyePosition, reference, slot, value);
        }
    }

    public void BuildFurniture(int sessionId, bool build, IReadOnlyList<FurnitureOpData> operations) {
        m_actions.SendFurnitureBuild(sessionId, build, operations);
    }

    public void EditFurnitureSet(byte op, int setIndex, int designIndex, int delta, string name) {
        m_actions.SendFurnitureSet(op, setIndex, designIndex, delta, name);
    }

    public bool DragDrop(IInventory source, int sourceSlot, DragMode mode, IInventory target, int targetSlot, bool processingOnly) {
        return DragDrop(source, sourceSlot, (int)mode, target, targetSlot, processingOnly);
    }

    public void ChangeWorld(CreativeWorldKind kind) {
        ChangeWorld((byte)kind);
    }

    public void RequestEditData(SubsystemBlockBehavior behavior, Point3? point, IInventory inventory, int slot, int value) {
        if (point.HasValue) {
            RequestEditData(point.GetValueOrDefault(), value);
        }
        else if (inventory == null) {
            _ = m_player.ComponentCreatureModel.EyePosition;
            LogUnresolved(inventory);
        }
        else {
            RequestEditData(point.GetValueOrDefault(), value, inventory, slot);
        }
    }

    public void EditFurnitureSet(FurnitureSetRequestKind kind, int setIndex, int designIndex, int delta, string name, Action localHandler) {
        if (Actions == null) {
            localHandler();
        }
        else if (Actions.CanPredict) {
            EditFurnitureSet((byte)kind, setIndex, designIndex, delta, name);
        }
    }

    public void BuildFurniture(int sessionId, bool build, List<FurnitureOpData> ops, Action<bool> localHandler) {
        if (Actions == null) {
            localHandler(build);
        }
        else {
            BuildFurniture(sessionId, build, ops);
        }
    }

    public void Choke() => m_actions.SendChoke();
}
