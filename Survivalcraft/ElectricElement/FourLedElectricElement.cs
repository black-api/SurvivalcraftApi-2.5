using Engine;

namespace Game {
    public class FourLedElectricElement : MountedElectricElement {
        public SubsystemGlow m_subsystemGlow;

        public float m_voltage;

        public Color m_color;

        public GlowPoint[] m_glowPoints = new GlowPoint[4];

        public FourLedElectricElement(SubsystemElectricity subsystemElectricity, CellFace cellFace) : base(subsystemElectricity, cellFace) =>
            m_subsystemGlow = subsystemElectricity.Project.FindSubsystem<SubsystemGlow>(true);

        public override void OnAdded() {
            CellFace cellFace = CellFaces[0];
            int data = Terrain.ExtractData(SubsystemElectricity.SubsystemTerrain.Terrain.GetCellValue(cellFace.X, cellFace.Y, cellFace.Z));
            m_color = LedBlock.LedColors[FourLedBlock.GetColor(data)];
            InitializeGlowPoints(m_subsystemGlow, cellFace, data, m_glowPoints);
            SubsystemElectricity.OnDisplayLevelChanged(cellFace, 0);
        }

        public static GlowPoint[] CreateGlowPoints(SubsystemGlow subsystemGlow, CellFace cellFace, int value) {
            GlowPoint[] points = new GlowPoint[4];
            InitializeGlowPoints(subsystemGlow, cellFace, Terrain.ExtractData(value), points);
            return points;
        }

        static void InitializeGlowPoints(SubsystemGlow subsystemGlow, CellFace cellFace, int data, GlowPoint[] points) {
            int mountingFace = FourLedBlock.GetMountingFace(data);
            for (int i = 0; i < 4; i++) {
                GlowPoint point = LedElectricElement.CreateGlowPoint(subsystemGlow, cellFace, mountingFace, 0.26f, 1f);
                point.Position += point.Right * (i % 2 == 0 ? 0.25f : -0.25f);
                point.Position += point.Up * (i / 2 == 0 ? 0.25f : -0.25f);
                points[i] = point;
            }
        }

        public static void ApplyLevel(GlowPoint[] glowPoints, int value, int level) {
            SetColors(glowPoints, LedBlock.LedColors[FourLedBlock.GetColor(Terrain.ExtractData(value))], level);
        }

        static void SetColors(GlowPoint[] points, Color color, int level) {
            for (int i = 0; i < 4; i++) {
                points[i].Color = (level & (1 << i)) != 0 ? color : Color.Transparent;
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
                SetColors(m_glowPoints, m_color, level);
                SubsystemElectricity.OnDisplayLevelChanged(CellFaces[0], level);
            }
            return false;
        }
    }
}
