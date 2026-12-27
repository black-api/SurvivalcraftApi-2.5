using System.Globalization;
using System.Text;
using Engine;
using Engine.Graphics;
using Engine.Serialization;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game {
    public class SubsystemMovingBlocks : Subsystem, IUpdateable, IDrawable {
        public class MovingBlockSet : IMovingBlockSet, IDisposable {
            public string Id;

            public object Tag;

            public bool Stop;

            internal Action<IMovingBlockSet, Point3, int> BlockChanged;

            public int RemainCounter;

            public Vector3 Position;

            public Vector3 StartPosition;

            public Vector3 TargetPosition;

            public float Speed;

            public float Acceleration;

            public float Drag;

            public Vector2 Smoothness;

            public List<MovingBlock> Blocks;

            public Box Box;

            public Vector3 CurrentVelocity;

            public Vector3 GeometryOffset;

            public Point3 GeometryGenerationPosition = new(int.MaxValue);

            Vector3 IMovingBlockSet.Position => Position;

            string IMovingBlockSet.Id => Id;

            object IMovingBlockSet.Tag => Tag;

            Vector3 IMovingBlockSet.CurrentVelocity => CurrentVelocity;
            bool IMovingBlockSet.Stopped => Stop;
            List<MovingBlock> IMovingBlockSet.Blocks => Blocks;

            public TerrainGeometry Geometry;

            // 绘制缓冲缓存（见 SubsystemMovingBlocks.DrawMovingBlockSet）：顶点按「MovingBlockSet 局部 XZ + 世界 Y」上传，
            // XZ 平移逐套件经 u_viewProjectionMatrix/u_viewPosition 下发；仅在几何重生成、Position.Y 变化、几何指纹变化
            // 或缓冲被外部释放时重建
            internal DynamicArray<TerrainChunkGeometry.Buffer> m_buffers;

            internal bool m_buffersDirty = true;

            internal int m_buffersFingerprint;

            internal float m_buffersPositionY;

            /// <summary>
            ///     作废绘制缓冲缓存，下次绘制按当前 <see cref="Geometry"/> 重新上传。
            ///     模组直接改写 <see cref="Geometry"/>（增删顶点、原地改顶点）后调用；
            ///     不会重新生成几何——置 <see cref="GeometryGenerationPosition"/> 会清空并重建原版几何，冲掉模组的改动
            /// </summary>
            public void InvalidateBuffers() {
                m_buffersDirty = true;
            }

            public void Dispose() {
                BlockChanged = null;
                Geometry.ClearGeometry();
                SubsystemMovingBlocks.DisposeBuffers(m_buffers);
                m_buffers = null;
                m_buffersDirty = true;
            }

            public virtual void UpdateBox() {
                Point3? point = null;
                Point3? point2 = null;
                foreach (MovingBlock block in Blocks) {
                    point = point.HasValue ? Point3.Min(point.Value, block.Offset) : block.Offset;
                    point2 = point2.HasValue ? Point3.Max(point2.Value, block.Offset) : block.Offset;
                }
                if (point.HasValue) {
                    Box = new Box(
                        point.Value.X,
                        point.Value.Y,
                        point.Value.Z,
                        point2.Value.X - point.Value.X + 1,
                        point2.Value.Y - point.Value.Y + 1,
                        point2.Value.Z - point.Value.Z + 1
                    );
                }
                else {
                    Box = default;
                }
            }

            public BoundingBox BoundingBox(bool extendToFillCells) {
                Vector3 min = new(Position.X + Box.Left, Position.Y + Box.Top, Position.Z + Box.Near);
                Vector3 max = new(Position.X + Box.Right, Position.Y + Box.Bottom, Position.Z + Box.Far);
                if (extendToFillCells) {
                    min.X = MathF.Floor(min.X);
                    min.Y = MathF.Floor(min.Y);
                    min.Z = MathF.Floor(min.Z);
                    max.X = MathF.Ceiling(max.X);
                    max.Y = MathF.Ceiling(max.Y);
                    max.Z = MathF.Ceiling(max.Z);
                }
                return new BoundingBox(min, max);
            }

            void IMovingBlockSet.SetBlock(Point3 offset, int value) {
                // 就地改值不换对象：方块实体/告示牌/可编辑物品数据均以 MovingBlock 引用为键，
                // ItemsScanner 也按列表下标定位块——原「删旧加新」会断开关联并使其后条目索引错位
                bool boxChanged = false;
                bool found = false;
                bool valueChanged = false;
                for (int i = 0; i < Blocks.Count; i++) {
                    MovingBlock existing = Blocks[i];
                    if (existing.Offset != offset) {
                        continue;
                    }
                    if (!found) {
                        found = true;
                        if (value != 0) {
                            valueChanged = existing.Value != value;
                            existing.Value = value;
                            continue;
                        }
                    }
                    // value == 0 的首个命中，或重复 offset 的后续块（异常数据，沿用原 RemoveAll 的一并清除）
                    Blocks.RemoveAt(i);
                    boxChanged = true;
                    i--;
                }
                if (!found
                    && value != 0) {
                    // 新块必须带回引，否则 Position 抛 NRE、IsNullOrStopped 误判为已停止
                    Blocks.Add(new MovingBlock { Offset = offset, Value = value, MovingBlockSet = this });
                    boxChanged = true;
                    valueChanged = true;
                }
                // 值未变不触发几何重生成（腐烂扫描每轮会对未到期的方块回写原伤害值）
                if (boxChanged
                    || valueChanged) {
                    if (boxChanged) {
                        UpdateBox();
                    }
                    GeometryGenerationPosition = new Point3(int.MaxValue);
                    BlockChanged?.Invoke(this, offset, value);
                }
            }

            void IMovingBlockSet.Stop() {
                Stop = true;
            }
        }

        public SubsystemTime m_subsystemTime;

        bool m_isAuthority = true;

        internal readonly Dictionary<string, Func<int, bool>> mirrorStops = [];

        readonly Func<Point2, bool> m_isChunkReady;

        readonly Action<IMovingBlockSet, Point3, int> m_blockChanged;

        public SubsystemTerrain m_subsystemTerrain;

        public SubsystemSky m_subsystemSky;

        public SubsystemAnimatedTextures m_subsystemAnimatedTextures;

        public List<MovingBlockSet> m_movingBlockSets = [];

        public List<MovingBlockSet> m_stopped = [];

        public List<MovingBlockSet> m_removing = [];

        // 最近一帧提交绘制的缓冲：引用各 MovingBlockSet 的缓存（跨帧存活，顶点为「局部 XZ + 世界 Y」坐标，
        // 平移经 u_viewProjectionMatrix/u_viewPosition 下发，见 DrawMovingBlockSet）；每帧 Draw 开头重置、不释放，
        // 套件移除时自动撤出。外部释放其中缓冲会触发所属套件下次绘制重编译
        public DynamicArray<TerrainChunkGeometry.Buffer> Buffers;

        public DynamicArray<IMovingBlockSet> m_result = [];
        public static DynamicArray<int> m_tmpIndices = [];
        public static DynamicArray<TerrainVertex> m_vertexList = [];
        public Shader m_shader;

        public BlockGeometryGenerator m_blockGeometryGenerator;

        public bool m_canGenerateGeometry;

        public static int[] m_drawOrders = [10];

        // OnMovingBlockSetUpdate 钩子委托：当前套件与 pass 状态经字段承载，免每套件每帧闭包分配。
        // 注意：同一钩子分发内模组若重入 Update 会覆盖 m_hookMovingBlockSet（重入 Update 本身即非合理用法）
        readonly Func<ModLoader, bool> m_onMovingBlockSetUpdateHook;

        MovingBlockSet m_hookMovingBlockSet;

        bool m_hookPass;

        // 缓冲编译复用件：单元素几何数组 + 顶点变换委托（CompileDrawSubsets 同步调用，调用期外不持引用）
        readonly TerrainGeometry[] m_compileGeometries = new TerrainGeometry[1];

        Vector3 m_compileOffset;

        readonly Func<TerrainVertex, TerrainVertex> m_compileVertexTransform;

        // shader 参数缓存：m_shader 为 public 字段，模组替换后自动重解析
        Shader m_cachedParametersShader;

        ShaderParameter m_originParameter;

        ShaderParameter m_viewProjectionMatrixParameter;

        ShaderParameter m_viewPositionParameter;

        ShaderParameter m_textureParameter;

        ShaderParameter m_samplerStateParameter;

        ShaderParameter m_fogYMultiplierParameter;

        ShaderParameter m_fogColorParameter;

        ShaderParameter m_fogBottomTopDensityParameter;

        ShaderParameter m_hazeStartDensityParameter;

        ShaderParameter m_alphaThresholdParameter;

        public SubsystemMovingBlocks() {
            m_isChunkReady = IsChunkReady;
            m_blockChanged = (set, offset, value) => MovingBlockSetBlockChanged?.Invoke(set, offset, value);
            m_onMovingBlockSetUpdateHook = loader => {
                loader.OnMovingBlockSetUpdate(m_hookMovingBlockSet, this, m_hookPass, out bool skipVanilla);
                m_hookPass |= skipVanilla;
                return false;
            };
            m_compileVertexTransform = vertex => {
                vertex.X += m_compileOffset.X;
                vertex.Y += m_compileOffset.Y;
                vertex.Z += m_compileOffset.Z;
                return vertex;
            };
        }

        [Obsolete("Use MovingBlockSetEnumerable instead. This is slow and uses more memory.")]
        public List<IMovingBlockSet> MovingBlockSets => [..m_movingBlockSets];

        public IEnumerable<IMovingBlockSet> MovingBlockSetEnumerable => m_movingBlockSets;

        public UpdateOrder UpdateOrder => UpdateOrder.Default;

        public int[] DrawOrders => m_drawOrders;

        public event Action<IMovingBlockSet, Point3> CollidedWithTerrain;

        public event Action<IMovingBlockSet> Stopped;

        public event Action<IMovingBlockSet> MovingBlockSetAdded;

        public event Action<IMovingBlockSet> MovingBlockSetRemoved;

        public event Action<IMovingBlockSet, Point3, int> MovingBlockSetBlockChanged;

        public bool m_noDropOnMovingBlockStopped = false;

        internal MovingBlockSetAddMessage CaptureMovingBlockSet(IMovingBlockSet set, int netId) {
            MovingBlockSet source = (MovingBlockSet)set;
            // API 中 MovingBlock 是引用类型，SetBlock 原地更新。上次发送的快照必须与当前方块完全隔离。
            MovingBlock[] blocks = new MovingBlock[source.Blocks.Count];
            for (int i = 0; i < blocks.Length; i++) {
                MovingBlock block = source.Blocks[i];
                blocks[i] = new MovingBlock { Offset = block.Offset, Value = block.Value };
            }
            return new MovingBlockSetAddMessage {
                NetId = netId,
                Position = source.Position,
                StartPosition = source.StartPosition,
                TargetPosition = source.TargetPosition,
                Speed = source.Speed,
                Acceleration = source.Acceleration,
                Drag = source.Drag,
                Smoothness = source.Smoothness,
                Id = source.Id,
                Tag = CaptureTag(source.Tag),
                Blocks = blocks
            };
        }

        static string CaptureTag(object tag) {
            if (tag == null) {
                return null;
            }
            try {
                string text = HumanReadableConverter.ConvertToString(tag);
                return NetSerialization.IsWireString(text, 64) ? text : null;
            }
            catch (Exception) {
                // 模组可附加任意对象，无法序列化的 Tag 不影响方块同步。
                return null;
            }
        }

        internal IMovingBlockSet AddMirroredSet(MovingBlockSetAddMessage message, IEnumerable<MovingBlock> blocks) {
            if (m_isAuthority) {
                return null;
            }
            MovingBlockSet set = CreateMovingBlockSet(
                message.Position,
                message.TargetPosition,
                message.Speed,
                message.Acceleration,
                message.Drag,
                message.Smoothness,
                blocks,
                message.Id,
                message.Tag,
                false
            );
            set.StartPosition = message.StartPosition;
            return set;
        }

        internal void RemoveMirroredSet(IMovingBlockSet set, Vector3 position) {
            if (!m_isAuthority && set is MovingBlockSet mirror) {
                mirror.Position = position;
                RemoveSet(mirror);
            }
        }

        internal void ClearMirroredSet(IMovingBlockSet set) {
            if (!m_isAuthority && set is MovingBlockSet mirror && m_movingBlockSets.Remove(mirror)) {
                ReleaseSet(mirror);
            }
        }

        public IMovingBlockSet AddMovingBlockSet(Vector3 position,
            Vector3 targetPosition,
            float speed,
            float acceleration,
            float drag,
            Vector2 smoothness,
            IEnumerable<MovingBlock> blocks,
            string id,
            object tag,
            bool testCollision) {
            if (!m_isAuthority) {
                return null;
            }
            return CreateMovingBlockSet(position, targetPosition, speed, acceleration, drag, smoothness, blocks, id, tag, testCollision);
        }

        MovingBlockSet CreateMovingBlockSet(Vector3 position,
            Vector3 targetPosition,
            float speed,
            float acceleration,
            float drag,
            Vector2 smoothness,
            IEnumerable<MovingBlock> blocks,
            string id,
            object tag,
            bool testCollision) {
            MovingBlockSet movingBlockSet = new() {
                Position = position,
                StartPosition = position,
                TargetPosition = targetPosition,
                Speed = speed,
                Acceleration = acceleration,
                Drag = drag,
                Smoothness = smoothness,
                Id = id,
                Tag = tag,
                Blocks = blocks.ToList(),
                Geometry = new TerrainGeometry(m_subsystemAnimatedTextures.AnimatedBlocksTexture)
            };
            for (int i = 0; i < movingBlockSet.Blocks.Count; i++) {
                movingBlockSet.Blocks[i].MovingBlockSet = movingBlockSet;
            }
            movingBlockSet.UpdateBox();
            if (m_isAuthority) {
                bool canAdd = true;
                ModsManager.HookAction(
                    "OnMovingBlockSetAdded",
                    loader => {
                        loader.OnMovingBlockSetAdded(ref movingBlockSet, this, ref testCollision, out bool doNotAdd);
                        canAdd &= !doNotAdd;
                        return false;
                    }
                );
                if (!canAdd) {
                    return null;
                }
                if (testCollision) {
                    MovingBlocksCollision(movingBlockSet);
                    if (movingBlockSet.Stop) {
                        return null;
                    }
                }
            }
            if (m_canGenerateGeometry) {
                GenerateGeometry(movingBlockSet);
            }
            m_movingBlockSets.Add(movingBlockSet);
            if (m_isAuthority) {
                movingBlockSet.BlockChanged = m_blockChanged;
                MovingBlockSetAdded?.Invoke(movingBlockSet);
            }
            return movingBlockSet;
        }

        public void RemoveMovingBlockSet(IMovingBlockSet movingBlockSet) {
            if (m_isAuthority) {
                RemoveSet((MovingBlockSet)movingBlockSet);
            }
        }

        void RemoveSet(MovingBlockSet set) {
            if (!m_movingBlockSets.Remove(set)) {
                return;
            }
            set.BlockChanged = null;
            if (!m_isAuthority && m_removing.Count >= 64) {
                ReleaseSet(m_removing[0]);
                m_removing.RemoveAt(0);
            }
            m_removing.Add(set);
            if (m_isAuthority) {
                ModsManager.HookAction(
                    "OnMovingBlockSetRemoved",
                    loader => {
                        loader.OnMovingBlockSetRemoved(set, this);
                        return false;
                    }
                );
                MovingBlockSetRemoved?.Invoke(set);
            }
            set.RemainCounter = 4;
        }

        void ReleaseSet(MovingBlockSet set) {
            // 网络移除可能发生在下一次 Draw 清空 Buffers 之前。
            if (Buffers != null) {
                RemoveFromDrawList(Buffers, set.m_buffers);
            }
            set.Dispose();
        }

        public void FindMovingBlocks(BoundingBox boundingBox, bool extendToFillCells, DynamicArray<IMovingBlockSet> result) {
            foreach (MovingBlockSet movingBlockSet in m_movingBlockSets) {
                if (!movingBlockSet.Stop
                    && ExclusiveBoxIntersection(boundingBox, movingBlockSet.BoundingBox(extendToFillCells))) {
                    result.Add(movingBlockSet);
                }
            }
        }

        public IMovingBlockSet FindMovingBlocks(string id, object tag) {
            foreach (MovingBlockSet movingBlockSet in m_movingBlockSets) {
                if (movingBlockSet.Id == id
                    && Equals(movingBlockSet.Tag, tag)) {
                    return movingBlockSet;
                }
            }
            return null;
        }

        public MovingBlocksRaycastResult? Raycast(Vector3 start, Vector3 end, bool extendToFillCells, Func<int, float, bool> action = null) {
            Ray3 ray = new(start, Vector3.Normalize(end - start));
            BoundingBox boundingBox = new(Vector3.Min(start, end), Vector3.Max(start, end));
            m_result.Clear();
            FindMovingBlocks(boundingBox, extendToFillCells, m_result);
            float num = float.MaxValue;
            MovingBlockSet movingBlockSet = null;
            IMovingBlockSet[] array = m_result.Array;
            try {
                // 只遍历 [0, Count)：Clear 仅清此区间，其后的闲置槽为 null（原遍历整个底层数组，徒增空转）
                for (int i = 0; i < m_result.Count; i++) {
                    if (array[i] is not MovingBlockSet item1
                        || item1.Stop) {
                        continue;
                    }
                    BoundingBox box = item1.BoundingBox(extendToFillCells);
                    float? num2 = ray.Intersection(box);
                    if (num2.HasValue
                        && num2.Value < num) {
                        num = num2.Value;
                        movingBlockSet = item1;
                    }
                }
            }
            catch (Exception e) {
                Log.Error($"Moving Blocks raycast error: {e}");
            }
            if (movingBlockSet != null) {
                float distance = float.MaxValue;
                MovingBlock rightMovingBlock = null;
                int rightCollisionBoxIndex = -1;
                BoundingBox? rightNearestBox = null;
                try {
                    // 逐块射线会进入模组可重写的 Block.Raycast 与 action 回调，与上段同待遇捕获，不让异常炸穿调用方
                    foreach (MovingBlock movingBlock in movingBlockSet.Blocks) {
                        int blockValue = movingBlock.Value;
                        Block block = BlocksManager.Blocks[Terrain.ExtractContents(blockValue)];
                        Ray3 equalRay = new(
                            ray.Position - movingBlockSet.Position - new Vector3(movingBlock.Offset.X, movingBlock.Offset.Y, movingBlock.Offset.Z),
                            ray.Direction
                        );
                        float? dist = block.Raycast(
                            equalRay,
                            m_subsystemTerrain,
                            blockValue,
                            true,
                            out int collisionBoxIndex,
                            out BoundingBox nearestBox
                        );
                        if (dist.HasValue
                            && dist.Value < distance
                            && (action == null || action(blockValue, dist.Value))) {
                            distance = dist.Value;
                            rightMovingBlock = movingBlock;
                            rightCollisionBoxIndex = collisionBoxIndex;
                            rightNearestBox = nearestBox;
                        }
                    }
                }
                catch (Exception e) {
                    Log.Error($"Moving Blocks raycast error: {e}");
                    return null;
                }
                // 必须走构造函数：default 会跳过 ValuesDictionaryForMods 的字段初始化器，模组读到的是 null
                MovingBlocksRaycastResult value = new();
                value.Ray = ray;
                value.Distance = distance == float.MaxValue ? num : distance;
                value.MovingBlockSet = movingBlockSet;
                value.MovingBlock = rightMovingBlock;
                value.CollisionBoxIndex = rightCollisionBoxIndex;
                value.BlockBoundingBox = rightNearestBox;
                return value;
            }
            return null;
        }

        internal bool IsChunkReady(Point2 coords) {
            TerrainChunk chunk = m_subsystemTerrain.Terrain.GetChunkAtCoords(coords.X, coords.Y);
            return chunk != null && chunk.State > TerrainChunkState.InvalidContents4;
        }

        internal bool OverlapsChunk(IMovingBlockSet set, Func<Point2, bool> predicate) {
            BoundingBox bounds = set.BoundingBox(false);
            if (set.Blocks.Count == 0) {
                bounds.Min = bounds.Max = set.Position;
            }
            int minX = Terrain.ToCell(bounds.Min.X) >> TerrainChunk.SizeBits;
            int minZ = Terrain.ToCell(bounds.Min.Z) >> TerrainChunk.SizeBits;
            int maxX = bounds.Max.X > bounds.Min.X ? ((int)MathF.Ceiling(bounds.Max.X) - 1) >> TerrainChunk.SizeBits : minX;
            int maxZ = bounds.Max.Z > bounds.Min.Z ? ((int)MathF.Ceiling(bounds.Max.Z) - 1) >> TerrainChunk.SizeBits : minZ;
            for (int x = minX; x <= maxX; x++) {
                for (int z = minZ; z <= maxZ; z++) {
                    if (predicate(new Point2(x, z))) {
                        return true;
                    }
                }
            }
            return false;
        }

        internal void StopMirroredSet(IMovingBlockSet movingSet, Vector3 direction) {
            if (m_isAuthority
                || movingSet is not MovingBlockSet set
                || set.Id == null
                || !mirrorStops.TryGetValue(set.Id, out Func<int, bool> supportAtCell)) {
                return;
            }
            // 客户端只限制视觉位置，落地方块与掉落物由房主提交。
            GetCollisionCells(set.Box, set.Position, out Point3 min, out Point3 max);
            Terrain terrain = m_subsystemTerrain.Terrain;
            for (int x = min.X; x < max.X; x++) {
                for (int z = min.Z; z < max.Z; z++) {
                    for (int y = min.Y; y < max.Y; y++) {
                        int value = terrain.GetCellValue(x, y, z);
                        if (Terrain.ExtractContents(value) != 0 && supportAtCell(value)) {
                            ClampStoppedPosition(ref set.Position, direction);
                            set.CurrentVelocity = Vector3.Zero;
                            return;
                        }
                    }
                }
            }
        }

        internal static void ClampStoppedPosition(ref Vector3 position, Vector3 direction) {
            static float ClampAxis(float coordinate, float speed) =>
                speed < 0f ? MathF.Ceiling(coordinate) : speed > 0f ? MathF.Floor(coordinate) : coordinate;

            position.X = ClampAxis(position.X, direction.X);
            position.Y = ClampAxis(position.Y, direction.Y);
            position.Z = ClampAxis(position.Z, direction.Z);
        }

        static bool AdvanceMotion(MovingBlockSet set, float dt, float maxStepSpeed, out Vector3 direction) {
            set.Speed += set.Acceleration * dt;
            if (set.Drag != 0f) {
                set.Speed *= MathF.Pow(1f - set.Drag, dt);
            }
            float traveled = Vector3.Distance(set.StartPosition, set.Position);
            float remaining = Vector3.Distance(set.TargetPosition, set.Position);
            float startFactor = set.Smoothness.X > 0f ? MathUtils.Saturate((MathF.Sqrt(traveled) + 0.05f) / set.Smoothness.X) : 1f;
            float endFactor = set.Smoothness.Y > 0f ? MathUtils.Saturate((remaining + 0.05f) / set.Smoothness.Y) : 1f;
            direction = remaining > 0f ? (set.TargetPosition - set.Position) / remaining : Vector3.Zero;
            float speed = MathUtils.Min(set.Speed * (startFactor * endFactor), maxStepSpeed);
            if (speed * dt >= remaining) {
                set.Position = set.TargetPosition;
                set.CurrentVelocity = Vector3.Zero;
                return true;
            }
            set.CurrentVelocity = speed / remaining * (set.TargetPosition - set.Position);
            set.Position += set.CurrentVelocity * dt;
            return false;
        }

        public virtual void Update(float dt) {
            m_canGenerateGeometry = true;
            float gameTimeDelta = m_subsystemTime.GameTimeDelta;
            float maxStepSpeed = gameTimeDelta > 0f ? 0.95f / gameTimeDelta : 0f;
            Terrain terrain = m_subsystemTerrain.Terrain;
            foreach (MovingBlockSet movingBlockSet in m_movingBlockSets) {
                if (!m_isAuthority) {
                    if (!OverlapsChunk(movingBlockSet, m_isChunkReady)) {
                        movingBlockSet.CurrentVelocity = Vector3.Zero;
                        continue;
                    }
                    AdvanceMotion(movingBlockSet, gameTimeDelta, maxStepSpeed, out Vector3 mirrorDirection);
                    StopMirroredSet(movingBlockSet, mirrorDirection);
                    continue;
                }
                m_hookMovingBlockSet = movingBlockSet;
                m_hookPass = false;
                ModsManager.HookAction("OnMovingBlockSetUpdate", m_onMovingBlockSetUpdateHook);
                if (m_hookPass) {
                    continue;
                }
                TerrainChunk chunkAtCell = terrain.GetChunkAtCell(
                    Terrain.ToCell(movingBlockSet.Position.X),
                    Terrain.ToCell(movingBlockSet.Position.Z)
                );
                if (chunkAtCell == null
                    || chunkAtCell.State <= TerrainChunkState.InvalidContents4) {
                    continue;
                }
                bool arrived = AdvanceMotion(movingBlockSet, gameTimeDelta, maxStepSpeed, out Vector3 direction);
                movingBlockSet.Stop = false;
                MovingBlocksCollision(movingBlockSet);
                TerrainCollision(movingBlockSet);
                if (movingBlockSet.Stop) {
                    ClampStoppedPosition(ref movingBlockSet.Position, direction);
                }
                if (movingBlockSet.Stop || arrived) {
                    m_stopped.Add(movingBlockSet);
                }
            }
            if (m_isAuthority) {
                foreach (MovingBlockSet item in m_stopped) {
                    Stopped?.Invoke(item);
                }
            }
            m_stopped.Clear();
        }

        public virtual void Draw(Camera camera, int drawOrder) {
            // 缓冲改为各套件缓存（见 DrawMovingBlockSet），不再每帧销毁重建；此处仅重置本帧提交列表
            Buffers.Clear();
            foreach (MovingBlockSet movingBlockSet2 in m_movingBlockSets) {
                DrawMovingBlockSet(camera, movingBlockSet2);
            }
            int num = 0;
            while (num < m_removing.Count) {
                MovingBlockSet movingBlockSet = m_removing[num];
                if (movingBlockSet.RemainCounter-- > 0) {
                    DrawMovingBlockSet(camera, movingBlockSet);
                    num++;
                }
                else {
                    m_removing.RemoveAt(num);
                    ReleaseSet(movingBlockSet);
                }
            }
        }

        public override void Load(ValuesDictionary valuesDictionary) {
            m_subsystemTime = Project.FindSubsystem<SubsystemTime>(true);
            m_subsystemTerrain = Project.FindSubsystem<SubsystemTerrain>(true);
            m_subsystemSky = Project.FindSubsystem<SubsystemSky>(true);
            m_subsystemAnimatedTextures = Project.FindSubsystem<SubsystemAnimatedTextures>(true);
            m_shader = ContentManager.Get<Shader>("Shaders/AlphaTested");
            Display.DeviceReset += Display_DeviceReset;
            Buffers = [];
            m_isAuthority = NetworkManager.Role != NetworkRole.Client;
            if (!m_isAuthority) {
                return;
            }
            foreach (ValuesDictionary value9 in valuesDictionary.GetValue<ValuesDictionary>("MovingBlockSets").Values) {
                Vector3 value = value9.GetValue<Vector3>("Position");
                Vector3 value2 = value9.GetValue<Vector3>("TargetPosition");
                float value3 = value9.GetValue<float>("Speed");
                float value4 = value9.GetValue<float>("Acceleration");
                float value5 = value9.GetValue<float>("Drag");
                Vector2 value6 = value9.GetValue("Smoothness", Vector2.Zero);
                string value7 = value9.GetValue<string>("Id", null);
                object value8 = value9.GetValue<object>("Tag", null);
                List<MovingBlock> list = [];
                string[] array = value9.GetValue<string>("Blocks").Split([';'], StringSplitOptions.RemoveEmptyEntries);
                foreach (string obj2 in array) {
                    MovingBlock item = new();
                    string[] array2 = obj2.Split([','], StringSplitOptions.RemoveEmptyEntries);
                    item.Value = HumanReadableConverter.ConvertFromString<int>(array2[0]);
                    item.Offset.X = HumanReadableConverter.ConvertFromString<int>(array2[1]);
                    item.Offset.Y = HumanReadableConverter.ConvertFromString<int>(array2[2]);
                    item.Offset.Z = HumanReadableConverter.ConvertFromString<int>(array2[3]);
                    list.Add(item);
                }
                AddMovingBlockSet(
                    value,
                    value2,
                    value3,
                    value4,
                    value5,
                    value6,
                    list,
                    value7,
                    value8,
                    false
                );
            }
        }

        public override void Save(ValuesDictionary valuesDictionary) {
            if (!m_isAuthority) {
                return;
            }
            ValuesDictionary valuesDictionary2 = [];
            valuesDictionary.SetValue("MovingBlockSets", valuesDictionary2);
            int num = 0;
            foreach (MovingBlockSet movingBlockSet in m_movingBlockSets) {
                ValuesDictionary valuesDictionary3 = [];
                valuesDictionary2.SetValue(num.ToString(CultureInfo.InvariantCulture), valuesDictionary3);
                valuesDictionary3.SetValue("Position", movingBlockSet.Position);
                valuesDictionary3.SetValue("TargetPosition", movingBlockSet.TargetPosition);
                valuesDictionary3.SetValue("Speed", movingBlockSet.Speed);
                valuesDictionary3.SetValue("Acceleration", movingBlockSet.Acceleration);
                valuesDictionary3.SetValue("Drag", movingBlockSet.Drag);
                if (movingBlockSet.Smoothness != Vector2.Zero) {
                    valuesDictionary3.SetValue("Smoothness", movingBlockSet.Smoothness);
                }
                if (movingBlockSet.Id != null) {
                    valuesDictionary3.SetValue("Id", movingBlockSet.Id);
                }
                if (movingBlockSet.Tag != null) {
                    valuesDictionary3.SetValue("Tag", movingBlockSet.Tag);
                }
                StringBuilder stringBuilder = new();
                foreach (MovingBlock block in movingBlockSet.Blocks) {
                    stringBuilder.Append(HumanReadableConverter.ConvertToString(block.Value));
                    stringBuilder.Append(',');
                    stringBuilder.Append(HumanReadableConverter.ConvertToString(block.Offset.X));
                    stringBuilder.Append(',');
                    stringBuilder.Append(HumanReadableConverter.ConvertToString(block.Offset.Y));
                    stringBuilder.Append(',');
                    stringBuilder.Append(HumanReadableConverter.ConvertToString(block.Offset.Z));
                    stringBuilder.Append(';');
                }
                valuesDictionary3.SetValue("Blocks", stringBuilder.ToString());
                num++;
            }
        }

        public override void Dispose() {
            Display.DeviceReset -= Display_DeviceReset;
            if (m_blockGeometryGenerator != null
                && m_blockGeometryGenerator.Terrain != null) {
                m_blockGeometryGenerator.Terrain.Dispose();
            }
            foreach (MovingBlockSet movingBlockSet in m_movingBlockSets) {
                movingBlockSet.Dispose();
            }
            foreach (MovingBlockSet item in m_removing) {
                item.Dispose();
            }
            m_movingBlockSets.Clear();
            m_removing.Clear();
            m_stopped.Clear();
            mirrorStops.Clear();
            Buffers?.Clear();
        }

        public void MovingBlocksCollision(MovingBlockSet movingBlockSet) {
            BoundingBox boundingBox = movingBlockSet.BoundingBox(true);
            m_result.Clear();
            FindMovingBlocks(boundingBox, true, m_result);
            for (int i = 0; i < m_result.Count; i++) {
                if (m_result.Array[i] != movingBlockSet) {
                    movingBlockSet.Stop = true;
                    break;
                }
            }
        }

        internal static void GetCollisionCells(Box box, Vector3 position, out Point3 min, out Point3 max) {
            min = Terrain.ToCell(box.Left + position.X, box.Top + position.Y, box.Near + position.Z);
            max = new Point3(
                (int)MathF.Ceiling(box.Right + position.X),
                (int)MathF.Ceiling(box.Bottom + position.Y),
                (int)MathF.Ceiling(box.Far + position.Z)
            );
        }

        public void TerrainCollision(MovingBlockSet movingBlockSet) {
            if (!m_isAuthority) {
                return;
            }
            Terrain terrain = m_subsystemTerrain.Terrain;
            GetCollisionCells(movingBlockSet.Box, movingBlockSet.Position, out Point3 point, out Point3 point2);
            for (int i = point.X; i < point2.X; i++) {
                for (int j = point.Z; j < point2.Z; j++) {
                    for (int k = point.Y; k < point2.Y; k++) {
                        if (Terrain.ExtractContents(terrain.GetCellValue(i, k, j)) != 0) {
                            CollidedWithTerrain?.Invoke(movingBlockSet, new Point3(i, k, j));
                        }
                    }
                }
            }
        }

        public void GenerateGeometry(MovingBlockSet movingBlockSet) {
            Point3 point = default;
            point.X = movingBlockSet.CurrentVelocity.X > 0f
                ? (int)MathF.Floor(movingBlockSet.Position.X)
                : (int)MathF.Ceiling(movingBlockSet.Position.X);
            point.Y = movingBlockSet.CurrentVelocity.Y > 0f
                ? (int)MathF.Floor(movingBlockSet.Position.Y)
                : (int)MathF.Ceiling(movingBlockSet.Position.Y);
            point.Z = movingBlockSet.CurrentVelocity.Z > 0f
                ? (int)MathF.Floor(movingBlockSet.Position.Z)
                : (int)MathF.Ceiling(movingBlockSet.Position.Z);
            if (!(point != movingBlockSet.GeometryGenerationPosition)) {
                return;
            }
            Point3 p = new(movingBlockSet.Box.Left, movingBlockSet.Box.Top, movingBlockSet.Box.Near);
            Point3 point2 = new(movingBlockSet.Box.Width, movingBlockSet.Box.Height, movingBlockSet.Box.Depth);
            int num = point.Y + p.Y;
            point2.Y = MathUtils.Min(point2.Y, 254);
            if (m_blockGeometryGenerator == null) {
                // 反编译残留 x = NextPowerOf2(2) 恒为 2：初始 2×2 区块作画布，不足部分由下方顶点循环按需分配
                const int canvasChunks = 2;
                Terrain canvasTerrain = new Terrain();
                SubsystemFurnitureBlockBehavior canvasFurniture = Project.FindSubsystem<SubsystemFurnitureBlockBehavior>(true);
                SubsystemPalette canvasPalette = Project.FindSubsystem<SubsystemPalette>(true);
                BlockGeometryGenerator canvasGenerator = null;
                ModsManager.HookAction(
                    "OnBlockGeometryGeneratorCreated",
                    loader => {
                        loader.OnBlockGeometryGeneratorCreated(
                            m_subsystemTerrain,
                            canvasTerrain,
                            null,
                            canvasFurniture,
                            null,
                            canvasPalette,
                            ref canvasGenerator
                        );
                        return false;
                    }
                );
                m_blockGeometryGenerator = canvasGenerator
                    ?? new BlockGeometryGenerator(canvasTerrain, m_subsystemTerrain, null, canvasFurniture, null, canvasPalette);
                for (int i = 0; i < canvasChunks; i++) {
                    for (int j = 0; j < canvasChunks; j++) {
                        m_blockGeometryGenerator.Terrain.AllocateChunk(i, j);
                    }
                }
            }
            Terrain terrain = m_subsystemTerrain.Terrain;
            for (int k = 0; k < point2.X + 2; k++) {
                for (int l = 0; l < point2.Z + 2; l++) {
                    int x2 = k + p.X + point.X - 1;
                    int z = l + p.Z + point.Z - 1;
                    int shaftValue = terrain.GetShaftValue(x2, z);
                    m_blockGeometryGenerator.Terrain.SetTemperature(k, l, Terrain.ExtractTemperature(shaftValue));
                    m_blockGeometryGenerator.Terrain.SetHumidity(k, l, Terrain.ExtractHumidity(shaftValue));
                    for (int m = 0; m < point2.Y + 2; m++) {
                        if (m_blockGeometryGenerator.Terrain.IsCellValid(k, m + num, l)) {
                            int y = m + p.Y + point.Y - 1;
                            int cellValue = terrain.GetCellValue(x2, y, z);
                            int num2 = Terrain.ExtractContents(cellValue);
                            int light = Terrain.ExtractLight(cellValue);
                            int shadowStrength = BlocksManager.Blocks[num2].GetShadowStrength(cellValue);
                            int value = Terrain.MakeBlockValue(257, light, ShadowBlock.SetShadowStrength(0, shadowStrength));
                            m_blockGeometryGenerator.Terrain.SetCellValueFast(k, m + num, l, value);
                        }
                    }
                }
            }
            m_blockGeometryGenerator.Terrain.SeasonTemperature = terrain.SeasonTemperature;
            m_blockGeometryGenerator.Terrain.SeasonHumidity = terrain.SeasonHumidity;
            foreach (MovingBlock block in movingBlockSet.Blocks) {
                int x3 = block.Offset.X - p.X + 1;
                int num3 = block.Offset.Y - p.Y + 1;
                int z2 = block.Offset.Z - p.Z + 1;
                if (m_blockGeometryGenerator.Terrain.IsCellValid(x3, num3 + num, z2)) {
                    int cellLightFast = m_blockGeometryGenerator.Terrain.GetCellLightFast(x3, num3 + num, z2);
                    int value2 = Terrain.ReplaceLight(block.Value, cellLightFast);
                    m_blockGeometryGenerator.Terrain.SetCellValueFast(x3, num3 + num, z2, value2);
                }
            }
            m_blockGeometryGenerator.ResetCache();
            movingBlockSet.Geometry.ClearGeometry();
            for (int n = 1; n < point2.X + 1; n++) {
                for (int num4 = 1; num4 < point2.Y + 1; num4++) {
                    for (int num5 = 1; num5 < point2.Z + 1; num5++) {
                        if (num4 + num > 0
                            && num4 + num < TerrainChunk.HeightMinusOne) {
                            int cellValueFast = m_blockGeometryGenerator.Terrain.GetCellValueFast(n, num4 + num, num5);
                            int num6 = Terrain.ExtractContents(cellValueFast);
                            if (num6 != 0) {
                                if (m_blockGeometryGenerator.Terrain.GetChunkAtCell(n + 1, num5) == null) {
                                    m_blockGeometryGenerator.Terrain.AllocateChunk((n + 1) >> 4, num5 >> 4);
                                }
                                if (m_blockGeometryGenerator.Terrain.GetChunkAtCell(n, num5 + 1) == null) {
                                    m_blockGeometryGenerator.Terrain.AllocateChunk(n >> 4, (num5 + 1) >> 4);
                                }
                                BlocksManager.Blocks[num6]
                                    .GenerateTerrainVertices(m_blockGeometryGenerator, movingBlockSet.Geometry, cellValueFast, n, num4 + num, num5);
                            }
                        }
                    }
                }
            }
            movingBlockSet.GeometryOffset = new Vector3(p) + new Vector3(0f, -num, 0f) - new Vector3(1f);
            movingBlockSet.GeometryGenerationPosition = point;
            movingBlockSet.m_buffersDirty = true;
        }

        public virtual void DrawMovingBlockSet(Camera camera, MovingBlockSet movingBlockSet) {
            if (!camera.ViewFrustum.Intersection(movingBlockSet.BoundingBox(false))) {
                return;
            }
            GenerateGeometry(movingBlockSet);
            int fingerprint = GeometryFingerprint(movingBlockSet.Geometry);
            if (movingBlockSet.m_buffersDirty
                || movingBlockSet.m_buffersPositionY != movingBlockSet.Position.Y
                || movingBlockSet.m_buffersFingerprint != fingerprint
                || AreBuffersDisposed(movingBlockSet.m_buffers)) {
                CompileMovingBlockSetBuffers(movingBlockSet, fingerprint);
            }
            DynamicArray<TerrainChunkGeometry.Buffer> buffers = movingBlockSet.m_buffers;
            if (buffers == null
                || buffers.Count == 0) {
                return;
            }
            ApplyDrawConstants(camera, out Vector3 viewPosition, out Matrix rotationProjection);
            // 顶点数据为「局部 XZ + 世界 Y」（世界坐标 = 顶点 + translation）。着色器对位置只做
            //   u_viewProjectionMatrix × vec4(position − (u_origin, 0, u_origin), 1) 与雾的 u_viewPosition − position，
            // 故令 u_origin = 0、矩阵取 T(translation − 相机) × View.Orientation × Projection：
            //   局部顶点 × T(套件 − 相机) ≡ (世界坐标 − 相机)，u_viewPosition 同减 translation；
            // Y 保留世界坐标随数据走（雾对高度非线性，不能走矩阵）。全程相机相对小量，精度优于原先烘焙世界坐标
            Vector3 translation = new(movingBlockSet.Position.X, 0f, movingBlockSet.Position.Z);
            m_viewProjectionMatrixParameter.SetValue(Matrix.CreateTranslation(translation - viewPosition) * rotationProjection);
            m_viewPositionParameter.SetValue(viewPosition - translation);
            TerrainChunkGeometry.Buffer[] array = buffers.Array;
            for (int i = 0; i < buffers.Count; i++) {
                TerrainChunkGeometry.Buffer buffer = array[i];
                Buffers.Add(buffer);
                m_textureParameter.SetValue(buffer.Texture);
                Display.DrawIndexed(
                    PrimitiveType.TriangleList,
                    m_shader,
                    buffer.VertexBuffer,
                    buffer.IndexBuffer,
                    0,
                    buffer.IndexBuffer.IndicesCount
                );
            }
        }

        void CompileMovingBlockSetBuffers(MovingBlockSet movingBlockSet, int fingerprint) {
            DynamicArray<TerrainChunkGeometry.Buffer> buffers = movingBlockSet.m_buffers ??= [];
            DisposeBuffers(buffers);
            m_compileGeometries[0] = movingBlockSet.Geometry;
            m_compileOffset = movingBlockSet.GeometryOffset;
            m_compileOffset.Y += movingBlockSet.Position.Y;
            TerrainRenderer.CompileDrawSubsets(m_compileGeometries, buffers, m_compileVertexTransform);
            movingBlockSet.m_buffersDirty = false;
            movingBlockSet.m_buffersFingerprint = fingerprint;
            movingBlockSet.m_buffersPositionY = movingBlockSet.Position.Y;
        }

        // 每套件绘制前重申（不缓存成每帧一次）：Display 状态 setter 只是静态赋值，ShaderParameter.SetValue 先比较再置脏，
        // 均无 GL 调用，成本可忽略；这样上一套件的 DrawMovingBlockSet 重写、模组钩子或 Block.GenerateTerrainVertices
        // 改动过的状态与 uniform 不会带到下一套件，也不存在跨帧/跨相机的陈旧帧常量
        void ApplyDrawConstants(Camera camera, out Vector3 viewPosition, out Matrix rotationProjection) {
            if (!ReferenceEquals(m_cachedParametersShader, m_shader)) {
                m_originParameter = m_shader.GetParameter("u_origin");
                m_viewProjectionMatrixParameter = m_shader.GetParameter("u_viewProjectionMatrix");
                m_viewPositionParameter = m_shader.GetParameter("u_viewPosition");
                m_textureParameter = m_shader.GetParameter("u_texture");
                m_samplerStateParameter = m_shader.GetParameter("u_samplerState");
                m_fogYMultiplierParameter = m_shader.GetParameter("u_fogYMultiplier");
                m_fogColorParameter = m_shader.GetParameter("u_fogColor");
                m_fogBottomTopDensityParameter = m_shader.GetParameter("u_fogBottomTopDensity");
                m_hazeStartDensityParameter = m_shader.GetParameter("u_hazeStartDensity");
                m_alphaThresholdParameter = m_shader.GetParameter("u_alphaThreshold");
                m_cachedParametersShader = m_shader;
            }
            viewPosition = camera.ViewPosition;
            rotationProjection = camera.ViewMatrix.OrientationMatrix * camera.ProjectionMatrix;
            Display.BlendState = BlendState.AlphaBlend;
            Display.DepthStencilState = DepthStencilState.Default;
            Display.RasterizerState = RasterizerState.CullCounterClockwiseScissor;
            // 顶点为套件局部坐标，不做世界原点重定基（原重定基为抵消远坐标浮点量化，现已无远坐标）
            m_originParameter.SetValue(Vector2.Zero);
            m_samplerStateParameter.SetValue(SamplerState.PointClamp);
            m_fogYMultiplierParameter.SetValue(m_subsystemSky.VisibilityRangeYMultiplier);
            m_fogColorParameter.SetValue(new Vector3(m_subsystemSky.ViewFogColor));
            m_fogBottomTopDensityParameter
                .SetValue(new Vector3(m_subsystemSky.ViewFogBottom, m_subsystemSky.ViewFogTop, m_subsystemSky.ViewFogDensity));
            m_hazeStartDensityParameter.SetValue(new Vector2(m_subsystemSky.ViewHazeStart, m_subsystemSky.ViewHazeDensity));
            m_alphaThresholdParameter.SetValue(0.5f);
        }

        internal static void DisposeBuffers(DynamicArray<TerrainChunkGeometry.Buffer> buffers) {
            if (buffers == null) {
                return;
            }
            TerrainChunkGeometry.Buffer[] array = buffers.Array;
            for (int i = 0; i < buffers.Count; i++) {
                array[i]?.Dispose();
                array[i] = null;
            }
            buffers.Clear();
        }

        // Buffers 为公共字段，外部可能释放其中缓冲：buffer.Dispose() 会把 VertexBuffer/IndexBuffer 置 null，
        // 直接释放内层 VertexBuffer/IndexBuffer 则引用仍在但 m_isDisposed 置位，两种都视作需重编译
        static bool AreBuffersDisposed(DynamicArray<TerrainChunkGeometry.Buffer> buffers) {
            if (buffers == null) {
                return false;
            }
            TerrainChunkGeometry.Buffer[] array = buffers.Array;
            for (int i = 0; i < buffers.Count; i++) {
                TerrainChunkGeometry.Buffer buffer = array[i];
                if (buffer == null
                    || buffer.VertexBuffer == null
                    || buffer.IndexBuffer == null
                    || buffer.VertexBuffer.m_isDisposed
                    || buffer.IndexBuffer.m_isDisposed) {
                    return true;
                }
            }
            return false;
        }

        static void RemoveFromDrawList(DynamicArray<TerrainChunkGeometry.Buffer> drawList, DynamicArray<TerrainChunkGeometry.Buffer> buffers) {
            if (buffers == null) {
                return;
            }
            TerrainChunkGeometry.Buffer[] owned = buffers.Array;
            for (int i = drawList.Count - 1; i >= 0; i--) {
                TerrainChunkGeometry.Buffer drawn = drawList.Array[i];
                for (int j = 0; j < buffers.Count; j++) {
                    if (ReferenceEquals(owned[j], drawn)) {
                        drawList.RemoveAt(i);
                        break;
                    }
                }
            }
        }

        static void DisposeCachedBuffers(MovingBlockSet movingBlockSet) {
            DisposeBuffers(movingBlockSet.m_buffers);
            movingBlockSet.m_buffersDirty = true;
        }

        // 几何指纹（各子集顶点/索引计数）：兜底识别模组直接改写 Geometry（public 字段）引起的增删类几何变化；
        // 原地改顶点不改计数者识别不到，需模组调 InvalidateBuffers()
        static int GeometryFingerprint(TerrainGeometry geometry) {
            int hash = SubsetsFingerprint(geometry);
            if (geometry.Draws != null) {
                foreach (KeyValuePair<Texture2D, TerrainGeometry> drawItem in geometry.Draws) {
                    if (drawItem.Value != geometry) {
                        hash = unchecked(hash * 31 + SubsetsFingerprint(drawItem.Value));
                    }
                }
            }
            return hash;
        }

        static int SubsetsFingerprint(TerrainGeometry geometry) {
            int hash = 17;
            TerrainGeometrySubset[] subsets = geometry.Subsets;
            if (subsets == null) {
                return hash;
            }
            for (int i = 0; i < subsets.Length; i++) {
                hash = unchecked(hash * 31 + subsets[i].Indices.Count);
                hash = unchecked(hash * 31 + subsets[i].Vertices.Count);
            }
            return hash;
        }

        public virtual void Display_DeviceReset() {
            // VertexBuffer/IndexBuffer.HandleDeviceReset 只重建空 GL 缓冲不回填数据：缓存全部作废，下帧重新编译
            foreach (MovingBlockSet movingBlockSet in m_movingBlockSets) {
                DisposeCachedBuffers(movingBlockSet);
            }
            foreach (MovingBlockSet item in m_removing) {
                DisposeCachedBuffers(item);
            }
            // 上一帧提交列表里属于上述套件的缓冲已释放，整表清空避免残留已释放引用
            Buffers.Clear();
        }

        public static bool ExclusiveBoxIntersection(BoundingBox b1, BoundingBox b2) {
            if (b1.Max.X > b2.Min.X
                && b1.Min.X < b2.Max.X
                && b1.Max.Y > b2.Min.Y
                && b1.Min.Y < b2.Max.Y
                && b1.Max.Z > b2.Min.Z) {
                return b1.Min.Z < b2.Max.Z;
            }
            return false;
        }

        public virtual void AddTerrainBlock(int x, int y, int z, int value, MovingBlock movingBlock) {
            if (!m_isAuthority) {
                return;
            }
            if (movingBlock == null) {
                Log.Error("Add terrain block when moving blocks stop error: movingBlock is null.");
                return;
            }
            try {
                movingBlock.MovingBlockSet?.Stop();
                m_subsystemTerrain.DestroyCell(
                    0,
                    x,
                    y,
                    z,
                    value,
                    m_noDropOnMovingBlockStopped,
                    false,
                    movingBlock
                );
            }
            catch (Exception ex) {
                Log.Error($"Add terrain block when moving blocks stop error: {ex}");
            }
        }
    }
}
