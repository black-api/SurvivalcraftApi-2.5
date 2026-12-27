using System;
using System.Collections.Generic;
using Engine;
using GameEntitySystem;

namespace Game;

public sealed class ClientPanels {
    private readonly GameEntitySink m_sink;

    private readonly Func<ComponentPlayer> m_owner;

    private readonly SubsystemTerrain m_subsystemTerrain;

    private readonly SubsystemSignBlockBehavior m_subsystemSignBlockBehavior;

    private readonly SubsystemMemoryBankBlockBehavior m_subsystemMemoryBankBlockBehavior;

    private readonly SubsystemTruthTableCircuitBlockBehavior m_subsystemTruthTableCircuitBlockBehavior;

    private readonly SubsystemFurnitureBlockBehavior m_subsystemFurnitureBlockBehavior;

    private ClientActions m_actions;

    private Widget m_panelWidget;

    private Dialog m_dialog;

    private int m_panelNetId;

    private int m_pendingEditData;

    internal PlacePrediction m_placementPrediction;

    public int Ignored { get; private set; }

    public int OpenPanelNetId {
        get {
            if (m_panelWidget != null) {
                return m_panelNetId;
            }
            return 0;
        }
    }

    public ClientPanels(Project project, GameEntitySink sink, Func<ComponentPlayer> ownPlayer) {
        if (project == null) {
            throw new ArgumentNullException("project");
        }
        if (sink == null) {
            throw new ArgumentNullException("sink");
        }
        if (ownPlayer == null) {
            throw new ArgumentNullException("ownPlayer");
        }
        m_sink = sink;
        m_owner = ownPlayer;
        m_subsystemTerrain = project.FindSubsystem<SubsystemTerrain>(throwOnError: true);
        m_subsystemSignBlockBehavior = project.FindSubsystem<SubsystemSignBlockBehavior>(throwOnError: true);
        m_subsystemMemoryBankBlockBehavior = project.FindSubsystem<SubsystemMemoryBankBlockBehavior>(throwOnError: true);
        m_subsystemTruthTableCircuitBlockBehavior = project.FindSubsystem<SubsystemTruthTableCircuitBlockBehavior>(throwOnError: true);
        m_subsystemFurnitureBlockBehavior = project.FindSubsystem<SubsystemFurnitureBlockBehavior>(throwOnError: true);
    }

    public void SetActions(ClientActions value) {
        m_actions = value;
        if (value == null) {
            m_pendingEditData = 0;
            m_panelNetId = 0;
            m_panelWidget = null;
        }
    }

    public void ExpectEditData() {
        if (m_pendingEditData < 5) {
            m_pendingEditData++;
        }
    }

    private IInventory FindOwnInventory(ComponentPlayer player, InventoryRef inventory) {
        if (!m_sink.TryGetNetId(player.Entity, out var netId) || netId != inventory.NetId) {
            return null;
        }
        foreach (Component component in player.Entity.Components) {
            if (component is IInventory result && component is INetworkComponent networkComponent && (uint)networkComponent.NetworkKind == inventory.Kind) {
                return result;
            }
        }
        return null;
    }

    internal static bool IsWorldCell(Point3 p) {
        if ((uint)p.Y <= 255u && Math.Abs((long)p.X) <= 1000000) {
            return Math.Abs((long)p.Z) <= 1000000;
        }
        return false;
    }

    internal static int[] MapUnknownContents(int[] cells) {
        if (cells == null) {
            return null;
        }
        bool[] knownContents = ChunkCodec.GetKnownContents();
        int[] array = new int[cells.Length];
        int num = knownContents.Length;
        for (int i = 0; i < cells.Length; i++) {
            int num2 = cells[i];
            int num3 = num2 & 0x3FF;
            if (num3 >= num || !knownContents[num3]) {
                num2 = 0;
            }
            array[i] = num2;
        }
        return array;
    }

    public string OpenFurnitureBuild(OpenFurnitureBuildMessage message) {
        ArgumentNullException.ThrowIfNull(message, "message");
        ComponentPlayer player = m_owner();
        if (player == null || player.ComponentGui == null || player.GuiWidget == null) {
            Ignored++;
            return null;
        }
        FurnitureDesign design2;
        try {
            FurnitureDesignRecord design = message.Design;
            design.Index = -1;
            design.LinkedIndex = -1;
            design.Values = MapUnknownContents(design.Values);
            design2 = FurnitureDesign.FromRecord(design, m_subsystemTerrain);
        }
        catch (Exception ex) {
            return "Furniture design not usable: " + ex.Message;
        }
        FurnitureDesign design3 = m_subsystemFurnitureBlockBehavior.GetDesign(message.SourceDesignIndex);
        int sessionId = message.SessionId;
        ShowDialog(player, new BuildFurnitureDialog(design2, design3, (bool build, List<FurnitureOpData> ops) => {
            if (player.ActionRequests is ClientActionRequests clientActionRequests) {
                clientActionRequests.Actions.SendFurnitureBuild(sessionId, build, ops);
            }
        }, (string name) => {
            List<FurnitureOpData> operations = new List<FurnitureOpData> {
                new FurnitureOpData {
                    Op = FurnitureOp.RenameSource,
                    Text = name
                }
            };
            if (player.ActionRequests is ClientActionRequests clientActionRequests) {
                clientActionRequests.Actions.SendFurnitureBuild(sessionId, build: false, operations);
            }
        }));
        return null;
    }

    private string OpenPanel(ComponentPlayer player, byte kind, int netId) {
        Entity entity = m_sink.GetEntity(netId);
        if (entity == null) {
            Ignored++;
            return null;
        }
        if (!m_sink.IsBlockEntity(netId)) {
            return $"{(UiKind)kind} panel for NetId {netId}, which is no block entity";
        }
        IInventory inventory = player.ComponentMiner.Inventory;
        Widget widget = null;
        switch (kind) {
        case 1: {
            ComponentChest componentChest = entity.FindComponent<ComponentChest>();
            if (componentChest != null) {
                widget = new ChestWidget(inventory, componentChest);
            }
            break;
        }
        case 2: {
            ComponentFurnace componentFurnace = entity.FindComponent<ComponentFurnace>();
            if (componentFurnace != null) {
                widget = new FurnaceWidget(inventory, componentFurnace);
            }
            break;
        }
        case 3: {
            ComponentDispenser componentDispenser = entity.FindComponent<ComponentDispenser>();
            if (componentDispenser != null) {
                widget = new DispenserWidget(inventory, componentDispenser);
            }
            break;
        }
        case 4: {
            ComponentCraftingTable componentCraftingTable = entity.FindComponent<ComponentCraftingTable>();
            if (componentCraftingTable != null) {
                widget = new CraftingTableWidget(inventory, componentCraftingTable);
            }
            break;
        }
        default:
            if (!CustomBlockEntityPanelRegistry.TryCreatePanel(kind, inventory, entity, out widget)) {
                Ignored++;
                Log.Warning("{0} panel for NetId {1} could not be created; ignored (Net/Actions)", (UiKind)kind, netId);
                return null;
            }
            break;
        }
        if (widget == null) {
            return $"{(UiKind)kind} panel for NetId {netId} of another container";
        }
        player.ComponentGui.ModalPanelWidget = widget;
        m_panelWidget = widget;
        m_panelNetId = netId;
        return null;
    }

    public string OpenUi(OpenUiMessage message) {
        ArgumentNullException.ThrowIfNull(message, "message");
        ComponentPlayer componentPlayer = m_owner();
        if (componentPlayer == null || componentPlayer.ComponentGui == null || componentPlayer.GuiWidget == null) {
            Ignored++;
            return null;
        }
        switch (message.Kind) {
        case 1:
        case 2:
        case 3:
        case 4:
            return OpenPanel(componentPlayer, message.Kind, message.NetId);
        case 5: {
            Point3 point = message.Point;
            if (!IsWorldCell(point)) {
                return $"Sign dialog at {point}, outside the world";
            }
            ShowDialog(componentPlayer, new EditSignDialog(m_subsystemSignBlockBehavior, point, componentPlayer));
            return null;
        }
        case 6:
        case 9:
            ShowLinkError(componentPlayer);
            return null;
        case 7:
        case 8:
            return ShowEditData(componentPlayer, message);
        default:
            if (CustomBlockEntityPanelRegistry.IsRegisteredPanel(message.Kind)) {
                return OpenPanel(componentPlayer, message.Kind, message.NetId);
            }
            return "Undefined UI kind " + message.Kind;
        }
    }

    private void ShowDialog(ComponentPlayer player, Dialog dialog) {
        if (m_dialog != null && DialogsManager.Dialogs.Contains(m_dialog)) {
            DialogsManager.HideDialog(m_dialog);
        }
        m_dialog = dialog;
        DialogsManager.ShowDialog(player.GuiWidget, dialog);
    }

    private string ShowEditData(ComponentPlayer player, OpenUiMessage message) {
        if (m_pendingEditData <= 0) {
            Ignored++;
            Log.Warning("{0} data nobody asked for; ignored (Net/Actions)", (UiKind)message.Kind);
            return null;
        }
        m_pendingEditData--;
        bool flag;
        if (message.Target != 0) {
            IInventory inventory = FindOwnInventory(player, message.Inventory);
            if (inventory == null) {
                Ignored++;
                return null;
            }
            int slot = message.Slot;
            if (slot < 0 || slot >= inventory.SlotsCount) {
                Ignored++;
                return null;
            }
            flag = ((message.Kind == 7) ? m_subsystemMemoryBankBlockBehavior.ShowEditDialog(player, null, inventory, slot, message.ExpectedValue, message.Text) : m_subsystemTruthTableCircuitBlockBehavior.ShowEditDialog(player, null, inventory, slot, message.ExpectedValue, message.Text));
        }
        else {
            Point3 point = message.Point;
            if (!IsWorldCell(point)) {
                return $"{(UiKind)message.Kind} data at {point}, outside the world";
            }
            flag = ((message.Kind == 7) ? m_subsystemMemoryBankBlockBehavior.ShowEditDialog(player, point, null, 0, message.ExpectedValue, message.Text) : m_subsystemTruthTableCircuitBlockBehavior.ShowEditDialog(player, point, null, 0, message.ExpectedValue, message.Text));
        }
        if (!flag) {
            Log.Warning("{0} data not shown: not data of its kind (Net/Actions)", (UiKind)message.Kind);
        }
        return null;
    }

    private void ShowLinkError(ComponentPlayer player) {
        ShowDialog(player, new MessageDialog("Link cannot be opened", "Only http and https links can be opened from signs.", "OK", null, null));
    }

    public void Update(ComponentPlayer player) {
        if (m_panelWidget != null && player?.ComponentGui?.ModalPanelWidget != m_panelWidget) {
            if (m_actions != null && m_sink.GetEntity(m_panelNetId) != null) {
                m_actions.SendUiClosed(m_panelNetId);
            }
            m_panelWidget = null;
            m_panelNetId = 0;
        }
    }
}
