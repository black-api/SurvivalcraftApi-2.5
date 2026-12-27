using Engine;
using TemplatesDatabase;

namespace Game {
    [ClientHooks]
    public sealed class SubsystemElectricDisplays : SubsystemBlockBehavior, IDisplayStateSink {
        private sealed class Display {
            public GlowPoint[] GlowPoints;
            public int Value;
            public int Level;
            public CellFace Face;
        }

        private struct PendingLevel {
            public int Level;
            public double Time;
        }

        private const int MaxWaitingLevels = 262144;
        private const int MaxPendingLevels = 4096;
        private const double PendingLifetime = 10.0;

        private readonly Dictionary<Point3, Display> m_displays = [];
        // 电平可能早于区块到达。区块已加载时只暂存短期内等待方块变更的电平。
        private readonly Dictionary<Point2, Dictionary<CellFace, int>> m_waiting = [];
        private readonly Dictionary<CellFace, PendingLevel> m_pending = [];
        private readonly Dictionary<CellFace, SoundParticleSystem> m_noteParticles = [];
        private readonly HashSet<Point2> m_discardedChunks = [];
        private readonly Random m_random = new();

        private SubsystemAudio m_subsystemAudio;
        private SubsystemParticles m_subsystemParticles;
        private SubsystemNetworkEvents m_effects;
        private SubsystemGlow m_subsystemGlow;
        private int m_waitingCount;

        internal Func<double> Clock = () => Time.RealTime;
        internal Func<Point2, TerrainChunk> FindChunk { get; set; }
        internal bool ForceActive { get; set; }
        public bool IsActive => ForceActive || SubsystemTerrain?.IsNetworkClient == true;
        public int NoteParticleSystemsCount => m_noteParticles.Count;
        public long NotesPlayed { get; private set; }
        public int DisplaysCount => m_displays.Count;
        public int PendingCount => m_pending.Count;
        public int WaitingCount => m_waitingCount;
        public long LevelsDropped { get; private set; }

        public override int[] HandledBlocks => [
            LedBlock.Index,
            MulticoloredLedBlock.Index,
            OneLedBlock.Index,
            FourLedBlock.Index,
            SevenSegmentDisplayBlock.Index,
            SoundGeneratorBlock.Index
        ];

        public SubsystemElectricDisplays() { }

        internal SubsystemElectricDisplays(SubsystemGlow glow, Func<Point2, TerrainChunk> findChunk) {
            m_subsystemGlow = glow ?? throw new ArgumentNullException(nameof(glow));
            FindChunk = findChunk ?? throw new ArgumentNullException(nameof(findChunk));
            ForceActive = true;
        }

        public override void Load(ValuesDictionary valuesDictionary) {
            base.Load(valuesDictionary);
            m_subsystemGlow = Project.FindSubsystem<SubsystemGlow>(true);
            m_subsystemAudio = Project.FindSubsystem<SubsystemAudio>(true);
            m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
            m_effects = Project.FindSubsystem<SubsystemNetworkEvents>(false);
            if (m_effects != null) {
                m_effects.PlayEffect += HandleEffect;
            }
        }

        public GlowPoint[] GetGlowPoints(Point3 point) =>
            m_displays.TryGetValue(point, out Display display) ? display.GlowPoints : null;

        public int GetLevel(Point3 point) => m_displays.TryGetValue(point, out Display display) ? display.Level : -1;

        public void SetLevels(IList<DisplayState> levels) {
            if (!IsActive) {
                return;
            }
            DropUnloaded();
            if (PendingCount >= MaxPendingLevels) {
                PruneExpired();
            }
            foreach (DisplayState level in levels) {
                SetLevel(level.Face, level.Level);
            }
        }

        public void SetLevel(CellFace face, int level) {
            if (!IsActive || (uint)face.Y >= TerrainChunk.Height || (uint)level > ElectricDisplays.MaxLevel) {
                return;
            }
            if (m_displays.TryGetValue(face.Point, out Display display) && display.Face == face) {
                display.Level = level;
                ElectricDisplays.ApplyLevel(display.GlowPoints, display.Value, level);
                RemoveWaiting(face);
                m_pending.Remove(face);
                return;
            }
            Point2 coords = ElectricDisplayLevels.GetChunk(face);
            if (GetChunk(coords)?.AreBehaviorsNotified != true) {
                m_pending.Remove(face);
                SetWaiting(coords, face, level);
            }
            else {
                RemoveWaiting(face);
                SetPending(face, level);
            }
        }

        private TerrainChunk GetChunk(Point2 coords) =>
            FindChunk != null ? FindChunk(coords) : SubsystemTerrain?.Terrain.GetChunkAtCoords(coords.X, coords.Y);

        private void SetWaiting(Point2 coords, CellFace face, int level) {
            if (level == 0) {
                RemoveWaiting(face);
                return;
            }
            if (!m_waiting.TryGetValue(coords, out Dictionary<CellFace, int> levels) || !levels.ContainsKey(face)) {
                if (WaitingCount >= MaxWaitingLevels) {
                    LevelsDropped++;
                    return;
                }
                if (levels == null) {
                    levels = [];
                    m_waiting.Add(coords, levels);
                }
                m_waitingCount++;
            }
            levels[face] = level;
        }

        private void RemoveWaiting(CellFace face) {
            Point2 coords = ElectricDisplayLevels.GetChunk(face);
            if (m_waiting.TryGetValue(coords, out Dictionary<CellFace, int> levels) && levels.Remove(face)) {
                m_waitingCount--;
                if (levels.Count == 0) {
                    m_waiting.Remove(coords);
                }
            }
        }

        private void SetPending(CellFace face, int level) {
            if (level == 0) {
                m_pending.Remove(face);
                return;
            }
            if (PendingCount >= MaxPendingLevels && !m_pending.ContainsKey(face)) {
                LevelsDropped++;
                return;
            }
            m_pending[face] = new PendingLevel { Level = level, Time = Clock() };
        }

        private bool IsExpired(PendingLevel pending) => Clock() - pending.Time > PendingLifetime;

        private void PruneExpired() {
            foreach ((CellFace face, PendingLevel pending) in m_pending) {
                if (IsExpired(pending)) {
                    m_pending.Remove(face);
                }
            }
        }

        public override void OnChunkInitialized(TerrainChunk chunk) {
            m_discardedChunks.Remove(chunk.Coords);
            if (!IsActive || !m_waiting.TryGetValue(chunk.Coords, out Dictionary<CellFace, int> levels)) {
                return;
            }
            foreach (CellFace face in levels.Keys) {
                int value = chunk.GetCellValueFast(face.X & TerrainChunk.SizeMinusOne, face.Y, face.Z & TerrainChunk.SizeMinusOne);
                if (!ElectricDisplays.IsDisplay(Terrain.ExtractContents(value)) || ElectricDisplays.GetFace(value) != face.Face) {
                    RemoveWaiting(face);
                }
            }
        }

        public override void OnChunkDiscarding(TerrainChunk chunk) {
            if (!IsActive) {
                return;
            }
            m_discardedChunks.Add(chunk.Coords);
            foreach ((Point3 point, Display display) in m_displays) {
                if (ElectricDisplayLevels.GetChunk(display.Face) == chunk.Coords) {
                    Remove(point);
                    SetWaiting(chunk.Coords, display.Face, display.Level);
                }
            }
            foreach ((CellFace face, PendingLevel pending) in m_pending) {
                if (ElectricDisplayLevels.GetChunk(face) == chunk.Coords) {
                    m_pending.Remove(face);
                    if (!IsExpired(pending)) {
                        SetWaiting(chunk.Coords, face, pending.Level);
                    }
                }
            }
            foreach (CellFace face in m_noteParticles.Keys) {
                if (ElectricDisplayLevels.GetChunk(face) == chunk.Coords) {
                    m_noteParticles.Remove(face);
                }
            }
        }

        private void Add(int value, Point3 point) {
            if (!IsActive || !ElectricDisplays.IsDisplay(Terrain.ExtractContents(value))) {
                return;
            }
            Remove(point);
            CellFace face = new(point.X, point.Y, point.Z, ElectricDisplays.GetFace(value));
            Point2 coords = ElectricDisplayLevels.GetChunk(face);
            int level = 0;
            if (m_waiting.TryGetValue(coords, out Dictionary<CellFace, int> levels) && levels.TryGetValue(face, out int waiting)) {
                level = waiting;
                RemoveWaiting(face);
            }
            else if (m_pending.Remove(face, out PendingLevel pending) && !IsExpired(pending)) {
                level = pending.Level;
            }
            GlowPoint[] glowPoints = ElectricDisplays.CreateGlowPoints(m_subsystemGlow, face, value);
            ElectricDisplays.ApplyLevel(glowPoints, value, level);
            m_displays.Add(point, new Display { GlowPoints = glowPoints, Value = value, Face = face, Level = level });
        }

        private void Remove(Point3 point) {
            if (m_displays.Remove(point, out Display display)) {
                ElectricDisplays.RemoveGlowPoints(m_subsystemGlow, display.GlowPoints);
            }
        }

        public override void OnBlockGenerated(int value, int x, int y, int z, bool isLoaded) => Add(value, new Point3(x, y, z));

        public override void OnBlockAdded(int value, int oldValue, int x, int y, int z) => Add(value, new Point3(x, y, z));

        public override void OnBlockModified(int value, int oldValue, int x, int y, int z) {
            Point3 point = new(x, y, z);
            if (m_displays.TryGetValue(point, out Display display)) {
                Remove(point);
                SetPending(display.Face, display.Level);
            }
            Add(value, point);
        }

        public override void OnBlockRemoved(int value, int newValue, int x, int y, int z) {
            Remove(new Point3(x, y, z));
            if (Terrain.ExtractContents(value) == SoundGeneratorBlock.Index) {
                m_noteParticles.Remove(new CellFace(x, y, z, SoundGeneratorElectricElement.GetMountingFace(value)));
            }
        }

        private void HandleEffect(EffectEvent ev, float delay) {
            CellFace face = ev.CellFace;
            if (ev.Type != EffectType.SoundGeneratorNote || !IsActive || (uint)face.Y >= TerrainChunk.Height) {
                return;
            }
            TerrainChunk chunk = GetChunk(ElectricDisplayLevels.GetChunk(face));
            if (chunk == null) {
                return;
            }
            int value = chunk.GetCellValueFast(face.X & TerrainChunk.SizeMinusOne, face.Y, face.Z & TerrainChunk.SizeMinusOne);
            if (Terrain.ExtractContents(value) != SoundGeneratorBlock.Index || SoundGeneratorElectricElement.GetMountingFace(value) != face.Face) {
                return;
            }
            if (!m_noteParticles.TryGetValue(face, out SoundParticleSystem particles)) {
                particles = SoundGeneratorElectricElement.CreateParticleSystem(SubsystemTerrain, face);
                m_noteParticles.Add(face, particles);
            }
            if (SoundGeneratorElectricElement.PlayNote(
                m_subsystemAudio,
                m_subsystemParticles,
                particles,
                face,
                ev.Tone,
                ev.NotePitch,
                ev.Octave,
                ev.NoteVolume,
                m_random,
                delay
            )) {
                NotesPlayed++;
            }
        }

        private void DropUnloaded() {
            foreach (Point2 coords in m_discardedChunks) {
                if (GetChunk(coords) == null && m_waiting.Remove(coords, out Dictionary<CellFace, int> levels)) {
                    m_waitingCount -= levels.Count;
                }
            }
            m_discardedChunks.Clear();
        }

        public void Clear() {
            foreach (Display display in m_displays.Values) {
                ElectricDisplays.RemoveGlowPoints(m_subsystemGlow, display.GlowPoints);
            }
            m_displays.Clear();
            m_waiting.Clear();
            m_waitingCount = 0;
            m_pending.Clear();
            m_discardedChunks.Clear();
            m_noteParticles.Clear();
        }

        public override void Dispose() {
            if (m_effects != null) {
                m_effects.PlayEffect -= HandleEffect;
            }
            Clear();
            base.Dispose();
        }
    }
}
