using System;

namespace Game;

public class GameSimulationRate : ISimulationRate {
    private readonly SubsystemTime m_subsystemTime;

    public bool IsFastForward => m_subsystemTime.FixedTimeStep.HasValue;

    public float GameTimeFactor => m_subsystemTime.GameTimeFactor;

    public double GameTime => m_subsystemTime.GameTime;

    public float FrameDuration => SubsystemTime.HostFrameDuration;

    public GameSimulationRate(SubsystemTime subsystemTime) {
        m_subsystemTime = subsystemTime ?? throw new ArgumentNullException("subsystemTime");
    }

    public void ApplyServerRate(byte mode, float gameTimeFactor, float fastForwardRate) {
        m_subsystemTime.ApplyServerRate(mode, gameTimeFactor, fastForwardRate);
    }

    public void ApplyServerRate(SimulationMode mode, float gameTimeFactor, float fastForwardRate) {
        m_subsystemTime.ApplyServerRate(mode, gameTimeFactor, fastForwardRate);
    }
}
