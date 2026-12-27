using System;
using System.Collections.Generic;
using System.Linq;
using Engine;
using GameEntitySystem;

namespace Game;

public class GameRemoteActor : IDisposable, IRemoteUiOpener, IRemoteActor {
    private readonly NetworkClient m_client;

    private readonly Project m_project;

    private readonly GameEntityHost m_entityHost;

    private readonly GameActionWorld m_world;

    private readonly SubsystemGameInfo m_subsystemGameInfo;

    private readonly SubsystemTerrain m_subsystemTerrain;

    private readonly SubsystemAudio m_subsystemAudio;

    private readonly SubsystemNetworkEvents m_networkEvents;

    private readonly SubsystemPickables m_subsystemPickables;

    private readonly SubsystemBlockBehaviors m_subsystemBlockBehaviors;

    private readonly SubsystemSignBlockBehavior m_subsystemSignBlockBehavior;

    private readonly SubsystemFurnitureBlockBehavior m_subsystemFurnitureBlockBehavior;

    private readonly SubsystemAudio.SoundCapture m_capture;

    private readonly Func<NetworkClient, IReplicatedEntity, bool> m_isPanelOpen;

    private readonly List<ActionSound> m_captured = new List<ActionSound>();

    private bool m_inContext;

    private ComponentCreatureModel m_eyeOverridden;

    private ComponentMiner m_bodyOverridden;

    private bool m_hasDigHit;

    private Ray3 m_digRay;

    private TerrainRaycastResult m_digHit;

    private GameActionPanel m_panel;

    private bool m_isDisposed;

    public ComponentPlayer Player {
        get {
            ComponentPlayer componentPlayer = ((m_client.Player is GameRemotePlayer gameRemotePlayer) ? gameRemotePlayer.CurrentPlayer : null);
            if (componentPlayer == null || !componentPlayer.Entity.IsAddedToProject) {
                return null;
            }
            return componentPlayer;
        }
    }

    public bool Exists => Player != null;

    public int NetId => GetNetId(Player);

    public bool IsAbleToAct {
        get {
            ComponentPlayer player = Player;
            if (player == null || !(player.ComponentHealth.Health > 0f) || m_client.State != ServerJoinState.Playing || m_client.IsFrozen) {
                return false;
            }
            if (player.ComponentSleep.IsSleeping) {
                return false;
            }
            return !player.ComponentSickness.IsPuking;
        }
    }

    public bool CanKeepPanel {
        get {
            ComponentPlayer player = Player;
            if (player == null || !(player.ComponentHealth.Health > 0f)) {
                return false;
            }
            if (player.ComponentSleep.IsSleeping) {
                return false;
            }
            return !player.ComponentSickness.IsPuking;
        }
    }

    public Vector3 EyePosition => Player?.ComponentCreatureModel.EyePosition ?? Vector3.Zero;

    public Vector3 Velocity => Player?.ComponentBody.Velocity ?? Vector3.Zero;

    public float RunSpeed {
        get {
            ComponentPlayer player = Player;
            if (player == null) {
                return 0f;
            }
            float walkSpeed = player.ComponentLocomotion.WalkSpeed;
            float num = ((player.ComponentLevel != null) ? player.ComponentLevel.SpeedFactor : 1f);
            return walkSpeed * num;
        }
    }

    public int ActiveSlotIndex {
        get {
            return MinerInventory?.ActiveSlotIndex ?? 0;
        }
        set {
            IInventory minerInventory = MinerInventory;
            if (minerInventory != null) {
                minerInventory.ActiveSlotIndex = value;
            }
        }
    }

    public int VisibleSlotsCount {
        get {
            return MinerInventory?.VisibleSlotsCount ?? 0;
        }
        set {
            IInventory minerInventory = MinerInventory;
            if (minerInventory != null) {
                minerInventory.VisibleSlotsCount = value;
            }
        }
    }

    public int HeldContents {
        get {
            ComponentPlayer player = Player;
            if (player == null) {
                return 0;
            }
            return Terrain.ExtractContents(player.ComponentMiner.ActiveBlockValue);
        }
    }

    public bool IsCreative => m_subsystemGameInfo.WorldSettings.GameMode == GameMode.Creative;

    public float Reach {
        get {
            if (m_subsystemGameInfo.WorldSettings.GameMode != GameMode.Creative) {
                return 5f;
            }
            return 10f;
        }
    }

    public bool IsLevelSufficient {
        get {
            ComponentPlayer player = Player;
            return player?.ComponentMiner.IsLevelSufficientForTool(player.ComponentMiner.ActiveBlockValue) ?? false;
        }
    }

    public bool IsHitGateOpen => Player?.ComponentMiner.IsHitGateOpen ?? false;

    public IInventory MinerInventory => Player?.ComponentMiner.Inventory;

    public bool IsMounted {
        get {
            ComponentPlayer player = Player;
            if (player != null) {
                return player.ComponentRider.Mount != null;
            }
            return false;
        }
    }

    public int MountNetId {
        get {
            ComponentPlayer player = Player;
            if (player == null || player.ComponentBody.ParentBody == null) {
                return 0;
            }
            GameReplicatedEntity entity = m_entityHost.Find(player.ComponentBody.ParentBody.Entity);
            return m_world.GetNetId(entity);
        }
    }

    public bool IsHeldAimable {
        get {
            ComponentPlayer player = Player;
            if (player == null) {
                return false;
            }
            int value = player.ComponentMiner.ActiveBlockValue;
            return BlocksManager.Blocks[Terrain.ExtractContents(value)].IsAimable_(value);
        }
    }

    public GameRemoteActor(NetworkClient client, Project project, GameEntityHost entityHost, GameActionWorld world) {
        m_capture = OnSoundCaptured;
        if (client == null) {
            throw new ArgumentNullException("client");
        }
        if (project == null) {
            throw new ArgumentNullException("project");
        }
        if (entityHost == null) {
            throw new ArgumentNullException("entityHost");
        }
        if (world == null) {
            throw new ArgumentNullException("world");
        }
        m_client = client;
        m_project = project;
        m_entityHost = entityHost;
        m_world = world;
        m_isPanelOpen = world.IsPanelOpen;
        m_subsystemGameInfo = project.FindSubsystem<SubsystemGameInfo>(throwOnError: true);
        m_subsystemTerrain = project.FindSubsystem<SubsystemTerrain>(throwOnError: true);
        m_subsystemAudio = project.FindSubsystem<SubsystemAudio>(throwOnError: true);
        m_networkEvents = project.FindSubsystem<SubsystemNetworkEvents>(throwOnError: false) ?? m_subsystemTerrain.NetworkEffects;
        m_subsystemPickables = project.FindSubsystem<SubsystemPickables>(throwOnError: true);
        m_subsystemBlockBehaviors = project.FindSubsystem<SubsystemBlockBehaviors>(throwOnError: true);
        m_subsystemSignBlockBehavior = project.FindSubsystem<SubsystemSignBlockBehavior>(throwOnError: true);
        m_subsystemFurnitureBlockBehavior = project.FindSubsystem<SubsystemFurnitureBlockBehavior>(throwOnError: true);
    }

    public void Dispose() {
        if (!m_isDisposed) {
            m_isDisposed = true;
            if (m_inContext) {
                EndContext(null);
            }
            m_panel = null;
        }
    }

    public void BeginContext(in ActionContext context) {
        BeginCapture();
        try {
            ComponentPlayer player = Player;
            if (player != null) {
                ComponentCreatureModel componentCreatureModel = player.ComponentCreatureModel;
                componentCreatureModel.SetEyeOverride(context.EyePosition, context.EyeRotation);
                m_eyeOverridden = componentCreatureModel;
                ComponentMiner componentMiner = player.ComponentMiner;
                componentMiner.SetActionBody(context.BodyPosition);
                m_bodyOverridden = componentMiner;
            }
        }
        catch (Exception) {
            EndContext(null);
            throw;
        }
    }

    public void BeginCapture() {
        if (m_inContext) {
            Log.Error($"{m_client.Name}: an action context was still open (Net/Actions)");
            EndContext(null);
        }
        if (m_subsystemAudio.Capture != null) {
            Log.Error($"{m_client.Name}: SubsystemAudio.Capture was still set (Net/Actions)");
        }
        m_inContext = true;
        m_captured.Clear();
        m_hasDigHit = false;
        if (m_networkEvents != null) {
            m_networkEvents.ActionOwner = m_client;
            m_networkEvents.ActingPlayer = Player;
        }
        m_subsystemAudio.Capture = m_capture;
    }

    public void EndContext(List<ActionSound> outSounds) {
        try {
            m_bodyOverridden?.SetActionBody(null);
        }
        finally {
            try {
                m_bodyOverridden = null;
                m_eyeOverridden?.ClearEyeOverride();
            }
            finally {
                m_eyeOverridden = null;
                if (m_subsystemAudio.Capture == m_capture) {
                    m_subsystemAudio.Capture = null;
                }
                if (m_networkEvents != null) {
                    m_networkEvents.ActionOwner = null;
                    m_networkEvents.ActingPlayer = null;
                }
                m_inContext = false;
                m_hasDigHit = false;
                outSounds?.AddRange(m_captured);
                m_captured.Clear();
            }
        }
    }

    private void OnSoundCaptured(string name, bool isRandom, float volume, float pitch, Vector3 position, float minDistance) {
        m_captured.Add(new ActionSound {
            Name = name,
            Volume = volume,
            Pitch = pitch,
            MinDistance = minDistance,
            IsRandom = isRandom,
            Position = position
        });
    }

    public ActionOutcome Interact(Ray3 ray) {
        return Player?.TryUseInteractPlace(ray) ?? ActionOutcome.None;
    }

    public bool RaycastDig(Ray3 ray, out CellFace face, out int value) {
        ComponentPlayer player = Player;
        if (player != null) {
            TerrainRaycastResult? terrainRaycastResult = player.ComponentMiner.Raycast<TerrainRaycastResult>(ray, RaycastMode.Digging);
            if (terrainRaycastResult.HasValue) {
                TerrainRaycastResult value2 = terrainRaycastResult.Value;
                m_hasDigHit = true;
                m_digRay = ray;
                m_digHit = value2;
                face = value2.CellFace;
                value = value2.Value;
                return true;
            }
        }
        face = default;
        value = 0;
        return false;
    }

    public float CalculateDigTime(int cellValue) {
        ComponentPlayer player = Player;
        return player?.ComponentMiner.CalculateDigTime(cellValue, player.ComponentMiner.ActiveBlockValue) ?? 1f;
    }

    public void SetRemoteDig(CellFace? face, float progress) {
        Player?.ComponentMiner.SetRemoteDig(face, progress);
    }

    public void FinishDig(CellFace target, Ray3 ray) {
        Point3 point = target.Point;
        int face = target.Face;
        ComponentPlayer player = Player;
        if (player == null) {
            return;
        }
        TerrainRaycastResult hit;
        if (m_hasDigHit && m_digRay == ray && m_digHit.CellFace.Point == point && m_digHit.CellFace.Face == face) {
            hit = m_digHit;
        }
        else {
            TerrainRaycastResult? terrainRaycastResult = player.ComponentMiner.Raycast<TerrainRaycastResult>(ray, RaycastMode.Digging);
            if (!terrainRaycastResult.HasValue || terrainRaycastResult.Value.CellFace.Point != point || terrainRaycastResult.Value.CellFace.Face != face) {
                Log.Warning($"{m_client.Name}: dig completion at {point} found no cell to dig (Net/Actions)");
                return;
            }
            hit = terrainRaycastResult.Value;
        }
        int cellValue = m_subsystemTerrain.Terrain.GetCellValue(point.X, point.Y, point.Z);
        player.ComponentMiner.FinishDig(hit, cellValue, player.ComponentMiner.ActiveBlockValue);
    }

    public bool TryGetHitTarget(int netId, out HitTargetPose target) {
        target = default;
        ComponentBody componentBody = FindTarget(netId);
        if (componentBody == null) {
            return false;
        }
        target = new HitTargetPose {
            BoundingBox = componentBody.BoundingBox,
            Position = componentBody.Position,
            Velocity = componentBody.Velocity,
            History = m_world.GetPoseHistory(netId)
        };
        return true;
    }

    public bool IsHitHidden(int netId, Vector3 origin, Vector3 direction, Vector3 point) {
        var target = FindTarget(netId);
        return target != null && ComponentMiner.IsBodyHidden(m_subsystemTerrain, origin, direction,
            target.BoundingBox, point, (value, _) => ComponentMiner.StopsRaycast(m_subsystemTerrain, value, RaycastMode.Interaction));
    }

    public HitResult Hit(int netId, Vector3 hitPosition, Vector3 hitDirection) {
        ComponentPlayer player = Player;
        ComponentBody componentBody = FindTarget(netId);
        if (player == null || componentBody == null) {
            return default;
        }
        return player.ComponentMiner.HitWithResult(componentBody, hitPosition, hitDirection);
    }

    public void Drop(DropKind kind, int value, int count, Vector3 direction) {
        ComponentPlayer player = Player;
        if (player != null) {
            Vector3 position;
            Vector3 value2;
            if (kind == DropKind.DragToWorld) {
                position = player.ComponentCreatureModel.EyePosition;
                value2 = direction * LocalActionRequests.DragToWorldSpeed;
            }
            else {
                ComponentBody componentBody = player.ComponentBody;
                Vector3 stanceBoxSize = componentBody.StanceBoxSize;
                Vector3 forward = componentBody.Matrix.Forward;
                position = componentBody.Position + new Vector3(0f, stanceBoxSize.Y * 0.66f, 0f) + forward * 0.25f;
                value2 = Matrix.CreateFromQuaternion(player.ComponentCreatureModel.EyeRotation).Forward * 8f;
            }
            m_subsystemPickables.AddPickable(value, count, position, value2, null, player.Entity);
        }
    }

    public bool PickBlockType(Ray3 ray) {
        return Player?.PickBlockType(ray, feedback: false) ?? false;
    }

    public int GetCellValue(Point3 point) {
        return m_subsystemTerrain.Terrain.GetCellValue(point.X, point.Y, point.Z);
    }

    public bool EditBlock(Point3 point, int expectedValue, BlockEdit edit) {
        ComponentPlayer player = Player;
        if (player == null) {
            return false;
        }
        int cellValue = GetCellValue(point);
        if (Terrain.ReplaceLight(cellValue, 0) != Terrain.ReplaceLight(expectedValue, 0)) {
            return false;
        }
        SubsystemBlockBehavior[] blockBehaviors = m_subsystemBlockBehaviors.GetBlockBehaviors(Terrain.ExtractContents(cellValue));
        for (int i = 0; i < blockBehaviors.Length; i++) {
            if (blockBehaviors[i].ApplyBlockEdit(point.X, point.Y, point.Z, cellValue, edit, player)) {
                return true;
            }
        }
        return false;
    }

    public bool EditItem(IInventory inventory, int slotIndex, int expectedValue, BlockEdit edit) {
        ComponentPlayer player = Player;
        if (player == null || inventory == null) {
            return false;
        }
        if (inventory.GetSlotValue(slotIndex) != expectedValue) {
            return false;
        }
        SubsystemBlockBehavior[] blockBehaviors = m_subsystemBlockBehaviors.GetBlockBehaviors(Terrain.ExtractContents(expectedValue));
        for (int i = 0; i < blockBehaviors.Length; i++) {
            if (blockBehaviors[i].ApplyItemEdit(inventory, slotIndex, expectedValue, edit, player)) {
                return true;
            }
        }
        return false;
    }

    public bool TryGetEditData(EditTarget target, Point3 point, IInventory inventory, int slot, int itemValue, out UiKind kind, out string text) {
        kind = UiKind.MemoryBank;
        text = null;
        bool flag = target != EditTarget.Block;
        int value = (flag ? itemValue : GetCellValue(point));
        SubsystemBlockBehavior[] blockBehaviors = m_subsystemBlockBehaviors.GetBlockBehaviors(Terrain.ExtractContents(value));
        for (int i = 0; i < blockBehaviors.Length; i++) {
            if (blockBehaviors[i] is SubsystemMemoryBankBlockBehavior subsystemMemoryBankBlockBehavior) {
                kind = UiKind.MemoryBank;
                text = (flag ? subsystemMemoryBankBlockBehavior.GetItemEditText(itemValue) : subsystemMemoryBankBlockBehavior.GetBlockEditText(point));
                return true;
            }
            if (blockBehaviors[i] is SubsystemTruthTableCircuitBlockBehavior subsystemTruthTableCircuitBlockBehavior) {
                kind = UiKind.TruthTable;
                text = (flag ? subsystemTruthTableCircuitBlockBehavior.GetItemEditText(itemValue) : subsystemTruthTableCircuitBlockBehavior.GetBlockEditText(point));
                return true;
            }
        }
        return false;
    }

    public bool BuildFurniture(object session, bool commit, List<FurnitureOpData> edits) {
        ComponentPlayer player = Player;
        if (!(session is FurnitureBuildSession session2) || player == null || edits == null) {
            return false;
        }
        return m_subsystemFurnitureBlockBehavior.ApplyFurnitureBuild(session2, commit, edits, player.ComponentMiner, replay: true);
    }

    public bool ChangeWorld(CreativeWorldKind kind) {
        byte b = (byte)kind;
        ComponentPlayer player = Player;
        if (player == null) {
            return false;
        }
        string text;
        if (WeatherControls.IsWeatherKind(b)) {
            text = player.ComponentGui.ChangeWeather(kind);
        }
        else {
            if (b != 1) {
                return false;
            }
            text = player.ComponentGui.AdvanceTimeOfDay();
        }
        if (text != null) {
            player.ComponentGui.DisplaySmallMessage(text, Color.White, blinking: false, playNotificationSound: false);
        }
        return true;
    }

    public bool EditFurnitureSets(FurnitureSetRequestKind op, int setIndex, int designIndex, int moveDelta, string name) {
        if (!RemotePlayerActions.IsSetNameAllowed(op, name)) {
            Player?.ComponentGui.DisplaySmallMessage("Some words cannot be used here.", Color.White, true, false);
            return false;
        }
        return RemotePlayerActions.ApplyFurnitureSetRequest(m_subsystemFurnitureBlockBehavior, op, setIndex, designIndex, moveDelta, name, m_subsystemFurnitureBlockBehavior.GarbageCollectDesigns);
    }

    public bool Sleep() {
        ComponentPlayer player = Player;
        if (player == null) {
            return false;
        }
        if (player.ComponentSleep.CanSleep(out var reason)) {
            player.ComponentSleep.Sleep(allowManualWakeup: true);
            return true;
        }
        player.ComponentGui.DisplaySmallMessage(reason, Color.White, blinking: false, playNotificationSound: false);
        return false;
    }

    public void RequestWakeUp() {
        Player?.ComponentSleep.RequestWakeUp();
    }

    public bool TryGetMountTarget(int netId, out MountTargetState target) {
        target = default;
        ComponentPlayer player = Player;
        ComponentMount componentMount = FindMount(netId);
        if (player == null || componentMount == null) {
            return false;
        }
        ComponentBody componentBody = componentMount.ComponentBody;
        ComponentHealth componentHealth = componentMount.Entity.FindComponent<ComponentHealth>();
        ComponentRider rider = componentMount.Rider;
        bool isSelfOrChild = componentBody == player.ComponentBody || componentBody.IsChildOfBody(player.ComponentBody);
        bool isAlive = componentHealth == null || componentHealth.Health > 0f;
        bool isOccupiedByOther = rider != null && rider.Entity != player.Entity;
        Vector3 vector = Vector3.Transform(componentMount.MountOffset, componentBody.Rotation);
        target = new MountTargetState {
            IsSelfOrChild = isSelfOrChild,
            IsAlive = isAlive,
            IsOccupiedByOther = isOccupiedByOther,
            MountPosition = componentBody.Position + vector,
            BodyPosition = componentBody.Position,
            BodyVelocity = componentBody.Velocity,
            History = m_world.GetPoseHistory(netId)
        };
        return true;
    }

    public bool Mount(int netId) {
        ComponentPlayer player = Player;
        ComponentMount componentMount = FindMount(netId);
        if (player != null && componentMount != null) {
            player.ComponentRider.StartMounting(componentMount);
            if (player.ComponentRider.Mount == componentMount) {
                player.ComponentGui.DisplaySmallMessage(LanguageControl.Get(ComponentGui.fName, 5), Color.White, false, false);
                return true;
            }
        }
        return false;
    }

    public bool Dismount() {
        ComponentPlayer player = Player;
        if (player != null && player.ComponentRider.Mount != null && !player.ComponentRider.IsDismounting) {
            player.ComponentRider.StartDismounting();
            return player.ComponentRider.IsDismounting;
        }
        return false;
    }

    public ComponentMount FindMount(int netId) {
        IReplicatedEntity entity = m_world.GetEntity(netId);
        if (entity == null || entity.IsBlockEntity) {
            return null;
        }
        Entity entity2 = entity.Entity;
        if (!entity2.IsAddedToProject) {
            return null;
        }
        return entity2.FindComponent<ComponentMount>();
    }

    public bool Aim(Ray3 ray, Quaternion eyeRotation, AimState state) {
        ComponentPlayer player = Player;
        if (player == null) {
            return false;
        }
        if (m_inContext && m_eyeOverridden == null) {
            ComponentCreatureModel componentCreatureModel = player.ComponentCreatureModel;
            componentCreatureModel.SetEyeOverride(componentCreatureModel.EyePosition, eyeRotation);
            m_eyeOverridden = componentCreatureModel;
        }
        ComponentPlayer predicted = ActionScope.Predicted;
        ActionScope.Predicted = player;
        try {
            using ((state == AimState.InProgress && m_networkEvents != null) ? m_networkEvents.Excluding(m_client) : default(SubsystemNetworkEvents.Scope)) {
                return player.ComponentMiner.Aim(ray, state);
            }
        }
        finally {
            ActionScope.Predicted = predicted;
        }
    }

    public IInventory Resolve(InventoryRef inventoryRef) {
        ComponentPlayer player = Player;
        if (player == null || inventoryRef.NetId == 0) {
            return null;
        }
        if (GetNetId(player) != inventoryRef.NetId) {
            return null;
        }
        return inventoryRef.Kind switch {
            2 => (IInventory)player.ComponentClothing,
            5 => player.ComponentMiner.Inventory as ComponentInventory,
            6 => player.ComponentMiner.Inventory as ComponentCreativeInventory,
            7 => player.Entity.FindComponent<ComponentCraftingTable>(),
            _ => null,
        };
    }

    public bool IsCatalogSlot(InventoryRef inventoryRef, int slotIndex) {
        ComponentPlayer player = Player;
        if (m_subsystemGameInfo.WorldSettings.GameMode != GameMode.Creative || player == null || inventoryRef.NetId == 0 || GetNetId(player) != inventoryRef.NetId) {
            return false;
        }
        if (inventoryRef.Kind == 11) {
            return true;
        }
        ComponentCreativeInventory componentCreativeInventory = player.ComponentMiner.Inventory as ComponentCreativeInventory;
        if (inventoryRef.Kind != 6 || componentCreativeInventory == null) {
            return false;
        }
        return slotIndex >= componentCreativeInventory.OpenSlotsCount;
    }

    public IInventory ResolveCatalog(InventoryRef inventoryRef, int value, out int slotIndex) {
        slotIndex = -1;
        if (!IsCatalogSlot(inventoryRef, int.MaxValue)) {
            return null;
        }
        if (inventoryRef.Kind == 11) {
            int furnitureCatalogValue = GetFurnitureCatalogValue(value);
            if (furnitureCatalogValue != 0) {
                slotIndex = 0;
                return new FurnitureCatalogSlot(furnitureCatalogValue, m_project);
            }
            return null;
        }
        ComponentCreativeInventory componentCreativeInventory = Player.ComponentMiner.Inventory as ComponentCreativeInventory;
        slotIndex = ActionChecks.FindCatalogSlot(componentCreativeInventory, componentCreativeInventory.OpenSlotsCount, value);
        if (slotIndex < 0) {
            return null;
        }
        return componentCreativeInventory;
    }

    public void SetInteracting(IInventory inventory, bool interacting) {
        if (inventory is ComponentChest componentChest) {
            componentChest.InteractingPlayer = (interacting ? Player : null);
        }
    }

    private int GetFurnitureCatalogValue(int value) {
        if (Terrain.ExtractContents(value) != FurnitureBlock.Index) {
            return 0;
        }
        int designIndex = FurnitureBlock.GetDesignIndex(Terrain.ExtractData(value));
        FurnitureDesign furnitureDesign = m_subsystemFurnitureBlockBehavior.GetDesign(designIndex);
        if (furnitureDesign == null) {
            return 0;
        }
        if (furnitureDesign.ListChain().Min((FurnitureDesign linked) => linked.Index) == furnitureDesign.Index) {
            int data = FurnitureBlock.SetDesignIndex(0, designIndex, furnitureDesign.ShadowStrengthFactor, furnitureDesign.IsLightEmitter);
            if (Terrain.MakeBlockValue(FurnitureBlock.Index, 0, data) == value) {
                return value;
            }
        }
        return 0;
    }

    public void OpenPanel(UiKind kind, ComponentBlockEntity blockEntity) {
        RemotePlayerActions actions = m_world.GetActions(m_client);
        if (actions == null || blockEntity == null) {
            return;
        }
        if (m_panel == null || m_panel.ComponentBlockEntity != blockEntity) {
            GameReplicatedEntity gameReplicatedEntity = m_entityHost.EnsureRegistered(blockEntity.Entity, m_isPanelOpen);
            if (gameReplicatedEntity == null) {
                Log.Warning($"{m_client.Name}: a {kind} panel at {blockEntity.Coordinates} cannot be replicated; not opened (Net/Actions)");
                return;
            }
            m_panel = new GameActionPanel(gameReplicatedEntity, blockEntity);
        }
        actions.OpenPanel(kind, m_panel);
    }

    public void OpenDialog(UiKind uiKind, Point3 coordinates) {
        byte b = (byte)uiKind;
        RemotePlayerActions actions = m_world.GetActions(m_client);
        if (actions != null) {
            string text = ((b == 6) ? m_subsystemSignBlockBehavior.GetSignWebUrl(coordinates) : null);
            if (b == 6 && text == null) {
                b = 9;
            }
            else if (b != 5 && b != 6 && b != 9) {
                Log.Warning($"{m_client.Name}: a {uiKind} dialog cannot be opened on a client; not opened (Net/Actions)");
                return;
            }
            actions.OpenDialog((UiKind)b, coordinates, text);
        }
    }

    public void PlayUiClick() {
        m_world.GetActions(m_client)?.PlayUiClick();
    }

    public void OpenFurnitureBuild(FurnitureBuildSession session) {
        if (session == null) {
            throw new ArgumentNullException("session");
        }
        RemotePlayerActions actions = m_world.GetActions(m_client);
        if (actions != null) {
            FurnitureDesign sourceDesign = session.SourceDesign;
            int index = ((sourceDesign != null && (uint)sourceDesign.Index <= 1023u) ? sourceDesign.Index : (-1));
            FurnitureDesignRecord record = session.Design.ToRecord();
            actions.OpenFurnitureBuild(session, index, record);
        }
    }

    private int GetNetId(ComponentPlayer player) {
        if (player == null) {
            return 0;
        }
        GameReplicatedEntity entity = m_entityHost.Find(player.Entity);
        return m_world.GetNetId(entity);
    }

    private static bool IsSelfOrMountChain(ComponentBody self, ComponentBody target) {
        if (target == self || target.IsChildOfBody(self)) {
            return true;
        }
        return self.IsChildOfBody(target);
    }

    private static bool IsSelfOrRider(ComponentBody self, ComponentBody target) {
        if (target == self) {
            return true;
        }
        return target.IsChildOfBody(self);
    }

    private ComponentBody FindTarget(int netId) {
        ComponentPlayer player = Player;
        if (player == null) {
            return null;
        }
        Entity entity = m_world.GetEntity(netId)?.Entity;
        if (entity == null || !entity.IsAddedToProject) {
            return null;
        }
        ComponentBody componentBody = entity.FindComponent<ComponentBody>();
        if (componentBody == null) {
            return null;
        }
        ComponentHealth componentHealth = entity.FindComponent<ComponentHealth>();
        ComponentDamage componentDamage = entity.FindComponent<ComponentDamage>();
        PlayerData playerData = entity.FindComponent<ComponentPlayer>()?.PlayerData;
        if (ActionChecks.IsHitTarget(new HitTargetState {
            IsSelfOrMountChain = IsSelfOrMountChain(player.ComponentBody, componentBody),
            IsDisconnecting = (playerData?.Owner != null && playerData.Owner.State == ServerJoinState.Leaving),
            HasHealth = (componentHealth != null),
            Health = (componentHealth?.Health ?? 0f),
            HasDamage = (componentDamage != null),
            Hitpoints = (componentDamage?.Hitpoints ?? 0f)
        })) {
            return componentBody;
        }
        return null;
    }

    void IRemoteActor.BeginContext(in ActionContext context) {
        BeginContext(in context);
    }

    public void Choke() => Player?.ComponentHealth.Injure(new SuicideInjury(0.1f));
}
