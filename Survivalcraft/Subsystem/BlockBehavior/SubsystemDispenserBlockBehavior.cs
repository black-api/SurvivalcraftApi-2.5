using TemplatesDatabase;

namespace Game {
    public class SubsystemDispenserBlockBehavior : SubsystemEntityBlockBehavior {
        public override int[] HandledBlocks => [216];

        public override void Load(ValuesDictionary valuesDictionary) {
            base.Load(valuesDictionary);
            m_databaseObject = Project.GameDatabase.Database.FindDatabaseObject("Dispenser", Project.GameDatabase.EntityTemplateType, true);
        }

        public override bool InteractBlockEntity(ComponentBlockEntity blockEntity, ComponentMiner componentMiner) {
            if (m_subsystemGameInfo.WorldSettings.GameMode != GameMode.Adventure) {
                if (blockEntity != null
                    && componentMiner.ComponentPlayer != null) {
                    ComponentDispenser componentDispenser = blockEntity.Entity.FindComponent<ComponentDispenser>(true);
                    componentMiner.ComponentPlayer.ComponentGui.ShowBlockEntityPanel(
                        UiKind.Dispenser,
                        blockEntity,
                        () => new DispenserWidget(componentMiner.Inventory, componentDispenser)
                    );
                    return true;
                }
            }
            return false;
        }

        public override bool ApplyBlockEdit(int x, int y, int z, int value, BlockEdit edit, ComponentPlayer player) {
            if (edit.Kind != BlockEditKind.Dispenser || Terrain.ExtractContents(value) != 216
                || m_subsystemGameInfo.WorldSettings.GameMode == GameMode.Adventure) {
                return false;
            }
            int data = EditData(Terrain.ExtractData(value), edit.NewData);
            SubsystemTerrain.ChangeCell(x, y, z, Terrain.ReplaceData(value, data));
            return true;
        }

        public static int EditData(int data, int newData) {
            data = DispenserBlock.SetMode(data, DispenserBlock.GetMode(newData));
            return DispenserBlock.SetAcceptsDrops(data, DispenserBlock.GetAcceptsDrops(newData));
        }

        public override void OnHitByProjectile(CellFace cellFace, WorldItem worldItem) {
            bool acceptDrops = DispenserBlock.GetAcceptsDrops(
                Terrain.ExtractData(m_subsystemTerrain.Terrain.GetCellValue(cellFace.X, cellFace.Y, cellFace.Z))
            );
            if (acceptDrops) {
                base.OnHitByProjectile(cellFace, worldItem);
            }
        }

        public override void OnHitByProjectile(MovingBlock movingBlock, WorldItem worldItem) {
            bool acceptDrops = DispenserBlock.GetAcceptsDrops(Terrain.ExtractData(movingBlock.Value));
            if (acceptDrops) {
                base.OnHitByProjectile(movingBlock, worldItem);
            }
        }
    }
}
