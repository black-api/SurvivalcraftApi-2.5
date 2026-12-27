namespace Game {
    public class SubsystemButtonBlockBehavior : SubsystemBlockBehavior {
        public override int[] HandledBlocks => [142];

        public override bool OnEditInventoryItem(IInventory inventory, int slotIndex, ComponentPlayer componentPlayer) {
            if (componentPlayer.DragHostWidget?.IsDragInProgress == true) {
                return false;
            }
            int value = inventory.GetSlotValue(slotIndex);
            int data = Terrain.ExtractData(value);
            DialogsManager.ShowDialog(
                componentPlayer.GuiWidget,
                new EditVoltageLevelDialog(ButtonBlock.GetVoltageLevel(data), newVoltageLevel => {
                    BlockEdit edit = new() {
                        Kind = BlockEditKind.Battery,
                        NewData = ButtonBlock.SetVoltageLevel(data, newVoltageLevel)
                    };
                    componentPlayer.ActionRequests.EditItem(this, inventory, slotIndex, value, edit);
                })
            );
            return true;
        }

        public override bool OnEditBlock(int x, int y, int z, int value, ComponentPlayer componentPlayer) {
            int data = Terrain.ExtractData(value);
            DialogsManager.ShowDialog(
                componentPlayer.GuiWidget,
                new EditVoltageLevelDialog(ButtonBlock.GetVoltageLevel(data), newVoltageLevel => {
                    BlockEdit edit = new() {
                        Kind = BlockEditKind.Battery,
                        NewData = ButtonBlock.SetVoltageLevel(data, newVoltageLevel)
                    };
                    componentPlayer.ActionRequests.EditBlock(this, x, y, z, value, edit);
                })
            );
            return true;
        }

        public override bool ApplyItemEdit(IInventory inventory, int slot, int value, BlockEdit edit, ComponentPlayer player) {
            if (edit.Kind != BlockEditKind.Battery || Terrain.ExtractContents(value) != 142) {
                return false;
            }
            return ReplaceEditedItem(inventory, slot, value, EditData(Terrain.ExtractData(value), edit.NewData));
        }

        public override bool ApplyBlockEdit(int x, int y, int z, int value, BlockEdit edit, ComponentPlayer player) {
            if (edit.Kind != BlockEditKind.Battery || Terrain.ExtractContents(value) != 142) {
                return false;
            }
            int data = Terrain.ExtractData(value);
            int newData = EditData(data, edit.NewData);
            if (newData != data) {
                SubsystemTerrain.ChangeCell(x, y, z, Terrain.ReplaceData(value, newData));
            }
            return true;
        }

        public static int EditData(int data, int newData) => ButtonBlock.SetVoltageLevel(data, ButtonBlock.GetVoltageLevel(newData));
    }
}
