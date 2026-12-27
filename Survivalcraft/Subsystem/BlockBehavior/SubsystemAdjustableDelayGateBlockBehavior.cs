namespace Game {
    public class SubsystemAdjustableDelayGateBlockBehavior : SubsystemBlockBehavior {
        public override int[] HandledBlocks => [224];

        public override bool OnEditInventoryItem(IInventory inventory, int slotIndex, ComponentPlayer componentPlayer) {
            if (componentPlayer.DragHostWidget?.IsDragInProgress == true) {
                return false;
            }
            int value = inventory.GetSlotValue(slotIndex);
            int data = Terrain.ExtractData(value);
            DialogsManager.ShowDialog(
                componentPlayer.GuiWidget,
                new EditAdjustableDelayGateDialog(AdjustableDelayGateBlock.GetDelay(data), newDelay => {
                    BlockEdit edit = new() {
                        Kind = BlockEditKind.AdjustableDelayGate,
                        NewData = AdjustableDelayGateBlock.SetDelay(data, newDelay)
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
                new EditAdjustableDelayGateDialog(AdjustableDelayGateBlock.GetDelay(data), newDelay => {
                    BlockEdit edit = new() {
                        Kind = BlockEditKind.AdjustableDelayGate,
                        NewData = AdjustableDelayGateBlock.SetDelay(data, newDelay)
                    };
                    componentPlayer.ActionRequests.EditBlock(this, x, y, z, value, edit);
                })
            );
            return true;
        }

        public override bool ApplyItemEdit(IInventory inventory, int slot, int value, BlockEdit edit, ComponentPlayer player) {
            if (edit.Kind != BlockEditKind.AdjustableDelayGate || Terrain.ExtractContents(value) != 224) {
                return false;
            }
            return ReplaceEditedItem(inventory, slot, value, EditData(Terrain.ExtractData(value), edit.NewData));
        }

        public override bool ApplyBlockEdit(int x, int y, int z, int value, BlockEdit edit, ComponentPlayer player) {
            if (edit.Kind != BlockEditKind.AdjustableDelayGate || Terrain.ExtractContents(value) != 224) {
                return false;
            }
            int data = Terrain.ExtractData(value);
            int newData = EditData(data, edit.NewData);
            if (newData != data) {
                SubsystemTerrain.ChangeCell(x, y, z, Terrain.ReplaceData(value, newData));
                int face = ((AdjustableDelayGateBlock)BlocksManager.Blocks[224]).GetFace(value);
                SubsystemElectricity electricity = Project.FindSubsystem<SubsystemElectricity>(true);
                ElectricElement element = electricity.GetElectricElement(x, y, z, face);
                if (element != null) {
                    electricity.QueueElectricElementForSimulation(element, electricity.CircuitStep + 1);
                }
            }
            return true;
        }

        public static int EditData(int data, int newData) => AdjustableDelayGateBlock.SetDelay(data, AdjustableDelayGateBlock.GetDelay(newData));
    }
}
