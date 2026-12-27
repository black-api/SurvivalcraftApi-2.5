using TemplatesDatabase;

namespace Game {
    public class SubsystemChestBlockBehavior : SubsystemEntityBlockBehavior {
        public override int[] HandledBlocks => [45];

        public override void Load(ValuesDictionary valuesDictionary) {
            base.Load(valuesDictionary);
            m_databaseObject = Project.GameDatabase.Database.FindDatabaseObject("Chest", Project.GameDatabase.EntityTemplateType, true);
        }

        public override bool InteractBlockEntity(ComponentBlockEntity blockEntity, ComponentMiner componentMiner) {
            if (blockEntity != null
                && componentMiner.ComponentPlayer != null) {
                ComponentChest componentChest = blockEntity.Entity.FindComponent<ComponentChest>(true);
                componentMiner.ComponentPlayer.ComponentGui.ShowBlockEntityPanel(
                    UiKind.Chest,
                    blockEntity,
                    () => new ChestWidget(componentMiner.Inventory, componentChest)
                );
                return true;
            }
            return false;
        }
    }
}