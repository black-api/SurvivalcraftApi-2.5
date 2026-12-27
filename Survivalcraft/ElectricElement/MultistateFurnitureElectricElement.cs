using Engine;

namespace Game {
    public class MultistateFurnitureElectricElement : FurnitureElectricElement {
        public bool m_isActionAllowed;

        public double? m_lastActionTime;

        // Simulate 每电路步执行，缓存 SubsystemFurnitureBlockBehavior 免去
        // FindSubsystem 的线性遍历 + IsAssignableFrom 反射查找
        public SubsystemFurnitureBlockBehavior m_subsystemFurnitureBlockBehavior;

        public MultistateFurnitureElectricElement(SubsystemElectricity subsystemElectricity, Point3 point) : base(subsystemElectricity, point) {
            m_subsystemFurnitureBlockBehavior = subsystemElectricity.SubsystemTerrain.SubsystemFurnitureBlockBehavior;
        }

        public override bool Simulate() {
            if (CalculateHighInputsCount() > 0) {
                if (m_isActionAllowed && (!m_lastActionTime.HasValue || SubsystemElectricity.SubsystemTime.GameTime - m_lastActionTime > 0.1)) {
                    m_isActionAllowed = false;
                    m_lastActionTime = SubsystemElectricity.SubsystemTime.GameTime;
                    m_subsystemFurnitureBlockBehavior.SwitchToNextState(CellFaces[0].X, CellFaces[0].Y, CellFaces[0].Z, false);
                }
            }
            else {
                m_isActionAllowed = true;
            }
            return false;
        }
    }
}