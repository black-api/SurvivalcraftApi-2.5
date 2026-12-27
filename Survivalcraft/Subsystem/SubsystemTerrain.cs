using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game {
    public class SubsystemTerrain : Subsystem, IDrawable, IUpdateable {
        public const float DebrisRange = 16f;

        private readonly HashSet<Point2> m_networkDirtyChunks = [];
        private bool m_networkNearView;
        private ComponentPlayer m_destroyingPlayer;

        public bool IsNetworkClient { get; private set; }

        public ITerrainChangeListener ChangeListener;

        public ITerrainListener NetworkListener {
            get => ChangeListener as ITerrainListener;
            set => ChangeListener = value;
        }

        internal SubsystemNetworkEvents NetworkEffects { get; set; }

        public static bool TerrainRenderingEnabled = true;
        public static bool TerrainUpdaterEnabled = true;

        public Dictionary<Point3, bool> m_modifiedCells = [];

        public DynamicArray<Point3> m_modifiedList = [];

        public static Point3[] m_neighborOffsets = [
            new(0, 0, 0),
            new(-1, 0, 0),
            new(1, 0, 0),
            new(0, -1, 0),
            new(0, 1, 0),
            new(0, 0, -1),
            new(0, 0, 1)
        ];

        public SubsystemSky m_subsystemsky;

        public SubsystemTime m_subsystemTime;

        public SubsystemTimeOfDay m_subsystemTimeOfDay;

        public SubsystemGameWidgets m_subsystemViews;

        public SubsystemParticles m_subsystemParticles;

        public SubsystemPickables m_subsystemPickables;

        public SubsystemBlockBehaviors m_subsystemBlockBehaviors;

        public List<BlockDropValue> m_dropValues = [];

        public static int[] m_drawOrders = [0, 100];

        public virtual SubsystemGameInfo SubsystemGameInfo { get; set; }

        public virtual SubsystemAnimatedTextures SubsystemAnimatedTextures { get; set; }

        public virtual SubsystemFurnitureBlockBehavior SubsystemFurnitureBlockBehavior { get; set; }

        public virtual SubsystemPalette SubsystemPalette { get; set; }

        public virtual Terrain Terrain { get; set; }

        public virtual TerrainUpdater TerrainUpdater { get; set; }

        public virtual TerrainRenderer TerrainRenderer { get; set; }

        public virtual TerrainSerializer23 TerrainSerializer { get; set; }

        public virtual ITerrainContentsGenerator TerrainContentsGenerator { get; set; }

        public virtual BlockGeometryGenerator BlockGeometryGenerator { get; set; }

        public int[] DrawOrders => m_drawOrders;

        public UpdateOrder UpdateOrder => UpdateOrder.Terrain;

        public void NotifyCellWrittenDirectly(int x, int y, int z) {
            if (ChangeListener != null && Terrain.GetChunkAtCell(x, z) is TerrainChunk chunk) {
                ChangeListener.OnCellWritten(chunk, x, y, z);
            }
        }

        public void NotifyCellDataChanged(INetworkCellData owner, Point3 point) => ChangeListener?.OnCellDataChanged(owner, point);

        public void ApplyPredictedCell(int x, int y, int z, int value) {
            if (!IsNetworkClient) {
                throw new InvalidOperationException("ApplyPredictedCell is for a network client's terrain.");
            }
            if ((uint)y < TerrainChunk.Height && Terrain.GetChunkAtCell(x, z) is TerrainChunk chunk) {
                ApplyNetworkCell(chunk, x, y, z, value);
                EndNetworkCellBatch();
            }
        }

        // Authoritative replication and local prediction run only visual behaviors, never harvest or simulate.
        public void ApplyNetworkCell(TerrainChunk chunk, int x, int y, int z, int value) {
            ArgumentNullException.ThrowIfNull(chunk);
            if (chunk.Coords != Terrain.ToChunk(x, z) || (uint)y >= TerrainChunk.Height) {
                throw new ArgumentException($"Cell ({x}, {y}, {z}) is not in chunk {chunk.Coords}.");
            }
            int localX = x & TerrainChunk.SizeMinusOne;
            int localZ = z & TerrainChunk.SizeMinusOne;
            int oldValue = Terrain.ReplaceLight(chunk.GetCellValueFast(localX, y, localZ), 0);
            value = Terrain.ReplaceLight(value, 0);
            if (oldValue == value) {
                return;
            }
            chunk.SetCellValueFast(localX, y, localZ, value);
            m_networkDirtyChunks.Add(chunk.Coords);
            if (!m_networkNearView && m_subsystemViews.CalculateSquaredDistanceFromNearestView(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f)) < 64f) {
                m_networkNearView = true;
            }
            if (!chunk.AreBehaviorsNotified) {
                return;
            }
            int oldContents = Terrain.ExtractContents(oldValue);
            int contents = Terrain.ExtractContents(value);
            if (oldContents == contents) {
                foreach (SubsystemBlockBehavior behavior in m_subsystemBlockBehaviors.GetClientBlockBehaviors(contents)) {
                    behavior.OnBlockModified(value, oldValue, x, y, z);
                }
                return;
            }
            foreach (SubsystemBlockBehavior behavior in m_subsystemBlockBehaviors.GetClientBlockBehaviors(oldContents)) {
                behavior.OnBlockRemoved(oldValue, value, x, y, z);
            }
            foreach (SubsystemBlockBehavior behavior in m_subsystemBlockBehaviors.GetClientBlockBehaviors(contents)) {
                behavior.OnBlockAdded(value, oldValue, x, y, z);
            }
        }

        public void EndNetworkCellBatch() {
            foreach (Point2 coords in m_networkDirtyChunks) {
                TerrainUpdater.DowngradeChunkNeighborhoodState(coords, 1, TerrainChunkState.InvalidLight, false);
            }
            m_networkDirtyChunks.Clear();
            if (m_networkNearView) {
                TerrainUpdater.RequestSynchronousUpdate();
                m_networkNearView = false;
            }
        }

        public virtual void ProcessModifiedCells() {
            m_modifiedList.Clear();
            foreach (Point3 key in m_modifiedCells.Keys) {
                m_modifiedList.Add(key);
            }
            m_modifiedCells.Clear();
            for (int i = 0; i < m_modifiedList.Count; i++) {
                Point3 point = m_modifiedList.Array[i];
                for (int j = 0; j < m_neighborOffsets.Length; j++) {
                    Point3 point2 = m_neighborOffsets[j];
                    int cellValue = Terrain.GetCellValue(point.X + point2.X, point.Y + point2.Y, point.Z + point2.Z);
                    SubsystemBlockBehavior[] blockBehaviors = m_subsystemBlockBehaviors.GetBlockBehaviors(Terrain.ExtractContents(cellValue));
                    for (int k = 0; k < blockBehaviors.Length; k++) {
                        blockBehaviors[k]
                            .OnNeighborBlockChanged(point.X + point2.X, point.Y + point2.Y, point.Z + point2.Z, point.X, point.Y, point.Z);
                    }
                }
            }
        }

        public virtual TerrainRaycastResult? Raycast(Vector3 start,
            Vector3 end,
            bool useInteractionBoxes,
            bool skipAirBlocks,
            Func<int, float, bool> action) {
            float num = Vector3.Distance(start, end);
            if (num > 1000f) {
                end = start + 1000f * Vector3.Normalize(end - start);
            }
            Ray3 ray = new(start, Vector3.Normalize(end - start));
            float x = start.X;
            float y = start.Y;
            float z = start.Z;
            float x2 = end.X;
            float y2 = end.Y;
            float z2 = end.Z;
            int num2 = Terrain.ToCell(x);
            int num3 = Terrain.ToCell(y);
            int num4 = Terrain.ToCell(z);
            int num5 = Terrain.ToCell(x2);
            int num6 = Terrain.ToCell(y2);
            int num7 = Terrain.ToCell(z2);
            int num8 = x < x2 ? 1 :
                x > x2 ? -1 : 0;
            int num9 = y < y2 ? 1 :
                y > y2 ? -1 : 0;
            int num10 = z < z2 ? 1 :
                z > z2 ? -1 : 0;
            float num11 = MathF.Floor(x);
            float num12 = num11 + 1f;
            float num13 = (x > x2 ? x - num11 : num12 - x) / Math.Abs(x2 - x);
            float num14 = MathF.Floor(y);
            float num15 = num14 + 1f;
            float num16 = (y > y2 ? y - num14 : num15 - y) / Math.Abs(y2 - y);
            float num17 = MathF.Floor(z);
            float num18 = num17 + 1f;
            float num19 = (z > z2 ? z - num17 : num18 - z) / Math.Abs(z2 - z);
            float num20 = 1f / Math.Abs(x2 - x);
            float num21 = 1f / Math.Abs(y2 - y);
            float num22 = 1f / Math.Abs(z2 - z);
            while (true) {
                BoundingBox boundingBox = default;
                int collisionBoxIndex = 0;
                float? num23 = null;
                int cellValue = Terrain.GetCellValue(num2, num3, num4);
                int num24 = Terrain.ExtractContents(cellValue);
                if (num24 != 0
                    || !skipAirBlocks) {
                    Ray3 ray2 = new(ray.Position - new Vector3(num2, num3, num4), ray.Direction);
                    float? num25 = BlocksManager.Blocks[num24]
                        .Raycast(ray2, this, cellValue, useInteractionBoxes, out int nearestBoxIndex, out BoundingBox nearestBox);
                    if (num25.HasValue /* && (!num23.HasValue || num25.Value < num23.Value)*/) {
                        num23 = num25;
                        collisionBoxIndex = nearestBoxIndex;
                        boundingBox = nearestBox;
                    }
                }
                if (num23.HasValue
                    && num23.Value <= num
                    && (action == null || action(cellValue, num23.Value))) {
                    int face = 0;
                    Vector3 vector = start - new Vector3(num2, num3, num4) + num23.Value * ray.Direction;
                    float num26 = float.MaxValue;
                    float num27 = MathF.Abs(vector.X - boundingBox.Min.X);
                    if (num27 < num26) {
                        num26 = num27;
                        face = 3;
                    }
                    num27 = MathF.Abs(vector.X - boundingBox.Max.X);
                    if (num27 < num26) {
                        num26 = num27;
                        face = 1;
                    }
                    num27 = MathF.Abs(vector.Y - boundingBox.Min.Y);
                    if (num27 < num26) {
                        num26 = num27;
                        face = 5;
                    }
                    num27 = MathF.Abs(vector.Y - boundingBox.Max.Y);
                    if (num27 < num26) {
                        num26 = num27;
                        face = 4;
                    }
                    num27 = MathF.Abs(vector.Z - boundingBox.Min.Z);
                    if (num27 < num26) {
                        num26 = num27;
                        face = 2;
                    }
                    num27 = MathF.Abs(vector.Z - boundingBox.Max.Z);
                    if (num27 < num26) {
                        //num26 = num27;
                        face = 0;
                    }
                    TerrainRaycastResult value = default;
                    value.Ray = ray;
                    value.Value = cellValue;
                    value.CellFace = new CellFace { X = num2, Y = num3, Z = num4, Face = face };
                    value.CollisionBoxIndex = collisionBoxIndex;
                    value.Distance = num23.Value;
                    return value;
                }
                if (num13 <= num16
                    && num13 <= num19) {
                    if (num2 == num5) {
                        break;
                    }
                    num13 += num20;
                    num2 += num8;
                }
                else if (num16 <= num13
                    && num16 <= num19) {
                    if (num3 == num6) {
                        break;
                    }
                    num16 += num21;
                    num3 += num9;
                }
                else {
                    if (num4 == num7) {
                        break;
                    }
                    num19 += num22;
                    num4 += num10;
                }
            }
            return null;
        }

        /// <summary>
        ///     一个不依赖于SubsystemTerrain的射线检测方法
        ///     注意！由于此方法不依赖于SubsystemTerrain，故射线检测某些方块（如家具等）会异常或报错
        ///     请谨慎使用
        /// </summary>
        /// <param name="terrain"></param>
        /// <param name="start"></param>
        /// <param name="end"></param>
        /// <param name="useInteractionBoxes"></param>
        /// <param name="skipAirBlocks"></param>
        /// <param name="action"></param>
        /// <returns></returns>
        public static TerrainRaycastResult? Raycast(Terrain terrain,
            Vector3 start,
            Vector3 end,
            bool useInteractionBoxes,
            bool skipAirBlocks,
            Func<int, float, bool> action) {
            float num = Vector3.Distance(start, end);
            if (num > 1000f) {
                end = start + 1000f * Vector3.Normalize(end - start);
            }
            Ray3 ray = new(start, Vector3.Normalize(end - start));
            float x = start.X;
            float y = start.Y;
            float z = start.Z;
            float x2 = end.X;
            float y2 = end.Y;
            float z2 = end.Z;
            int num2 = Terrain.ToCell(x);
            int num3 = Terrain.ToCell(y);
            int num4 = Terrain.ToCell(z);
            int num5 = Terrain.ToCell(x2);
            int num6 = Terrain.ToCell(y2);
            int num7 = Terrain.ToCell(z2);
            int num8 = x < x2 ? 1 :
                x > x2 ? -1 : 0;
            int num9 = y < y2 ? 1 :
                y > y2 ? -1 : 0;
            int num10 = z < z2 ? 1 :
                z > z2 ? -1 : 0;
            float num11 = MathF.Floor(x);
            float num12 = num11 + 1f;
            float num13 = (x > x2 ? x - num11 : num12 - x) / Math.Abs(x2 - x);
            float num14 = MathF.Floor(y);
            float num15 = num14 + 1f;
            float num16 = (y > y2 ? y - num14 : num15 - y) / Math.Abs(y2 - y);
            float num17 = MathF.Floor(z);
            float num18 = num17 + 1f;
            float num19 = (z > z2 ? z - num17 : num18 - z) / Math.Abs(z2 - z);
            float num20 = 1f / Math.Abs(x2 - x);
            float num21 = 1f / Math.Abs(y2 - y);
            float num22 = 1f / Math.Abs(z2 - z);
            while (true) {
                BoundingBox boundingBox = default;
                int collisionBoxIndex = 0;
                float? num23 = null;
                int cellValue = terrain.GetCellValue(num2, num3, num4);
                int num24 = Terrain.ExtractContents(cellValue);
                if (num24 != 0
                    || !skipAirBlocks) {
                    Ray3 ray2 = new(ray.Position - new Vector3(num2, num3, num4), ray.Direction);
                    float? num25 = BlocksManager.Blocks[num24]
                        .Raycast(ray2, null, cellValue, useInteractionBoxes, out int nearestBoxIndex, out BoundingBox nearestBox);
                    if (num25.HasValue /* && (!num23.HasValue || num25.Value < num23.Value)*/) {
                        num23 = num25;
                        collisionBoxIndex = nearestBoxIndex;
                        boundingBox = nearestBox;
                    }
                }
                if (num23.HasValue
                    && num23.Value <= num
                    && (action == null || action(cellValue, num23.Value))) {
                    int face = 0;
                    Vector3 vector = start - new Vector3(num2, num3, num4) + num23.Value * ray.Direction;
                    float num26 = float.MaxValue;
                    float num27 = MathF.Abs(vector.X - boundingBox.Min.X);
                    if (num27 < num26) {
                        num26 = num27;
                        face = 3;
                    }
                    num27 = MathF.Abs(vector.X - boundingBox.Max.X);
                    if (num27 < num26) {
                        num26 = num27;
                        face = 1;
                    }
                    num27 = MathF.Abs(vector.Y - boundingBox.Min.Y);
                    if (num27 < num26) {
                        num26 = num27;
                        face = 5;
                    }
                    num27 = MathF.Abs(vector.Y - boundingBox.Max.Y);
                    if (num27 < num26) {
                        num26 = num27;
                        face = 4;
                    }
                    num27 = MathF.Abs(vector.Z - boundingBox.Min.Z);
                    if (num27 < num26) {
                        num26 = num27;
                        face = 2;
                    }
                    num27 = MathF.Abs(vector.Z - boundingBox.Max.Z);
                    if (num27 < num26) {
                        //num26 = num27;
                        face = 0;
                    }
                    TerrainRaycastResult value = default;
                    value.Ray = ray;
                    value.Value = cellValue;
                    value.CellFace = new CellFace { X = num2, Y = num3, Z = num4, Face = face };
                    value.CollisionBoxIndex = collisionBoxIndex;
                    value.Distance = num23.Value;
                    return value;
                }
                if (num13 <= num16
                    && num13 <= num19) {
                    if (num2 == num5) {
                        break;
                    }
                    num13 += num20;
                    num2 += num8;
                }
                else if (num16 <= num13
                    && num16 <= num19) {
                    if (num3 == num6) {
                        break;
                    }
                    num16 += num21;
                    num3 += num9;
                }
                else {
                    if (num4 == num7) {
                        break;
                    }
                    num19 += num22;
                    num4 += num10;
                }
            }
            return null;
        }

        public virtual void ChangeCell(int x, int y, int z, int value, bool updateModificationCounter = true, MovingBlock movingBlock = null) {
            if (IsNetworkClient) {
                return;
            }
            bool pass = false;
            ModsManager.HookAction(
                "TerrainChangeCell",
                loader => {
                    // ReSharper disable AccessToModifiedClosure
                    loader.TerrainChangeCell(this, x, y, z, value, out bool Skip);
                    // ReSharper restore AccessToModifiedClosure
                    pass |= Skip;
                    return false;
                }
            );
            if (pass) {
                return;
            }
            if (!Terrain.IsCellValid(x, y, z)) {
                return;
            }
            int cellValueFast = Terrain.GetCellValueFast(x, y, z);
            value = Terrain.ReplaceLight(value, 0);
            cellValueFast = Terrain.ReplaceLight(cellValueFast, 0);
            if (value == cellValueFast) {
                return;
            }
            Terrain.SetCellValueFast(x, y, z, value);
            TerrainChunk chunkAtCell = Terrain.GetChunkAtCell(x, z);
            if (chunkAtCell != null) {
                if (updateModificationCounter) {
                    chunkAtCell.ModificationCounter++;
                }
                TerrainUpdater.DowngradeChunkNeighborhoodState(chunkAtCell.Coords, 1, TerrainChunkState.InvalidLight, false);
                ChangeListener?.OnCellWritten(chunkAtCell, x, y, z);
            }
            m_modifiedCells[new Point3(x, y, z)] = true;
            try {
                ChangeCellToBehavior(x, y, z, cellValueFast, value, movingBlock);
            }
            catch (Exception e) {
                Log.Error($"Block behavior on terrain change execute error: {e}");
            }
        }

        public virtual void ChangeCellToBehavior(int x, int y, int z, int oldValue, int newValue, MovingBlock movingBlock) {
            int num = Terrain.ExtractContents(oldValue);
            int num2 = Terrain.ExtractContents(newValue);
            SubsystemBlockBehavior[] blockBehaviors = m_subsystemBlockBehaviors.GetBlockBehaviors(Terrain.ExtractContents(oldValue));
            SubsystemBlockBehavior[] blockBehaviors2 = m_subsystemBlockBehaviors.GetBlockBehaviors(Terrain.ExtractContents(newValue));
            if (movingBlock?.MovingBlockSet != null) {
                if (movingBlock.MovingBlockSet.Stopped) {
                    for (int j = 0; j < blockBehaviors2.Length; j++) {
                        blockBehaviors2[j].OnBlockStopMoving(newValue, oldValue, x, y, z, movingBlock);
                    }
                }
                else {
                    for (int j = 0; j < blockBehaviors.Length; j++) {
                        blockBehaviors[j].OnBlockStartMoving(oldValue, newValue, x, y, z, movingBlock);
                    }
                }
                return;
            }
            if (num2 != num) {
                for (int i = 0; i < blockBehaviors.Length; i++) {
                    blockBehaviors[i].OnBlockRemoved(oldValue, newValue, x, y, z);
                }
                for (int j = 0; j < blockBehaviors2.Length; j++) {
                    blockBehaviors2[j].OnBlockAdded(newValue, oldValue, x, y, z);
                }
            }
            else {
                for (int k = 0; k < blockBehaviors2.Length; k++) {
                    blockBehaviors2[k].OnBlockModified(newValue, oldValue, x, y, z);
                }
            }
        }

        internal void DestroyCell(int toolLevel, int x, int y, int z, int newValue, bool noDrop, bool noParticleSystem, ComponentPlayer player) {
            // Preserve the virtual call for mods that override DestroyCell with a moving-block argument.
            ComponentPlayer previous = m_destroyingPlayer;
            try {
                m_destroyingPlayer = player;
                DestroyCell(toolLevel, x, y, z, newValue, noDrop, noParticleSystem);
            }
            finally {
                m_destroyingPlayer = previous;
            }
        }

        public virtual void DestroyCell(int toolLevel,
            int x,
            int y,
            int z,
            int newValue,
            bool noDrop,
            bool noParticleSystem,
            MovingBlock movingBlock = null) {
            if (IsNetworkClient) {
                return;
            }
            ComponentPlayer player = m_destroyingPlayer;
            m_destroyingPlayer = null;
            int cellValue = Terrain.GetCellValue(x, y, z);
            int num = Terrain.ExtractContents(cellValue);
            Block block = BlocksManager.Blocks[num];
            if (num != 0) {
                bool showDebris = true;
                if (!noDrop) {
                    m_dropValues.Clear();
                    block.GetDropValues(this, cellValue, newValue, toolLevel, m_dropValues, out showDebris);
                    for (int i = 0; i < m_dropValues.Count; i++) {
                        BlockDropValue dropValue = m_dropValues[i];
                        if (dropValue.Count > 0) {
                            SubsystemBlockBehavior[] blockBehaviors =
                                m_subsystemBlockBehaviors.GetBlockBehaviors(Terrain.ExtractContents(dropValue.Value));
                            for (int j = 0; j < blockBehaviors.Length; j++) {
                                blockBehaviors[j].OnItemHarvested(x, y, z, cellValue, ref dropValue, ref newValue);
                            }
                            if (dropValue.Count > 0
                                && Terrain.ExtractContents(dropValue.Value) != 0) {
                                Vector3 position = new Vector3(x, y, z) + new Vector3(0.5f);
                                m_subsystemPickables.AddPickable(dropValue.Value, dropValue.Count, position, null, null, fadeIn: true);
                            }
                        }
                    }
                }
                if (showDebris && !noParticleSystem) {
                    Vector3 center = new(x + 0.5f, y + 0.5f, z + 0.5f);
                    if (NetworkEffects != null) {
                        using (NetworkEffects.PredictedBy(player)) {
                            EffectSites.BlockDebris(NetworkEffects, center, cellValue, 1f);
                        }
                    }
                    if (m_subsystemViews.CalculateDistanceFromNearestView(new Vector3(x, y, z)) < DebrisRange) {
                        m_subsystemParticles.AddParticleSystem(block.CreateDebrisParticleSystem(this, center, cellValue, 1f));
                    }
                }
            }
            ChangeCell(x, y, z, newValue, true, movingBlock);
        }

        public virtual void Draw(Camera camera, int drawOrder) {
            if (TerrainRenderingEnabled) {
                if (drawOrder == DrawOrders[0]) {
                    TerrainUpdater.PrepareForDrawing(camera);
                    TerrainRenderer.PrepareForDrawing(camera);
                    TerrainRenderer.DrawOpaque(camera);
                    TerrainRenderer.DrawAlphaTested(camera);
                }
                else if (drawOrder == m_drawOrders[1]) {
                    TerrainRenderer.DrawTransparent(camera);
                }
            }
            ModsManager.HookAction(
                "OnTerrainDraw",
                loader => {
                    loader.OnTerrainDraw(this, camera, drawOrder);
                    return false;
                }
            );
        }

        public virtual void Update(float dt) {
            if (TerrainUpdaterEnabled) {
                TerrainUpdater.Update();
                ProcessModifiedCells();
            }
        }

        public override void Load(ValuesDictionary valuesDictionary) {
            IsNetworkClient = NetworkManager.Role == NetworkRole.Client;
            NetworkEffects = Project.FindSubsystem<SubsystemNetworkEvents>(false);
            m_subsystemViews = Project.FindSubsystem<SubsystemGameWidgets>(true);
            SubsystemGameInfo = Project.FindSubsystem<SubsystemGameInfo>(true);
            m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
            m_subsystemPickables = Project.FindSubsystem<SubsystemPickables>(true);
            m_subsystemBlockBehaviors = Project.FindSubsystem<SubsystemBlockBehaviors>(true);
            SubsystemAnimatedTextures = Project.FindSubsystem<SubsystemAnimatedTextures>(true);
            SubsystemFurnitureBlockBehavior = Project.FindSubsystem<SubsystemFurnitureBlockBehavior>(true);
            m_subsystemsky = Project.FindSubsystem<SubsystemSky>();
            m_subsystemTime = Project.FindSubsystem<SubsystemTime>();
            m_subsystemTimeOfDay = Project.FindSubsystem<SubsystemTimeOfDay>();
            SubsystemPalette = Project.FindSubsystem<SubsystemPalette>(true);
            Terrain terrain = new Terrain();
            ModsManager.HookAction(
                "OnTerrainCreated",
                loader => {
                    loader.OnTerrainCreated(this, ref terrain);
                    return false;
                }
            );
            Terrain = terrain;
            TerrainRenderer = new TerrainRenderer(this);
            TerrainUpdater = new TerrainUpdater(this) { IsNetworkClient = IsNetworkClient };
            if (!IsNetworkClient) {
                TerrainSerializer = new TerrainSerializer23(SubsystemGameInfo.DirectoryName);
            }
            SubsystemElectricity subsystemElectricity = Project.FindSubsystem<SubsystemElectricity>(true);
            SubsystemMetersBlockBehavior subsystemMetersBlockBehavior = Project.FindSubsystem<SubsystemMetersBlockBehavior>(true);
            BlockGeometryGenerator blockGeometryGenerator = null;
            ModsManager.HookAction(
                "OnBlockGeometryGeneratorCreated",
                loader => {
                    loader.OnBlockGeometryGeneratorCreated(
                        this,
                        Terrain,
                        subsystemElectricity,
                        SubsystemFurnitureBlockBehavior,
                        subsystemMetersBlockBehavior,
                        SubsystemPalette,
                        ref blockGeometryGenerator
                    );
                    return false;
                }
            );
            BlockGeometryGenerator = blockGeometryGenerator ?? new BlockGeometryGenerator(
                Terrain,
                this,
                subsystemElectricity,
                SubsystemFurnitureBlockBehavior,
                subsystemMetersBlockBehavior,
                SubsystemPalette
            );
            TerrainGenerationMode terrainGenerationMode = SubsystemGameInfo.WorldSettings.TerrainGenerationMode;
            if (string.CompareOrdinal(SubsystemGameInfo.WorldSettings.OriginalSerializationVersion, "2.1") <= 0) {
                if (terrainGenerationMode == TerrainGenerationMode.FlatContinent
                    || terrainGenerationMode == TerrainGenerationMode.FlatIsland) {
                    TerrainContentsGenerator = new TerrainContentsGeneratorFlat(this);
                }
                else {
                    TerrainContentsGenerator = new TerrainContentsGenerator21(this);
                }
            }
            else if (string.CompareOrdinal(SubsystemGameInfo.WorldSettings.OriginalSerializationVersion, "2.2") == 0) {
                if (terrainGenerationMode == TerrainGenerationMode.FlatContinent
                    || terrainGenerationMode == TerrainGenerationMode.FlatIsland) {
                    TerrainContentsGenerator = new TerrainContentsGeneratorFlat(this);
                }
                else {
                    TerrainContentsGenerator = new TerrainContentsGenerator22(this);
                }
            }
            else if (string.CompareOrdinal(SubsystemGameInfo.WorldSettings.OriginalSerializationVersion, "2.3") == 0) {
                if (terrainGenerationMode == TerrainGenerationMode.FlatContinent
                    || terrainGenerationMode == TerrainGenerationMode.FlatIsland) {
                    TerrainContentsGenerator = new TerrainContentsGeneratorFlat(this);
                }
                else {
                    TerrainContentsGenerator = new TerrainContentsGenerator23(this);
                }
            }
            else if (terrainGenerationMode == TerrainGenerationMode.FlatContinent
                || terrainGenerationMode == TerrainGenerationMode.FlatIsland) {
                TerrainContentsGenerator = new TerrainContentsGeneratorFlat(this);
            }
            else {
                TerrainContentsGenerator = new TerrainContentsGenerator24(this);
            }
        }

        public override void Save(ValuesDictionary valuesDictionary) {
            if (IsNetworkClient || TerrainSerializer == null) {
                return;
            }
            ModsManager.HookAction(
                "BeforeTerrainSave",
                loader => {
                    loader.BeforeTerrainSave(this);
                    return false;
                }
            );
            TerrainUpdater.UpdateEvent.WaitOne();
            try {
                TerrainChunk[] allocatedChunks = Terrain.AllocatedChunks;
                foreach (TerrainChunk chunk in allocatedChunks) {
                    TerrainSerializer.SaveChunk(chunk);
                }
            }
            finally {
                TerrainUpdater.UpdateEvent.Set();
            }
        }

        public override void Dispose() {
            TerrainRenderer.Dispose();
            TerrainUpdater.Dispose();
            TerrainSerializer?.Dispose();
            Terrain.Dispose();
        }
    }
}
