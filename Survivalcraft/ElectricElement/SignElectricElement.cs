using Engine;

namespace Game {
    public class SignElectricElement : ElectricElement {
        public bool m_isMessageAllowed = true;

        public double? m_lastMessageTime;

        public SignElectricElement(SubsystemElectricity subsystemElectricity, CellFace cellFace) : base(subsystemElectricity, cellFace) { }

        public override bool Simulate() {
            bool flag = CalculateHighInputsCount() > 0;
            if (flag
                && m_isMessageAllowed
                && (!m_lastMessageTime.HasValue || SubsystemElectricity.SubsystemTime.GameTime - m_lastMessageTime.Value > 0.5)) {
                m_isMessageAllowed = false;
                m_lastMessageTime = SubsystemElectricity.SubsystemTime.GameTime;
                CellFace cell = CellFaces[0];
                SignData signData = SubsystemElectricity.Project.FindSubsystem<SubsystemSignBlockBehavior>(true).GetSignData(cell.Point);
                string text = signData == null ? null : SubsystemSignBlockBehavior.GetMessageText(signData.Lines);
                if (text != null && (!WordList.IsInUse || WordList.IsAllowed(text))) {
                    ServerSettings settings = SubsystemElectricity.Project.FindSubsystem<SubsystemNetwork>(false)?.HostSettings;
                    Vector3 center = new(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f);
                    Color color = signData.Colors[0] == Color.Black ? Color.White : signData.Colors[0];
                    color *= 255f / MathUtils.Max(color.R, color.G, color.B);
                    foreach (ComponentPlayer componentPlayer in SubsystemElectricity.Project.FindSubsystem<SubsystemPlayers>(true).ComponentPlayers) {
                        if (settings == null || settings.IsSignMessageInRange(Vector3.Distance(center, componentPlayer.ComponentBody.Position))) {
                            componentPlayer.ComponentGui.DisplaySmallMessage(text, color, true, true, fromSign: true);
                        }
                    }
                }
            }
            if (!flag) {
                m_isMessageAllowed = true;
            }
            return false;
        }
    }
}
