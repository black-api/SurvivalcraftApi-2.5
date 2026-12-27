using Engine;
using Engine.Graphics;
using Engine.Serialization;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game {
    public class SubsystemPickables : Subsystem, IDrawable, IUpdateable {
        [Flags]
        internal enum PickableSimulation {
            Motion = 0,
            Collection = 1,
            Removal = 2,
            Expiry = 4,
            HitBehaviors = 8,
            Burning = 16,
            All = Collection | Removal | Expiry | HitBehaviors | Burning
        }

        public bool IsNetworkClient { get; private set; }

        internal static PickableSimulation GetSimulation(bool isNetworkClient) =>
            isNetworkClient ? PickableSimulation.Motion : PickableSimulation.All;

        internal PickableSimulation Simulation => GetSimulation(IsNetworkClient);

        public SubsystemAudio m_subsystemAudio;

        public SubsystemPlayers m_subsystemPlayers;

        public SubsystemTerrain m_subsystemTerrain;

        public SubsystemSky m_subsystemSky;

        public SubsystemTime m_subsystemTime;

        public SubsystemGameInfo m_subsystemGameInfo;

        public SubsystemParticles m_subsystemParticles;

        public SubsystemExplosions m_subsystemExplosions;

        public SubsystemBlockBehaviors m_subsystemBlockBehaviors;

        public SubsystemFireBlockBehavior m_subsystemFireBlockBehavior;

        public SubsystemFluidBlockBehavior m_subsystemFluidBlockBehavior;

        [Obsolete("该字段已弃用，掉落物被玩家的拾取逻辑被转移到ComponentPickableGathererPlayer中")]
        public List<ComponentPlayer> m_tmpPlayers = [];

        public List<Pickable> m_pickables = [];

        public List<Pickable> m_pickablesToRemove = [];

        /// <summary>掉落物方块绘制容量需求账本（增删自报，绘制前据此预扩容共享批次）。</summary>
        readonly BlockDrawDemandLedger m_blockDemandLedger = new();

        public PrimitivesRenderer3D m_primitivesRenderer = new();

        public Random m_random = new();

        public DrawBlockEnvironmentData m_drawBlockEnvironmentData = new();

        public static int[] m_drawOrders = [10];
        /// <summary>
        /// 单帧允许掉落物播放音效的最大次数（水花/燃烧等同质音效风暴限流）。
        /// </summary>
        public static int MaxSoundPlayInOneFrame = 10;

        int m_soundPlaysInFrame;

        /// <summary>
        /// 带每帧次数上限的音效播放；超限直接丢弃，防止大量掉落物同步入水时音效风暴拖垮 Update。
        /// </summary>
        public void PlayRandomSound(string directory, float volume, float pitch, Vector3 position, float minDistance, bool autoDelay) {
            if (m_soundPlaysInFrame >= MaxSoundPlayInOneFrame) {
                return;
            }
            m_soundPlaysInFrame++;
            m_subsystemAudio.PlayRandomSound(directory, volume, pitch, position, minDistance, autoDelay);
        }

        public ReadOnlyList<Pickable> Pickables {
            get {
                lock (m_lock) {
                    return new ReadOnlyList<Pickable>(m_pickables);
                }
            }
        }

        public int[] DrawOrders => m_drawOrders;

        public virtual Action<Pickable> PickableAdded { get; set; }
        public virtual Action<Pickable> PickableRemoved { get; set; }
        public UpdateOrder UpdateOrder => UpdateOrder.Default;

        readonly Lock m_lock = new();

        // 旧版模组可重写五参数、带 owner 或泛型的 AddPickable。通过原虚方法链传递一次淡入请求。
        [ThreadStatic]
        static SubsystemPickables s_fadeRequest;

        internal static bool CanCollect(float health, PlayerData playerData) =>
            health > 0f && (playerData.IsLocal || playerData.Owner is { IsFrozen: false });

        internal static void RecordCollected(Pickable pickable, ComponentPlayer componentPlayer) {
            pickable.RemovalReason = PickableRemoveReason.Collected;
            pickable.Collector ??= componentPlayer;
            pickable.ToRemove = true;
        }

        public static bool PlaysCollectedSound(int value, PickableRemoveReason reason) =>
            reason == PickableRemoveReason.Collected && Terrain.ExtractContents(value) != ExperienceBlock.Index;

        internal static bool PlaysCollectedSound(int value, byte reason) => PlaysCollectedSound(value, (PickableRemoveReason)reason);

        internal void PlayCollectedSound(Vector3 position) {
            // 远端根据移除消息播放，不能同时经音效消息转发。
            using SubsystemNetworkEvents.Scope scope = m_subsystemAudio.NetworkEvents?.LocalOnly() ?? default;
            m_subsystemAudio.PlaySound("Audio/PickableCollected", 0.7f, -0.4f, position, 2f, false);
        }

        void CheckNetworkClient() {
            if (!IsNetworkClient) {
                throw new InvalidOperationException("Network pickables exist only on a network client.");
            }
        }

        internal static Pickable CreateNetworkPickable(PickableAddEntry entry) => new() {
            Value = entry.Value,
            Count = entry.Count,
            Position = entry.Position,
            Velocity = entry.Velocity,
            CreationTime = entry.CreationTime,
            StuckMatrix = entry.StuckMatrix,
            FlyToPosition = entry.FlyToPosition
        };

        internal Pickable AddNetworkPickable(PickableAddEntry entry) {
            CheckNetworkClient();
            Pickable pickable = CreateNetworkPickable(entry);
            pickable.Project = Project;
            InitializePickableData(pickable);
            pickable.FadeStartTime = entry.FadeIn ? m_subsystemTime.GameTime : double.MinValue;
            // 客户端按服务端发来的数据创建镜像，不能重新计算出生时间或触发本地掉落逻辑。
            RegisterPickable(pickable);
            return pickable;
        }

        internal void UpdateNetworkPickable(Pickable item, PickableUpdateEntry entry) {
            CheckNetworkClient();
            lock (m_lock) {
                ApplyNetworkUpdate(item, entry);
            }
        }

        internal static void ApplyNetworkUpdate(Pickable item, PickableUpdateEntry entry) {
            PickableUpdateMask mask = (PickableUpdateMask)entry.Mask;
            if ((mask & PickableUpdateMask.StuckCleared) != 0) {
                item.StuckMatrix = null;
            }
            if ((mask & PickableUpdateMask.Position) != 0) {
                item.Position = entry.Position;
            }
            if ((mask & PickableUpdateMask.Velocity) != 0) {
                item.Velocity = entry.Velocity;
            }
            if ((mask & PickableUpdateMask.Count) != 0) {
                item.Count = entry.Count;
            }
            if ((mask & PickableUpdateMask.FlyToSet) != 0) {
                item.FlyToPosition = entry.FlyTarget;
            }
            else if ((mask & PickableUpdateMask.FlyToCleared) != 0) {
                item.FlyToPosition = null;
                item.FlyToGatherer = null;
            }
        }

        internal void RemoveNetworkPickable(Pickable item, byte reason) {
            CheckNetworkClient();
            lock (m_lock) {
                if (item == null || !m_pickables.Remove(item)) {
                    return;
                }
                item.RemovalReason = (PickableRemoveReason)reason;
                item.ToRemove = true;
                m_blockDemandLedger.Book(BlocksManager.GetBlockDrawDemand(item.Value, m_subsystemTerrain), -1);
            }
            if (PlaysCollectedSound(item.Value, reason)) {
                PlayCollectedSound(item.Position);
            }
            PickableRemoved?.Invoke(item);
        }

        void InitializePickableData(Pickable pickable) {
            pickable.InitializeData(
                () => m_subsystemTerrain.Terrain,
                () => m_drawBlockEnvironmentData,
                DefaultCalcVisibilityRange,
                () => m_subsystemSky.CalculateFog,
                () => m_primitivesRenderer
            );
        }

        void RegisterPickable(Pickable pickable) {
            lock (m_lock) {
                m_blockDemandLedger.Book(BlocksManager.GetBlockDrawDemand(pickable.Value, m_subsystemTerrain), 1);
                m_pickables.Add(pickable);
            }
            PickableAdded?.Invoke(pickable);
        }

        public virtual Pickable AddPickable(Pickable pickable) {
            if (IsNetworkClient || pickable == null) {
                return null;
            }
            //如果掉落物创建时间没有初始化，就初始化一下
            if (pickable.CreationTime == 0) {
                pickable.CreationTime = m_subsystemGameInfo.TotalElapsedGameTime;
            }
            ModsManager.HookAction(
                "OnPickableAdded",
                loader => {
                    loader.OnPickableAdded(this, ref pickable, null);
                    return false;
                }
            );
            RegisterPickable(pickable);
            return pickable;
        }

        public virtual Pickable AddPickable(int value, int count, Vector3 position, Vector3? velocity, Matrix? stuckMatrix) =>
            AddPickable(value, count, position, velocity, stuckMatrix, null);

        public virtual Pickable AddPickable(int value, int count, Vector3 position, Vector3? velocity, Matrix? stuckMatrix, Entity owner) =>
            AddPickable<Pickable>(value, count, position, velocity, stuckMatrix, owner);

        public virtual Pickable AddPickable(int value, int count, Vector3 position, Vector3? velocity, Matrix? stuckMatrix, bool fadeIn) =>
            AddPickable(value, count, position, velocity, stuckMatrix, null, fadeIn);

        public virtual Pickable AddPickable(int value,
            int count,
            Vector3 position,
            Vector3? velocity,
            Matrix? stuckMatrix,
            Entity owner,
            bool fadeIn) {
            if (IsNetworkClient) {
                return null;
            }
            SubsystemPickables previous = s_fadeRequest;
            try {
                s_fadeRequest = fadeIn ? this : null;
                return owner == null
                    ? AddPickable(value, count, position, velocity, stuckMatrix)
                    : AddPickable(value, count, position, velocity, stuckMatrix, owner);
            }
            finally {
                s_fadeRequest = previous;
            }
        }

        public virtual Pickable CreatePickable(int value, int count, Vector3 position, Vector3? velocity, Matrix? stuckMatrix, Entity owner) =>
            CreatePickable<Pickable>(value, count, position, velocity, stuckMatrix, owner);

        public virtual T CreatePickable<T>(int value, int count, Vector3 position, Vector3? velocity, Matrix? stuckMatrix, Entity owner)
            where T : Pickable, new() {
            try {
                T pickable = new();
                InitializePickableData(pickable);
                pickable.Initialize(value, count, position, velocity, stuckMatrix, owner);
                pickable.CreationTime = m_subsystemGameInfo.TotalElapsedGameTime;
                return pickable;
            }
            catch (Exception e) {
                Log.Error($"Pickable create error: {e}");
                return null;
            }
        }

        public virtual T AddPickable<T>(int value, int count, Vector3 position, Vector3? velocity, Matrix? stuckMatrix, Entity owner)
            where T : Pickable, new() {
            if (IsNetworkClient) {
                return null;
            }
            try {
                // 在创建和钩子回调前消费，避免嵌套生成的掉落物继承淡入。
                bool fadeIn = ReferenceEquals(s_fadeRequest, this);
                if (fadeIn) {
                    s_fadeRequest = null;
                }
                Pickable pickable = fadeIn && typeof(T) == typeof(Pickable)
                    ? CreatePickable(value, count, position, velocity, stuckMatrix, owner)
                    : CreatePickable<T>(value, count, position, velocity, stuckMatrix, owner);
                if (fadeIn && pickable != null) {
                    pickable.FadeStartTime = m_subsystemTime.GameTime;
                }
                Pickable pickable2 = AddPickable(pickable);
                return pickable2 as T;
            }
            catch (Exception e) {
                Log.Error($"Pickable add error: {e}");
                return null;
            }
        }

        public virtual void Draw(Camera camera, int drawOrder) {
            double totalElapsedGameTime = m_subsystemGameInfo.TotalElapsedGameTime;
            m_drawBlockEnvironmentData.SubsystemTerrain = m_subsystemTerrain;
            Matrix matrix = Matrix.CreateRotationY((float)MathUtils.Remainder(totalElapsedGameTime, 6.2831854820251465));
            lock (m_lock) {
                // 按账本对方块批次一次性精确预扩容：消除逐块扩容爬坡（DynamicArray 精确扩容下大批量入队是 O(N²) 拷贝）；
                // 与记账同锁（lock 为模组多线程防御，原版无锁），避免读到记账中途的账本
                if (m_blockDemandLedger.Demand.Count > 0) {
                    Texture2D blocksTexture = m_subsystemTerrain.SubsystemAnimatedTextures.AnimatedBlocksTexture;
                    foreach (KeyValuePair<TexturedBatchKey, (int Verts, int Idxs)> entry in m_blockDemandLedger.Demand) {
                        BlocksManager.GetTexturedBatch(m_primitivesRenderer, blocksTexture, entry.Key)
                            .EnsureCapacity(entry.Value.Verts, entry.Value.Idxs);
                    }
                }
                foreach (Pickable pickable in m_pickables) {
                    try {
                        pickable.Project = Project;
                        pickable.Draw(camera, drawOrder, totalElapsedGameTime, matrix);
                    }
                    catch (Exception e) {
                        if (pickable.LogDrawError) {
                            Log.Error($"Pickable draw error: {e}");
                            pickable.LogDrawError = false;
                        }
                    }
                }
            }
            m_primitivesRenderer.Flush(camera.ViewProjectionMatrix);
        }

        public virtual void Update(float dt) {
            m_soundPlaysInFrame = 0;
            lock (m_lock) {
                foreach (Pickable pickable in m_pickables) {
                    if (pickable.ToRemove && (Simulation & PickableSimulation.Removal) != 0) {
                        m_pickablesToRemove.Add(pickable);
                    }
                    else {
                        try {
                            pickable.Project = Project;
                            pickable.Update(dt);
                        }
                        catch (Exception e) {
                            Log.Error($"Pickable update error: {e}");
                            pickable.ToRemove = !IsNetworkClient;
                        }
                    }
                }
                foreach (Pickable item in m_pickablesToRemove) {
                    m_blockDemandLedger.Book(BlocksManager.GetBlockDrawDemand(item.Value, m_subsystemTerrain), -1);
                    m_pickables.Remove(item);
                    PickableRemoved?.Invoke(item);
                }
                m_pickablesToRemove.Clear();
            }
        }

        public override void Load(ValuesDictionary valuesDictionary) {
            m_subsystemAudio = Project.FindSubsystem<SubsystemAudio>(true);
            m_subsystemPlayers = Project.FindSubsystem<SubsystemPlayers>(true);
            m_subsystemTerrain = Project.FindSubsystem<SubsystemTerrain>(true);
            m_subsystemSky = Project.FindSubsystem<SubsystemSky>(true);
            m_subsystemTime = Project.FindSubsystem<SubsystemTime>(true);
            m_subsystemGameInfo = Project.FindSubsystem<SubsystemGameInfo>(true);
            m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
            m_subsystemExplosions = Project.FindSubsystem<SubsystemExplosions>(true);
            m_subsystemBlockBehaviors = Project.FindSubsystem<SubsystemBlockBehaviors>(true);
            m_subsystemFireBlockBehavior = Project.FindSubsystem<SubsystemFireBlockBehavior>(true);
            m_subsystemFluidBlockBehavior = Project.FindSubsystem<SubsystemFluidBlockBehavior>(true);
            IsNetworkClient = NetworkManager.Role == NetworkRole.Client;
            if (IsNetworkClient) {
                // 远端世界中的掉落物全部来自复制流，避免与快照中残留的条目重复。
                return;
            }
            foreach (ValuesDictionary item in valuesDictionary.GetValue<ValuesDictionary>("Pickables").Values.Where(v => v is ValuesDictionary)) {
                try {
                    string className = item.GetValue("Class", typeof(Pickable).FullName);
                    Type type = TypeCache.FindType(className, false, true);
#pragma warning disable IL2072
                    if (Activator.CreateInstance(type) is Pickable pickable) {
#pragma warning restore IL2072
                        pickable.Project = Project;
                        InitializePickableData(pickable);
                        pickable.Load(item);
                        ModsManager.HookAction(
                            "OnPickableAdded",
                            loader => {
                                loader.OnPickableAdded(this, ref pickable, item);
                                return false;
                            }
                        );
                        lock (m_lock) {
                            // 存档恢复的实体也要入账：否则其移除时 Book(-1) 会抵掉同键已记账实体的容量。
                            // 家具设计若此时未加载会自报 null（Book 跳过），与其后续移除侧的 null 跳过对称，无漂移。
                            m_blockDemandLedger.Book(BlocksManager.GetBlockDrawDemand(pickable.Value, m_subsystemTerrain), 1);
                            m_pickables.Add(pickable);
                        }
                    }
                }
                catch (Exception ex) {
                    Log.Error("Pickable Loaded Error");
                    Log.Error(ex);
                }
            }
        }

        public override void Save(ValuesDictionary valuesDictionary) {
            ValuesDictionary valuesDictionary2 = new();
            valuesDictionary.SetValue("Pickables", valuesDictionary2);
            int num = 0;
            lock (m_lock) {
                foreach (Pickable pickable in m_pickables) {
                    ValuesDictionary valuesDictionary3 = new();
                    pickable.Save(valuesDictionary3);
                    ModsManager.HookAction(
                        "SavePickable",
                        loader => {
                            loader.SavePickable(this, pickable, ref valuesDictionary3);
                            return false;
                        }
                    );
                    valuesDictionary2.SetValue(num.ToString(), valuesDictionary3);
                    num++;
                }
            }
        }

        public float DefaultCalcVisibilityRange() => Math.Min(m_subsystemSky.VisibilityRange, 48);
    }
}
