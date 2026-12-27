using System.Xml.Linq;
using Engine;
using GameEntitySystem;

namespace Game {
    public class DispenserWidget : CanvasWidget {
        public SubsystemTerrain m_subsystemTerrain;

        ComponentPlayer m_componentPlayer;
        SubsystemDispenserBlockBehavior m_subsystemDispenserBlockBehavior;

        public ComponentDispenser m_componentDispenser;

        public ComponentBlockEntity m_componentBlockEntity;

        public GridPanelWidget m_inventoryGrid;

        public GridPanelWidget m_dispenserGrid;

        public ButtonWidget m_dispenseButton;

        public ButtonWidget m_shootButton;

        public CheckboxWidget m_acceptsDropsBox;

        public DispenserWidget(IInventory inventory, ComponentDispenser componentDispenser) {
            m_componentDispenser = componentDispenser;
            m_componentBlockEntity = componentDispenser.Entity.FindComponent<ComponentBlockEntity>(true);
            m_subsystemTerrain = componentDispenser.Project.FindSubsystem<SubsystemTerrain>(true);
            BindLocalEditor(componentDispenser, (inventory as Component)?.Entity?.FindComponent<ComponentPlayer>());
            XElement node = ContentManager.Get<XElement>("Widgets/DispenserWidget");
            LoadContents(this, node);
            m_inventoryGrid = Children.Find<GridPanelWidget>("InventoryGrid");
            m_dispenserGrid = Children.Find<GridPanelWidget>("DispenserGrid");
            m_dispenseButton = Children.Find<ButtonWidget>("DispenseButton");
            m_shootButton = Children.Find<ButtonWidget>("ShootButton");
            m_acceptsDropsBox = Children.Find<CheckboxWidget>("AcceptsDropsBox");
            int num = 0;
            for (int i = 0; i < m_dispenserGrid.RowsCount; i++) {
                for (int j = 0; j < m_dispenserGrid.ColumnsCount; j++) {
                    InventorySlotWidget inventorySlotWidget = new();
                    inventorySlotWidget.AssignInventorySlot(componentDispenser, num++);
                    m_dispenserGrid.Children.Add(inventorySlotWidget);
                    m_dispenserGrid.SetWidgetCell(inventorySlotWidget, new Point2(j, i));
                }
            }
            num = 10;
            for (int k = 0; k < m_inventoryGrid.RowsCount; k++) {
                for (int l = 0; l < m_inventoryGrid.ColumnsCount; l++) {
                    InventorySlotWidget inventorySlotWidget2 = new();
                    inventorySlotWidget2.AssignInventorySlot(inventory, num++);
                    m_inventoryGrid.Children.Add(inventorySlotWidget2);
                    m_inventoryGrid.SetWidgetCell(inventorySlotWidget2, new Point2(l, k));
                }
            }
        }

        public override void Update() {
            int value = m_componentBlockEntity.BlockValue;
            int data = Terrain.ExtractData(value);
            if (m_dispenseButton.IsClicked) {
                data = DispenserBlock.SetMode(data, DispenserBlock.Mode.Dispense);
                value = EditMode(value, data);
            }
            if (m_shootButton.IsClicked) {
                data = DispenserBlock.SetMode(data, DispenserBlock.Mode.Shoot);
                value = EditMode(value, data);
            }
            if (m_acceptsDropsBox.IsClicked) {
                data = DispenserBlock.SetAcceptsDrops(data, !DispenserBlock.GetAcceptsDrops(data));
                EditMode(value, data);
            }
            DispenserBlock.Mode mode = DispenserBlock.GetMode(data);
            m_dispenseButton.IsChecked = mode == DispenserBlock.Mode.Dispense;
            m_shootButton.IsChecked = mode == DispenserBlock.Mode.Shoot;
            m_acceptsDropsBox.IsChecked = DispenserBlock.GetAcceptsDrops(data);
            if (!m_componentDispenser.IsAddedToProject) {
                ParentWidget.Children.Remove(this);
            }
        }

        internal void BindLocalEditor(ComponentDispenser expectedDispenser, ComponentPlayer player) {
            if (m_componentDispenser == expectedDispenser) {
                m_componentPlayer = player;
                m_subsystemDispenserBlockBehavior = expectedDispenser.Project.FindSubsystem<SubsystemDispenserBlockBehavior>();
            }
        }

        int EditMode(int value, int data) {
            int updatedValue = Terrain.ReplaceData(value, data);
            // 移动中的发射器由方块实体持有，原坐标可能已是其他方块。
            if (!MovingBlock.IsNullOrStopped(m_componentBlockEntity.MovingBlock)
                || m_componentPlayer?.ActionRequests == null || m_subsystemDispenserBlockBehavior == null) {
                if (NetworkManager.Role == NetworkRole.Client) {
                    return value;
                }
                m_componentBlockEntity.BlockValue = updatedValue;
            }
            else {
                Point3 coordinates = m_componentBlockEntity.Coordinates;
                m_componentPlayer.ActionRequests.EditBlock(
                    m_subsystemDispenserBlockBehavior, coordinates.X, coordinates.Y, coordinates.Z, value,
                    new BlockEdit { Kind = BlockEditKind.Dispenser, NewData = data }
                );
            }
            return updatedValue;
        }
    }
}
