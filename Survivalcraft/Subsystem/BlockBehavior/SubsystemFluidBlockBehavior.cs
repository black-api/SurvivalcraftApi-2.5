using Engine;
using TemplatesDatabase;

namespace Game {
    public abstract class SubsystemFluidBlockBehavior : SubsystemBlockBehavior {
        public static Point2[] m_sideNeighbors = [new(-1, 0), new(1, 0), new(0, -1), new(0, 1)];

        public FluidBlock m_fluidBlock;

        public Dictionary<Point3, bool> m_toUpdate = [];

        public Dictionary<Point3, int> m_toSet = [];

        /// <summary>
        ///     仅为兼容保留：SpreadFluid 的落差探测已改用内部窗口数组（m_levelVisitsGrid），不再读写本字段。
        ///     公开的 LevelAtNearestFall 仍按调用方传入的 Dictionary 工作。
        /// </summary>
        public Dictionary<Point3, int> m_visited = [];

        public Dictionary<Point3, Vector2> m_fluidRandomFlowDirections = [];

        public bool m_generateSources;

        // SpreadFluid 探测落差时的访问登记窗口：以被处理格为中心的方形数组，首次使用时按 MaxLevel 定型
        private int[] m_levelVisitsGrid;

        public SubsystemTime SubsystemTime { get; set; }

        public SubsystemAudio SubsystemAudio { get; set; }

        public SubsystemAmbientSounds SubsystemAmbientSounds { get; set; }

        public SubsystemFluidBlockBehavior(FluidBlock fluidBlock, bool generateSources) {
            m_fluidBlock = fluidBlock;
            m_generateSources = generateSources;
        }

        public virtual void UpdateIsTop(int value, int x, int y, int z) {
            Terrain terrain = SubsystemTerrain.Terrain;
            if (y < 255) {
                TerrainChunk chunkAtCell = terrain.GetChunkAtCell(x, z);
                if (chunkAtCell != null) {
                    int num = TerrainChunk.CalculateCellIndex(x & 0xF, y, z & 0xF);
                    int contents = Terrain.ExtractContents(chunkAtCell.GetCellValueFast(num + 1));
                    int data = Terrain.ExtractData(value);
                    bool isTop = !m_fluidBlock.IsTheSameFluid(contents);
                    int updatedValue = Terrain.ReplaceData(value, FluidBlock.SetIsTop(data, isTop));
                    chunkAtCell.SetCellValueFast(num, updatedValue);
                    if (updatedValue != value) {
                        SubsystemTerrain.NotifyCellWrittenDirectly(x, y, z);
                    }
                }
            }
        }

        public override void OnBlockAdded(int value, int oldValue, int x, int y, int z) {
            UpdateIsTop(value, x, y, z);
        }

        public override void OnBlockModified(int value, int oldValue, int x, int y, int z) {
            UpdateIsTop(value, x, y, z);
        }

        public override void OnNeighborBlockChanged(int x, int y, int z, int neighborX, int neighborY, int neighborZ) {
            m_toUpdate[new Point3 { X = x, Y = y, Z = z }] = true;
            if (neighborY == y + 1) {
                UpdateIsTop(SubsystemTerrain.Terrain.GetCellValueFast(x, y, z), x, y, z);
            }
        }

        public override void OnItemHarvested(int x, int y, int z, int blockValue, ref BlockDropValue dropValue, ref int newBlockValue) {
            newBlockValue = Terrain.MakeBlockValue(m_fluidBlock.BlockIndex);
            dropValue.Value = 0;
            dropValue.Count = 0;
        }

        public float? GetSurfaceHeight(int x, int y, int z, out FluidBlock surfaceFluidBlock) {
            if (y >= 0
                && y < 255) {
                TerrainChunk chunkAtCell = SubsystemTerrain.Terrain.GetChunkAtCell(x, z);
                if (chunkAtCell != null) {
                    int num = TerrainChunk.CalculateCellIndex(x & 0xF, 0, z & 0xF);
                    while (y < 255) {
                        int num2 = Terrain.ExtractContents(chunkAtCell.GetCellValueFast(num + y + 1));
                        if (BlocksManager.FluidBlocks[num2] == null) {
                            int cellValueFast = chunkAtCell.GetCellValueFast(num + y);
                            int num3 = Terrain.ExtractContents(cellValueFast);
                            FluidBlock fluidBlock = BlocksManager.FluidBlocks[num3];
                            if (fluidBlock != null) {
                                surfaceFluidBlock = fluidBlock;
                                int level = FluidBlock.GetLevel(Terrain.ExtractData(cellValueFast));
                                return y + surfaceFluidBlock.GetLevelHeight(level);
                            }
                            surfaceFluidBlock = null;
                            return null;
                        }
                        y++;
                    }
                }
            }
            surfaceFluidBlock = null;
            return null;
        }

        public float? GetSurfaceHeight(int x, int y, int z) => GetSurfaceHeight(x, y, z, out FluidBlock _);

        public Vector2? CalculateFlowSpeed(int x, int y, int z, out FluidBlock surfaceBlock, out float? surfaceHeight) {
            surfaceHeight = GetSurfaceHeight(x, y, z, out surfaceBlock);
            if (surfaceHeight.HasValue) {
                y = (int)surfaceHeight.Value;
                int cellValue = SubsystemTerrain.Terrain.GetCellValue(x, y, z);
                int num = Terrain.ExtractContents(cellValue);
                if (BlocksManager.Blocks[num] is FluidBlock) {
                    int cellValue2 = SubsystemTerrain.Terrain.GetCellValue(x - 1, y, z);
                    int cellValue3 = SubsystemTerrain.Terrain.GetCellValue(x + 1, y, z);
                    int cellValue4 = SubsystemTerrain.Terrain.GetCellValue(x, y, z - 1);
                    int cellValue5 = SubsystemTerrain.Terrain.GetCellValue(x, y, z + 1);
                    int num2 = Terrain.ExtractContents(cellValue2);
                    int num3 = Terrain.ExtractContents(cellValue3);
                    int num4 = Terrain.ExtractContents(cellValue4);
                    int num5 = Terrain.ExtractContents(cellValue5);
                    int level = FluidBlock.GetLevel(Terrain.ExtractData(cellValue));
                    int num6 = num2 == num ? FluidBlock.GetLevel(Terrain.ExtractData(cellValue2)) : level;
                    int num7 = num3 == num ? FluidBlock.GetLevel(Terrain.ExtractData(cellValue3)) : level;
                    int num8 = num4 == num ? FluidBlock.GetLevel(Terrain.ExtractData(cellValue4)) : level;
                    int num9 = num5 == num ? FluidBlock.GetLevel(Terrain.ExtractData(cellValue5)) : level;
                    Vector2 vector = default;
                    vector.X = Math.Sign(level - num6) - Math.Sign(level - num7);
                    vector.Y = Math.Sign(level - num8) - Math.Sign(level - num9);
                    Vector2 v = vector;
                    if (v.LengthSquared() > 1f) {
                        v = Vector2.Normalize(v);
                    }
                    if (!m_fluidRandomFlowDirections.TryGetValue(new Point3(x, y, z), out Vector2 value)) {
                        value.X = 0.05f * (2f * SimplexNoise.OctavedNoise(x + 0.2f * (float)SubsystemTime.GameTime, z, 0.1f, 1, 1f, 1f) - 1f);
                        value.Y = 0.05f * (2f * SimplexNoise.OctavedNoise(x + 0.2f * (float)SubsystemTime.GameTime + 100f, z, 0.1f, 1, 1f, 1f) - 1f);
                        if (m_fluidRandomFlowDirections.Count < 1000) {
                            m_fluidRandomFlowDirections[new Point3(x, y, z)] = value;
                        }
                        else {
                            m_fluidRandomFlowDirections.Clear();
                        }
                    }
                    v += value;
                    return v * 2f;
                }
            }
            return null;
        }

        public Vector2? CalculateFlowSpeed(int x, int y, int z) => CalculateFlowSpeed(x, y, z, out FluidBlock _, out float? _);

        public override void Load(ValuesDictionary valuesDictionary) {
            base.Load(valuesDictionary);
            SubsystemTime = Project.FindSubsystem<SubsystemTime>(true);
            SubsystemAudio = Project.FindSubsystem<SubsystemAudio>(true);
            SubsystemAmbientSounds = Project.FindSubsystem<SubsystemAmbientSounds>(true);
        }

        public void SpreadFluid() {
            if (SubsystemTerrain.IsNetworkClient) {
                return;
            }
            Terrain terrain = SubsystemTerrain.Terrain;
            FluidBlock fluid = m_fluidBlock;
            int maxLevel = fluid.MaxLevel;
            for (int i = 0; i < 2; i++) {
                // 要写入的格子先登记进 m_toSet，扫描结束后统一写入地形
                foreach (Point3 cell in m_toUpdate.Keys) {
                    int x = cell.X;
                    int y = cell.Y;
                    int z = cell.Z;
                    int cellValue = terrain.GetCellValue(x, y, z);
                    int contents = Terrain.ExtractContents(cellValue);
                    if (!fluid.IsTheSameFluid(contents)) {
                        continue;
                    }
                    int data = Terrain.ExtractData(cellValue);
                    int level = FluidBlock.GetLevel(data);
                    int belowValue = terrain.GetCellValue(x, y - 1, z);
                    int belowContents = Terrain.ExtractContents(belowValue);
                    int belowData = Terrain.ExtractData(belowValue);
                    int belowLevel = FluidBlock.GetLevel(belowData);
                    int lowestNeighborLevel = maxLevel + 1;
                    int sourceNeighbors = 0;
                    for (int j = 0; j < 4; j++) {
                        Point2 sideNeighbor = m_sideNeighbors[j];
                        int neighborValue = terrain.GetCellValue(x + sideNeighbor.X, y, z + sideNeighbor.Y);
                        if (fluid.IsTheSameFluid(Terrain.ExtractContents(neighborValue))) {
                            int neighborLevel = FluidBlock.GetLevel(Terrain.ExtractData(neighborValue));
                            lowestNeighborLevel = MathUtils.Min(lowestNeighborLevel, neighborLevel);
                            if (neighborLevel == 0) {
                                sourceNeighbors++;
                            }
                        }
                    }
                    if (level != 0
                        && level <= lowestNeighborLevel) {
                        int aboveContents = Terrain.ExtractContents(terrain.GetCellValue(x, y + 1, z));
                        if (!fluid.IsTheSameFluid(aboveContents)) {
                            // 非源，且没有比它更满的邻居在供它（液位数值越小越满）：退到「最满邻居液位 + 1」，再退就超出上限则消失
                            Set(
                                x,
                                y,
                                z,
                                lowestNeighborLevel + 1 > maxLevel
                                    ? 0
                                    : Terrain.MakeBlockValue(contents, 0, FluidBlock.SetLevel(data, lowestNeighborLevel + 1))
                            );
                            continue;
                        }
                    }
                    if (m_generateSources
                        && level != 0
                        && sourceNeighbors >= 2) {
                        Set(x, y, z, Terrain.MakeBlockValue(contents, 0, FluidBlock.SetLevel(data, 0)));
                    }
                    else if (fluid.IsTheSameFluid(belowContents)) {
                        if (belowLevel > 1) {
                            Set(x, y - 1, z, Terrain.MakeBlockValue(belowContents, 0, FluidBlock.SetLevel(belowData, 1)));
                        }
                    }
                    else if (!OnFluidInteract(
                            belowValue,
                            x,
                            y - 1,
                            z,
                            Terrain.MakeBlockValue(fluid.BlockIndex, 0, FluidBlock.SetLevel(0, 1))
                        )
                        && level < maxLevel) {
                        // 流不下去：朝「离最近落差最近」的侧向流，其余侧向只以最低液位铺开
                        FindFallLevels(terrain, x, y, z, level, out int east, out int west, out int south, out int north);
                        int lowest = MathUtils.Min(east, west, south, north);
                        if (east == lowest) {
                            FlowTo(x + 1, y, z, level + 1);
                            FlowTo(x, y, z - 1, maxLevel);
                            FlowTo(x, y, z + 1, maxLevel);
                        }
                        if (west == lowest) {
                            FlowTo(x - 1, y, z, level + 1);
                            FlowTo(x, y, z - 1, maxLevel);
                            FlowTo(x, y, z + 1, maxLevel);
                        }
                        if (south == lowest) {
                            FlowTo(x, y, z + 1, level + 1);
                            FlowTo(x - 1, y, z, maxLevel);
                            FlowTo(x + 1, y, z, maxLevel);
                        }
                        if (north == lowest) {
                            FlowTo(x, y, z - 1, level + 1);
                            FlowTo(x - 1, y, z, maxLevel);
                            FlowTo(x + 1, y, z, maxLevel);
                        }
                    }
                }
                m_toUpdate.Clear();
                foreach (KeyValuePair<Point3, int> item in m_toSet) {
                    int x2 = item.Key.X;
                    int y2 = item.Key.Y;
                    int z2 = item.Key.Z;
                    int value = item.Value;
                    int contents = Terrain.ExtractContents(item.Value);
                    int cellContents = SubsystemTerrain.Terrain.GetCellContents(x2, y2, z2);
                    FluidBlock cellFluidBlock = BlocksManager.FluidBlocks[cellContents];
                    // 目标格此刻是另一种流体：按销毁处理，走掉落与收获逻辑
                    if (cellFluidBlock != null
                        && !cellFluidBlock.IsTheSameFluid(contents)) {
                        SubsystemTerrain.DestroyCell(
                            0,
                            x2,
                            y2,
                            z2,
                            value,
                            false,
                            false
                        );
                    }
                    else {
                        SubsystemTerrain.ChangeCell(x2, y2, z2, value);
                    }
                }
                m_toSet.Clear();
                SubsystemTerrain.ProcessModifiedCells();
            }
        }

        public virtual bool OnFluidInteract(int interactValue, int x, int y, int z, int fluidValue) {
            if (!BlocksManager.Blocks[Terrain.ExtractContents(interactValue)].IsFluidBlocker_(interactValue)) {
                SubsystemTerrain.DestroyCell(
                    0,
                    x,
                    y,
                    z,
                    0,
                    false,
                    false
                );
                Set(x, y, z, fluidValue);
                return true;
            }
            return false;
        }

        public float? CalculateDistanceToFluid(Vector3 p, int radius, bool flowingFluidOnly) {
            float num = float.MaxValue;
            Terrain terrain = SubsystemTerrain.Terrain;
            int num2 = Terrain.ToCell(p.X) - radius;
            int num3 = Terrain.ToCell(p.X) + radius;
            int num4 = Math.Clamp(Terrain.ToCell(p.Y) - radius, 0, 254);
            int num5 = Math.Clamp(Terrain.ToCell(p.Y) + radius, 0, 254);
            int num6 = Terrain.ToCell(p.Z) - radius;
            int num7 = Terrain.ToCell(p.Z) + radius;
            for (int i = num6; i <= num7; i++) {
                for (int j = num2; j <= num3; j++) {
                    TerrainChunk chunkAtCell = terrain.GetChunkAtCell(j, i);
                    if (chunkAtCell == null) {
                        continue;
                    }
                    int k = TerrainChunk.CalculateCellIndex(j & 0xF, num4, i & 0xF);
                    for (int l = num4; l <= num5; l++, k++) {
                        int cellValueFast = chunkAtCell.GetCellValueFast(k);
                        int contents = Terrain.ExtractContents(cellValueFast);
                        if (!m_fluidBlock.IsTheSameFluid(contents)) {
                            continue;
                        }
                        if (flowingFluidOnly) {
                            if (FluidBlock.GetLevel(Terrain.ExtractData(cellValueFast)) == 0) {
                                continue;
                            }
                            int contents2 = Terrain.ExtractContents(chunkAtCell.GetCellValueFast(k + 1));
                            if (m_fluidBlock.IsTheSameFluid(contents2)) {
                                continue;
                            }
                        }
                        float num8 = p.X - (j + 0.5f);
                        float num9 = p.Y - (l + 1f);
                        float num10 = p.Z - (i + 0.5f);
                        float num11 = num8 * num8 + num9 * num9 + num10 * num10;
                        if (num11 < num) {
                            num = num11;
                        }
                    }
                }
            }
            if (num == float.MaxValue) {
                return null;
            }
            return MathF.Sqrt(num);
        }

        public void Set(int x, int y, int z, int value) {
            Point3 key = new(x, y, z);
            m_toSet.TryAdd(key, value);
        }

        public void FlowTo(int x, int y, int z, int level) {
            if (level > m_fluidBlock.MaxLevel) {
                return;
            }
            int cellValue = SubsystemTerrain.Terrain.GetCellValue(x, y, z);
            int contents = Terrain.ExtractContents(cellValue);
            int data = Terrain.ExtractData(cellValue);
            if (m_fluidBlock.IsTheSameFluid(contents)) {
                int level2 = FluidBlock.GetLevel(data);
                if (level < level2) {
                    Set(x, y, z, Terrain.MakeBlockValue(contents, 0, FluidBlock.SetLevel(data, level)));
                }
            }
            else {
                OnFluidInteract(cellValue, x, y, z, Terrain.MakeBlockValue(m_fluidBlock.BlockIndex, 0, FluidBlock.SetLevel(0, level)));
            }
        }

        public int LevelAtNearestFall(int x, int y, int z, int level, Dictionary<Point3, int> levels) {
            DictionaryLevelVisits visits = new(levels, y);
            return LevelAtNearestFallCore(SubsystemTerrain.Terrain, x, y, z, level, ref visits);
        }

        // SpreadFluid 用：以 (x, z) 为窗口中心，从四个侧向各探测一次「到最近落差要经过的层级」。
        // 四次探测共用一份访问登记（先探测的方向剪掉后探测的方向）。起点离本格 1 步、至多再走 MaxLevel 步，
        // 所以窗口半宽取 MaxLevel + 2
        private void FindFallLevels(Terrain terrain,
            int x,
            int y,
            int z,
            int level,
            out int east,
            out int west,
            out int south,
            out int north) {
            int windowSize = 2 * (m_fluidBlock.MaxLevel + 2) + 1;
            m_levelVisitsGrid ??= new int[windowSize * windowSize];
            Array.Fill(m_levelVisitsGrid, int.MaxValue);
            GridLevelVisits visits = new() {
                Grid = m_levelVisitsGrid,
                OriginX = x,
                OriginZ = z,
                Size = windowSize
            };
            east = LevelAtNearestFallCore(terrain, x + 1, y, z, level + 1, ref visits);
            west = LevelAtNearestFallCore(terrain, x - 1, y, z, level + 1, ref visits);
            south = LevelAtNearestFallCore(terrain, x, y, z + 1, level + 1, ref visits);
            north = LevelAtNearestFallCore(terrain, x, y, z - 1, level + 1, ref visits);
        }

        // terrain 与访问登记表随递归传递；两种登记表共用下面这一份探测逻辑
        private int LevelAtNearestFallCore<TVisits>(Terrain terrain, int x, int y, int z, int level, ref TVisits visits)
            where TVisits : struct, ILevelVisits {
            if (level > m_fluidBlock.MaxLevel) {
                return int.MaxValue;
            }
            if (!visits.TryEnter(x, z, level)) {
                return int.MaxValue;
            }
            int cellValue = terrain.GetCellValue(x, y, z);
            int contents = Terrain.ExtractContents(cellValue);
            if (m_fluidBlock.IsTheSameFluid(contents)) {
                // 那里的同类流体已经比「流过去后的液位」更满，流不过去，不必再深入
                if (FluidBlock.GetLevel(Terrain.ExtractData(cellValue)) < level) {
                    return int.MaxValue;
                }
            }
            else if (BlocksManager.Blocks[contents].IsFluidBlocker_(cellValue)) {
                return int.MaxValue;
            }
            int belowValue = terrain.GetCellValue(x, y - 1, z);
            int belowContents = Terrain.ExtractContents(belowValue);
            // 正下方是同类流体或可被流体替换的方块：此处就是落差
            if (m_fluidBlock.IsTheSameFluid(belowContents)
                || !BlocksManager.Blocks[belowContents].IsFluidBlocker_(belowValue)) {
                return level;
            }
            int west = LevelAtNearestFallCore(terrain, x - 1, y, z, level + 1, ref visits);
            int east = LevelAtNearestFallCore(terrain, x + 1, y, z, level + 1, ref visits);
            int north = LevelAtNearestFallCore(terrain, x, y, z - 1, level + 1, ref visits);
            int south = LevelAtNearestFallCore(terrain, x, y, z + 1, level + 1, ref visits);
            return MathUtils.Min(west, east, north, south);
        }

        // 落差探测的访问登记表：以 level 访问一格，已被不高于 level 的访问登记过则剪枝
        private interface ILevelVisits {
            bool TryEnter(int x, int z, int level);
        }

        // 公开方法传入的字典：键与改动前完全相同
        private readonly struct DictionaryLevelVisits : ILevelVisits {
            private readonly Dictionary<Point3, int> m_levels;

            private readonly int m_y;

            public DictionaryLevelVisits(Dictionary<Point3, int> levels, int y) {
                m_levels = levels;
                m_y = y;
            }

            public bool TryEnter(int x, int z, int level) {
                Point3 cell = new(x, m_y, z);
                if (m_levels.TryGetValue(cell, out int visitedLevel) && level >= visitedLevel) {
                    return false;
                }
                m_levels[cell] = level;
                return true;
            }
        }

        // SpreadFluid 内部用的定长窗口数组：登记与剪枝都不经过哈希
        private struct GridLevelVisits : ILevelVisits {
            public int[] Grid;

            public int OriginX;

            public int OriginZ;

            public int Size;

            public bool TryEnter(int x, int z, int level) {
                // 探测每走一步 level 加一，超过 MaxLevel 即被剪掉，所以离起点最远 MaxLevel 步；
                // 窗口半宽大于 MaxLevel 时窗口外不可达，这里只是防御
                int gridX = x - OriginX + Size / 2;
                int gridZ = z - OriginZ + Size / 2;
                if ((uint)gridX >= (uint)Size || (uint)gridZ >= (uint)Size) {
                    return false;
                }
                int index = gridZ * Size + gridX;
                if (level >= Grid[index]) {
                    return false;
                }
                Grid[index] = level;
                return true;
            }
        }
    }
}
