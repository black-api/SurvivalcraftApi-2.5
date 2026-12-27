using Engine;

namespace Game {
    public class LedElectricElement : MountedElectricElement {
        public SubsystemGlow m_subsystemGlow;

        public float m_voltage;

        public GlowPoint m_glowPoint;

        public Color m_color;

        public LedElectricElement(SubsystemElectricity subsystemElectricity, CellFace cellFace) : base(subsystemElectricity, cellFace) =>
            m_subsystemGlow = subsystemElectricity.Project.FindSubsystem<SubsystemGlow>(true);

        public override void OnAdded() {
            CellFace cellFace = CellFaces[0];
            int data = Terrain.ExtractData(SubsystemElectricity.SubsystemTerrain.Terrain.GetCellValue(cellFace.X, cellFace.Y, cellFace.Z));
            m_color = LedBlock.LedColors[LedBlock.GetColor(data)];
            m_glowPoint = CreateGlowPoint(m_subsystemGlow, cellFace, LedBlock.GetMountingFace(data));
            SubsystemElectricity.OnDisplayLevelChanged(cellFace, 0);
        }

        internal static GlowPoint CreateGlowPoint(SubsystemGlow subsystemGlow, CellFace cellFace, int mountingFace,
            float size = 0.0324f, float farDistance = 0f) {
            GlowPoint glow = subsystemGlow.AddGlowPoint();
            Vector3 center = new(cellFace.X + 0.5f, cellFace.Y + 0.5f, cellFace.Z + 0.5f);
            glow.Forward = CellFace.FaceToVector3(mountingFace);
            glow.Position = center - 0.4375f * glow.Forward;
            glow.Up = mountingFace < 4 ? Vector3.UnitY : Vector3.UnitX;
            glow.Right = Vector3.Cross(glow.Forward, glow.Up);
            glow.Color = Color.Transparent;
            glow.Size = size;
            glow.FarSize = size;
            glow.FarDistance = farDistance;
            glow.Type = GlowPointType.Square;
            return glow;
        }

        public static GlowPoint[] CreateGlowPoints(SubsystemGlow subsystemGlow, CellFace cellFace, int value) =>
            [CreateGlowPoint(subsystemGlow, cellFace, LedBlock.GetMountingFace(Terrain.ExtractData(value)))];

        public static void ApplyLevel(GlowPoint[] glowPoints, int value, int level) {
            glowPoints[0].Color = level >= 8 ? LedBlock.LedColors[LedBlock.GetColor(Terrain.ExtractData(value))] : Color.Transparent;
        }

        public override void OnRemoved() {
            m_subsystemGlow.RemoveGlowPoint(m_glowPoint);
            SubsystemElectricity.OnDisplayRemoved(CellFaces[0]);
        }

        public override bool Simulate() {
            float voltage = m_voltage;
            m_voltage = CalculateVoltage();
            if (IsSignalHigh(m_voltage) != IsSignalHigh(voltage)) {
                m_glowPoint.Color = IsSignalHigh(m_voltage) ? m_color : Color.Transparent;
                SubsystemElectricity.OnDisplayLevelChanged(CellFaces[0], IsSignalHigh(m_voltage) ? 15 : 0);
            }
            return false;
        }

        public float CalculateVoltage() => CalculateHighInputsCount() > 0 ? 1 : 0;
    }
}
