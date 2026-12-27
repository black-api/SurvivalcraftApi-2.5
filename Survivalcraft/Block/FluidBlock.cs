using Engine;

namespace Game {
    public abstract class FluidBlock : CubeBlock {
        public float[] m_heightByLevel = new float[16];

        public BoundingBox[][] m_boundingBoxesByLevel = new BoundingBox[16][];

        public bool[] m_theSameFluidsByIndex;

        public readonly int MaxLevel;

        public FluidBlock(int maxLevel) {
            MaxLevel = maxLevel;
            for (int i = 0; i < 16; i++) {
                float num = 0.875f * MathUtils.Saturate(1f - i / (float)MaxLevel);
                m_heightByLevel[i] = num;
                m_boundingBoxesByLevel[i] = [new BoundingBox(new Vector3(0f, 0f, 0f), new Vector3(1f, num, 1f))];
            }
        }

        public override void Initialize() {
            base.Initialize();
            // 找到直接继承 FluidBlock 的那一层类型：它及其子类视为同一种流体
            Type fluidType = GetType();
            while (fluidType != null && fluidType.BaseType != typeof(FluidBlock)) {
                fluidType = fluidType.BaseType;
            }
            if (fluidType == null) {
                throw new InvalidOperationException("Fluid type not found.");
            }
            m_theSameFluidsByIndex = new bool[BlocksManager.Blocks.Length];
            for (int i = 0; i < BlocksManager.Blocks.Length; i++) {
                m_theSameFluidsByIndex[i] = fluidType.IsAssignableFrom(BlocksManager.Blocks[i].GetType());
            }
        }

        public override BoundingBox[] GetCustomCollisionBoxes(SubsystemTerrain terrain, int value) =>
            m_boundingBoxesByLevel[GetLevel(Terrain.ExtractData(value))];

        public bool IsTheSameFluid(int contents) => m_theSameFluidsByIndex[contents];

        public float GetLevelHeight(int level) => m_heightByLevel[level];

        public void GenerateFluidTerrainVertices(BlockGeometryGenerator generator,
            int value,
            int x,
            int y,
            int z,
            Color sideColor,
            Color topColor,
            TerrainGeometrySubset[] subset) {
            int data = Terrain.ExtractData(value);
            if (GetIsTop(data)) {
                // 液面格：每个角取「本格液面高度」与角外三格邻居高度的最大值。
                // 最大值达到 1（旁边是满块）时封顶为 1；否则四格里只要有一格是空气（高度记作 0.01）就压到 0
                Terrain terrain = generator.Terrain;
                int northWestValue = terrain.GetCellValueFast(x - 1, y, z - 1);
                int northValue = terrain.GetCellValueFast(x, y, z - 1);
                int northEastValue = terrain.GetCellValueFast(x + 1, y, z - 1);
                int westValue = terrain.GetCellValueFast(x - 1, y, z);
                int eastValue = terrain.GetCellValueFast(x + 1, y, z);
                int southWestValue = terrain.GetCellValueFast(x - 1, y, z + 1);
                int southValue = terrain.GetCellValueFast(x, y, z + 1);
                int southEastValue = terrain.GetCellValueFast(x + 1, y, z + 1);
                float northWest = CalculateNeighborHeight(northWestValue);
                float north = CalculateNeighborHeight(northValue);
                float northEast = CalculateNeighborHeight(northEastValue);
                float west = CalculateNeighborHeight(westValue);
                float east = CalculateNeighborHeight(eastValue);
                float southWest = CalculateNeighborHeight(southWestValue);
                float south = CalculateNeighborHeight(southValue);
                float southEast = CalculateNeighborHeight(southEastValue);
                float levelHeight = GetLevelHeight(GetLevel(data));
                // 角的次序与 BlockGeometryGenerator.GenerateCubeVertices 的 height11/height21/height22/height12 一致
                float height11 = CalculateFluidVertexHeight(northWest, north, west, levelHeight);
                float height21 = CalculateFluidVertexHeight(north, northEast, levelHeight, east);
                float height22 = CalculateFluidVertexHeight(levelHeight, east, south, southEast);
                float height12 = CalculateFluidVertexHeight(west, levelHeight, southWest, south);
                // 东西、南北两侧的液面落差决定顶面用 3×3 贴图中的哪一格斜坡
                float slopeX = ZeroSubst(east, levelHeight) - ZeroSubst(west, levelHeight);
                float slopeZ = ZeroSubst(south, levelHeight) - ZeroSubst(north, levelHeight);
                int topTextureSlot = DefaultTextureSlot - MathF.Sign(slopeX) - 16 * Math.Sign(slopeZ);
                generator.GenerateCubeVertices(
                    this,
                    value,
                    x,
                    y,
                    z,
                    height11,
                    height21,
                    height22,
                    height12,
                    sideColor,
                    topColor,
                    topColor,
                    topColor,
                    topColor,
                    topTextureSlot,
                    subset
                );
            }
            else {
                generator.GenerateCubeVertices(
                    this,
                    value,
                    x,
                    y,
                    z,
                    sideColor,
                    subset
                );
            }
        }

        public static float ZeroSubst(float v, float subst) {
            if (v != 0f) {
                return v;
            }
            return subst;
        }

        public static float CalculateFluidVertexHeight(float h1, float h2, float h3, float h4) {
            float num = MathUtils.Max(h1, h2, h3, h4);
            if (num < 1f) {
                if (h1 == 0.01f
                    || h2 == 0.01f
                    || h3 == 0.01f
                    || h4 == 0.01f) {
                    return 0f;
                }
                return num;
            }
            return 1f;
        }

        public override BlockPlacementData GetPlacementValue(SubsystemTerrain subsystemTerrain,
            ComponentMiner componentMiner,
            int value,
            TerrainRaycastResult raycastResult) {
            // 必须走构造函数：default 会跳过 ValuesDictionaryForMods 的字段初始化器，模组读到的是 null
            BlockPlacementData result = new();
            result.Value = Terrain.ReplaceData(Terrain.ReplaceContents(BlockIndex), 0);
            result.CellFace = raycastResult.CellFace;
            return result;
        }

        public override int GetFaceTextureSlot(int face, int value) {
            if (face >= 4) {
                return DefaultTextureSlot;
            }
            return DefaultTextureSlot + 16;
        }

        public override bool ShouldGenerateFace(SubsystemTerrain subsystemTerrain,
            int face,
            int value,
            int neighborValue,
            int x,
            int y,
            int z) {
            int contents = Terrain.ExtractContents(neighborValue);
            if (IsTheSameFluid(contents)) {
                return false;
            }
            return base.ShouldGenerateFace(
                subsystemTerrain,
                face,
                value,
                neighborValue,
                x,
                y,
                z
            );
        }

        public float CalculateNeighborHeight(int value) {
            int num = Terrain.ExtractContents(value);
            if (IsTheSameFluid(num)) {
                int data = Terrain.ExtractData(value);
                if (GetIsTop(data)) {
                    return GetLevelHeight(GetLevel(data));
                }
                return 1f;
            }
            if (num == 0) {
                return 0.01f;
            }
            return 0f;
        }

        public override bool IsHeatBlocker(int value) => true;

        public static int GetLevel(int data) => data & 0xF;

        public static int SetLevel(int data, int level) => (data & -16) | (level & 0xF);

        public static bool GetIsTop(int data) => (data & 0x10) != 0;

        public static int SetIsTop(int data, bool isTop) {
            if (!isTop) {
                return data & -17;
            }
            return data | 0x10;
        }

        public override bool IsCollapseDestructibleBlock(int value) => false;
    }
}