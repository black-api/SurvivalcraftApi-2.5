using Engine;
using RankedCell = System.Collections.Generic.KeyValuePair<System.Collections.Generic.KeyValuePair<Engine.Point3, float>, float>;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game {
    [AuthorityOnly]
    public class SubsystemExplosions : Subsystem, IUpdateable, IExplosionSink {
        public class SparseSpatialArray<T> {
            public const int m_bits1 = 4;

            public const int m_bits2 = 4;

            public const int m_mask1 = 15;

            public const int m_mask2 = 15;

            public const int m_diameter = 256;

            public int m_originX;

            public int m_originY;

            public int m_originZ;

            public T[][] m_data;

            /// <summary>非 null 桶的 index 列表（Set 新桶时追加），供遍历跳过空桶；
            /// 全量扫描 4096×4096 = 16.7M 槽是巨型爆炸冻结的主要组成之一。遍历前须 Sort 升序。</summary>
            public readonly List<int> m_activeBuckets = [];

            public T m_outside;

            public SparseSpatialArray(int centerX, int centerY, int centerZ, T outside) {
                m_data = new T[4096][];
                m_originX = centerX - 128;
                m_originY = centerY - 128;
                m_originZ = centerZ - 128;
                m_outside = outside;
            }

            public T Get(int x, int y, int z) {
                x -= m_originX;
                y -= m_originY;
                z -= m_originZ;
                if (x >= 0
                    && x < 256
                    && y >= 0
                    && y < 256
                    && z >= 0
                    && z < 256) {
                    int num = x >> 4;
                    int explosionPower = y >> 4;
                    int num3 = z >> 4;
                    int num4 = num + (explosionPower << 4) + (num3 << 4 << 4);
                    T[] array = m_data[num4];
                    if (array != null) {
                        int num5 = x & 0xF;
                        int num6 = y & 0xF;
                        int num7 = z & 0xF;
                        int num8 = num5 + (num6 << 4) + (num7 << 4 << 4);
                        return array[num8];
                    }
                    return default;
                }
                return m_outside;
            }

            public void Set(int x, int y, int z, T value) {
                x -= m_originX;
                y -= m_originY;
                z -= m_originZ;
                if (x >= 0
                    && x < 256
                    && y >= 0
                    && y < 256
                    && z >= 0
                    && z < 256) {
                    int num = x >> 4;
                    int explosionPower = y >> 4;
                    int num3 = z >> 4;
                    int num4 = num + (explosionPower << 4) + (num3 << 4 << 4);
                    T[] array = m_data[num4];
                    if (array == null) {
                        array = new T[4096];
                        m_data[num4] = array;
                        m_activeBuckets.Add(num4);
                    }
                    int num5 = x & 0xF;
                    int num6 = y & 0xF;
                    int num7 = z & 0xF;
                    int num8 = num5 + (num6 << 4) + (num7 << 4 << 4);
                    array[num8] = value;
                }
            }

            public void Clear() {
                for (int i = 0; i < m_data.Length; i++) {
                    m_data[i] = null;
                }
                m_activeBuckets.Clear();
            }

            /// <summary>
            /// 按桶序升序+桶内槽序升序枚举全部非零条目——与原 ToDictionary 遍历完全同序
            /// （消费点 1 的 pressure 累积依赖该顺序），但不分配中转字典。
            /// 槽级零值判定要求 T 的判等走 IEquatable 路径（struct 未实现时 EqualityComparer 会退化为反射+装箱）。
            /// </summary>
            public IEnumerable<KeyValuePair<Point3, T>> NonDefaultEntries() {
                if (m_activeBuckets.Count > 1) {
                    m_activeBuckets.Sort();
                }
                for (int i = 0; i < m_activeBuckets.Count; i++) {
                    int num = m_activeBuckets[i];
                    T[] array = m_data[num];
                    if (array == null) {
                        continue;
                    }
                    int num2 = m_originX + ((num & 0xF) << 4);
                    int num3 = m_originY + (((num >> 4) & 0xF) << 4);
                    int num4 = m_originZ + (((num >> 8) & 0xF) << 4);
                    for (int j = 0; j < array.Length; j++) {
                        if (!EqualityComparer<T>.Default.Equals(array[j], default)) {
                            int num5 = j & 0xF;
                            int num6 = (j >> 4) & 0xF;
                            int num7 = (j >> 8) & 0xF;
                            yield return new KeyValuePair<Point3, T>(new Point3(num2 + num5, num3 + num6, num4 + num7), array[j]);
                        }
                    }
                }
            }

            public Dictionary<Point3, T> ToDictionary() {
                Dictionary<Point3, T> dictionary = new();
                foreach (KeyValuePair<Point3, T> entry in NonDefaultEntries()) {
                    dictionary.Add(entry.Key, entry.Value);
                }
                return dictionary;
            }
        }

        public struct ExplosionData {
            public ExplosionData() { }

            public int X;

            public int Y;

            public int Z;

            public float Pressure;

            public bool IsIncendiary;

            public bool NoExplosionSound;

            /// <summary>
            ///     模组如果需要添加或使用额外信息，可以在这个ValuesDictionary读写元素
            /// </summary>
            public ValuesDictionary ValuesDictionaryForMods = new();
        }

        public struct ProcessPoint {
            public int X;

            public int Y;

            public int Z;

            public int Axis;
        }

        public struct SurroundingPressurePoint : IEquatable<SurroundingPressurePoint> {
            public float Pressure;

            public bool IsIncendiary;

            public bool Equals(SurroundingPressurePoint other) =>
                Pressure == other.Pressure && IsIncendiary == other.IsIncendiary;

            public override bool Equals(object obj) =>
                obj is SurroundingPressurePoint other && Equals(other);

            public override int GetHashCode() => HashCode.Combine(Pressure, IsIncendiary);

            public static bool operator ==(SurroundingPressurePoint left, SurroundingPressurePoint right) => left.Equals(right);

            public static bool operator !=(SurroundingPressurePoint left, SurroundingPressurePoint right) => !left.Equals(right);
        }

        public SubsystemTerrain m_subsystemTerrain;

        public SubsystemAudio m_subsystemAudio;

        public SubsystemParticles m_subsystemParticles;

        public SubsystemNoise m_subsystemNoise;

        public SubsystemBodies m_subsystemBodies;

        public SubsystemPickables m_subsystemPickables;

        public SubsystemProjectiles m_subsystemProjectiles;

        public SubsystemBlockBehaviors m_subsystemBlockBehaviors;

        public SubsystemFireBlockBehavior m_subsystemFireBlockBehavior;

        public List<ExplosionData> m_queuedExplosions = [];

        public SparseSpatialArray<float> m_pressureByPoint;

        public SparseSpatialArray<SurroundingPressurePoint> m_surroundingPressureByPoint;

        public int m_projectilesCount;

        public Dictionary<Projectile, bool> m_generatedProjectiles = [];

        public Random m_random = new();

        public ExplosionParticleSystem m_explosionParticleSystem;

        public bool ShowExplosionPressure;

        public const int MaxCenterDistance = 4;
        public const int ExplosionSoundsCount = 7;
        const int MaxSources = 64;
        const int MaxCloudCells = 2000;
        const int FallbackReach = MaxCenterDistance + 6;
        const int FallbackSize = 2 * FallbackReach + 1;

        static readonly float[] m_explosionSoundPressures = [0f, 0f, 80f, 3500f, 16000f, 80000f, 400000f, 2000000f];
        static readonly string[] s_soundNames = [
            null, "Audio/Explosion1", "Audio/Explosion2", "Audio/Explosion3",
            "Audio/Explosion4", "Audio/Explosion5", "Audio/Explosion6", "Audio/Explosion7"
        ];
        static readonly float[] s_soundDistances = [0f, 20f, 23f, 27f, 32f, 38f, 45f, 53f];
        static readonly float[] s_noiseRanges = [0f, 30f, 35f, 40f, 50f, 70f, 100f, 130f];

        SubsystemNetwork m_subsystemNetwork;
        SubsystemNetworkEvents m_networkEvents;
        bool m_isAuthority = true;
        Point3 m_batchCenter;
        readonly List<ExplosionSource> m_shakeSources = [];
        readonly List<NetworkClient> m_recipients = [];
        readonly ExplosionMessage m_batch = new();

        // 客户端以收到的爆心邻域为初始状态，只在临时覆盖表中模拟，不销毁方块或触发模组掉落。
        readonly ReceiveBudget m_dryRunBudget = new(400000, 100000);
        readonly Dictionary<Point3, int> m_dryRunCells = [];
        readonly List<RankedCell> m_rankedCloud = [];
        readonly bool[] m_fallbackUsed = new bool[FallbackSize * FallbackSize * FallbackSize];
        bool m_dryRun;
        bool m_dryRunExhausted;
        int m_dryRunPoints;
        int m_dryRunLimit;

        public Func<double> DryRunClock { get; set; }
        public int LastDryRunCloudCells { get; private set; }
        public int LastCloudCells { get; private set; }
        public int LastServerCloudCells { get; private set; }
        public Action<ExplosionMessage> ShowingServerBatch { get; set; }
        public UpdateOrder UpdateOrder => UpdateOrder.Default;

        public bool AreExplosivesAllowed => m_subsystemNetwork?.HostSettings?.AreExplosivesAllowed ?? true;

        public static void ShowExplosivesDisallowed(ComponentCreature owner) {
            if (owner is ComponentPlayer player) {
                string message = NetworkUi.Text("NetworkUi.ExplosivesDisabled", "Explosives are turned off");
                player.ComponentGui.DisplaySmallMessage(message, Color.White, true, false);
            }
        }

        public bool TryExplodeBlock(int x, int y, int z, int value) {
            if (!m_isAuthority || !AreExplosivesAllowed) {
                return false;
            }
            int num = Terrain.ExtractContents(value);
            Block obj = BlocksManager.Blocks[num];
            float explosionPressure = obj.GetExplosionPressure(value);
            bool explosionIncendiary = obj.GetExplosionIncendiary(value);
            if (explosionPressure > 0f) {
                AddExplosion(x, y, z, explosionPressure, explosionIncendiary, false);
                return true;
            }
            return false;
        }

        public void AddExplosion(int x, int y, int z, float pressure, bool isIncendiary, bool noExplosionSound) {
            if (m_isAuthority && pressure > 0f) {
                m_queuedExplosions.Add(
                    new ExplosionData { X = x, Y = y, Z = z, Pressure = pressure, IsIncendiary = isIncendiary, NoExplosionSound = noExplosionSound }
                );
                ApplyBodiesShaking(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f), pressure);
            }
        }

        public virtual void Update(float dt) {
            if (!m_isAuthority || m_queuedExplosions.Count <= 0) {
                return;
            }
            int x = m_queuedExplosions[0].X;
            int y = m_queuedExplosions[0].Y;
            int z = m_queuedExplosions[0].Z;
            m_pressureByPoint = new SparseSpatialArray<float>(x, y, z, 0f);
            m_surroundingPressureByPoint = new SparseSpatialArray<SurroundingPressurePoint>(
                x,
                y,
                z,
                new SurroundingPressurePoint { IsIncendiary = false, Pressure = 0f }
            );
            m_projectilesCount = 0;
            m_generatedProjectiles.Clear();
            bool capture = m_networkEvents?.IsCapturing == true;
            if (capture) {
                m_networkEvents.FlushCellChanges();
            }
            m_batch.Reset();
            m_batchCenter = new Point3(x, y, z);
            m_shakeSources.Clear();
            bool playSound = false;
            int index = 0;
            while (index < m_queuedExplosions.Count) {
                ExplosionData explosion = m_queuedExplosions[index];
                if (Math.Abs((long)explosion.X - x) > MaxCenterDistance
                    || Math.Abs((long)explosion.Y - y) > MaxCenterDistance
                    || Math.Abs((long)explosion.Z - z) > MaxCenterDistance) {
                    index++;
                    continue;
                }
                m_queuedExplosions.RemoveAt(index);
                Point3 sourcePoint = new(explosion.X, explosion.Y, explosion.Z);
                ExplosionSource source = new() { Offset = sourcePoint - m_batchCenter, Strength = explosion.Pressure };
                m_shakeSources.Add(source);
                if (capture && m_batch.Sources.Count < MaxSources) {
                    // 必须在每次模拟前采集，后续连锁爆炸依赖上一次修改过的地形。
                    source.Strength = MathF.Min(source.Strength, 10000f);
                    m_batch.Sources.Add(source);
                    for (int i = 0; i < ExplosionMessage.SourceCellsCount; i++) {
                        Point3 cell = sourcePoint + ExplosionMessage.GetSourceCellOffset(i);
                        int value = m_subsystemTerrain.Terrain.GetCellValue(cell.X, cell.Y, cell.Z);
                        m_batch.SourceCells.Add(Terrain.ReplaceLight(value, 0));
                    }
                }
                SimulateExplosion(explosion.X, explosion.Y, explosion.Z, explosion.Pressure, explosion.IsIncendiary);
                playSound |= !explosion.NoExplosionSound;
            }
            PostprocessExplosions(playSound);
            if (!ShowExplosionPressure) {
                m_pressureByPoint = null;
                m_surroundingPressureByPoint = null;
            }
        }

        public override void Load(ValuesDictionary valuesDictionary) {
            m_subsystemAudio = Project.FindSubsystem<SubsystemAudio>(true);
            m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
            m_subsystemTerrain = Project.FindSubsystem<SubsystemTerrain>(true);
            m_subsystemNoise = Project.FindSubsystem<SubsystemNoise>(true);
            m_subsystemBodies = Project.FindSubsystem<SubsystemBodies>(true);
            m_subsystemPickables = Project.FindSubsystem<SubsystemPickables>(true);
            m_subsystemProjectiles = Project.FindSubsystem<SubsystemProjectiles>(true);
            m_subsystemBlockBehaviors = Project.FindSubsystem<SubsystemBlockBehaviors>(true);
            m_subsystemFireBlockBehavior = Project.FindSubsystem<SubsystemFireBlockBehavior>(true);
            m_isAuthority = NetworkManager.Role != NetworkRole.Client;
            m_subsystemNetwork = Project.FindSubsystem<SubsystemNetwork>(false);
            m_networkEvents = Project.FindSubsystem<SubsystemNetworkEvents>(false);
            m_explosionParticleSystem = new ExplosionParticleSystem();
            m_subsystemParticles.AddParticleSystem(m_explosionParticleSystem);
        }

        public void SimulateExplosion(int x, int y, int z, float pressure, bool isIncendiary) {
            int explosionPointValue = 0;
            float num = MathUtils.Max(0.13f * MathF.Pow(pressure, 0.5f), 1f);
            if (m_dryRun) {
                m_dryRunCells[new Point3(x, y, z)] = 0;
            }
            else if (m_isAuthority) {
                explosionPointValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
                m_subsystemTerrain.ChangeCell(x, y, z, Terrain.MakeBlockValue(0));
            }
            else {
                return;
            }
            SparseSpatialArray<bool> processed = new(x, y, z, true);
            List<ProcessPoint> list = new();
            List<ProcessPoint> list2 = new();
            List<ProcessPoint> list3 = new();
            TryAddPoint(
                x,
                y,
                z,
                -1,
                pressure,
                isIncendiary,
                list,
                processed
            );
            int explosionPower = 0;
            int num3 = 0;
            if (Terrain.ExtractContents(explosionPointValue) != 0) {
                ModsManager.HookAction(
                    "OnBlockExploded",
                    loader => {
                        loader.OnBlockExploded(m_subsystemTerrain, x, y, z, explosionPointValue);
                        return false;
                    }
                );
            }
            while (list.Count > 0
                || list2.Count > 0) {
                explosionPower += list.Count;
                num3++;
                float num4 = 5f * MathUtils.Max(num3 - 7, 0);
                float num5 = pressure / (MathF.Pow(explosionPower, 0.66f) + num4);
                if (num5 >= num) {
                    foreach (ProcessPoint item in list) {
                        float num6 = m_pressureByPoint.Get(item.X, item.Y, item.Z);
                        float num7 = num5 + num6;
                        m_pressureByPoint.Set(item.X, item.Y, item.Z, num7);
                        if (item.Axis == 0) {
                            TryAddPoint(
                                item.X - 1,
                                item.Y,
                                item.Z,
                                0,
                                num7,
                                isIncendiary,
                                list3,
                                processed
                            );
                            TryAddPoint(
                                item.X + 1,
                                item.Y,
                                item.Z,
                                0,
                                num7,
                                isIncendiary,
                                list3,
                                processed
                            );
                            TryAddPoint(
                                item.X,
                                item.Y - 1,
                                item.Z,
                                -1,
                                num7,
                                isIncendiary,
                                list2,
                                processed
                            );
                            TryAddPoint(
                                item.X,
                                item.Y + 1,
                                item.Z,
                                -1,
                                num7,
                                isIncendiary,
                                list2,
                                processed
                            );
                            TryAddPoint(
                                item.X,
                                item.Y,
                                item.Z - 1,
                                -1,
                                num7,
                                isIncendiary,
                                list2,
                                processed
                            );
                            TryAddPoint(
                                item.X,
                                item.Y,
                                item.Z + 1,
                                -1,
                                num7,
                                isIncendiary,
                                list2,
                                processed
                            );
                        }
                        else if (item.Axis == 1) {
                            TryAddPoint(
                                item.X - 1,
                                item.Y,
                                item.Z,
                                -1,
                                num7,
                                isIncendiary,
                                list2,
                                processed
                            );
                            TryAddPoint(
                                item.X + 1,
                                item.Y,
                                item.Z,
                                -1,
                                num7,
                                isIncendiary,
                                list2,
                                processed
                            );
                            TryAddPoint(
                                item.X,
                                item.Y - 1,
                                item.Z,
                                1,
                                num7,
                                isIncendiary,
                                list3,
                                processed
                            );
                            TryAddPoint(
                                item.X,
                                item.Y + 1,
                                item.Z,
                                1,
                                num7,
                                isIncendiary,
                                list3,
                                processed
                            );
                            TryAddPoint(
                                item.X,
                                item.Y,
                                item.Z - 1,
                                -1,
                                num7,
                                isIncendiary,
                                list2,
                                processed
                            );
                            TryAddPoint(
                                item.X,
                                item.Y,
                                item.Z + 1,
                                -1,
                                num7,
                                isIncendiary,
                                list2,
                                processed
                            );
                        }
                        else if (item.Axis == 2) {
                            TryAddPoint(
                                item.X - 1,
                                item.Y,
                                item.Z,
                                -1,
                                num7,
                                isIncendiary,
                                list2,
                                processed
                            );
                            TryAddPoint(
                                item.X + 1,
                                item.Y,
                                item.Z,
                                -1,
                                num7,
                                isIncendiary,
                                list2,
                                processed
                            );
                            TryAddPoint(
                                item.X,
                                item.Y - 1,
                                item.Z,
                                -1,
                                num7,
                                isIncendiary,
                                list2,
                                processed
                            );
                            TryAddPoint(
                                item.X,
                                item.Y + 1,
                                item.Z,
                                -1,
                                num7,
                                isIncendiary,
                                list2,
                                processed
                            );
                            TryAddPoint(
                                item.X,
                                item.Y,
                                item.Z - 1,
                                2,
                                num7,
                                isIncendiary,
                                list3,
                                processed
                            );
                            TryAddPoint(
                                item.X,
                                item.Y,
                                item.Z + 1,
                                2,
                                num7,
                                isIncendiary,
                                list3,
                                processed
                            );
                        }
                        else {
                            TryAddPoint(
                                item.X - 1,
                                item.Y,
                                item.Z,
                                0,
                                num7,
                                isIncendiary,
                                list3,
                                processed
                            );
                            TryAddPoint(
                                item.X + 1,
                                item.Y,
                                item.Z,
                                0,
                                num7,
                                isIncendiary,
                                list3,
                                processed
                            );
                            TryAddPoint(
                                item.X,
                                item.Y - 1,
                                item.Z,
                                1,
                                num7,
                                isIncendiary,
                                list3,
                                processed
                            );
                            TryAddPoint(
                                item.X,
                                item.Y + 1,
                                item.Z,
                                1,
                                num7,
                                isIncendiary,
                                list3,
                                processed
                            );
                            TryAddPoint(
                                item.X,
                                item.Y,
                                item.Z - 1,
                                2,
                                num7,
                                isIncendiary,
                                list3,
                                processed
                            );
                            TryAddPoint(
                                item.X,
                                item.Y,
                                item.Z + 1,
                                2,
                                num7,
                                isIncendiary,
                                list3,
                                processed
                            );
                        }
                    }
                }
                List<ProcessPoint> list4 = list;
                list4.Clear();
                list = list2;
                list2 = list3;
                list3 = list4;
            }
        }

        public void TryAddPoint(int x,
            int y,
            int z,
            int axis,
            float currentPressure,
            bool isIncendiary,
            List<ProcessPoint> toProcess,
            SparseSpatialArray<bool> processed) {
            if (m_dryRun) {
                if (m_dryRunExhausted || ++m_dryRunPoints > m_dryRunLimit) {
                    m_dryRunExhausted = true;
                    return;
                }
            }
            else if (!m_isAuthority) {
                return;
            }
            if (processed.Get(x, y, z)) {
                return;
            }
            int cellValue;
            if (m_dryRun) {
                if (!TryReadDryRunCell(x, y, z, out cellValue)) {
                    return;
                }
            }
            else {
                cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
            }
            int num = Terrain.ExtractContents(cellValue);
            if (num != 0) {
                int explosionPower = (int)(MathUtils.Hash((uint)(x + 913 * y + 217546 * z)) % 100u);
                float num3 = MathUtils.Lerp(1f, 2f, explosionPower / 100f);
                if (explosionPower % 8 == 0) {
                    num3 *= 3f;
                }
                Block block = BlocksManager.Blocks[num];
                float num4 = m_pressureByPoint.Get(x - 1, y, z)
                    + m_pressureByPoint.Get(x + 1, y, z)
                    + m_pressureByPoint.Get(x, y - 1, z)
                    + m_pressureByPoint.Get(x, y + 1, z)
                    + m_pressureByPoint.Get(x, y, z - 1)
                    + m_pressureByPoint.Get(x, y, z + 1);
                float num5 = MathUtils.Max(block.GetExplosionResilience(cellValue) * num3, 1f);
                float num6 = num4 / num5;
                if (num6 > 1f && m_dryRun) {
                    m_dryRunCells[new Point3(x, y, z)] = 0;
                }
                else if (num6 > 1f) {
                    int newValue = Terrain.MakeBlockValue(0);
                    m_subsystemTerrain.DestroyCell(
                        0,
                        x,
                        y,
                        z,
                        newValue,
                        true,
                        true
                    );
                    bool flag = false;
                    float probability = num6 > 5f ? 0.95f : 0.75f;
                    if (m_random.Bool(probability)) {
                        flag = TryExplodeBlock(x, y, z, cellValue);
                    }
                    if (!flag) {
                        CalculateImpulseAndDamage(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f), 60f, 2f * num4, out Vector3 impulse, out float _);
                        bool flag2 = false;
                        List<BlockDropValue> list = new();
                        block.GetDropValues(m_subsystemTerrain, cellValue, newValue, 0, list, out bool _);
                        ModsManager.HookAction(
                            "OnBlockExploded",
                            loader => {
                                loader.OnBlockExploded(m_subsystemTerrain, x, y, z, cellValue);
                                return false;
                            }
                        );
                        if (list.Count == 0) {
                            list.Add(new BlockDropValue { Value = cellValue, Count = 1 });
                            flag2 = true;
                        }
                        foreach (BlockDropValue item in list) {
                            int num7 = Terrain.ExtractContents(item.Value);
                            Block block2 = BlocksManager.Blocks[num7];
                            if (block2 is FluidBlock) {
                                continue;
                            }
                            float num8 = m_projectilesCount < 80 || block2.ExplosionKeepsPickables ? 1f :
                                m_projectilesCount < 100 ? 0.25f :
                                m_projectilesCount >= 120 ? 1f / 64f : 0.0625f;
                            if (!(m_random.Float(0f, 1f) < num8)) {
                                continue;
                            }
                            Vector3 velocity = impulse + m_random.Vector3(0.05f * impulse.Length());
                            if (m_projectilesCount >= 1) {
                                velocity *= m_random.Float(0.5f, 1f);
                                velocity += m_random.Vector3(0.2f * velocity.Length());
                                if (velocity.LengthSquared() > 8100f) {
                                    velocity *= 90f / velocity.Length();
                                }
                            }
                            float num9 = flag2 ? 0f :
                                block2.ExplosionKeepsPickables ? 1f : MathUtils.Lerp(1f, 0f, m_projectilesCount / 25f);
                            Projectile projectile = m_subsystemProjectiles.AddProjectile(
                                item.Value,
                                new Vector3(x + 0.5f, y + 0.5f, z + 0.5f),
                                velocity,
                                m_random.Vector3(0f, 20f),
                                null
                            );
                            projectile.ProjectileStoppedAction = !(m_random.Float(0f, 1f) < num9)
                                ? ProjectileStoppedAction.Disappear
                                : ProjectileStoppedAction.TurnIntoPickable;
                            if (m_random.Float(0f, 1f) < 0.5f
                                && m_projectilesCount < 70) {
                                float num10 = num4 > 60f ? m_random.Float(3f, 7f) : m_random.Float(1f, 3f);
                                if (isIncendiary) {
                                    num10 += 10f;
                                }
                                m_subsystemProjectiles.AddTrail(
                                    projectile,
                                    Vector3.Zero,
                                    new SmokeTrailParticleSystem(
                                        15,
                                        m_random.Float(0.75f, 1.5f),
                                        num10,
                                        isIncendiary ? new Color(255, 140, 192) : Color.White
                                    )
                                );
                                projectile.IsIncendiary = isIncendiary;
                            }
                            m_generatedProjectiles.Add(projectile, true);
                            m_projectilesCount++;
                        }
                    }
                }
                else {
                    m_surroundingPressureByPoint.Set(x, y, z, new SurroundingPressurePoint { Pressure = num4, IsIncendiary = isIncendiary });
                    if (block.IsCollidable_(cellValue)) {
                        return;
                    }
                }
            }
            toProcess.Add(new ProcessPoint { X = x, Y = y, Z = z, Axis = axis });
            processed.Set(x, y, z, true);
        }

        public virtual void ApplyBodiesShaking(Vector3 center, float pressure) {
            foreach (ComponentBody body in m_subsystemBodies.Bodies) {
                if (!body.ForwardsImpulses) {
                    body.UnderExplosionStart(center, pressure);
                }
            }
        }

        public virtual void PostprocessExplosions(bool playExplosionSound) {
            if (!m_isAuthority) {
                return;
            }
            bool capture = m_networkEvents?.IsCapturing == true && m_batch.Sources.Count > 0;
            int cloudCells = 0;
            Point3 point = Point3.Zero;
            float num = float.MaxValue;
            float pressure = 0f;
            foreach (KeyValuePair<Point3, float> item in m_pressureByPoint.NonDefaultEntries()) {
                pressure += item.Value;
                float num3 = m_subsystemAudio.CalculateListenerDistance(new Vector3(item.Key));
                if (num3 < num) {
                    num = num3;
                    point = item.Key;
                }
                float strength = CalculateCellStrength(item.Value, pressure, m_random);
                if (strength > 0.1f) {
                    m_explosionParticleSystem.SetExplosionCell(item.Key, strength);
                    if (capture) {
                        Point3 offset = item.Key - m_batchCenter;
                        m_batch.CloudMin = cloudCells == 0 ? offset : Point3.Min(m_batch.CloudMin, offset);
                        m_batch.CloudMax = cloudCells == 0 ? offset : Point3.Max(m_batch.CloudMax, offset);
                        cloudCells++;
                    }
                }
            }
            ModsManager.HookAction(
                "CalculateExplosionPower",
                loader => {
                    loader.CalculateExplosionPower(this, ref pressure);
                    return false;
                }
            );
            foreach (KeyValuePair<Point3, SurroundingPressurePoint> item2 in m_surroundingPressureByPoint.NonDefaultEntries()) {
                int cellValue = m_subsystemTerrain.Terrain.GetCellValue(item2.Key.X, item2.Key.Y, item2.Key.Z);
                int num6 = Terrain.ExtractContents(cellValue);
                SubsystemBlockBehavior[] blockBehaviors = m_subsystemBlockBehaviors.GetBlockBehaviors(Terrain.ExtractContents(cellValue));
                if (blockBehaviors.Length != 0) {
                    for (int i = 0; i < blockBehaviors.Length; i++) {
                        blockBehaviors[i].OnExplosion(cellValue, item2.Key.X, item2.Key.Y, item2.Key.Z, item2.Value.Pressure);
                    }
                }
                float probability = item2.Value.IsIncendiary ? 0.5f : 0.2f;
                Block block = BlocksManager.Blocks[num6];
                if (block.GetFireDuration(cellValue) > 0f
                    && item2.Value.Pressure / block.GetExplosionResilience(cellValue) > 0.2f
                    && m_random.Bool(probability)) {
                    m_subsystemFireBlockBehavior.SetCellOnFire(item2.Key.X, item2.Key.Y, item2.Key.Z, item2.Value.IsIncendiary ? 1f : 0.3f);
                }
            }
            foreach (ComponentBody body in m_subsystemBodies.Bodies) {
                CalculateImpulseAndDamage(body, null, out Vector3 impulse, out float damage);
                body.UnderExplosion(impulse, damage);
            }
            foreach (Pickable pickable in m_subsystemPickables.Pickables) {
                //Block block2 = BlocksManager.Blocks[Terrain.ExtractContents(pickable.Value)];
                CalculateImpulseAndDamage(
                    pickable.Position + new Vector3(0f, 0.5f, 0f),
                    pickable.ExplosionMass,
                    null,
                    out Vector3 impulse2,
                    out float damage2
                );
                pickable.Project = Project;
                pickable.UnderExplosion(impulse2, damage2);
            }
            foreach (Projectile projectile2 in m_subsystemProjectiles.Projectiles) {
                if (!m_generatedProjectiles.ContainsKey(projectile2)) {
                    CalculateImpulseAndDamage(
                        projectile2.Position + new Vector3(0f, 0.5f, 0f),
                        projectile2.ExplosionMass,
                        null,
                        out Vector3 impulse3,
                        out float damage3
                    );
                    projectile2.UnderExplosion(impulse3, damage3);
                }
            }
            Vector3 position = new(point.X, point.Y, point.Z);
            int level = GetExplosionSoundLevel(pressure);
            float pitch = 0f;
            if (level > 0) {
                if (playExplosionSound) {
                    pitch = m_random.Float(-0.1f, 0.1f);
                    // 爆炸消息本身携带声音，避免再以通用音效重复下发。
                    using (m_networkEvents?.LocalOnly() ?? default) {
                        m_subsystemAudio.PlaySound(
                            GetExplosionSoundName(level),
                            1f,
                            pitch,
                            position,
                            GetExplosionSoundMinDistance(level),
                            m_subsystemAudio.CalculateDelay(num)
                        );
                    }
                }
                m_subsystemNoise.MakeNoise(position, 1f, GetExplosionNoiseRange(level));
            }
            m_recipients.Clear();
            if (capture && ExplosionMessage.IsSendableCenter(m_batchCenter)) {
                m_batch.Center = m_batchCenter;
                m_batch.CloudCells = Math.Min(cloudCells, MaxCloudCells);
                m_batch.SoundLevel = playExplosionSound ? level : 0;
                m_batch.Pitch = pitch;
                float range = m_batch.SoundLevel > 0 ? EffectRanges.Explosion(1f, GetExplosionSoundMinDistance(level)) : 64f;
                m_networkEvents.SendExplosion(m_batch, new Vector3(m_batchCenter) + new Vector3(0.5f), range, m_recipients);
            }
            m_batch.Reset();
            ForwardShaking(m_subsystemBodies.Bodies, m_batchCenter, m_shakeSources, m_recipients, OwnerOfBody);
        }

        internal static int GetExplosionSoundLevel(float pressure) {
            for (int level = ExplosionSoundsCount; level > 0; level--) {
                if (pressure > m_explosionSoundPressures[level]) {
                    return level;
                }
            }
            return 0;
        }

        public static string GetExplosionSoundName(int level) => s_soundNames[level];

        public static float GetExplosionSoundMinDistance(int level) => s_soundDistances[level];

        public static float GetExplosionNoiseRange(int level) => s_noiseRanges[level];

        internal static float CalculateShakingStrength(float distance, float pressure) {
            if (!(pressure > 0f)) {
                return 0f;
            }
            float reach = 2f * MathF.Pow(pressure, 0.33f);
            return 4f * MathF.Sqrt(pressure) / (MathUtils.Sqr(distance / reach) + 1f);
        }

        internal static float CalculateShakingStrength(Vector3 position, Point3 center, IList<ExplosionSource> sources) {
            float strength = 0f;
            for (int i = 0; i < sources.Count; i++) {
                Vector3 source = new Vector3(center + sources[i].Offset) + new Vector3(0.5f);
                strength += CalculateShakingStrength(Vector3.Distance(position, source), sources[i].Strength);
            }
            return strength;
        }

        static NetworkClient OwnerOfBody(ComponentBody body) => body.Entity.FindComponent<ComponentPlayer>()?.PlayerData?.Owner;

        internal static void ForwardShaking(
            IEnumerable<ComponentBody> bodies,
            Point3 center,
            IList<ExplosionSource> sources,
            ICollection<NetworkClient> recipients,
            Func<ComponentBody, NetworkClient> ownerOf
        ) {
            foreach (ComponentBody body in bodies) {
                if (body.ForwardsImpulses) {
                    NetworkClient owner = ownerOf(body);
                    // 已收到爆炸消息的玩家本地重建震动，其他玩家仍由房主转发。
                    if (owner == null || !recipients.Contains(owner)) {
                        body.ApplyShaking(CalculateShakingStrength(body.Position, center, sources));
                    }
                }
            }
        }

        void IExplosionSink.Show(ExplosionMessage message) => ShowExplosion(message);

        internal void ShowExplosion(ExplosionMessage message) {
            Vector3 position = new(message.Center);
            float distance = m_subsystemAudio.CalculateListenerDistance(position);
            ShowingServerBatch?.Invoke(message);
            CalculateCloud(message);
            foreach (RankedCell ranked in m_rankedCloud) {
                Point3 point = ranked.Key.Key;
                m_explosionParticleSystem.SetExplosionCell(point, ranked.Key.Value);
                Vector3 candidate = new(point);
                float candidateDistance = m_subsystemAudio.CalculateListenerDistance(candidate);
                if (candidateDistance < distance) {
                    position = candidate;
                    distance = candidateDistance;
                }
            }
            m_rankedCloud.Clear();
            foreach (ComponentBody body in m_subsystemBodies.Bodies) {
                body.ApplyShaking(MathF.Min(100f, CalculateShakingStrength(body.Position, message.Center, message.Sources)));
            }
            if (message.SoundLevel > 0) {
                m_subsystemAudio.PlaySound(
                    GetExplosionSoundName(message.SoundLevel),
                    1f,
                    message.Pitch,
                    position,
                    GetExplosionSoundMinDistance(message.SoundLevel),
                    m_subsystemAudio.CalculateDelay(distance)
                );
            }
        }

        bool TryReadDryRunCell(int x, int y, int z, out int value) {
            if (m_dryRunCells.TryGetValue(new Point3(x, y, z), out value)) {
                return true;
            }
            TerrainChunk chunk = m_subsystemTerrain.Terrain.GetChunkAtCell(x, z);
            if (chunk == null || chunk.State < TerrainChunkState.InvalidLight) {
                value = 0;
                return false;
            }
            value = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
            return true;
        }

        void SimulateDryRun(ExplosionMessage message) {
            double now = DryRunClock?.Invoke() ?? Time.RealTime;
            m_dryRunLimit = (int)Math.Min(Math.Floor(m_dryRunBudget.Available(now)), 100000);
            m_dryRunPoints = 0;
            m_dryRunExhausted = false;
            Point3 center = message.Center;
            m_pressureByPoint = new SparseSpatialArray<float>(center.X, center.Y, center.Z, 0f);
            m_surroundingPressureByPoint = new SparseSpatialArray<SurroundingPressurePoint>(center.X, center.Y, center.Z, default);
            m_dryRun = true;
            try {
                int index = 0;
                foreach (ExplosionSource source in message.Sources) {
                    if (m_dryRunExhausted) {
                        break;
                    }
                    Point3 point = center + source.Offset;
                    for (int i = 0; i < ExplosionMessage.SourceCellsCount; i++) {
                        int value = message.SourceCells[index++];
                        m_dryRunCells[point + ExplosionMessage.GetSourceCellOffset(i)] = ComponentInventoryBase.IsValidNetworkValue(value) ? value : 0;
                    }
                    SimulateExplosion(point.X, point.Y, point.Z, source.Strength, false);
                }
            }
            finally {
                m_dryRun = false;
                m_dryRunCells.Clear();
                m_dryRunBudget.Spend(Math.Min(m_dryRunLimit, m_dryRunPoints));
            }
        }

        internal void CalculateCloud(ExplosionMessage message) {
            m_rankedCloud.Clear();
            try {
                SimulateDryRun(message);
                if (!m_dryRunExhausted) {
                    float total = 0f;
                    foreach (KeyValuePair<Point3, float> entry in m_pressureByPoint.NonDefaultEntries()) {
                        total += entry.Value;
                        float strength = CalculateCellStrength(entry.Value, total, m_random);
                        if (strength > 0.1f && message.IsInCloudBox(entry.Key - message.Center)) {
                            m_rankedCloud.Add(new RankedCell(new(entry.Key, strength), entry.Value));
                        }
                    }
                }
            }
            finally {
                if (!ShowExplosionPressure) {
                    m_pressureByPoint = null;
                    m_surroundingPressureByPoint = null;
                }
            }
            LastDryRunCloudCells = m_rankedCloud.Count;
            LastServerCloudCells = message.CloudCells;
            int limit = (int)(message.CloudCells * 1.25f);
            if (m_rankedCloud.Count > limit) {
                KeepStrongestCells(limit);
            }
            else if (m_rankedCloud.Count < message.CloudCells * 0.25f || m_dryRunExhausted) {
                AddFallbackCloud(message);
            }
            KeepStrongestCells(MaxCloudCells);
            LastCloudCells = m_rankedCloud.Count;
        }

        internal static float CalculateCellStrength(float pressure, float total, Random random) =>
            MathUtils.Saturate(pressure / 15f - 0.001f * MathF.Pow(total, 0.5f)) * random.Float(0.2f, 1f);

        internal static int CompareCloudCells(RankedCell leftCell, RankedCell rightCell) {
            // 先按压力，再按粒子强度排序，保持 NaN 和正负零的比较规则。
            if (leftCell.Value != rightCell.Value) {
                return rightCell.Value.CompareTo(leftCell.Value);
            }
            return rightCell.Key.Value.CompareTo(leftCell.Key.Value);
        }

        void KeepStrongestCells(int count) {
            if (m_rankedCloud.Count > count) {
                m_rankedCloud.Sort(CompareCloudCells);
                m_rankedCloud.RemoveRange(count, m_rankedCloud.Count - count);
            }
        }

        internal static int FallbackIndex(Point3 point) {
            int x = point.X + FallbackReach;
            int y = point.Y + FallbackReach;
            int z = point.Z + FallbackReach;
            if ((uint)x >= FallbackSize || (uint)y >= FallbackSize || (uint)z >= FallbackSize) {
                return -1;
            }
            return x + FallbackSize * (y + FallbackSize * z);
        }

        void AddFallbackCloud(ExplosionMessage message) {
            Array.Clear(m_fallbackUsed);
            foreach (RankedCell ranked in m_rankedCloud) {
                int index = FallbackIndex(ranked.Key.Key - message.Center);
                if (index >= 0) {
                    m_fallbackUsed[index] = true;
                }
            }
            foreach (ExplosionSource source in message.Sources) {
                float radius = MathUtils.Clamp(MathF.Pow(source.Strength, 1f / 3f), 1f, 6f);
                int reach = (int)radius;
                for (int z = -reach; z <= reach; z++) {
                    for (int y = -reach; y <= reach; y++) {
                        for (int x = -reach; x <= reach; x++) {
                            float distance = MathF.Sqrt(x * x + y * y + z * z);
                            if (distance > radius) {
                                continue;
                            }
                            Point3 point = source.Offset + new Point3(x, y, z);
                            int index = FallbackIndex(point);
                            if (index >= 0 && !m_fallbackUsed[index] && message.IsInCloudBox(point)) {
                                m_fallbackUsed[index] = true;
                                float strength = 1f + distance / radius * -0.8f;
                                m_rankedCloud.Add(new RankedCell(new(message.Center + point, strength), 0f));
                            }
                        }
                    }
                }
            }
        }

        public virtual void CalculateImpulseAndDamage(ComponentBody componentBody, float? obstaclePressure, out Vector3 impulse, out float damage) {
            CalculateImpulseAndDamage(
                0.5f * (componentBody.BoundingBox.Min + componentBody.BoundingBox.Max),
                componentBody.Mass,
                obstaclePressure,
                out impulse,
                out damage
            );
        }

        public virtual void CalculateImpulseAndDamage(Vector3 position, float mass, float? obstaclePressure, out Vector3 impulse, out float damage) {
            Point3 point = Terrain.ToCell(position);
            obstaclePressure ??= m_pressureByPoint.Get(point.X, point.Y, point.Z);
            float num = 0f;
            Vector3 zero = Vector3.Zero;
            for (int i = -1; i <= 1; i++) {
                for (int j = -1; j <= 1; j++) {
                    for (int k = -1; k <= 1; k++) {
                        int pressure = point.X + i;
                        int num3 = point.Y + j;
                        int num4 = point.Z + k;
                        float num5 = m_subsystemTerrain.Terrain.GetCellContents(pressure, num3, num4) != 0
                            ? obstaclePressure.Value
                            : m_pressureByPoint.Get(pressure, num3, num4);
                        if (i != 0
                            || j != 0
                            || k != 0) {
                            zero += num5 * Vector3.Normalize(new Vector3(point.X - pressure, point.Y - num3, point.Z - num4));
                        }
                        num += num5;
                    }
                }
            }
            float num6 = MathUtils.Max(MathF.Pow(mass, 0.5f), 1f);
            impulse = 5.5555553f * Vector3.Normalize(zero) * MathF.Sqrt(zero.Length()) / num6;
            damage = 2.59259248f * MathF.Sqrt(num) / num6;
        }
    }
}
