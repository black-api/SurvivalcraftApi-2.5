using System;
using System.Collections.Generic;
using Comms;
using Engine;

namespace Game;

public sealed class RemotePlayerActions {
    private struct DigRecord {
        public bool Active;

        public CellFace Face;

        public double Time;

        public double RealTime;

        public int Value;

        public double Gap;
    }

    private sealed class HeldHit {
        public int TargetNetId;

        public ActionContext Context;

        public Ray3 Ray;

        public Vector3 HitPoint;
    }

    private readonly NetworkClient m_client;

    private readonly IRemoteActor m_actor;

    private readonly GameActionWorld m_world;

    private readonly List<Message> m_queue = new List<Message>();

    private readonly List<ActionSound> m_sounds = new List<ActionSound>();

    private readonly Writer m_writer = new Writer();

    private HeldHit m_heldHit;

    private IActionPanel m_panel;

    private object m_furnitureSession;

    private readonly AimEngine m_aim = new AimEngine();

    public readonly long[] Refusals = new long[EnumUtils.GetEnumValues<ActionRefusal>().Count];

    public readonly long[] AimStops = new long[EnumUtils.GetEnumValues<AimStopReason>().Count];

    private double m_lastRefusalTime = double.NegativeInfinity;

    private double m_lastAimTime = double.NegativeInfinity;

    private double m_lastAimGap;

    private double m_lastGapEnd = double.NegativeInfinity;

    private double m_aimGapStart = double.NegativeInfinity;

    public long SoundsDropped;

    public long HeldHitsReplaced;

    public long HeldHitsRun;

    public long RequestsWithoutPlayer;

    private int m_lastSeq;

    private int m_panelId;

    private int m_sessionId;

    private int m_nextSessionId;

    private int m_skippedRefusals;

    private bool m_protocolError;

    private bool m_running;

    private bool m_uiClick;

    private bool m_ignoreAimEnd;

    private DigRecord m_dig;

    private ActionContext m_aimContext;

    public bool ChecksEnabled { get; set; } = true;

    public NetworkClient Client => m_client;

    public AimEngine Aim => m_aim;

    public long RefusedCount {
        get {
            long num = 0L;
            for (int i = 1; i < Refusals.Length; i++) {
                num += Refusals[i];
            }
            return num;
        }
    }

    public int LastSeq => m_lastSeq;

    public bool HasProtocolError => m_protocolError;

    public int QueuedCount => m_queue.Count;

    public bool HasHeldHit => m_heldHit != null;

    public bool HasDigRecord => m_dig.Active;

    public CellFace DigRecordFace => m_dig.Face;

    public double DigRecordTime => m_dig.Time;

    public IActionPanel OpenPanelEntity => m_panel;

    public int OpenPanelNetId {
        get {
            if (m_panel == null) {
                return 0;
            }
            return m_panelId;
        }
    }

    public object FurnitureSession => m_furnitureSession;

    public int FurnitureSessionId {
        get {
            if (m_furnitureSession == null) {
                return 0;
            }
            return m_sessionId;
        }
    }

    private ClientRateLimits Limits => ClientRateLimits.Get(m_client, m_world.RealTime);

    internal static bool IsSetNameAllowed(FurnitureSetRequestKind kind, string name) =>
        kind is not (FurnitureSetRequestKind.Create or FurnitureSetRequestKind.Rename) || WordList.IsAllowed(name);

    public static bool ApplyFurnitureSetRequest(SubsystemFurnitureBlockBehavior subsystem, FurnitureSetRequestKind kind, int setIndex, int designIndex, int moveDelta, string name, Action changed) {
        ArgumentNullException.ThrowIfNull(subsystem, "furniture");
        ArgumentNullException.ThrowIfNull(changed, "collectDesigns");
        if (!IsSetNameAllowed(kind, name))
            return false;
        ReadOnlyList<FurnitureSet> furnitureSets = subsystem.FurnitureSets;
        FurnitureSet furnitureSet = ((setIndex >= 0 && setIndex < furnitureSets.Count) ? furnitureSets[setIndex] : null);
        switch ((byte)kind) {
        case 0:
            if (furnitureSets.Count < 32) {
                subsystem.NewFurnitureSet(name ?? string.Empty, null);
                return true;
            }
            break;
        case 1:
            if (furnitureSet != null) {
                subsystem.RenameFurnitureSet(furnitureSet, name ?? "");
                return true;
            }
            break;
        case 2:
            if (furnitureSet != null) {
                subsystem.DeleteFurnitureSet(furnitureSet);
                changed();
                return true;
            }
            break;
        case 3:
            if (furnitureSet != null) {
                subsystem.MoveFurnitureSet(furnitureSet, moveDelta);
                return true;
            }
            break;
        case 4: {
            ReadOnlyList<FurnitureDesign> furnitureDesigns = subsystem.FurnitureDesigns;
            FurnitureDesign furnitureDesign = ((designIndex >= 0 && designIndex < furnitureDesigns.Count) ? furnitureDesigns[designIndex] : null);
            if (furnitureDesign != null && (setIndex < 0 || furnitureSet != null)) {
                subsystem.AddToFurnitureSet(furnitureDesign, furnitureSet);
                return true;
            }
            break;
        }
        }
        return false;
    }

    public RemotePlayerActions(NetworkClient client, IRemoteActor actor, GameActionWorld world) {
        if (client == null) {
            throw new ArgumentNullException("client");
        }
        if (actor == null) {
            throw new ArgumentNullException("actor");
        }
        if (world == null) {
            throw new ArgumentNullException("world");
        }
        m_client = client;
        m_actor = actor;
        m_world = world;
    }

    public bool IsPanelOpen(IReplicatedEntity entity) {
        if (m_panel != null && entity != null) {
            return m_panel.Entity == entity;
        }
        return false;
    }

    private bool BeginRequest(int seq) {
        if (m_protocolError) {
            return false;
        }
        if (seq <= m_lastSeq) {
            m_protocolError = true;
            string text = $"Action request Seq {seq} not above {m_lastSeq}";
            Log.Warning(string.Format("{0}: {1} (Net/Actions)", new object[2] { m_client.Name, text }));
            m_world.ProtocolError(m_client, "Actions: " + text);
            return false;
        }
        m_lastSeq = seq;
        return true;
    }

    private ActionRefusal CheckContext(in ActionContext context, bool checkEye, bool checkSlot) {
        if (!m_actor.IsAbleToAct) {
            return ActionRefusal.NotAble;
        }
        if (checkEye && ChecksEnabled && !ActionChecks.IsEyeNear(context.EyePosition, m_actor.EyePosition)) {
            return ActionRefusal.EyeTooFar;
        }
        if (!checkSlot) {
            return ActionRefusal.None;
        }
        return CheckSlot(in context);
    }

    private ActionRefusal CheckSlot(in ActionContext context) {
        m_actor.ActiveSlotIndex = context.ActiveSlotIndex;
        if (m_actor.ActiveSlotIndex != context.ActiveSlotIndex) {
            return ActionRefusal.SlotMismatch;
        }
        if (m_actor.HeldContents != context.HeldContents) {
            return ActionRefusal.HeldMismatch;
        }
        return ActionRefusal.None;
    }

    private ActionRefusal CheckBlockTarget(Vector3 eye, Point3 point, int expectedValue) {
        if (!m_actor.IsAbleToAct) {
            return ActionRefusal.NotAble;
        }
        if (ChecksEnabled && !ActionChecks.IsEyeNear(eye, m_actor.EyePosition)) {
            return ActionRefusal.EyeTooFar;
        }
        if (Terrain.ReplaceLight(m_actor.GetCellValue(point), 0) != Terrain.ReplaceLight(expectedValue, 0)) {
            return ActionRefusal.CellChanged;
        }
        if (!ActionChecks.IsReachable(eye, new Vector3(point) + new Vector3(0.5f), m_actor.Reach)) {
            return ActionRefusal.OutOfReach;
        }
        return ActionRefusal.None;
    }

    private ActionRefusal CheckItemTarget(InventoryRef source, int slot, int expected, out IInventory inventory) {
        inventory = null;
        if (!m_actor.IsAbleToAct) {
            return ActionRefusal.NotAble;
        }
        if (m_actor.IsCatalogSlot(source, slot)) {
            return ActionRefusal.BadInventory;
        }
        inventory = m_actor.Resolve(source);
        if (inventory == null || slot >= inventory.SlotsCount) {
            return ActionRefusal.BadInventory;
        }
        if (inventory.GetSlotCount(slot) <= 0 || inventory.GetSlotValue(slot) != expected) {
            return ActionRefusal.StaleSlots;
        }
        return ActionRefusal.None;
    }

    private ActionRefusal ResolveSlot(InventoryRef source, ref int slot, int value, int count, out IInventory inventory) {
        inventory = null;
        if (m_actor.IsCatalogSlot(source, slot)) {
            if (!m_actor.IsCreative || m_actor.NetId != source.NetId) {
                return ActionRefusal.NotCreative;
            }
            inventory = m_actor.ResolveCatalog(source, value, out slot);
            if (inventory != null) {
                return ActionRefusal.None;
            }
            return ActionRefusal.StaleSlots;
        }
        inventory = m_actor.Resolve(source);
        if (inventory == null && m_panel != null && m_panelId == source.NetId && m_panel.Exists) {
            inventory = m_panel.GetInventory((NetComponentKind)source.Kind);
        }
        if (inventory == null) {
            if (m_actor.NetId == source.NetId || (m_panel != null && m_panelId == source.NetId)) {
                return ActionRefusal.BadInventory;
            }
            return ActionRefusal.NoPanel;
        }
        if ((uint)slot >= (uint)inventory.SlotsCount) {
            return ActionRefusal.BadInventory;
        }
        if (inventory.GetSlotCount(slot) != count || (count > 0 && inventory.GetSlotValue(slot) != value)) {
            return ActionRefusal.StaleSlots;
        }
        return ActionRefusal.None;
    }

    private void BeginRun(ActionContext context) {
        m_sounds.Clear();
        m_uiClick = false;
        m_actor.BeginContext(in context);
        m_running = true;
        NetScopes.IsRunningRemoteRequest = true;
    }

    private void BeginCapture() {
        m_sounds.Clear();
        m_uiClick = false;
        m_actor.BeginCapture();
        m_running = true;
        NetScopes.IsRunningRemoteRequest = true;
    }

    private void EndRun() {
        NetScopes.IsRunningRemoteRequest = false;
        m_running = false;
        m_actor.EndContext(m_sounds);
    }

    private static T Rent<T>() where T : Message {
        return (T)MessageRegistry.Get(typeof(T)).Rent();
    }

    private ActionResultMessage NewResult(int seq, ActionOutcome outcome, ActionRefusal refusal = ActionRefusal.None) {
        ActionResultMessage actionResultMessage = Rent<ActionResultMessage>();
        actionResultMessage.Seq = seq;
        actionResultMessage.Outcome = (byte)outcome;
        actionResultMessage.Refusal = (byte)refusal;
        if (m_uiClick) {
            actionResultMessage.Flags |= 1;
        }
        m_uiClick = false;
        foreach (ActionSound sound in m_sounds) {
            if (actionResultMessage.Sounds.Count < 8 && SoundNames.IsValid(sound.Name)) {
                actionResultMessage.Sounds.Add(sound);
            }
            else {
                SoundsDropped++;
            }
        }
        m_sounds.Clear();
        return actionResultMessage;
    }

    private void QueueResult(ActionResultMessage result) {
        Refusals[result.Refusal]++;
        m_queue.Add(result);
    }

    private void Accept(int seq, ActionOutcome outcome) {
        QueueResult(NewResult(seq, outcome));
    }

    private void Refuse(int seq, string action, ActionRefusal reason) {
        QueueResult(NewResult(seq, ActionOutcome.Refused, reason));
        LogRefusal(action, reason);
    }

    private void LogRefusal(string action, ActionRefusal reason) {
        double realTime = m_world.RealTime;
        if (realTime - m_lastRefusalTime >= 1.0) {
            m_lastRefusalTime = realTime;
            m_skippedRefusals = 0;
        }
        else {
            m_skippedRefusals++;
        }
    }

    private bool TryQueue(Message message) {
        MessageInfo messageInfo = MessageRegistry.Get(message.GetType());
        m_writer.Length = 0;
        try {
            message.Write(m_writer);
        }
        catch (ArgumentException ex) {
            Log.Warning(string.Format("{0} for {1} not sent: {2} (Net/Actions)", new object[3] {
                message.GetType().Name,
                m_client.Name,
                ex.Message
            }));
            goto IL_00c9;
        }
        if (m_writer.Length > messageInfo.MaxSize) {
            Log.Warning(string.Format("{0} for {1} not sent: {2} bytes (Net/Actions)", new object[3] {
                message.GetType().Name,
                m_client.Name,
                m_writer.Length
            }));
            goto IL_00c9;
        }
        m_queue.Add(message);
        return true;
        IL_00c9:
        messageInfo.Return(message);
        return false;
    }

    public void Flush(NetTransport transport) {
        if (transport == null) {
            throw new ArgumentNullException("transport");
        }
        for (int i = 0; i < m_queue.Count; i++) {
            transport.Send(m_client, m_queue[i]);
        }
        m_queue.Clear();
    }

    public void Flush(Action<Message> send) {
        if (send == null) {
            throw new ArgumentNullException("send");
        }
        for (int i = 0; i < m_queue.Count; i++) {
            send(m_queue[i]);
        }
        m_queue.Clear();
    }

    public void Close() {
        if (m_panel != null) {
            ClosePanel("closed");
        }
        m_furnitureSession = null;
        m_heldHit = null;
        if (m_aim.IsAiming) {
            if (m_actor.Exists) {
                RunAim(AimState.Cancelled);
            }
            m_aim.End();
        }
        m_sounds.Clear();
        if (m_dig.Active && m_actor.Exists) {
            m_actor.SetRemoteDig(null, 0f);
        }
        m_dig = default;
        foreach (Message item in m_queue) {
            MessageRegistry.Get(item.GetType()).Return(item);
        }
        m_queue.Clear();
    }

    public void OpenPanel(UiKind kind, IActionPanel panel) {
        ArgumentNullException.ThrowIfNull(panel, "panel");
        byte b = (byte)kind;
        if (b < 1 || b > 4 && !CustomBlockEntityPanelRegistry.IsRegisteredPanel(b)) {
            throw new ArgumentException("Not a panel kind: " + kind.ToString() + ".");
        }
        if (m_panel != null && m_panel != panel) {
            ClosePanel("replaced");
        }
        int num = m_world.Register(panel.Entity);
        if (num <= 0) {
            Log.Warning(string.Format("{0}: a {1} panel cannot be replicated (no NetId); not opened (Net/Actions)", new object[2] { m_client.Name, kind }));
            return;
        }
        m_panel = panel;
        m_panelId = num;
        m_world.Recheck(panel.Entity);
        OpenUiMessage openUiMessage = Rent<OpenUiMessage>();
        openUiMessage.Kind = (byte)kind;
        openUiMessage.NetId = num;
        TryQueue(openUiMessage);
    }

    private void ClosePanel(string reason) {
        IActionPanel panel = m_panel;
        m_panel = null;
        m_panelId = 0;
        m_world.Recheck(panel.Entity);
    }

    public void PlayUiClick() {
        if (m_running) {
            m_uiClick = true;
        }
    }

    public void OpenDialog(UiKind kind, Point3 point, string url) {
        OpenUiMessage openUiMessage = Rent<OpenUiMessage>();
        openUiMessage.Kind = (byte)kind;
        switch (kind) {
        case UiKind.Sign:
            openUiMessage.Point = point;
            break;
        case UiKind.OpenUrl:
            openUiMessage.Url = url;
            break;
        default:
            throw new ArgumentException("Not a dialog kind: " + kind.ToString() + ".");
        case UiKind.LinkError:
            break;
        }
        TryQueue(openUiMessage);
    }

    public int OpenFurnitureBuild(object session, int index, FurnitureDesignRecord record) {
        ArgumentNullException.ThrowIfNull(session, "session");
        OpenFurnitureBuildMessage openFurnitureBuildMessage = Rent<OpenFurnitureBuildMessage>();
        openFurnitureBuildMessage.SessionId = m_nextSessionId + 1;
        openFurnitureBuildMessage.SourceDesignIndex = index;
        record.Name = FurnitureDesign.GetNameForOthers(record.Name);
        openFurnitureBuildMessage.Design = record;
        if (!TryQueue(openFurnitureBuildMessage)) {
            return 0;
        }
        m_nextSessionId++;
        m_furnitureSession = session;
        m_sessionId = m_nextSessionId;
        return m_sessionId;
    }

    public void Handle(InteractRequestMessage m) {
        ActionContext context = m.Context;
        if (!BeginRequest(context.Seq)) {
            return;
        }
        ActionRefusal actionRefusal = ActionRefusal.None;
        actionRefusal = (Limits.AllowInteract(m_world.RealTime) ? CheckContext(in context, checkEye: true, checkSlot: true) : ActionRefusal.RateLimited);
        if (actionRefusal != ActionRefusal.None) {
            Refuse(context.Seq, "InteractRequest", actionRefusal);
            return;
        }
        BeginRun(context);
        ActionOutcome actionOutcome;
        try {
            actionOutcome = m_actor.Interact(m.Ray);
        }
        finally {
            EndRun();
        }
        if (actionOutcome != ActionOutcome.None) {
            Accept(context.Seq, actionOutcome);
        }
        else {
            Refuse(context.Seq, "InteractRequest", ActionRefusal.GameRule);
        }
    }

    public void Handle(PickBlockRequestMessage m) {
        ActionContext context = m.Context;
        if (!BeginRequest(context.Seq)) {
            return;
        }
        ActionRefusal actionRefusal = ActionRefusal.None;
        actionRefusal = (Limits.AllowPickBlock(m_world.RealTime) ? CheckContext(in context, checkEye: true, checkSlot: true) : ActionRefusal.RateLimited);
        if (actionRefusal == ActionRefusal.None && !m_actor.IsCreative) {
            actionRefusal = ActionRefusal.NotCreative;
        }
        if (actionRefusal != ActionRefusal.None) {
            Refuse(context.Seq, "PickBlockRequest", actionRefusal);
            return;
        }
        BeginRun(context);
        bool flag;
        try {
            flag = m_actor.PickBlockType(m.Ray);
        }
        finally {
            EndRun();
        }
        if (flag) {
            Accept(context.Seq, ActionOutcome.Picked);
        }
        else {
            Refuse(context.Seq, "PickBlockRequest", ActionRefusal.GameRule);
        }
    }

    public void Handle(CreativeWorldRequestMessage m) {
        ActionContext context = m.Context;
        if (!BeginRequest(context.Seq)) {
            return;
        }
        ActionRefusal actionRefusal = ActionRefusal.None;
        actionRefusal = (Limits.AllowWorldRequest(m_world.RealTime) ? CheckContext(in context, checkEye: true, checkSlot: false) : ActionRefusal.RateLimited);
        if (actionRefusal == ActionRefusal.None && !m_actor.IsCreative) {
            actionRefusal = ActionRefusal.NotCreative;
        }
        if (actionRefusal != ActionRefusal.None) {
            Refuse(context.Seq, "CreativeWorldRequest", actionRefusal);
            return;
        }
        BeginRun(context);
        bool flag;
        try {
            flag = m_actor.ChangeWorld((CreativeWorldKind)m.Kind);
        }
        finally {
            EndRun();
        }
        if (flag) {
            Accept(context.Seq, WeatherControls.IsWeatherKind(m.Kind) ? ActionOutcome.CreativeWeather : ActionOutcome.WorldChanged);
        }
        else {
            Refuse(context.Seq, "CreativeWorldRequest", ActionRefusal.GameRule);
        }
    }

    public void Handle(SleepRequestMessage m) {
        ActionContext context = m.Context;
        if (!BeginRequest(context.Seq)) {
            return;
        }
        ActionRefusal actionRefusal = ActionRefusal.None;
        actionRefusal = (Limits.AllowSleepRequest(m_world.RealTime) ? CheckContext(in context, checkEye: true, checkSlot: false) : ActionRefusal.RateLimited);
        if (actionRefusal != ActionRefusal.None) {
            Refuse(context.Seq, "SleepRequest", actionRefusal);
            return;
        }
        BeginRun(context);
        bool flag;
        try {
            flag = m_actor.Sleep();
        }
        finally {
            EndRun();
        }
        if (flag) {
            Accept(context.Seq, ActionOutcome.Slept);
        }
        else {
            Refuse(context.Seq, "SleepRequest", ActionRefusal.GameRule);
        }
    }

    public void Handle(DismountRequestMessage m) {
        ActionContext context = m.Context;
        if (!BeginRequest(context.Seq)) {
            return;
        }
        ActionRefusal actionRefusal = ActionRefusal.None;
        if (!Limits.AllowMountRequest(m_world.RealTime)) {
            actionRefusal = ActionRefusal.RateLimited;
        }
        else if (!m_actor.IsMounted) {
            actionRefusal = ActionRefusal.NotMounted;
        }
        if (actionRefusal != ActionRefusal.None) {
            Refuse(context.Seq, "DismountRequest", actionRefusal);
            return;
        }
        BeginRun(context);
        bool flag;
        try {
            flag = m_actor.Dismount();
        }
        finally {
            EndRun();
        }
        if (flag) {
            Accept(context.Seq, ActionOutcome.Dismount);
        }
        else {
            Refuse(context.Seq, "DismountRequest", ActionRefusal.GameRule);
        }
    }

    public void Handle(MountRequestMessage m) {
        ActionContext context = m.Context;
        if (!BeginRequest(context.Seq)) {
            return;
        }
        ActionRefusal actionRefusal = ActionRefusal.None;
        actionRefusal = (Limits.AllowMountRequest(m_world.RealTime) ? CheckContext(in context, checkEye: true, checkSlot: false) : ActionRefusal.RateLimited);
        if (actionRefusal == ActionRefusal.None) {
            MountTargetState target;
            if (m_actor.IsMounted) {
                actionRefusal = ActionRefusal.AlreadyMounted;
            }
            else if (!m_actor.TryGetMountTarget(m.SteedNetId, out target)) {
                actionRefusal = ActionRefusal.NoTarget;
            }
            else {
                float num = m_world.Ping(m_client);
                actionRefusal = ActionChecks.CheckMount(context.EyePosition, m_actor.EyePosition, m_actor.Velocity, m_actor.RunSpeed, target, num, m_world.RealTime, GetTargetHistoryWindow(num));
            }
        }
        if (actionRefusal != ActionRefusal.None) {
            Refuse(context.Seq, "MountRequest", actionRefusal);
            return;
        }
        BeginRun(context);
        bool flag;
        try {
            flag = m_actor.Mount(m.SteedNetId);
        }
        finally {
            EndRun();
        }
        if (flag) {
            Accept(context.Seq, ActionOutcome.Mount);
        }
        else {
            Refuse(context.Seq, "MountRequest", ActionRefusal.GameRule);
        }
    }

    public void Handle(BlockEditRequestMessage m) {
        if (!BeginRequest(m.Seq)) {
            return;
        }
        ActionRefusal actionRefusal = ActionRefusal.None;
        actionRefusal = (Limits.AllowEdit(m_world.RealTime) ? CheckBlockTarget(m.Eye, m.Point, m.ExpectedValue) : ActionRefusal.RateLimited);
        if (actionRefusal != ActionRefusal.None) {
            Refuse(m.Seq, "BlockEditRequest", actionRefusal);
            return;
        }
        BeginCapture();
        bool flag;
        try {
            flag = m_actor.EditBlock(m.Point, m.ExpectedValue, m.Edit);
        }
        finally {
            EndRun();
        }
        if (flag) {
            Accept(m.Seq, ActionOutcome.Edited);
        }
        else {
            Refuse(m.Seq, "BlockEditRequest", ActionRefusal.BadEdit);
        }
    }

    public void Handle(ItemEditRequestMessage m) {
        if (!BeginRequest(m.Seq)) {
            return;
        }
        ActionRefusal actionRefusal = ActionRefusal.None;
        if (!Limits.AllowEdit(m_world.RealTime)) {
            actionRefusal = ActionRefusal.RateLimited;
        }
        IInventory inventory = null;
        if (actionRefusal == ActionRefusal.None) {
            actionRefusal = CheckItemTarget(m.Inventory, m.Slot, m.ExpectedValue, out inventory);
        }
        if (actionRefusal != ActionRefusal.None) {
            Refuse(m.Seq, "ItemEditRequest", actionRefusal);
            return;
        }
        BeginCapture();
        bool flag;
        try {
            flag = m_actor.EditItem(inventory, m.Slot, m.ExpectedValue, m.Edit);
        }
        finally {
            EndRun();
        }
        if (flag) {
            Accept(m.Seq, ActionOutcome.Edited);
        }
        else {
            Refuse(m.Seq, "ItemEditRequest", ActionRefusal.BadEdit);
        }
    }

    public void Handle(FurnitureSetRequestMessage m) {
        if (!BeginRequest(m.Seq)) {
            return;
        }
        ActionRefusal actionRefusal = ActionRefusal.None;
        if (!Limits.AllowFurnitureSetRequest(m_world.RealTime)) {
            actionRefusal = ActionRefusal.RateLimited;
        }
        else if (!m_actor.IsAbleToAct) {
            actionRefusal = ActionRefusal.NotAble;
        }
        if (actionRefusal == ActionRefusal.None && !m_actor.IsCreative) {
            actionRefusal = ActionRefusal.NotCreative;
        }
        if (actionRefusal != ActionRefusal.None) {
            Refuse(m.Seq, "FurnitureSetRequest", actionRefusal);
            return;
        }
        BeginCapture();
        bool flag;
        try {
            var kind = (FurnitureSetRequestKind)m.Kind;
            flag = m_actor.EditFurnitureSets(kind, m.SetIndex, m.DesignIndex, m.Delta, m.Name);
        }
        finally {
            EndRun();
        }
        if (flag) {
            Accept(m.Seq, ActionOutcome.FurnitureSet);
        }
        else {
            Refuse(m.Seq, "FurnitureSetRequest", ActionRefusal.GameRule);
        }
    }

    public void Handle(FurnitureBuildRequestMessage m) {
        if (!BeginRequest(m.Seq)) {
            return;
        }
        ActionRefusal actionRefusal = ActionRefusal.None;
        if (!Limits.AllowFurnitureBuild(m_world.RealTime)) {
            actionRefusal = ActionRefusal.RateLimited;
        }
        else if (!m_actor.IsAbleToAct) {
            actionRefusal = ActionRefusal.NotAble;
        }
        object furnitureSession = m_furnitureSession;
        if (furnitureSession == null || m.SessionId != m_sessionId) {
            actionRefusal = ActionRefusal.BadEdit;
        }
        else {
            m_furnitureSession = null;
        }
        if (actionRefusal != ActionRefusal.None) {
            Refuse(m.Seq, "FurnitureBuildRequest", actionRefusal);
            return;
        }
        BeginCapture();
        bool flag;
        try {
            flag = m_actor.BuildFurniture(furnitureSession, m.Build, m.Ops);
        }
        finally {
            EndRun();
        }
        if (flag) {
            Accept(m.Seq, ActionOutcome.Built);
        }
        else {
            Refuse(m.Seq, "FurnitureBuildRequest", ActionRefusal.BadEdit);
        }
    }

    public void Handle(DropRequestMessage m) {
        ActionContext context = m.Context;
        if (!BeginRequest(context.Seq)) {
            return;
        }
        ActionRefusal actionRefusal = ActionRefusal.None;
        actionRefusal = (Limits.AllowDrop(m_world.RealTime) ? CheckContext(in context, checkEye: true, checkSlot: true) : ActionRefusal.RateLimited);
        int slot = m.Slot;
        IInventory inventory = null;
        if (actionRefusal == ActionRefusal.None) {
            actionRefusal = ResolveSlot(m.Inventory, ref slot, m.ExpectedValue, m.ExpectedCount, out inventory);
        }
        if (actionRefusal != ActionRefusal.None) {
            Refuse(context.Seq, "DropRequest", actionRefusal);
            return;
        }
        BeginRun(context);
        try {
            int slotValue = inventory.GetSlotValue(slot);
            int num = inventory.RemoveSlotItems(slot, m.Count);
            if (num > 0) {
                m_actor.Drop((DropKind)m.Kind, slotValue, num, m.Direction);
            }
        }
        finally {
            EndRun();
        }
        Accept(context.Seq, ActionOutcome.Dropped);
    }

    public void Handle(InventoryOpRequestMessage m) {
        if (!BeginRequest(m.Seq)) {
            return;
        }
        ActionRefusal actionRefusal = ActionRefusal.None;
        if (!Limits.AllowInventoryOperation(m_world.RealTime)) {
            actionRefusal = ActionRefusal.RateLimited;
        }
        else if (!m_actor.IsAbleToAct) {
            actionRefusal = ActionRefusal.NotAble;
        }
        int slot = m.SourceSlot;
        int slot2 = m.TargetSlot;
        IInventory inventory = null;
        IInventory inventory2 = null;
        if (actionRefusal == ActionRefusal.None) {
            actionRefusal = ResolveSlot(m.Source, ref slot, m.SourceValue, m.SourceCount, out inventory);
        }
        if (actionRefusal == ActionRefusal.None) {
            actionRefusal = ResolveSlot(m.Target, ref slot2, m.TargetValue, m.TargetCount, out inventory2);
        }
        if (actionRefusal == ActionRefusal.None && m.Op == 2) {
            if (inventory != inventory2 || slot != slot2) {
                actionRefusal = ActionRefusal.BadInventory;
            }
            else if (!InventoryOperations.CanPullCrossbow(inventory.GetSlotValue(slot))) {
                actionRefusal = ActionRefusal.GameRule;
            }
        }
        else if (actionRefusal == ActionRefusal.None && (m.Op > 2 || (inventory == inventory2 && slot == slot2))) {
            actionRefusal = ActionRefusal.BadInventory;
        }
        if (actionRefusal != ActionRefusal.None) {
            Refuse(m.Seq, "InventoryOpRequest", actionRefusal);
            return;
        }
        BeginCapture();
        try {
            m_actor.SetInteracting(inventory, interacting: true);
            if (inventory2 != inventory) {
                m_actor.SetInteracting(inventory2, interacting: true);
            }
            switch (m.Op) {
            case 0:
                InventoryOperations.MoveItems(inventory, slot, inventory2, slot2, m.Count);
                break;
            case 1:
                InventoryOperations.DragDrop(inventory, slot, m.DragMode, inventory2, slot2, m.ProcessingOnly);
                break;
            case 2:
                InventoryOperations.SetCrossbowDraw(inventory, slot, m.Count);
                break;
            }
        }
        finally {
            m_actor.SetInteracting(inventory, interacting: false);
            if (inventory2 != inventory) {
                m_actor.SetInteracting(inventory2, interacting: false);
            }
            EndRun();
        }
        Accept(m.Seq, ActionOutcome.Moved);
    }

    public void Handle(EditDataRequestMessage m) {
        if (!BeginRequest(m.Seq)) {
            return;
        }
        IInventory inventory = null;
        ActionRefusal actionRefusal;
        if (Limits.AllowEdit(m_world.RealTime)) {
            actionRefusal = ((m.Target == 0) ? CheckBlockTarget(m.Eye, m.Point, m.ExpectedValue) : CheckItemTarget(m.Inventory, m.Slot, m.ExpectedValue, out inventory));
        }
        else {
            actionRefusal = ActionRefusal.RateLimited;
        }
        if (actionRefusal != ActionRefusal.None) {
            LogRefusal("EditData", actionRefusal);
            return;
        }
        BeginCapture();
        bool flag;
        UiKind kind;
        string text;
        try {
            flag = m_actor.TryGetEditData((EditTarget)m.Target, m.Point, inventory, m.Slot, m.ExpectedValue, out kind, out text);
        }
        finally {
            EndRun();
        }
        m_sounds.Clear();
        if (!flag) {
            LogRefusal("EditData", ActionRefusal.BadEdit);
            return;
        }
        OpenUiMessage openUiMessage = Rent<OpenUiMessage>();
        openUiMessage.Kind = (byte)kind;
        openUiMessage.Point = m.Point;
        openUiMessage.Target = m.Target;
        openUiMessage.Inventory = m.Inventory;
        openUiMessage.Slot = m.Slot;
        openUiMessage.ExpectedValue = m.ExpectedValue;
        openUiMessage.Text = text;
        TryQueue(openUiMessage);
    }

    public void Handle(SetActiveSlotRequestMessage m) {
        if (!m_protocolError) {
            Limits.CountStateRequest(m_world.RealTime);
            if (m_actor.Exists) {
                m_actor.ActiveSlotIndex = m.Index;
            }
            else {
                RequestsWithoutPlayer++;
            }
        }
    }

    public void Handle(SetVisibleSlotsRequestMessage m) {
        if (!m_protocolError) {
            Limits.CountStateRequest(m_world.RealTime);
            if (m_actor.Exists) {
                m_actor.VisibleSlotsCount = m.Count;
            }
            else {
                RequestsWithoutPlayer++;
            }
        }
    }

    public void Handle(UiClosedMessage m) {
        if (!m_protocolError) {
            Limits.CountUiClosed(m_world.RealTime);
            if (m_panel != null && m_panelId == m.NetId) {
                ClosePanel("client closed");
            }
        }
    }

    public void Handle(ChokeRequestMessage message) {
        if (m_protocolError || !Limits.AllowChokeRequest(m_world.RealTime))
            return;
        if (m_actor.Exists)
            m_actor.Choke();
        else
            RequestsWithoutPlayer++;
    }

    public void Handle(WakeUpRequestMessage m) {
        if (!m_protocolError && Limits.AllowWakeUpRequest(m_world.RealTime)) {
            if (m_actor.Exists) {
                m_actor.RequestWakeUp();
            }
            else {
                RequestsWithoutPlayer++;
            }
        }
    }

    public void Handle(DigCancelMessage m) {
        if (!m_protocolError) {
            Limits.CountStateRequest(m_world.RealTime);
            if (m_actor.Exists) {
                ForgetDig();
            }
            else {
                RequestsWithoutPlayer++;
            }
        }
    }

    private void ForgetDig() {
        if (m_dig.Active) {
            m_dig = default;
            if (m_actor.Exists) {
                m_actor.SetRemoteDig(null, 0f);
            }
        }
    }

    public void Handle(DigStartMessage m) {
        ActionContext context = m.Context;
        if (!BeginRequest(context.Seq)) {
            return;
        }
        Limits.CountStateRequest(m_world.RealTime);
        ActionRefusal actionRefusal = CheckContext(in context, checkEye: true, checkSlot: true);
        if (actionRefusal != ActionRefusal.None) {
            ForgetDig();
            LogRefusal("DigStart", actionRefusal);
            return;
        }
        BeginRun(context);
        bool flag;
        CellFace face;
        int value;
        try {
            flag = m_actor.RaycastDig(m.Ray, out face, out value);
        }
        finally {
            EndRun();
        }
        if (!flag || face.Point != m.Face.Point) {
            ForgetDig();
            LogRefusal("DigStart", ActionRefusal.NoTarget);
        }
        else if (!m_dig.Active || !(face.Point == m_dig.Face.Point)) {
            m_dig.Active = true;
            m_dig.Face = face;
            m_dig.Time = m_world.GameTime;
            m_dig.RealTime = m_world.RealTime;
            m_dig.Value = value;
            m_dig.Gap = m_world.MaxReceiveGap(m_client);
            m_actor.SetRemoteDig(face, 0f);
        }
    }

    public void Handle(DigCompleteMessage m) {
        ActionContext context = m.Context;
        if (!BeginRequest(context.Seq)) {
            return;
        }
        ActionRefusal actionRefusal = (Limits.AllowDigComplete(m_world.RealTime) ? CheckContext(in context, checkEye: true, checkSlot: true) : ActionRefusal.RateLimited);
        if (actionRefusal == ActionRefusal.None) {
            BeginRun(context);
            try {
                actionRefusal = CompleteDig(m.Face, m.Ray);
            }
            finally {
                EndRun();
            }
            ForgetDig();
        }
        if (actionRefusal == ActionRefusal.None) {
            Accept(context.Seq, ActionOutcome.Dug);
        }
        else {
            Refuse(context.Seq, "DigComplete", actionRefusal);
        }
    }

    private ActionRefusal CompleteDig(CellFace target, Ray3 ray) {
        if (!m_actor.RaycastDig(ray, out var face, out var value) || face.Point != target.Point) {
            return ActionRefusal.NoTarget;
        }
        float num = m_actor.CalculateDigTime(value);
        if (!(num >= 0f) || float.IsInfinity(num)) {
            return ActionRefusal.GameRule;
        }
        bool flag = m_dig.Active && face.Point == m_dig.Face.Point;
        if (num > 0f && !flag) {
            return ActionRefusal.DigTooFast;
        }
        if (flag && Terrain.ExtractContents(m_dig.Value) != Terrain.ExtractContents(value)) {
            return ActionRefusal.CellChanged;
        }
        if (!m_actor.IsLevelSufficient) {
            return ActionRefusal.LevelTooLow;
        }
        if (ChecksEnabled && num > 0f && !ActionChecks.IsDigTimeMet(Math.Max(m_world.GameTime - m_dig.Time, m_world.RealTime - m_dig.RealTime), m_world.Ping(m_client), m_world.ResendPeriod, m_dig.Gap, num)) {
            return ActionRefusal.DigTooFast;
        }
        m_actor.FinishDig(face, ray);
        return ActionRefusal.None;
    }

    public void Handle(HitRequestMessage m) {
        ActionContext context = m.Context;
        if (!BeginRequest(context.Seq)) {
            return;
        }
        ActionRefusal actionRefusal = (Limits.AllowHit(m_world.RealTime) ? CheckContext(in context, checkEye: true, checkSlot: true) : ActionRefusal.RateLimited);
        if (actionRefusal == ActionRefusal.None) {
            actionRefusal = CheckHitTarget(in context, m.TargetNetId);
            if (actionRefusal == ActionRefusal.None && ChecksEnabled &&
                m_actor.IsHitHidden(m.TargetNetId, m.Ray.Position, m.Ray.Direction, m.HitPoint))
                actionRefusal = ActionRefusal.NoTarget;
        }
        if (actionRefusal != ActionRefusal.None) {
            Refuse(context.Seq, "Hit", actionRefusal);
            return;
        }
        HeldHit heldHit = new HeldHit {
            Context = context,
            TargetNetId = m.TargetNetId,
            Ray = m.Ray,
            HitPoint = m.HitPoint
        };
        if (m_actor.IsHitGateOpen) {
            RunHit(heldHit);
            return;
        }
        if (m_heldHit != null) {
            HeldHitsReplaced++;
            Refuse(m_heldHit.Context.Seq, "Hit", ActionRefusal.RateLimited);
        }
        m_heldHit = heldHit;
    }

    private ActionRefusal CheckHitTarget(in ActionContext context, int targetNetId) {
        if (!m_actor.TryGetHitTarget(targetNetId, out var target)) {
            return ActionRefusal.NoTarget;
        }
        if (ChecksEnabled) {
            float ping = m_world.Ping(m_client);
            if (!ActionChecks.IsHitInRange(context.EyePosition, target, ping, m_world.RealTime - GetTargetHistoryWindow(ping), 2f, 0.35f)) {
                return ActionRefusal.OutOfReach;
            }
        }
        return ActionRefusal.None;
    }

    private double GetTargetHistoryWindow(float ping) {
        return ActionChecks.GetTargetHistoryWindow(ping, m_world.ResendPeriod, m_world.MaxReceiveGap(m_client));
    }

    private void RunHit(HeldHit hit) {
        bool isLevelSufficient = m_actor.IsLevelSufficient;
        BeginRun(hit.Context);
        HitResult hitResult;
        try {
            hitResult = m_actor.Hit(hit.TargetNetId, hit.HitPoint, hit.Ray.Direction);
        }
        finally {
            EndRun();
        }
        if (!isLevelSufficient) {
            Refuse(hit.Context.Seq, "Hit", ActionRefusal.LevelTooLow);
            return;
        }
        ActionResultMessage actionResultMessage = NewResult(hit.Context.Seq, hitResult.IsHit ? ActionOutcome.Hit : ActionOutcome.Missed);
        if (hitResult.IsHit) {
            actionResultMessage.HitValue = ActionResultMessage.ToHitValue(hitResult.HitValue);
            actionResultMessage.HitPoint = hit.HitPoint;
            actionResultMessage.HitDirection = hit.Ray.Direction;
        }
        QueueResult(actionResultMessage);
    }

    public void Update() {
        if (m_protocolError) {
            return;
        }
        HeldHit heldHit = m_heldHit;
        if (heldHit != null) {
            ActionRefusal actionRefusal = ((!m_actor.IsAbleToAct) ? ActionRefusal.NotAble : ((!m_actor.TryGetHitTarget(heldHit.TargetNetId, out var _)) ? ActionRefusal.NoTarget : ActionRefusal.None));
            if (actionRefusal != ActionRefusal.None) {
                m_heldHit = null;
                Refuse(heldHit.Context.Seq, "Hit", actionRefusal);
            }
            else if (m_actor.IsHitGateOpen) {
                m_heldHit = null;
                int activeSlotIndex = m_actor.ActiveSlotIndex;
                try {
                    actionRefusal = CheckSlot(in heldHit.Context);
                    if (actionRefusal == ActionRefusal.None) {
                        HeldHitsRun++;
                        RunHit(heldHit);
                    }
                    else {
                        Refuse(heldHit.Context.Seq, "Hit", actionRefusal);
                    }
                }
                finally {
                    m_actor.ActiveSlotIndex = activeSlotIndex;
                }
            }
        }
        if (m_dig.Active) {
            if (!m_actor.IsAbleToAct) {
                ForgetDig();
            }
            else {
                float num = m_actor.CalculateDigTime(m_dig.Value);
                num = ((!(num > 0f) || !float.IsFinite(num)) ? 0f : MathUtils.Saturate((float)((m_world.GameTime - m_dig.Time) / (double)num)));
                m_actor.SetRemoteDig(m_dig.Face, num);
            }
        }
        if (m_panel != null && (!m_panel.Exists || !m_actor.CanKeepPanel)) {
            ClosePanel("invalid");
        }
        if (m_aim.IsAiming) {
            UpdateAim();
        }
    }

    public void Handle(AimStartMessage m) {
        ActionContext context = m.Context;
        if (!BeginRequest(context.Seq)) {
            return;
        }
        ActionRefusal actionRefusal;
        if (Limits.AllowAimRequest(m_world.RealTime)) {
            actionRefusal = (m_aim.IsAiming ? ActionRefusal.AlreadyAiming : CheckContext(in context, checkEye: true, checkSlot: true));
        }
        else {
            actionRefusal = ActionRefusal.RateLimited;
        }
        if (actionRefusal == ActionRefusal.None) {
            if (m_actor.IsMounted) {
                actionRefusal = ActionRefusal.NotAble;
            }
            else if (Terrain.ExtractContents(m.HeldValue) != context.HeldContents) {
                actionRefusal = ActionRefusal.HeldMismatch;
            }
            else if (!m_actor.IsHeldAimable || !ActionChecks.IsAimDelayMet(m_world.AimClock - m_lastAimTime, m_world.Ping(m_client), m_world.ResendPeriod, m_lastAimGap, m_actor.IsCreative ? 0.1f : 1.4f)) {
                actionRefusal = ActionRefusal.GameRule;
            }
        }
        if (actionRefusal != ActionRefusal.None) {
            if (!m_aim.IsAiming) {
                m_ignoreAimEnd = true;
            }
            Refuse(context.Seq, "AimStart", actionRefusal);
        }
        else {
            m_aim.Start(context.Seq, m.Ray.Direction, m_world.AimClock, ActionChecks.GetAimLimit(context.HeldContents));
            m_aimContext = context;
            m_aimGapStart = Math.Max(m_lastGapEnd, m_aimGapStart);
            m_ignoreAimEnd = false;
            Accept(context.Seq, ActionOutcome.AimStart);
        }
    }

    public void Handle(AimEndMessage m) {
        ActionContext context = m.Context;
        if (!BeginRequest(context.Seq)) {
            return;
        }
        ActionRefusal actionRefusal = ((!Limits.AllowAimRequest(m_world.RealTime)) ? ActionRefusal.RateLimited : ActionRefusal.None);
        if (!m_aim.IsAiming) {
            if (actionRefusal == ActionRefusal.None && m_ignoreAimEnd) {
                m_ignoreAimEnd = false;
                Accept(context.Seq, ActionOutcome.AimEnd);
            }
            else {
                Refuse(context.Seq, "AimEnd", (actionRefusal == ActionRefusal.None) ? ActionRefusal.NoAim : actionRefusal);
            }
            return;
        }
        if (actionRefusal == ActionRefusal.None) {
            actionRefusal = CheckContext(in context, checkEye: false, checkSlot: true);
        }
        m_aim.SetDirection(m.Ray.Direction);
        AimState aimState = ((actionRefusal != ActionRefusal.None || m.Kind != 0) ? AimState.Cancelled : AimState.Completed);
        if (m_actor.Exists) {
            if (m_aim.Frames == 0) {
                if (RunAim(AimState.InProgress)) {
                    aimState = AimState.Cancelled;
                }
                m_sounds.Clear();
            }
            RunAim(aimState);
        }
        m_aim.End();
        if (aimState == AimState.Completed) {
            m_lastAimTime = m_world.AimClock;
            m_lastAimGap = m_world.MaxReceiveGapAfter(m_client, m_aimGapStart, out m_lastGapEnd);
        }
        if (actionRefusal == ActionRefusal.None) {
            Accept(context.Seq, ActionOutcome.AimEnd);
        }
        else {
            Refuse(context.Seq, "AimEnd", actionRefusal);
        }
    }

    public void Handle(AimRayMessage m) {
        if (!m_protocolError && Limits.AllowAimRay(m_world.RealTime)) {
            m_aim.OnRay(m.Seq, m.Ray.Direction);
        }
    }

    private void UpdateAim() {
        if (!m_actor.IsAbleToAct || m_actor.IsMounted) {
            StopAim(AimStopReason.NotAble);
        }
        else if (m_aim.IsOverLimit(m_world.AimClock)) {
            StopAim(AimStopReason.Limit);
        }
        else if (RunAim(AimState.InProgress)) {
            StopAim(AimStopReason.Behavior);
        }
        else {
            m_sounds.Clear();
        }
    }

    private void StopAim(AimStopReason reason) {
        int startSeq = m_aim.StartSeq;
        if (m_actor.Exists) {
            RunAim(AimState.Cancelled);
        }
        m_sounds.Clear();
        m_aim.End();
        m_ignoreAimEnd = true;
        AimStops[(uint)reason]++;
        AimStoppedMessage aimStoppedMessage = Rent<AimStoppedMessage>();
        aimStoppedMessage.Seq = startSeq;
        aimStoppedMessage.Reason = (byte)reason;
        TryQueue(aimStoppedMessage);
    }

    private bool RunAim(AimState state) {
        BeginCapture();
        bool result;
        try {
            result = m_actor.Aim(new Ray3(m_actor.EyePosition, m_aim.Direction), m_aimContext.EyeRotation, state);
        }
        finally {
            EndRun();
        }
        if (state == AimState.InProgress) {
            m_aim.CountFrame();
        }
        return result;
    }
}
