using Engine;

namespace Game {
    public class SevenSegmentDisplayElectricElement : MountedElectricElement {
        public SubsystemGlow m_subsystemGlow;

        public float m_voltage = 1f / 0f;

        public GlowPoint[] m_glowPoints = new GlowPoint[7];

        public Color m_color;

        static readonly Vector2[] DefaultCenters = [
            new(0f, 6f),
            new(-4f, 3f),
            new(-4f, -3f),
            new(0f, -6f),
            new(4f, -3f),
            new(4f, 3f),
            new(0f, 0f)
        ];

        static readonly Vector2[] DefaultSizes = [
            new(3.2f, 1f),
            new(1f, 2.3f),
            new(1f, 2.3f),
            new(3.2f, 1f),
            new(1f, 2.3f),
            new(1f, 2.3f),
            new(3.2f, 1f)
        ];

        static readonly int[] DefaultPatterns = [
            63,
            6,
            91,
            79,
            102,
            109,
            125,
            7,
            127,
            111,
            119,
            124,
            57,
            94,
            121,
            113
        ];

        // Preserve mod-customizable geometry and patterns on simulated elements.
        public Vector2[] m_centers = [.. DefaultCenters];

        public Vector2[] m_sizes = [.. DefaultSizes];

        public int[] m_patterns = [.. DefaultPatterns];

        public SevenSegmentDisplayElectricElement(SubsystemElectricity subsystemElectricity, CellFace cellFace) :
            base(subsystemElectricity, cellFace) => m_subsystemGlow = subsystemElectricity.Project.FindSubsystem<SubsystemGlow>(true);

        public override void OnAdded() {
            CellFace cellFace = CellFaces[0];
            int data = Terrain.ExtractData(SubsystemElectricity.SubsystemTerrain.Terrain.GetCellValue(cellFace.X, cellFace.Y, cellFace.Z));
            m_color = LedBlock.LedColors[SevenSegmentDisplayBlock.GetColor(data)];
            InitializeGlowPoints(m_subsystemGlow, cellFace, data, m_glowPoints, m_centers, m_sizes);
            SubsystemElectricity.OnDisplayLevelChanged(cellFace, 0);
        }

        public static GlowPoint[] CreateGlowPoints(SubsystemGlow subsystemGlow, CellFace cellFace, int value) {
            GlowPoint[] points = new GlowPoint[7];
            InitializeGlowPoints(subsystemGlow, cellFace, Terrain.ExtractData(value), points, DefaultCenters, DefaultSizes);
            return points;
        }

        static void InitializeGlowPoints(SubsystemGlow glow, CellFace face, int data, GlowPoint[] points, Vector2[] centers, Vector2[] sizes) {
            int mountingFace = SevenSegmentDisplayBlock.GetMountingFace(data);
            for (int i = 0; i < 7; i++) {
                GlowPoint point = LedElectricElement.CreateGlowPoint(glow, face, mountingFace, 1.35f, 1f);
                point.Position += centers[i].X * 0.0625f * point.Right;
                point.Position += centers[i].Y * 0.0625f * point.Up;
                point.Right *= sizes[i].X * 0.0625f;
                point.Up *= sizes[i].Y * 0.0625f;
                point.Type = sizes[i].X > sizes[i].Y ? GlowPointType.HorizontalRectangle : GlowPointType.VerticalRectangle;
                points[i] = point;
            }
        }

        public static void ApplyLevel(GlowPoint[] glowPoints, int value, int level) {
            Color color = LedBlock.LedColors[SevenSegmentDisplayBlock.GetColor(Terrain.ExtractData(value))];
            ApplyPattern(glowPoints, color, DefaultPatterns[level]);
        }

        static void ApplyPattern(GlowPoint[] points, Color color, int pattern) {
            for (int i = 0; i < 7; i++) {
                points[i].Color = (pattern & (1 << i)) != 0 ? color : Color.Transparent;
            }
        }

        public override void OnRemoved() {
            ElectricDisplays.RemoveGlowPoints(m_subsystemGlow, m_glowPoints);
            SubsystemElectricity.OnDisplayRemoved(CellFaces[0]);
        }

        public override bool Simulate() {
            float voltage = m_voltage;
            m_voltage = 0f;
            foreach (ElectricConnection connection in Connections) {
                if (connection.ConnectorType != ElectricConnectorType.Output
                    && connection.NeighborConnectorType != 0) {
                    m_voltage = MathUtils.Max(m_voltage, connection.NeighborElectricElement.GetOutputVoltage(connection.NeighborConnectorFace));
                }
            }
            if (m_voltage != voltage) {
                int level = (int)MathF.Round(m_voltage * 15f);
                ApplyPattern(m_glowPoints, m_color, m_patterns[level]);
                SubsystemElectricity.OnDisplayLevelChanged(CellFaces[0], level);
            }
            return false;
        }
    }
}
