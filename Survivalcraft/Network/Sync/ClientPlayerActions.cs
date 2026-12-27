using System;
using System.Collections.Generic;
using Engine;
using GameEntitySystem;

namespace Game;

internal sealed class ClientPlayerActions : IPlayerActionDriver {
    private readonly ClientActions actions;

    private readonly GameClientActor actor;

    private readonly SubsystemTerrain terrain;

    private readonly SubsystemTime time;

    private readonly PlacePrediction placement;

    private readonly ClientPanels panels;

    private int activeSlot = -1;

    private int visibleSlots = -1;

    private double lastWakeUp = double.NegativeInfinity;

    private bool detached;

    private bool completingDig;

    private Ray3 aimRay;

    private Ray3 digRay;

    private CellFace? digFace;

    public readonly ComponentPlayer ComponentPlayer;

    private readonly ComponentMiner Miner;

    private Random m_hitRandom = new Random();

    private List<BlockDropValue> m_predictedDrops = new List<BlockDropValue>();

    private PlayerInput m_aimFrameInput;

    private int m_aimFrameValue;

    private Action<TerrainRaycastResult, int, int> m_digCompleteHandler;

    public ComponentPlayer Player => ComponentPlayer;

    public ClientPlayerActions(ComponentPlayer player, ClientActions actions, GameClientActor actor, ClientPanels panels) {
        ArgumentNullException.ThrowIfNull(player, "player");
        ArgumentNullException.ThrowIfNull(actions, "actions");
        ArgumentNullException.ThrowIfNull(actor, "actor");
        if (panels == null || panels.m_placementPrediction == null) {
            throw new ArgumentNullException("placePrediction");
        }
        ComponentPlayer = player;
        Miner = player.ComponentMiner;
        this.actions = actions;
        this.actor = actor;
        this.panels = panels;
        placement = panels.m_placementPrediction;
        time = player.Project.FindSubsystem<SubsystemTime>(throwOnError: true);
        terrain = player.Project.FindSubsystem<SubsystemTerrain>(throwOnError: true);
        m_digCompleteHandler = OnDigCompleted;
        player.ComponentMiner.DigCompleted += m_digCompleteHandler;
    }

    public void Detach() {
        if (!detached) {
            detached = true;
            Player.ComponentMiner.DigCompleted -= m_digCompleteHandler;
        }
    }

    public void Update(ComponentPlayer player, PlayerInput input, float dt) {
        if (player == Player) {
            Update(input, dt);
        }
    }

    private void Update(PlayerInput input, float dt) {
        if (detached) {
            return;
        }
        if (panels != null) {
            panels.Update(Player);
        }
        SendSlotStates();
        UpdateWakeUp();
        int activeBlockValue = Player.ComponentMiner.ActiveBlockValue;
        Ray3? interact = input.Interact;
        int num;
        if (interact.HasValue) {
            Ray3 valueOrDefault = interact.GetValueOrDefault();
            if (time.GameTime - Player.LastActionTime > 0.33000001311302185) {
                num = (Interact(valueOrDefault) ? 1 : 0);
                goto IL_009b;
            }
        }
        num = 0;
        goto IL_009b;
        IL_009b:
        bool flag = (byte)num != 0;
        if (flag) {
            Player.IsAimBlocked = true;
        }
        bool flag2 = flag;
        m_aimFrameInput = input;
        m_aimFrameValue = activeBlockValue;
        flag = flag2 | Aim(input.Aim);
        if (!flag) {
            interact = input.Hit;
            if (interact.HasValue) {
                Ray3 valueOrDefault2 = interact.GetValueOrDefault();
                if (time.GameTime - Player.LastActionTime > 0.33000001311302185) {
                    flag = Hit(valueOrDefault2);
                }
            }
        }
        UpdateDig(input.Dig, flag);
        if (input.Drop) {
            Drop();
        }
        if (flag) {
            return;
        }
        interact = input.PickBlockType;
        if (!interact.HasValue) {
            return;
        }
        Ray3 valueOrDefault3 = interact.GetValueOrDefault();
        if (Player.ComponentMiner.Inventory is ComponentCreativeInventory && actions.CanPredict) {
            ActionContext context = ClientActionRequests.BuildContext(Player, actions.NextSeq());
            bool flag3;
            using (actions.BeginPrediction(context.Seq)) {
                flag3 = Player.PickBlockType(valueOrDefault3, feedback: true);
            }
            if (flag3) {
                actions.SendPickBlock(context, valueOrDefault3);
                int activeSlotIndex = Player.ComponentMiner.Inventory.ActiveSlotIndex;
                actions.SendActiveSlot(activeSlotIndex);
                activeSlot = activeSlotIndex;
            }
        }
    }

    private void Drop() {
        IInventory inventory = Player.ComponentMiner.Inventory;
        if (inventory == null) {
            return;
        }
        int activeSlotIndex = inventory.ActiveSlotIndex;
        if ((uint)activeSlotIndex >= inventory.SlotsCount) {
            return;
        }
        int slotValue = inventory.GetSlotValue(activeSlotIndex);
        int slotCount = inventory.GetSlotCount(activeSlotIndex);
        if (slotValue == 0 || slotCount <= 0 || !actor.TryResolve(inventory, out var inventoryRef)) {
            return;
        }
        ActionContext context = ClientActionRequests.BuildContext(Player, actions.NextSeq());
        if (actions.CanPredict && !(inventory is ComponentClothing)) {
            using (actions.BeginPrediction(context.Seq)) {
                inventory.RemoveSlotItems(activeSlotIndex, slotCount);
            }
        }
        actions.SendDrop(context, DropKind.DropKey, inventoryRef, activeSlotIndex, slotValue, slotCount, slotCount, Matrix.CreateFromQuaternion(Player.ComponentCreatureModel.EyeRotation).Forward);
    }

    private void SendSlotStates() {
        IInventory inventory2;
        IInventory inventory = (inventory2 = Player.ComponentMiner.Inventory);
        if (inventory != null) {
            int activeSlotIndex = inventory.ActiveSlotIndex;
            if (activeSlotIndex != activeSlot && (uint)activeSlotIndex <= 9u) {
                actions.SendActiveSlot(activeSlotIndex);
                activeSlot = activeSlotIndex;
            }
            int visibleSlotsCount = inventory2.VisibleSlotsCount;
            if (visibleSlotsCount != visibleSlots) {
                actions.SendVisibleSlots(visibleSlotsCount);
                visibleSlots = visibleSlotsCount;
            }
        }
    }

    private void UpdateWakeUp() {
        GameWidget gameWidget = Player.GameWidget;
        ComponentScreenOverlays componentScreenOverlays = Player.ComponentScreenOverlays;
        if (gameWidget != null && PlayerHudLink.IsWakePrompt(componentScreenOverlays?.Message)
            && gameWidget.Input.Any && !DialogsManager.HasDialogs(gameWidget)) {
            gameWidget.Input.Clear();
            double realTime;
            if (!((realTime = Time.RealTime) - lastWakeUp < 0.5)) {
                lastWakeUp = realTime;
                actions.SendWakeUp();
            }
        }
    }

    private bool Aim(Ray3? input) {
        PlayerInput aimFrameInput = m_aimFrameInput;
        int aimFrameValue = m_aimFrameValue;
        ComponentPlayer player = Player;
        ActionContext context = ClientActionRequests.BuildContext(player, 0);
        Ray3? ray = player.AimRay;
        bool flag = default;
        if (ray.HasValue) {
            aimRay = ray.GetValueOrDefault();
            flag = actions.TakeAimStop();
        }
        bool result = default;
        using (actions.BeginAimPrediction()) {
            if (flag) {
                player.CancelAim();
            }
            else {
                result = player.UpdateAim(aimFrameInput, BlocksManager.Blocks[aimFrameValue & 0x3FF]);
            }
        }
        if (!flag) {
            Ray3? ray2 = player.AimRay;
            if (ray2.HasValue) {
                Ray3 valueOrDefault = ray2.GetValueOrDefault();
                if (!ray.HasValue) {
                    ClientActions clientActions = actions;
                    context.Seq = actions.NextSeq();
                    clientActions.SendAimStart(context, valueOrDefault, player.ComponentMiner.ActiveBlockValue);
                }
                else {
                    actions.SendAimRay(valueOrDefault);
                }
                return result;
            }
            if (!ray.HasValue) {
                if (actions.HasAimHeld) {
                    actions.ReleaseAimHeld();
                }
                return result;
            }
        }
        ClientActions clientActions2 = actions;
        context.Seq = actions.NextSeq();
        clientActions2.SendAimEnd(context, aimRay, (flag | player.IsAimBlocked) ? AimEndKind.Cancelled : AimEndKind.Completed);
        return result;
    }

    private bool Interact(Ray3 ray) {
        ComponentMiner componentMiner;
        int activeBlockValue = (componentMiner = Player.ComponentMiner).ActiveBlockValue;
        int blockIndex = Terrain.ExtractContents(activeBlockValue);
        bool flag = placement.OverridesOnUse(blockIndex);
        TerrainRaycastResult? terrainRaycastResult = componentMiner.Raycast<TerrainRaycastResult>(ray, RaycastMode.Interaction);
        if (componentMiner.IsLevelSufficientForTool(activeBlockValue) && !flag && !terrainRaycastResult.HasValue) {
            return false;
        }
        bool flag2 = false;
        Vector3 position = ray.Position;
        bool flag3 = false;
        TerrainRaycastResult valueOrDefault = default;
        if (terrainRaycastResult.HasValue) {
            valueOrDefault = terrainRaycastResult.GetValueOrDefault();
            flag2 = placement.OverridesOnInteract(Terrain.ExtractContents(valueOrDefault.Value));
        }
        ActionContext context = ClientActionRequests.BuildContext(Player, actions.NextSeq());
        if (terrainRaycastResult.HasValue) {
            position = new Vector3(valueOrDefault.CellFace.Point);
            if (!flag && actions.CanPredict && !flag2) {
                using (actions.BeginPrediction(context.Seq)) {
                    int num;
                    if (componentMiner.PredictPlace(valueOrDefault, out var position2, out var placedValue)) {
                        actions.PredictCell(context.Seq, position2, placedValue);
                        num = 1;
                    }
                    else {
                        num = 0;
                    }
                    flag3 = (byte)num != 0;
                    if (flag3) {
                        IInventory inventory = componentMiner.Inventory;
                        inventory?.RemoveSlotItems(inventory.ActiveSlotIndex, 1);
                    }
                }
            }
        }
        if (flag3) {
            terrain.TerrainUpdater.RequestSynchronousUpdate();
        }
        actions.SendInteract(context, ray, flag3, position);
        return (terrainRaycastResult.HasValue & flag2) | flag3;
    }

    internal bool PredictPlacement(Point3 point, int value) {
        if (InventorySlotHook.Recorder != actions) {
            return false;
        }
        actions.PredictCell(actions.PredictionSequence, point, value);
        actor.PlayPlaceSound(new Vector3(point.X, point.Y, point.Z));
        actor.Poke();
        return true;
    }

    private bool Hit(Ray3 ray) {
        ComponentMiner componentMiner;
        BodyRaycastResult? bodyRaycastResult = (componentMiner = Player.ComponentMiner).Raycast<BodyRaycastResult>(ray, RaycastMode.Interaction);
        if (bodyRaycastResult.HasValue) {
            BodyRaycastResult valueOrDefault = bodyRaycastResult.GetValueOrDefault();
            Player.IsDigBlocked = true;
            if (!(Vector3.Distance(valueOrDefault.HitPoint(), Player.ComponentCreatureModel.EyePosition) > 2f) && actor.TryGetNetId(valueOrDefault.ComponentBody, out var netId) && componentMiner.TryBeginHit()) {
                ClientActions clientActions = actions;
                ActionContext context = ClientActionRequests.BuildContext(Player, actions.NextSeq());
                componentMiner.PlayPredictedSound("Audio/Swoosh", 1f, m_hitRandom.Float(-0.2f, 0.2f), valueOrDefault.ComponentBody.Position, 3f, autoDelay: false);
                componentMiner.Poke(forceRestart: false);
                clientActions.SendHit(context, ray, netId, valueOrDefault.HitPoint());
            }
            return true;
        }
        return false;
    }

    private void UpdateDig(Ray3? dig, bool used) {
        if (dig.HasValue) {
            digRay = dig.Value;
        }
        completingDig = false;
        Player.UpdateDig(dig, used);
        CellFace? digCellFace = Player.ComponentMiner.DigCellFace;
        if (!(digCellFace?.Point == digFace?.Point)) {
            if (digCellFace.HasValue) {
                actions.SendDigStart(ClientActionRequests.BuildContext(Player, actions.NextSeq()), digCellFace.Value, digRay);
            }
            else if (digFace.HasValue && !completingDig) {
                actions.SendDigCancel();
            }
            digFace = digCellFace;
        }
    }

    internal void OnDigCompleted(TerrainRaycastResult hit, int value, int tool) {
        if (detached) {
            return;
        }
        digFace = null;
        completingDig = true;
        ComponentMiner componentMiner = Player.ComponentMiner;
        ActionContext context = ClientActionRequests.BuildContext(Player, actions.NextSeq());
        Point3 point = hit.CellFace.Point;
        componentMiner.PlayPredictedImpactSound(value, new Vector3(point.X, point.Y, point.Z), 2f, 3f);
        BlockPlacementData digValue = BlocksManager.Blocks[Terrain.ExtractContents(value)].GetDigValue(terrain, componentMiner, value, tool, hit);
        Point3 point2 = digValue.CellFace.Point;
        int cellValue = terrain.Terrain.GetCellValue(point2.X, point2.Y, point2.Z);
        Block block = BlocksManager.Blocks[Terrain.ExtractContents(cellValue)];
        if (block.BlockIndex != 0) {
            m_predictedDrops.Clear();
            int toolLevel = BlocksManager.Blocks[Terrain.ExtractContents(tool)].GetToolLevel(tool);
            block.GetDropValues(terrain, cellValue, digValue.Value, toolLevel, m_predictedDrops, out bool showDebris);
            m_predictedDrops.Clear();
            if (showDebris) {
                Player.Project.FindSubsystem<SubsystemParticles>(throwOnError: true).AddParticleSystem(block.CreateDebrisParticleSystem(terrain, new Vector3(point2.X, point2.Y, point2.Z) + new Vector3(0.5f), cellValue, 1f));
            }
        }
        if (actions.CanPredict) {
            using (actions.BeginPrediction(context.Seq)) {
                actions.PredictCell(context.Seq, point2, digValue.Value);
                componentMiner.DamageActiveTool(1);
            }
        }
        actions.SendDigComplete(context, hit.CellFace, digRay);
    }

    internal static PlacePrediction CreatePlacementPrediction(Project sourceProject) {
        SubsystemBlockBehaviors behaviors = sourceProject.FindSubsystem<SubsystemBlockBehaviors>(throwOnError: true);
        return new PlacePrediction((int contents) => Array.ConvertAll(behaviors.GetBlockBehaviors(contents), (SubsystemBlockBehavior b) => b.GetType()));
    }
}
