using Engine;

namespace Game {
    public class SubsystemTruthTableCircuitBlockBehavior : SubsystemEditableItemBehavior<TruthTableData> {
        public override int[] HandledBlocks => [188];

        public SubsystemTruthTableCircuitBlockBehavior() : base(188) { }

        public override bool OnEditInventoryItem(IInventory inventory, int slotIndex, ComponentPlayer componentPlayer) {
            if (componentPlayer.DragHostWidget?.IsDragInProgress == true) {
                return false;
            }
            int value = inventory.GetSlotValue(slotIndex);
            if (!IsAuthority) {
                componentPlayer.ActionRequests.RequestEditData(this, null, inventory, slotIndex, value);
                return true;
            }
            TruthTableData data = GetItemData(Terrain.ExtractData(value));
            ShowEditItemDialog(componentPlayer, inventory, slotIndex, value, (TruthTableData)data?.Copy() ?? new TruthTableData());
            return true;
        }

        public override bool OnEditBlock(int x, int y, int z, int value, ComponentPlayer componentPlayer) {
            Point3 point = new(x, y, z);
            if (!IsAuthority) {
                componentPlayer.ActionRequests.RequestEditData(this, point, null, 0, value);
                return true;
            }
            ShowEditBlockDialog(componentPlayer, x, y, z, value, GetBlockData(point) ?? new TruthTableData());
            return true;
        }

        private static void ShowEditor(ComponentPlayer player, TruthTableData data, Action onConfirm) {
            DialogsManager.ShowDialog(player.GuiWidget, new EditTruthTableDialog(data, accepted => {
                if (accepted) {
                    onConfirm();
                }
            }));
        }

        protected override void ShowEditItemDialog(ComponentPlayer componentPlayer,
            IInventory inventory,
            int slotIndex,
            int value,
            TruthTableData data) {
            ShowEditor(componentPlayer, data, () => {
                BlockEdit edit = new() { Kind = BlockEditKind.TruthTableCircuit, Text = GetEditText(data) };
                componentPlayer.ActionRequests.EditItem(this, inventory, slotIndex, value, edit);
            });
        }

        protected override void ShowEditBlockDialog(ComponentPlayer componentPlayer, int x, int y, int z, int value, TruthTableData data) {
            ShowEditor(componentPlayer, data, () => {
                BlockEdit edit = new() { Kind = BlockEditKind.TruthTableCircuit, Text = GetEditText(data) };
                componentPlayer.ActionRequests.EditBlock(this, x, y, z, value, edit);
            });
        }

        public override bool ApplyItemEdit(IInventory inventory, int slot, int value, BlockEdit edit, ComponentPlayer player) {
            if (edit.Kind != BlockEditKind.TruthTableCircuit || Terrain.ExtractContents(value) != 188
                || !TryParseEditText(edit.Text, out TruthTableData data)) {
                return false;
            }
            int id = FindFreeItemId();
            if (id == 0) {
                return false;
            }
            m_itemsData.Add(id, data);
            if (!ReplaceEditedItem(inventory, slot, value, id)) {
                m_itemsData.Remove(id);
                return false;
            }
            return true;
        }

        public override bool ApplyBlockEdit(int x, int y, int z, int value, BlockEdit edit, ComponentPlayer player) {
            if (edit.Kind != BlockEditKind.TruthTableCircuit || Terrain.ExtractContents(value) != 188
                || !TryParseEditText(edit.Text, out TruthTableData data)) {
                return false;
            }
            Point3 point = new(x, y, z);
            SetBlockData(point, data);
            int face = ((TruthTableCircuitBlock)BlocksManager.Blocks[188]).GetFace(value);
            SubsystemElectricity electricity = Project.FindSubsystem<SubsystemElectricity>(true);
            ElectricElement element = electricity.GetElectricElement(x, y, z, face);
            if (element != null) {
                electricity.QueueElectricElementForSimulation(element, electricity.CircuitStep + 1);
            }
            return true;
        }
    }
}
