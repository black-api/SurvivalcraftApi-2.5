using Engine;
using TemplatesDatabase;

namespace Game {
    [ClientHooks]
    public class SubsystemFurnaceBlockBehavior : SubsystemEntityBlockBehavior {
        private bool m_isAuthority = true;

        public SubsystemParticles m_subsystemParticles;

        public Dictionary<Point3, FireParticleSystem> m_particleSystemsByCell = [];

        public override int[] HandledBlocks => [64, 65];

        public override void OnBlockAdded(int value, int oldValue, int x, int y, int z) {
            if (m_isAuthority && Terrain.ExtractContents(oldValue) != 64
                && Terrain.ExtractContents(oldValue) != 65) {
                base.OnBlockAdded(value, oldValue, x, y, z);
            }
            if (Terrain.ExtractContents(value) == 65) {
                AddFire(value, x, y, z);
            }
        }

        public override void OnBlockRemoved(int value, int newValue, int x, int y, int z) {
            if (m_isAuthority && Terrain.ExtractContents(newValue) != 64
                && Terrain.ExtractContents(newValue) != 65) {
                base.OnBlockRemoved(value, newValue, x, y, z);
            }
            if (Terrain.ExtractContents(value) == 65) {
                RemoveFire(x, y, z);
            }
        }

        public override void OnBlockGenerated(int value, int x, int y, int z, bool isLoaded) {
            if (Terrain.ExtractContents(value) == 65) {
                AddFire(value, x, y, z);
            }
        }

        public override void OnChunkDiscarding(TerrainChunk chunk) {
            List<Point3> list = new();
            foreach (Point3 key in m_particleSystemsByCell.Keys) {
                if (key.X >= chunk.Origin.X
                    && key.X < chunk.Origin.X + 16
                    && key.Z >= chunk.Origin.Y
                    && key.Z < chunk.Origin.Y + 16) {
                    list.Add(key);
                }
            }
            foreach (Point3 item in list) {
                RemoveFire(item.X, item.Y, item.Z);
            }
        }

        public override bool InteractBlockEntity(ComponentBlockEntity blockEntity, ComponentMiner componentMiner) {
            if (blockEntity != null
                && componentMiner.ComponentPlayer != null) {
                ComponentFurnace componentFurnace = blockEntity.Entity.FindComponent<ComponentFurnace>(true);
                componentMiner.ComponentPlayer.ComponentGui.ShowBlockEntityPanel(
                    UiKind.Furnace, blockEntity, () => new FurnaceWidget(componentMiner.Inventory, componentFurnace)
                );
                return true;
            }
            return false;
        }

        public override void Load(ValuesDictionary valuesDictionary) {
            base.Load(valuesDictionary);
            m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
            m_isAuthority = NetworkManager.Role != NetworkRole.Client;
            m_databaseObject = Project.GameDatabase.Database.FindDatabaseObject("Furnace", Project.GameDatabase.EntityTemplateType, true);
        }

        public void AddFire(int value, int x, int y, int z) {
            // 单机和房主由 ComponentFurnace 维护可随方块移动的粒子，客户端只根据收到的方块值显示。
            if (m_isAuthority || m_subsystemParticles.IsHeadless) {
                return;
            }
            RemoveFire(x, y, z);
            FireParticleSystem fireParticleSystem = new(new Vector3(x + 0.5f, y + 0.2f, z + 0.5f), 0.15f, 16f);
            m_subsystemParticles.AddParticleSystem(fireParticleSystem);
            m_particleSystemsByCell[new Point3(x, y, z)] = fireParticleSystem;
        }

        public void RemoveFire(int x, int y, int z) {
            if (m_particleSystemsByCell.Remove(new Point3(x, y, z), out FireParticleSystem fire)) {
                m_subsystemParticles.RemoveParticleSystem(fire);
            }
        }
    }
}
