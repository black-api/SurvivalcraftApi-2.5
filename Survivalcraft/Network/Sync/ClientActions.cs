using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public sealed class ClientActions : ICellPredictionActions, IInventorySlotRecorder {
    internal enum RequestKind {
        Interact,
        DigComplete,
        Hit,
        Drop,
        PickBlock,
        InventoryOp,
        BlockEdit,
        ItemEdit,
        FurnitureBuild,
        CreativeWorld,
        Sleep,
        AimStart,
        AimEnd,
        Mount,
        Dismount,
        FurnitureSet
    }

    internal sealed class Pending {
        public int Seq;

        public RequestKind Kind;

        public double Time;

        public bool Predicted;

        public bool PlacePredicted;

        public Vector3 Position;

        public Vector3 Direction;
    }

    private sealed class PredictionScope : IDisposable {
        public ClientActions Owner;

        public void Dispose() {
            Owner.EndPrediction();
        }
    }

    private readonly IClientActor m_actor;

    private readonly Action<Message> m_send;

    private readonly Func<double> m_clock;

    private readonly PredictionBuffer<Point3, int> m_cells = new PredictionBuffer<Point3, int>();

    private readonly PredictionBuffer<SlotKey, SlotValue> m_slots = new PredictionBuffer<SlotKey, SlotValue>();

    private readonly SortedDictionary<int, Pending> m_pending = new SortedDictionary<int, Pending>();

    private readonly PredictionScope m_predictionScope;

    private readonly Action<Point3, int> m_restoreCell;

    private readonly Action<SlotKey, SlotValue> m_restoreSlot;

    private const int AimHeldSeq = int.MaxValue;

    private readonly Dictionary<int, double> m_unsentPredicted = new Dictionary<int, double>();

    private readonly List<int> m_abandoned = new List<int>();

    private IInventorySlotRecorder m_previousRecorder;

    private int m_lastSentSeq;

    private int m_predictingCount;

    internal int PredictionSequence;

    private bool m_aimStopped;

    private double m_lastAimRayTime;

    private int m_AimSeq;

    private bool m_HasAimHeld;

    public long ResultsHandled;

    public long UnknownResults;

    public long Timeouts;

    public long UnpredictedRequests;

    public long RequestsNotSent;

    public long UnresolvedSlots;

    public long UnsentReleased;

    public long AimStopsReceived;

    public long AimRaysSent;

    private int m_LastSeq;

    public int UnresolvedInventoryCount;

    private Queue<int> submissionOrder = new Queue<int>();

    public int AimSeq => m_AimSeq;

    public bool HasAimHeld => m_HasAimHeld;

    public int PredictingCount => m_predictingCount + m_unsentPredicted.Count;

    public int LastSeq => m_LastSeq;

    public int PendingCount => m_pending.Count;

    public int PredictedCellsCount => m_cells.Count;

    public int PredictedSlotsCount => m_slots.Count;

    public bool CanPredict => HasPredictionRoom;

    private bool HasPredictionRoom => PredictingCount < 256;

    public ActionOutcome LastOutcome { get; private set; }

    public ActionRefusal LastRefusal { get; private set; }

    public bool IsPending(int seq) {
        return m_pending.ContainsKey(seq);
    }

    public bool IsCellPredicted(Point3 point) {
        return m_cells.IsPredicted(point);
    }

    public bool IsSlotPredicted(InventoryRef inventory, int slot) {
        return m_slots.IsPredicted(new SlotKey(inventory, slot));
    }

    public ClientActions(IClientActor actor, Action<Message> send, Func<double> clock) {
        if (actor == null) {
            throw new ArgumentNullException("actor");
        }
        if (send == null) {
            throw new ArgumentNullException("send");
        }
        if (clock == null) {
            throw new ArgumentNullException("realTime");
        }
        m_actor = actor;
        m_send = send;
        m_clock = clock;
        m_predictionScope = new PredictionScope {
            Owner = this
        };
        m_restoreCell = (Point3 point, int value) => {
            m_actor.WritePredictedCell(point, value);
        };
        m_restoreSlot = (SlotKey key, SlotValue state) => {
            m_actor.SetSlot(key.Inventory, key.Index, state.Value, state.Count);
        };
    }

    public int NextSeq() {
        return ++m_LastSeq;
    }

    public IDisposable BeginPrediction(int seq) {
        if (PredictionSequence != 0) {
            throw new InvalidOperationException("Prediction scopes do not nest.");
        }
        if (seq < 1 || seq > LastSeq) {
            throw new ArgumentOutOfRangeException("seq");
        }
        PredictionSequence = seq;
        m_previousRecorder = InventorySlotHook.Recorder;
        InventorySlotHook.Recorder = this;
        return m_predictionScope;
    }

    public IDisposable BeginAimPrediction() {
        if (PredictionSequence != 0) {
            throw new InvalidOperationException("Prediction scopes do not nest.");
        }
        PredictionSequence = int.MaxValue;
        m_previousRecorder = InventorySlotHook.Recorder;
        InventorySlotHook.Recorder = this;
        return m_predictionScope;
    }

    private void EndPrediction() {
        if (PredictionSequence != 0) {
            if (InventorySlotHook.Recorder == this) {
                InventorySlotHook.Recorder = m_previousRecorder;
            }
            m_previousRecorder = null;
            PredictionSequence = 0;
        }
    }

    private void MarkPredicted(int seq) {
        Pending value;
        if (seq == int.MaxValue) {
            m_HasAimHeld = true;
        }
        else if (m_pending.TryGetValue(seq, out value)) {
            if (!value.Predicted) {
                value.Predicted = true;
                m_predictingCount++;
            }
        }
        else if (!m_unsentPredicted.ContainsKey(seq)) {
            m_unsentPredicted.Add(seq, m_clock());
        }
    }

    internal Pending SendWithResult(Message message, int seq, RequestKind kind = RequestKind.Interact) {
        if (!SendWithoutResult(message, seq)) {
            return null;
        }
        Pending pending = new Pending {
            Seq = seq,
            Kind = kind,
            Time = m_clock(),
            Predicted = m_unsentPredicted.Remove(seq)
        };
        if (pending.Predicted) {
            m_predictingCount++;
        }
        else {
            UnpredictedRequests++;
        }
        m_pending.Add(seq, pending);
        submissionOrder.Enqueue(seq);
        return pending;
    }

    private bool SendWithoutResult(Message message, int seq = 0) {
        if (seq != 0 && (seq <= m_lastSentSeq || seq > LastSeq)) {
            Log.Error($"{message.GetType().Name} with Seq {seq} after {m_lastSentSeq} (of {LastSeq}) not sent (Net/Actions)");
            Skip(seq);
            goto IL_008f;
        }
        try {
            m_send(message);
        }
        catch (ArgumentException ex) {
            Log.Warning($"{message.GetType().Name} not sent: {ex.Message} (Net/Actions)");
            if (seq != 0) {
                Skip(seq);
            }
            goto IL_008f;
        }
        if (seq != 0) {
            m_lastSentSeq = seq;
            ReleaseUnsentBelow(seq);
        }
        return true;
        IL_008f:
        return false;
    }

    private void Skip(int seq) {
        RequestsNotSent++;
        if (seq > m_lastSentSeq) {
            m_lastSentSeq = Math.Min(seq, LastSeq);
        }
        ReleaseUnsent(seq);
        ReleaseUnsentBelow(seq);
    }

    private void ReleaseUnsentBelow(int seq) {
        if (m_unsentPredicted.Count == 0) {
            return;
        }
        m_abandoned.Clear();
        foreach (int key in m_unsentPredicted.Keys) {
            if (key < seq) {
                m_abandoned.Add(key);
            }
        }
        foreach (int item in m_abandoned) {
            ReleaseUnsent(item);
        }
        m_abandoned.Clear();
    }

    private void ReleaseUnsent(int seq) {
        if (m_unsentPredicted.Remove(seq)) {
            UnsentReleased++;
            m_cells.ResolveExact(seq, m_restoreCell);
            m_slots.ResolveExact(seq, m_restoreSlot);
        }
    }

    private static bool IsActionCell(Point3 point) {
        if (Math.Abs((long)point.X) <= 1000000 && Math.Abs((long)point.Z) <= 1000000) {
            return (uint)point.Y < 256u;
        }
        return false;
    }

    internal static T Rent<T>() where T : Message, new() {
        return (T)MessageRegistry.Get(typeof(T)).Rent();
    }

    public void SendBlockEdit(Point3 point, Vector3 eye, int value, BlockEdit edit) {
        SendBlockEdit(NextSeq(), point, value, eye, edit);
    }

    public void SendBlockEdit(int seq, Point3 point, int value, Vector3 eye, BlockEdit edit) {
        if (!IsActionCell(point)) {
            Skip(seq);
            return;
        }
        BlockEditRequestMessage blockEditRequestMessage = Rent<BlockEditRequestMessage>();
        blockEditRequestMessage.Seq = seq;
        blockEditRequestMessage.Point = point;
        blockEditRequestMessage.Eye = eye;
        blockEditRequestMessage.ExpectedValue = value;
        blockEditRequestMessage.Edit = edit;
        SendWithResult(blockEditRequestMessage, seq, RequestKind.BlockEdit);
    }

    public void SendItemEdit(InventoryRef inventory, int slot, int value, BlockEdit edit) {
        SendItemEdit(NextSeq(), inventory, slot, value, edit);
    }

    public void SendItemEdit(int seq, InventoryRef inventory, int slot, int value, BlockEdit edit) {
        ItemEditRequestMessage itemEditRequestMessage = Rent<ItemEditRequestMessage>();
        itemEditRequestMessage.Seq = seq;
        itemEditRequestMessage.Inventory = inventory;
        itemEditRequestMessage.Slot = slot;
        itemEditRequestMessage.ExpectedValue = value;
        itemEditRequestMessage.Edit = edit;
        SendWithResult(itemEditRequestMessage, seq, RequestKind.ItemEdit);
    }

    public void SendFurnitureSet(byte kind, int setIndex, int designIndex, int delta, string name) {
        SendFurnitureSet(NextSeq(), (FurnitureSetRequestKind)kind, setIndex, designIndex, delta, name);
    }

    public void SendFurnitureSet(int seq, FurnitureSetRequestKind kind, int setIndex, int designIndex, int delta, string name) {
        string name2 = ((kind > FurnitureSetRequestKind.Rename) ? "" : WorldSnapshotBuilder.SanitizeString(name, 20));
        if (FurnitureSetRequestMessage.Validate(seq, kind, setIndex, designIndex, delta, name2) != null) {
            Skip(seq);
            return;
        }
        FurnitureSetRequestMessage furnitureSetRequestMessage = Rent<FurnitureSetRequestMessage>();
        furnitureSetRequestMessage.Seq = seq;
        furnitureSetRequestMessage.Kind = (byte)kind;
        furnitureSetRequestMessage.SetIndex = setIndex;
        furnitureSetRequestMessage.DesignIndex = designIndex;
        furnitureSetRequestMessage.Delta = delta;
        furnitureSetRequestMessage.Name = name2;
        SendWithResult(furnitureSetRequestMessage, seq, RequestKind.FurnitureSet);
    }

    void IInventorySlotRecorder.Before(IInventory inventory, int slot) {
        if (PredictionSequence != 0) {
            PredictSlot(PredictionSequence, inventory, slot);
        }
    }

    internal void PredictSlot(int seq, IInventory inventory, int slot) {
        if (inventory == null) {
            throw new ArgumentNullException("inventory");
        }
        if (m_actor.TryResolve(inventory, out var inventoryRef)) {
            m_slots.Predict(seq, new SlotKey(inventoryRef, slot), new SlotValue(inventory.GetSlotValue(slot), inventory.GetSlotCount(slot)));
            MarkPredicted(seq);
        }
        else {
            UnresolvedInventoryCount++;
            UnresolvedSlots++;
        }
    }

    public void PredictCell(int seq, Point3 point, int value) {
        m_cells.Predict(seq, point, m_actor.GetCell(point));
        MarkPredicted(seq);
        m_actor.WritePredictedCell(point, value);
    }

    public bool OnServerCell(Point3 point, int value) {
        return m_cells.TryDeferServerValue(point, value);
    }

    public bool OnServerSlot(InventoryRef inventory, int slot, int value, int count) {
        return m_slots.TryDeferServerValue(new SlotKey(inventory, slot), new SlotValue(value, count));
    }

    public bool FilterServerSlot(IInventory inventory, int slot, int value, int count) {
        if (inventory != null && m_actor.TryResolve(inventory, out var inventoryRef)) {
            return OnServerSlot(inventoryRef, slot, value, count);
        }
        return false;
    }

    public void OnChunkUnloaded(Point2 coords) {
        m_cells.Drop((Point3 point) => point.X >> 4 == coords.X && point.Z >> 4 == coords.Y);
    }

    public void OnEntityDespawned(int netId) {
        m_slots.Drop((SlotKey key) => key.Inventory.NetId == netId);
    }

    public void OnResult(ActionResultMessage result) {
        ArgumentNullException.ThrowIfNull(result, "result");
        if (!m_pending.TryGetValue(result.Seq, out var value)) {
            UnknownResults++;
            return;
        }
        Release(value);
        ResultsHandled++;
        LastOutcome = (ActionOutcome)result.Outcome;
        LastRefusal = (ActionRefusal)result.Refusal;
        if (value.Kind == RequestKind.AimStart && result.Seq == AimSeq && result.Outcome == 14) {
            m_aimStopped = true;
        }
        if ((result.Flags & 1) != 0) {
            m_actor.PlayUiClick();
        }
        foreach (ActionSound sound in result.Sounds) {
            m_actor.PlaySound(sound);
        }
        IClientActor actor = m_actor;
        switch ((ActionOutcome)result.Outcome) {
        case ActionOutcome.Used:
        case ActionOutcome.Interacted:
            if (value.Kind == RequestKind.Interact) {
                actor.Poke();
            }
            break;
        case ActionOutcome.Placed:
            if (value.Kind == RequestKind.Interact && !value.PlacePredicted) {
                actor.PlayPlaceSound(value.Position);
                actor.Poke();
            }
            break;
        case ActionOutcome.Hit:
            if (value.Kind == RequestKind.Hit) {
                actor.ShowHit(result.HitPoint, result.HitDirection, result.HitValue);
            }
            break;
        case ActionOutcome.Missed:
            if (value.Kind == RequestKind.Hit) {
                actor.ShowMiss(value.Position, value.Direction);
            }
            break;
        case ActionOutcome.Dismount:
            if (value.Kind == RequestKind.Dismount) {
                actor.StartDismounting();
            }
            break;
        }
    }

    public void Update(double now) {
        int num = 0;
        Pending pending = default;
        while (submissionOrder.Count != 0) {
            if (m_pending.TryGetValue(submissionOrder.Peek(), out var value)) {
                if (now - value.Time < 10.0) {
                    break;
                }
                submissionOrder.Dequeue();
                Release(value);
                if (num == 0) {
                    pending = value;
                }
                num++;
                Timeouts++;
            }
            else {
                submissionOrder.Dequeue();
            }
        }
        if (num != 0) {
            Log.Warning("No result for action request {0} ({1}) in {2} s; its predictions show the server's values{3} (Net/Desync)", pending.Seq, pending.Kind, 10.0, (num == 1) ? "" : $" ({num - 1} more since the last line)");
        }
        if (m_unsentPredicted.Count == 0) {
            return;
        }
        m_abandoned.Clear();
        foreach (KeyValuePair<int, double> item in m_unsentPredicted) {
            if (item.Key != PredictionSequence && now - item.Value >= 10.0) {
                m_abandoned.Add(item.Key);
            }
        }
        foreach (int item2 in m_abandoned) {
            Log.Warning($"Action request {item2} predicted but was never sent; its predictions show the server's values (Net/Desync)");
            ReleaseUnsent(item2);
        }
        m_abandoned.Clear();
    }

    private void Release(Pending pending) {
        int seq = pending.Seq;
        m_pending.Remove(seq);
        if (pending.Predicted) {
            m_predictingCount--;
        }
        m_cells.Resolve(seq, m_restoreCell);
        m_slots.Resolve(seq, m_restoreSlot);
    }

    public void SendInteract(ActionContext context, Ray3 ray, bool placePredicted, Vector3 position) {
        InteractRequestMessage interactRequestMessage = Rent<InteractRequestMessage>();
        interactRequestMessage.Context = context;
        interactRequestMessage.Ray = ray;
        Pending pending = SendWithResult(interactRequestMessage, context.Seq);
        if (pending != null) {
            pending.Position = position;
            pending.PlacePredicted = placePredicted;
        }
    }

    public void SendDigStart(ActionContext context, CellFace face, Ray3 ray) {
        if (!IsActionCell(face.Point)) {
            Skip(context.Seq);
            return;
        }
        DigStartMessage digStartMessage = Rent<DigStartMessage>();
        digStartMessage.Context = context;
        digStartMessage.Face = face;
        digStartMessage.Ray = ray;
        SendWithoutResult(digStartMessage, context.Seq);
    }

    public void SendDigCancel() {
        SendWithoutResult(Rent<DigCancelMessage>());
    }

    public void SendDigComplete(ActionContext context, CellFace face, Ray3 ray) {
        if (!IsActionCell(face.Point)) {
            Skip(context.Seq);
            return;
        }
        DigCompleteMessage digCompleteMessage = Rent<DigCompleteMessage>();
        digCompleteMessage.Context = context;
        digCompleteMessage.Ray = ray;
        digCompleteMessage.Face = face;
        SendWithResult(digCompleteMessage, context.Seq, RequestKind.DigComplete);
    }

    public void SendHit(ActionContext context, Ray3 ray, int target, Vector3 point) {
        if ((uint)(target - 1) > 268435454u) {
            Skip(context.Seq);
            return;
        }
        HitRequestMessage hitRequestMessage = Rent<HitRequestMessage>();
        hitRequestMessage.Context = context;
        hitRequestMessage.Ray = ray;
        hitRequestMessage.TargetNetId = target;
        hitRequestMessage.HitPoint = point;
        Pending pending = SendWithResult(hitRequestMessage, context.Seq, RequestKind.Hit);
        if (pending != null) {
            pending.Position = point;
            pending.Direction = ray.Direction;
        }
    }

    public void SendDrop(ActionContext context, DropKind kind, InventoryRef inventory, int slot, int value, int available, int count, Vector3 direction) {
        if (slot < 0 || count <= 0 || available <= 0) {
            Skip(context.Seq);
            return;
        }
        available = Math.Min(9999, available);
        DropRequestMessage dropRequestMessage = Rent<DropRequestMessage>();
        dropRequestMessage.Context = context;
        dropRequestMessage.Kind = (byte)kind;
        dropRequestMessage.Inventory = inventory;
        dropRequestMessage.Slot = slot;
        dropRequestMessage.ExpectedValue = value;
        dropRequestMessage.ExpectedCount = available;
        dropRequestMessage.Count = Math.Min(available, count);
        dropRequestMessage.Direction = direction;
        SendWithResult(dropRequestMessage, context.Seq, RequestKind.Drop);
    }

    public void SendPickBlock(ActionContext context, Ray3 ray) {
        PickBlockRequestMessage pickBlockRequestMessage = Rent<PickBlockRequestMessage>();
        pickBlockRequestMessage.Context = context;
        pickBlockRequestMessage.Ray = ray;
        SendWithResult(pickBlockRequestMessage, context.Seq, RequestKind.PickBlock);
    }

    public void SendActiveSlot(int index) {
        if ((uint)index <= 9u) {
            SetActiveSlotRequestMessage setActiveSlotRequestMessage = Rent<SetActiveSlotRequestMessage>();
            setActiveSlotRequestMessage.Index = index;
            SendWithoutResult(setActiveSlotRequestMessage);
        }
    }

    public void SendVisibleSlots(int count) {
        SetVisibleSlotsRequestMessage setVisibleSlotsRequestMessage = Rent<SetVisibleSlotsRequestMessage>();
        setVisibleSlotsRequestMessage.Count = Math.Clamp(count, 0, 10);
        SendWithoutResult(setVisibleSlotsRequestMessage);
    }

    public bool SendInventoryOp(int seq, InventoryOp operation, InventoryRef source, int sourceSlot, InventoryRef target, int targetSlot, DragMode mode, int count, bool processingOnly, SlotValue from, SlotValue to) {
        if (operation == InventoryOp.DragDrop) {
            count = 1;
        }
        if (operation > InventoryOp.CrossbowDraw || !InventoryOpRequestMessage.IsWireDragMode((int)mode)
            || count < ((operation != InventoryOp.CrossbowDraw) ? 1 : 0) || (sourceSlot | targetSlot) < 0) {
            Skip(seq);
            return false;
        }
        InventoryOpRequestMessage inventoryOpRequestMessage = Rent<InventoryOpRequestMessage>();
        inventoryOpRequestMessage.Seq = seq;
        inventoryOpRequestMessage.Op = (byte)operation;
        inventoryOpRequestMessage.Source = source;
        inventoryOpRequestMessage.SourceSlot = sourceSlot;
        inventoryOpRequestMessage.Target = target;
        inventoryOpRequestMessage.TargetSlot = targetSlot;
        inventoryOpRequestMessage.DragMode = (int)mode;
        inventoryOpRequestMessage.Count = Math.Min(count, 9999);
        inventoryOpRequestMessage.ProcessingOnly = processingOnly;
        inventoryOpRequestMessage.SourceValue = from.Value;
        inventoryOpRequestMessage.SourceCount = Math.Clamp(from.Count, 0, 9999);
        inventoryOpRequestMessage.TargetValue = to.Value;
        inventoryOpRequestMessage.TargetCount = Math.Clamp(to.Count, 0, 9999);
        return SendWithResult(inventoryOpRequestMessage, seq, RequestKind.InventoryOp) != null;
    }

    public void SendEditData(int seq, EditTarget target, Point3 point, Vector3 eye, InventoryRef inventory, int slot, int expectedValue) {
        if (target == EditTarget.Block && !IsActionCell(point)) {
            Skip(seq);
            return;
        }
        EditDataRequestMessage editDataRequestMessage = Rent<EditDataRequestMessage>();
        editDataRequestMessage.Seq = seq;
        editDataRequestMessage.Target = (byte)target;
        editDataRequestMessage.Point = point;
        editDataRequestMessage.Eye = eye;
        editDataRequestMessage.Inventory = inventory;
        editDataRequestMessage.Slot = slot;
        editDataRequestMessage.ExpectedValue = expectedValue;
        SendWithoutResult(editDataRequestMessage, seq);
    }

    public void SendFurnitureBuild(int sessionId, bool build, IReadOnlyList<FurnitureOpData> operations) {
        SendFurnitureBuild(NextSeq(), sessionId, build, (operations as List<FurnitureOpData>) ?? ((operations == null) ? null : new List<FurnitureOpData>(operations)));
    }

    public void SendFurnitureBuild(int seq, int sessionId, bool build, List<FurnitureOpData> operations) {
        if (sessionId < 0) {
            Skip(seq);
            return;
        }
        FurnitureBuildRequestMessage furnitureBuildRequestMessage = Rent<FurnitureBuildRequestMessage>();
        furnitureBuildRequestMessage.Seq = seq;
        furnitureBuildRequestMessage.SessionId = sessionId;
        furnitureBuildRequestMessage.Build = build;
        furnitureBuildRequestMessage.Ops.Clear();
        for (int i = 0; i < Math.Min(operations?.Count ?? 0, 1024); i++) {
            furnitureBuildRequestMessage.Ops.Add(operations[i]);
        }
        SendWithResult(furnitureBuildRequestMessage, seq, RequestKind.FurnitureBuild);
    }

    public void SendCreativeWorld(ActionContext context, CreativeWorldKind kind) {
        CreativeWorldRequestMessage creativeWorldRequestMessage = Rent<CreativeWorldRequestMessage>();
        creativeWorldRequestMessage.Context = context;
        creativeWorldRequestMessage.Kind = (byte)kind;
        SendWithResult(creativeWorldRequestMessage, context.Seq, RequestKind.CreativeWorld);
    }

    public void SendSleep(ActionContext context) {
        SleepRequestMessage sleepRequestMessage = Rent<SleepRequestMessage>();
        sleepRequestMessage.Context = context;
        SendWithResult(sleepRequestMessage, context.Seq, RequestKind.Sleep);
    }

    public void SendMount(ActionContext context, int id) {
        if ((uint)(id - 1) > 268435454u) {
            Skip(context.Seq);
            return;
        }
        MountRequestMessage mountRequestMessage = Rent<MountRequestMessage>();
        mountRequestMessage.Context = context;
        mountRequestMessage.SteedNetId = id;
        SendWithResult(mountRequestMessage, context.Seq, RequestKind.Mount);
    }

    public void SendDismount(ActionContext context) {
        DismountRequestMessage dismountRequestMessage = Rent<DismountRequestMessage>();
        dismountRequestMessage.Context = context;
        SendWithResult(dismountRequestMessage, context.Seq, RequestKind.Dismount);
    }

    public void SendWakeUp() {
        SendWithoutResult(Rent<WakeUpRequestMessage>());
    }

    public void SendUiClosed(int netId) {
        if ((uint)(netId - 1) <= 268435454u) {
            UiClosedMessage uiClosedMessage = Rent<UiClosedMessage>();
            uiClosedMessage.NetId = netId;
            SendWithoutResult(uiClosedMessage);
        }
    }

    public void SendAimStart(ActionContext context, Ray3 ray, int heldValue) {
        AimStartMessage aimStartMessage = Rent<AimStartMessage>();
        aimStartMessage.Context = context;
        aimStartMessage.Ray = ray;
        aimStartMessage.HeldValue = heldValue;
        m_aimStopped = false;
        m_lastAimRayTime = m_clock();
        m_AimSeq = SendWithResult(aimStartMessage, context.Seq, RequestKind.AimStart)?.Seq ?? 0;
        if (AimSeq == 0) {
            m_aimStopped = true;
        }
    }

    public void SendAimRay(Ray3 ray) {
        if (AimSeq == 0) {
            return;
        }
        double num = m_clock();
        if (!(num - m_lastAimRayTime < 0.05)) {
            m_lastAimRayTime = num;
            AimRayMessage aimRayMessage = Rent<AimRayMessage>();
            aimRayMessage.Seq = AimSeq;
            aimRayMessage.Ray = ray;
            if (SendWithoutResult(aimRayMessage)) {
                AimRaysSent++;
            }
        }
    }

    public void SendAimEnd(ActionContext context, Ray3 ray, AimEndKind kind) {
        if (HasAimHeld) {
            m_slots.Retag(int.MaxValue, context.Seq);
            m_HasAimHeld = false;
            MarkPredicted(context.Seq);
        }
        m_AimSeq = 0;
        m_aimStopped = false;
        AimEndMessage aimEndMessage = Rent<AimEndMessage>();
        aimEndMessage.Context = context;
        aimEndMessage.Ray = ray;
        aimEndMessage.Kind = (byte)kind;
        SendWithResult(aimEndMessage, context.Seq, RequestKind.AimEnd);
    }

    public void ReleaseAimHeld() {
        m_AimSeq = 0;
        m_aimStopped = false;
        if (m_HasAimHeld) {
            m_HasAimHeld = false;
            m_slots.ResolveExact(int.MaxValue, m_restoreSlot);
        }
    }

    public void OnAimStopped(AimStoppedMessage message) {
        ArgumentNullException.ThrowIfNull(message, "message");
        AimStopsReceived++;
        if (message.Seq == AimSeq && AimSeq != 0) {
            m_aimStopped = true;
        }
    }

    public bool TakeAimStop() {
        if (!m_aimStopped) {
            return false;
        }
        m_aimStopped = false;
        return true;
    }

    public void SendChoke() => SendWithoutResult(Rent<ChokeRequestMessage>());
}
