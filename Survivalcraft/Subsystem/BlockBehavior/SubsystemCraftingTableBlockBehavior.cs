using TemplatesDatabase;

namespace Game {
    public class SubsystemCraftingTableBlockBehavior : SubsystemEntityBlockBehavior {
        public override int[] HandledBlocks => [27];

        public override void Load(ValuesDictionary valuesDictionary) {
            base.Load(valuesDictionary);
            m_databaseObject = Project.GameDatabase.Database.FindDatabaseObject("CraftingTable", Project.GameDatabase.EntityTemplateType, true);
        }

        public override bool InteractBlockEntity(ComponentBlockEntity blockEntity, ComponentMiner componentMiner) {
            if (blockEntity != null
                && componentMiner.ComponentPlayer != null) {
                ComponentCraftingTable componentCraftingTable = blockEntity.Entity.FindComponent<ComponentCraftingTable>(true);
                componentMiner.ComponentPlayer.ComponentGui.ShowBlockEntityPanel(
                    UiKind.CraftingTable,
                    blockEntity,
                    () => new CraftingTableWidget(componentMiner.Inventory, componentCraftingTable)
                );
                return true;
            }
            return false;
        }
    }
}