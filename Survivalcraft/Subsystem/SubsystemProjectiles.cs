using System.Globalization;
using Engine;
using Engine.Graphics;
using Engine.Serialization;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game {
    public class SubsystemProjectiles : Subsystem, IUpdateable, IDrawable {
        public SubsystemAudio m_subsystemAudio;

        public SubsystemSoundMaterials m_subsystemSoundMaterials;

        public SubsystemParticles m_subsystemParticles;

        public SubsystemPickables m_subsystemPickables;

        public SubsystemBodies m_subsystemBodies;

        public SubsystemTerrain m_subsystemTerrain;

        public SubsystemSky m_subsystemSky;

        public SubsystemTime m_subsystemTime;

        public SubsystemNoise m_subsystemNoise;

        public SubsystemExplosions m_subsystemExplosions;

        public SubsystemGameInfo m_subsystemGameInfo;

        public SubsystemBlockBehaviors m_subsystemBlockBehaviors;

        public SubsystemFluidBlockBehavior m_subsystemFluidBlockBehavior;

        public SubsystemFireBlockBehavior m_subsystemFireBlockBehavior;

        public List<Projectile> m_projectiles = [];

        public List<Projectile> m_projectilesToRemove = [];

        /// <summary>抛射物方块绘制容量需求账本（增删自报，绘制前据此预扩容共享批次）。</summary>
        readonly BlockDrawDemandLedger m_blockDemandLedger = new();

        public PrimitivesRenderer3D m_primitivesRenderer = new();

        public Random m_random = new();

        public DrawBlockEnvironmentData m_drawBlockEnvironmentData = new();

        public const float BodyInflateAmount = 0.2f;

        public static int[] m_drawOrders = [10];

        public ReadOnlyList<Projectile> Projectiles => new(m_projectiles);

        public int[] DrawOrders => m_drawOrders;

        public virtual Action<Projectile> ProjectileAdded { get; set; }

        public virtual Action<Projectile> ProjectileRemoved { get; set; }

        public UpdateOrder UpdateOrder => UpdateOrder.Default;

        readonly Lock m_lock = new();

        internal const float MaxAge = 40f;
        readonly Dictionary<int, Projectile> m_networkProjectiles = [];
        ComponentBody m_rayOwner;
        Func<ComponentBody, float, bool> m_rayFilter;

        public bool IsNetworkClient { get; private set; }
        internal SubsystemNetworkEvents ProjectileEvents { get; private set; }
        internal Func<int, ComponentBody> NetworkBodyOfNetId { get; set; }
        internal Func<float> NetworkRoundTrip { get; set; } = () => NetworkManager.Client?.InterpolationDelay ?? 0f;

        internal static float GetNetworkBodyHitPause(float roundTrip) =>
            roundTrip > 0f && float.IsFinite(roundTrip) ? Math.Clamp(roundTrip + 0.1f, 0.15f, 1f) : 0.15f;

        internal static void IntegrateMotion(Projectile projectile, Vector3 newPosition, float blockDamping, float dt) {
            float friction = MathF.Pow(projectile.IsInFluid ? projectile.DampingInFluid : blockDamping, dt);
            projectile.Velocity.Y -= projectile.Gravity * dt;
            projectile.Velocity *= friction;
            projectile.AngularVelocity *= friction;
            projectile.Position = newPosition;
            projectile.Rotation += projectile.AngularVelocity * dt;
        }

        internal void AddNetworkProjectile(ProjectileAddEntry entry) {
            if (!IsNetworkClient) {
                throw new InvalidOperationException("Cannot mirror a projectile on the authority.");
            }
            Vector3 axis = new(entry.Rotation.X, entry.Rotation.Y, entry.Rotation.Z);
            float length = axis.Length();
            // Avoid AddProjectile here: firing hooks, player stats and hits belong to the host.
            Projectile projectile = new() {
                Project = Project,
                Value = entry.Value,
                Position = entry.Position,
                Velocity = entry.Velocity,
                Rotation = length > 0f ? axis * (2f * (float)Math.Atan2(length, entry.Rotation.W) / length) : Vector3.Zero,
                AngularVelocity = entry.AngularVelocity,
                CreationTime = entry.CreationTime,
                OwnerNetId = entry.OwnerNetId,
                IsIncendiary = entry.Incendiary,
                IsInFluid = entry.InWater,
                NetworkLastLocalWater = IsWater(entry.Position),
                TrailOffset = entry.TrailOffset,
                TrailParticleSystem = (ProjectileTrailKind)entry.TrailMode switch {
                    ProjectileTrailKind.Smoke => new SmokeTrailParticleSystem(
                        entry.TrailCount, entry.TrailSize, entry.TrailDuration, entry.TrailColor
                    ),
                    ProjectileTrailKind.Fireworks => new FireworksTrailParticleSystem(),
                    _ => null
                }
            };
            InitializeProjectileData(projectile);
            lock (m_lock) {
                m_networkProjectiles.Add(entry.NetId, projectile);
                m_blockDemandLedger.Book(BlocksManager.GetBlockDrawDemand(projectile.Value, m_subsystemTerrain), 1);
                m_projectiles.Add(projectile);
            }
        }

        internal void UpdateNetworkProjectile(ProjectileUpdateEntry entry) {
            lock (m_lock) {
                if (!m_networkProjectiles.TryGetValue(entry.NetId, out Projectile projectile)) {
                    return;
                }
                ProjectileUpdateMask mask = (ProjectileUpdateMask)entry.Mask;
                if ((mask & ProjectileUpdateMask.Position) != 0) {
                    projectile.Position = entry.Position;
                }
                if ((mask & ProjectileUpdateMask.WaterState) != 0) {
                    projectile.IsInFluid = entry.InWater;
                }
                if ((mask & (ProjectileUpdateMask.Position | ProjectileUpdateMask.WaterState)) != 0) {
                    projectile.NetworkLastLocalWater = IsWater(projectile.Position);
                }
                if ((mask & ProjectileUpdateMask.Velocity) != 0) {
                    projectile.Velocity = entry.Velocity;
                }
                if ((mask & ProjectileUpdateMask.AngularVelocity) != 0) {
                    projectile.AngularVelocity = entry.AngularVelocity;
                }
                projectile.NetworkStopHit = default;
                projectile.NetworkStoppedTime = 0f;
                projectile.NetworkTerrainStop = false;
                projectile.NetworkBodyHitPredicted = false;
                projectile.NetworkBodyHitPauseRemaining = 0f;
                projectile.NetworkUpdatesApplied++;
            }
        }

        internal void RemoveNetworkProjectile(int netId) {
            lock (m_lock) {
                if (!m_networkProjectiles.Remove(netId, out Projectile projectile)) {
                    return;
                }
                if (projectile.TrailParticleSystem != null) {
                    projectile.TrailParticleSystem.IsStopped = true;
                }
                m_blockDemandLedger.Book(BlocksManager.GetBlockDrawDemand(projectile.Value, m_subsystemTerrain), -1);
                m_projectiles.Remove(projectile);
                projectile.OnRemove?.Invoke();
            }
        }

        /// <summary>Look up a mirrored client-side projectile by its replicated NetId.</summary>
        public bool TryGetNetworkProjectile(int netId, out Projectile projectile) {
            lock (m_lock) {
                return m_networkProjectiles.TryGetValue(netId, out projectile);
            }
        }

        bool IsNetworkTerrainStopObstructed(TerrainRaycastResult hit) {
            CellFace face = hit.CellFace;
            Terrain terrain = m_subsystemTerrain.Terrain;
            TerrainChunk chunk = terrain.GetChunkAtCell(face.X, face.Z);
            if (chunk == null || chunk.State <= TerrainChunkState.InvalidContents4) {
                return true;
            }
            int value = terrain.GetCellValue(face.X, face.Y, face.Z);
            int contents = Terrain.ExtractContents(value);
            if (contents == 0 || !BlocksManager.Blocks[contents].IsCollidable_(value)) {
                return false;
            }
            Ray3 ray = hit.Ray;
            ray.Position -= new Vector3(face.Point);
            foreach (BoundingBox box in BlocksManager.Blocks[contents].GetCustomCollisionBoxes(m_subsystemTerrain, value)) {
                if (ray.Intersection(box) <= hit.Distance) {
                    return true;
                }
            }
            return false;
        }

        bool PredictNetworkHit(Projectile projectile, Block block, Vector3 delta, float dt, float hitPause) {
            float distance = delta.Length();
            if (distance <= 0f) {
                return false;
            }
            Vector3 start = projectile.Position + delta * (1f / distance) * block.ProjectileTipOffset;
            Vector3 end = start + delta;
            BodyRaycastResult? bodyHit = null;
            if (!projectile.NetworkBodyHitPredicted) {
                m_rayOwner = projectile.OwnerNetId == 0 ? null : NetworkBodyOfNetId?.Invoke(projectile.OwnerNetId);
                try {
                    m_rayFilter ??= (body, _) => body != m_rayOwner;
                    bodyHit = m_subsystemBodies.Raycast(start, end, BodyInflateAmount, m_rayFilter);
                }
                finally {
                    m_rayOwner = null;
                }
            }
            TerrainRaycastResult? terrainHit = m_subsystemTerrain.Raycast(
                start,
                end,
                false,
                true,
                static (value, _) => BlocksManager.Blocks[Terrain.ExtractContents(value)].IsCollidable_(value)
            );
            float hitDistance;
            if (bodyHit.HasValue && (!terrainHit.HasValue || bodyHit.Value.Distance < terrainHit.Value.Distance)) {
                projectile.NetworkBodyHitPredicted = true;
                projectile.NetworkBodyHitPauseRemaining = hitPause;
                hitDistance = bodyHit.Value.Distance;
            }
            else if (terrainHit.HasValue) {
                projectile.NetworkTerrainStop = true;
                projectile.NetworkStopHit = terrainHit.Value;
                projectile.NetworkStopOrigin = projectile.Position;
                projectile.NetworkStoppedTime = dt;
                hitDistance = terrainHit.Value.Distance;
            }
            else {
                return false;
            }
            projectile.Position += delta * Math.Clamp(hitDistance / distance, 0f, 1f);
            return true;
        }

        void UpdateNetworkMotion(Projectile projectile, float dt, float hitPause) {
            TerrainChunk chunk = m_subsystemTerrain.Terrain.GetChunkAtCell(
                Terrain.ToCell(projectile.Position.X), Terrain.ToCell(projectile.Position.Z)
            );
            projectile.NoChunk = chunk == null || chunk.State <= TerrainChunkState.InvalidContents4;
            float pause = Math.Min(projectile.NetworkBodyHitPauseRemaining, dt);
            projectile.NetworkBodyHitPauseRemaining -= pause;
            dt -= pause;
            if (dt <= 0f) {
                return;
            }
            Block block = BlocksManager.Blocks[Terrain.ExtractContents(projectile.Value)];
            float damping = block.GetProjectileDamping(projectile.Value);
            if (projectile.NetworkTerrainStop) {
                if (IsNetworkTerrainStopObstructed(projectile.NetworkStopHit)) {
                    projectile.NetworkStoppedTime += dt;
                    return;
                }
                // An authoritative edit cleared the predicted obstruction. Replay the time spent waiting.
                projectile.NetworkStopHit = default;
                projectile.NetworkTerrainStop = false;
                projectile.Position = projectile.NetworkStopOrigin;
                float remaining = projectile.NetworkStoppedTime;
                float maxStep = Math.Max(dt, remaining / 64f);
                while (remaining > 0f) {
                    float step = Math.Min(maxStep, remaining);
                    IntegrateMotion(projectile, projectile.Position + projectile.Velocity * step, damping, step);
                    remaining -= step;
                }
                projectile.NetworkStoppedTime = 0f;
            }
            Vector3 delta = projectile.Velocity * dt;
            if (projectile.NoChunk || !PredictNetworkHit(projectile, block, delta, dt, hitPause)) {
                IntegrateMotion(projectile, projectile.Position + delta, damping, dt);
            }
            if (projectile.NoChunk) {
                if (projectile.TrailParticleSystem != null) {
                    projectile.TrailParticleSystem.IsStopped = true;
                }
                return;
            }
            if (projectile.TrailParticleSystem != null) {
                projectile.UpdateTrailParticleSystem(dt);
            }
            bool inFluid = IsWater(projectile.Position);
            if (inFluid != projectile.NetworkLastLocalWater) {
                projectile.IsInFluid = inFluid;
                projectile.NetworkLastLocalWater = inFluid;
            }
        }

        void InitializeProjectileData(Projectile projectile) {
            projectile.InitializeData(
                () => m_subsystemTerrain.Terrain,
                () => m_drawBlockEnvironmentData,
                () => m_subsystemSky.VisibilityRange,
                () => m_subsystemSky.CalculateFog,
                () => m_primitivesRenderer
            );
        }

        public virtual Projectile AddProjectile(Projectile projectile) {
            if (IsNetworkClient || projectile == null) {
                return null;
            }
            projectile.CreationTime = m_subsystemGameInfo.TotalElapsedGameTime;
            projectile.IsInFluid = IsWater(projectile.Position);
            ModsManager.HookAction(
                "OnProjectileAdded",
                loader => {
                    loader.OnProjectileAdded(this, ref projectile, null);
                    return false;
                }
            );
            lock (m_lock) {
                m_blockDemandLedger.Book(BlocksManager.GetBlockDrawDemand(projectile.Value, m_subsystemTerrain), 1);
                m_projectiles.Add(projectile);
            }
            if (projectile.Owner != null
                && projectile.Owner.PlayerStats != null) {
                projectile.Owner.PlayerStats.RangedAttacks++;
            }
            ProjectileAdded?.Invoke(projectile);
            return projectile;
        }

        public virtual Projectile AddProjectile(int value, Vector3 position, Vector3 velocity, Vector3 angularVelocity, ComponentCreature owner) =>
            AddProjectile<Projectile>(value, position, velocity, angularVelocity, owner);

        public virtual Projectile CreateProjectile(int value, Vector3 position, Vector3 velocity, Vector3 angularVelocity, ComponentCreature owner) =>
            CreateProjectile<Projectile>(value, position, velocity, angularVelocity, owner);

        public virtual T CreateProjectile<T>(int value, Vector3 position, Vector3 velocity, Vector3 angularVelocity, ComponentCreature owner)
            where T : Projectile, new() {
            try {
                T projectile = new();
                InitializeProjectileData(projectile);
                projectile.Initialize(value, position, velocity, angularVelocity, owner);
                return projectile;
            }
            catch (Exception ex) {
                Log.Error($"Projectile create error: {ex}");
                return null;
            }
        }

        public virtual T AddProjectile<T>(int value, Vector3 position, Vector3 velocity, Vector3 angularVelocity, ComponentCreature owner)
            where T : Projectile, new() {
            if (IsNetworkClient) {
                return null;
            }
            try {
                T projectile = CreateProjectile<T>(value, position, velocity, angularVelocity, owner);
                Projectile projectile2 = AddProjectile(projectile);
                return projectile2 as T;
            }
            catch (Exception ex) {
                Log.Error($"Projectile add error: {ex}");
                return null;
            }
        }

        public virtual Projectile FireProjectile(int value, Vector3 position, Vector3 velocity, Vector3 angularVelocity, ComponentCreature owner) =>
            FireProjectile<Projectile>(value, position, velocity, angularVelocity, owner);

        public virtual bool CanFireProjectile(int value, Vector3 position, Vector3 velocity, ComponentCreature owner, out Vector3 firePosition) {
            int num = Terrain.ExtractContents(value);
            Block block = BlocksManager.Blocks[num];
            Vector3 v = Vector3.Normalize(velocity);
            firePosition = position;
            if (owner != null) {
                Ray3 ray = new(position + v * 5f, -v);
                BoundingBox boundingBox = owner.ComponentBody.BoundingBox;
                boundingBox.Min -= new Vector3(0.4f);
                boundingBox.Max += new Vector3(0.4f);
                float? num2 = ray.Intersection(boundingBox);
                if (num2.HasValue) {
                    if (num2.Value == 0f) {
                        firePosition = Vector3.Zero;
                        return false;
                    }
                    firePosition = position + v * (5f - num2.Value + 0.1f);
                }
            }
            Vector3 end = firePosition + v * block.ProjectileTipOffset;
            return !m_subsystemTerrain.Raycast(
                    position,
                    end,
                    false,
                    true,
                    (testValue, _) => BlocksManager.Blocks[Terrain.ExtractContents(testValue)].IsCollidable_(testValue)
                )
                .HasValue;
        }

        public virtual T FireProjectile<T>(int value, Vector3 position, Vector3 velocity, Vector3 angularVelocity, ComponentCreature owner)
            where T : Projectile, new() {
            if (!IsNetworkClient && CanFireProjectile(value, position, velocity, owner, out Vector3 firePosition)) {
                T projectile = CreateProjectile<T>(value, firePosition, velocity, angularVelocity, owner);
                FireProjectileFast(projectile);
                return projectile;
            }
            return null;
        }

        public virtual void FireProjectileFast(Projectile projectile) {
            projectile = AddProjectile(projectile);
            if (projectile == null) {
                return;
            }
            SubsystemBlockBehavior[] blockBehaviors = m_subsystemBlockBehaviors.GetBlockBehaviors(Terrain.ExtractContents(projectile.Value));
            for (int i = 0; i < blockBehaviors.Length; i++) {
                blockBehaviors[i].OnFiredAsProjectile(projectile);
            }
        }

        public virtual void AddTrail(Projectile projectile, Vector3 offset, ITrailParticleSystem particleSystem) {
            RemoveTrail(projectile);
            projectile.TrailParticleSystem = particleSystem;
            projectile.TrailOffset = offset;
        }

        public virtual void RemoveTrail(Projectile projectile) {
            if (projectile.TrailParticleSystem != null) {
                if (m_subsystemParticles.ContainsParticleSystem((ParticleSystemBase)projectile.TrailParticleSystem)) {
                    m_subsystemParticles.RemoveParticleSystem((ParticleSystemBase)projectile.TrailParticleSystem);
                }
                projectile.TrailParticleSystem = null;
            }
        }

        public virtual void Draw(Camera camera, int drawOrder) {
            // 按账本对方块批次一次性精确预扩容：消除逐块扩容爬坡（DynamicArray 精确扩容下大批量入队是 O(N²) 拷贝）；
            // 与记账同锁（lock 为模组多线程防御，原版无锁），避免读到记账中途的账本
            lock (m_lock) {
                if (m_blockDemandLedger.Demand.Count > 0) {
                    Texture2D blocksTexture = m_subsystemTerrain.SubsystemAnimatedTextures.AnimatedBlocksTexture;
                    foreach (KeyValuePair<TexturedBatchKey, (int Verts, int Idxs)> entry in m_blockDemandLedger.Demand) {
                        BlocksManager.GetTexturedBatch(m_primitivesRenderer, blocksTexture, entry.Key)
                            .EnsureCapacity(entry.Value.Verts, entry.Value.Idxs);
                    }
                }
            }
            m_drawBlockEnvironmentData.SubsystemTerrain = m_subsystemTerrain;
            m_drawBlockEnvironmentData.InWorldMatrix = Matrix.Identity;
            for (int i = 0; i < m_projectiles.Count; i++) {
                Projectile projectile = m_projectiles[i];
                try {
                    projectile.Project = Project;
                    projectile.Draw(camera, drawOrder);
                }
                catch (Exception e) {
                    if (projectile.LogDrawError) {
                        Log.Error($"Projectile draw error: {e}");
                        projectile.LogDrawError = false;
                    }
                }
            }
            m_primitivesRenderer.Flush(camera.ViewProjectionMatrix);
        }

        public virtual void Update(float dt) {
            lock (m_lock) {
                if (IsNetworkClient) {
                    float hitPause = GetNetworkBodyHitPause(NetworkRoundTrip?.Invoke() ?? 0f);
                    foreach (Projectile projectile in m_projectiles) {
                        UpdateNetworkMotion(projectile, dt, hitPause);
                    }
                    return;
                }
                foreach (Projectile projectile in m_projectiles) {
                    if (projectile != null) {
                        if (projectile.ToRemove) {
                            m_projectilesToRemove.Add(projectile);
                        }
                        else {
                            try {
                                projectile.Project = Project;
                                projectile.Update(dt);
                            }
                            catch (Exception ex) {
                                Log.Error("Projectile update error: ");
                                Log.Error(ex);
                                projectile.ToRemove = true;
                            }
                        }
                    }
                }
                foreach (Projectile item in m_projectilesToRemove) {
                    if (item.TrailParticleSystem != null) {
                        item.TrailParticleSystem.IsStopped = true;
                    }
                    item.OnRemove?.Invoke();
                    m_blockDemandLedger.Book(BlocksManager.GetBlockDrawDemand(item.Value, m_subsystemTerrain), -1);
                    m_projectiles.Remove(item);
                    ProjectileRemoved?.Invoke(item);
                }
                m_projectilesToRemove.Clear();
            }
        }

        public override void Load(ValuesDictionary valuesDictionary) {
            IsNetworkClient = NetworkManager.Role == NetworkRole.Client;
            ProjectileEvents = Project.FindSubsystem<SubsystemNetworkEvents>(false);
            m_subsystemAudio = Project.FindSubsystem<SubsystemAudio>(true);
            m_subsystemSoundMaterials = Project.FindSubsystem<SubsystemSoundMaterials>(true);
            m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
            m_subsystemPickables = Project.FindSubsystem<SubsystemPickables>(true);
            m_subsystemBodies = Project.FindSubsystem<SubsystemBodies>(true);
            m_subsystemTerrain = Project.FindSubsystem<SubsystemTerrain>(true);
            m_subsystemSky = Project.FindSubsystem<SubsystemSky>(true);
            m_subsystemTime = Project.FindSubsystem<SubsystemTime>(true);
            m_subsystemNoise = Project.FindSubsystem<SubsystemNoise>(true);
            m_subsystemExplosions = Project.FindSubsystem<SubsystemExplosions>(true);
            m_subsystemGameInfo = Project.FindSubsystem<SubsystemGameInfo>(true);
            m_subsystemBlockBehaviors = Project.FindSubsystem<SubsystemBlockBehaviors>(true);
            m_subsystemFluidBlockBehavior = Project.FindSubsystem<SubsystemFluidBlockBehavior>(true);
            m_subsystemFireBlockBehavior = Project.FindSubsystem<SubsystemFireBlockBehavior>(true);
            if (IsNetworkClient) {
                return;
            }
            foreach (ValuesDictionary item in valuesDictionary.GetValue<ValuesDictionary>("Projectiles").Values.Where(v => v is ValuesDictionary)) {
                try {
                    string className = item.GetValue("Class", typeof(Projectile).FullName);
                    Type type = TypeCache.FindType(className, false, true);
#pragma warning disable IL2072
                    Projectile projectile = (Projectile)Activator.CreateInstance(type);
#pragma warning restore IL2072
                    if (projectile == null) {
                        continue;
                    }
                    projectile.Project = Project;
                    InitializeProjectileData(projectile);
                    projectile.Load(item);
                    ModsManager.HookAction(
                        "OnProjectileAdded",
                        loader => {
                            loader.OnProjectileAdded(this, ref projectile, item);
                            return false;
                        }
                    );
                    // 存档恢复的实体也要入账：否则其移除时 Book(-1) 会抵掉同键已记账实体的容量。
                    m_blockDemandLedger.Book(BlocksManager.GetBlockDrawDemand(projectile.Value, m_subsystemTerrain), 1);
                    m_projectiles.Add(projectile);
                }
                catch (Exception ex) {
                    Log.Error("Projectile Loaded Error");
                    Log.Error(ex);
                }
            }
        }

        public override void Save(ValuesDictionary valuesDictionary) {
            ValuesDictionary valuesDictionary2 = new();
            valuesDictionary.SetValue("Projectiles", valuesDictionary2);
            if (IsNetworkClient) {
                return;
            }
            int num = 0;
            foreach (Projectile projectile in m_projectiles) {
                try {
                    ValuesDictionary valuesDictionary3 = new();
                    projectile.Save(this, valuesDictionary3);
                    valuesDictionary2.SetValue(num.ToString(CultureInfo.InvariantCulture), valuesDictionary3);
                    num++;
                }
                catch (Exception ex) {
                    Log.Error($"Projectile Save Error: {ex}");
                }
            }
        }

        public virtual bool IsWater(Vector3 position) {
            int cellContents = m_subsystemTerrain.Terrain.GetCellContents(
                Terrain.ToCell(position.X),
                Terrain.ToCell(position.Y),
                Terrain.ToCell(position.Z)
            );
            return BlocksManager.Blocks[cellContents] is FluidBlock;
        }

        [Obsolete("SubsystemProjectiles不再提供射弹更新，请转移到Projectile.Update()中")]
        public virtual bool IsMagma(Vector3 position) {
            int cellContents = m_subsystemTerrain.Terrain.GetCellContents(
                Terrain.ToCell(position.X),
                Terrain.ToCell(position.Y),
                Terrain.ToCell(position.Z)
            );
            return BlocksManager.Blocks[cellContents] is MagmaBlock;
        }

        [Obsolete("SubsystemProjectiles不再提供射弹更新，请转移到Projectile.Update()中")]
        public virtual void MakeProjectileNoise(Projectile projectile) {
            if (m_subsystemTime.GameTime - projectile.LastNoiseTime > 0.5) {
                m_subsystemNoise.MakeNoise(projectile.Position, 0.25f, 6f);
                projectile.LastNoiseTime = m_subsystemTime.GameTime;
            }
        }

        public static void CalculateVelocityAlignMatrix(Block projectileBlock, Vector3 position, Vector3 velocity, out Matrix matrix) {
            matrix = Matrix.Identity;
            matrix.Up = Vector3.Normalize(velocity);
            matrix.Right = Vector3.Normalize(Vector3.Cross(matrix.Up, Vector3.UnitY));
            matrix.Forward = Vector3.Normalize(Vector3.Cross(matrix.Up, matrix.Right));
            matrix.Translation = position;
        }
    }
}
