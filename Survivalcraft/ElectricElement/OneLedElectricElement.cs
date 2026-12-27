using Engine;

namespace Game {
    public class OneLedElectricElement : MountedElectricElement {
        public SubsystemGlow m_subsystemGlow;

        public float m_voltage;

        public Color m_color;

        public GlowPoint m_glowPoint;

        public OneLedElectricElement(SubsystemElectricity subsystemElectricity, CellFace cellFace) : base(subsystemElectricity, cellFace) =>
            m_subsystemGlow = subsystemElectricity.Project.FindSubsystem<SubsystemGlow>(true);

        public override void OnAdded() {
            CellFace cellFace = CellFaces[0];
            int data = Terrain.ExtractData(SubsystemElectricity.SubsystemTerrain.Terrain.GetCellValue(cellFace.X, cellFace.Y, cellFace.Z));
            int mountingFace = FourLedBlock.GetMountingFace(data);
            m_color = LedBlock.LedColors[FourLedBlock.GetColor(data)];
            m_glowPoint = LedElectricElement.CreateGlowPoint(m_subsystemGlow, cellFace, mountingFace, 0.52f, 1f);
            SubsystemElectricity.OnDisplayLevelChanged(cellFace, 0);
        }

        public static GlowPoint[] CreateGlowPoints(SubsystemGlow subsystemGlow, CellFace cellFace, int value) =>
            [LedElectricElement.CreateGlowPoint(subsystemGlow, cellFace, FourLedBlock.GetMountingFace(Terrain.ExtractData(value)), 0.52f, 1f)];

        public static void ApplyLevel(GlowPoint[] glowPoints, int value, int level) {
            glowPoints[0].Color = MulticoloredLedElectricElement.GetLevelColor(level);
        }

        public override void OnRemoved() {
            m_subsystemGlow.RemoveGlowPoint(m_glowPoint);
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
                m_glowPoint.Color = MulticoloredLedElectricElement.GetLevelColor(level);
                SubsystemElectricity.OnDisplayLevelChanged(CellFaces[0], level);
            }
            return false;
        }
    }
}
