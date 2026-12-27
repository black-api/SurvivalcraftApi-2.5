using Engine;

namespace Game {
    public class SubsystemMemoryBankBlockBehavior : SubsystemEditableItemBehavior<MemoryBankData> {
        public override int[] HandledBlocks => [186];
        public static string fName = "MemoryBankBlockBehavior";

        public SubsystemMemoryBankBlockBehavior() : base(186) { }

        public override bool OnEditInventoryItem(IInventory inventory, int slotIndex, ComponentPlayer componentPlayer) {
            if (componentPlayer.DragHostWidget?.IsDragInProgress == true) {
                return false;
            }
            int value = inventory.GetSlotValue(slotIndex);
            if (!IsAuthority) {
                componentPlayer.ActionRequests.RequestEditData(this, null, inventory, slotIndex, value);
                return true;
            }
            MemoryBankData data = GetItemData(Terrain.ExtractData(value));
            ShowEditItemDialog(componentPlayer, inventory, slotIndex, value, (MemoryBankData)data?.Copy() ?? new MemoryBankData());
            return true;
        }

        public override bool OnEditBlock(int x, int y, int z, int value, ComponentPlayer componentPlayer) {
            Point3 point = new(x, y, z);
            if (!IsAuthority) {
                componentPlayer.ActionRequests.RequestEditData(this, point, null, 0, value);
                return true;
            }
            ShowEditBlockDialog(componentPlayer, x, y, z, value, GetBlockData(point) ?? new MemoryBankData());
            return true;
        }

        public override string GetEditText(MemoryBankData data) => ToEditText(data);

        public static string ToEditText(MemoryBankData data) {
            string text = data.SaveString(saveLastOutput: true);
            // LoadString 会跳过空字段，必须显式表示全零数据以免输出电平被当成首字节。
            return text.StartsWith(';') ? "0" + text : text;
        }

        private static void ShowEditor(ComponentPlayer player, MemoryBankData data, Action onConfirm) {
            Dialog dialog = SettingsManager.UsePrimaryMemoryBank
                ? new EditMemoryBankDialog(data, onConfirm)
                : new EditMemoryBankDialogAPI(data, onConfirm);
            DialogsManager.ShowDialog(player.GuiWidget, dialog);
        }

        protected override void ShowEditItemDialog(ComponentPlayer componentPlayer,
            IInventory inventory,
            int slotIndex,
            int value,
            MemoryBankData data) {
            ShowEditor(componentPlayer, data, () => {
                BlockEdit edit = new() { Kind = BlockEditKind.MemoryBank, Text = GetEditText(data) };
                componentPlayer.ActionRequests.EditItem(this, inventory, slotIndex, value, edit);
            });
        }

        protected override void ShowEditBlockDialog(ComponentPlayer componentPlayer, int x, int y, int z, int value, MemoryBankData data) {
            ShowEditor(componentPlayer, data, () => {
                BlockEdit edit = new() { Kind = BlockEditKind.MemoryBank, Text = GetEditText(data) };
                componentPlayer.ActionRequests.EditBlock(this, x, y, z, value, edit);
            });
        }

        public override bool ApplyItemEdit(IInventory inventory, int slot, int value, BlockEdit edit, ComponentPlayer player) {
            if (edit.Kind != BlockEditKind.MemoryBank || Terrain.ExtractContents(value) != 186
                || !TryParseEditText(edit.Text, out MemoryBankData data)) {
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
            if (edit.Kind != BlockEditKind.MemoryBank || Terrain.ExtractContents(value) != 186
                || !TryParseEditText(edit.Text, out MemoryBankData data)) {
                return false;
            }
            Point3 point = new(x, y, z);
            if (IsRemotePlayer(player)) {
                data.LastOutput = GetBlockData(point)?.LastOutput ?? 0;
            }
            SetBlockData(point, data);
            int face = ((MemoryBankBlock)BlocksManager.Blocks[186]).GetFace(value);
            SubsystemElectricity electricity = Project.FindSubsystem<SubsystemElectricity>(true);
            ElectricElement element = electricity.GetElectricElement(x, y, z, face);
            if (element != null) {
                electricity.QueueElectricElementForSimulation(element, electricity.CircuitStep + 1);
            }
            return true;
        }
    }
}
