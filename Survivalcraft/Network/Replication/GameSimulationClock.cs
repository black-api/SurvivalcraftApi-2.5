using System;
using GameEntitySystem;

namespace Game;

public class GameSimulationClock : ISimulationClock {
    private readonly SubsystemTime m_subsystemTime;

    private readonly SubsystemGameInfo m_subsystemGameInfo;

    private readonly SubsystemTimeOfDay m_subsystemTimeOfDay;

    public double GameTime => m_subsystemTime.GameTime;

    public double TotalElapsedGameTime => m_subsystemGameInfo.TotalElapsedGameTime;

    public float TimeOfYear => m_subsystemGameInfo.WorldSettings.TimeOfYear;

    public double TimeOfDayOffset => m_subsystemTimeOfDay.TimeOfDayOffset;

    public float StartsTimeOfYear => m_subsystemTimeOfDay.StartsTimeOfYear;

    public float GameTimeDelta => m_subsystemTime.CurrentFrameGameTimeDelta;

    public GameSimulationClock(Project project) {
        if (project == null) {
            throw new ArgumentNullException("project");
        }
        m_subsystemTime = project.FindSubsystem<SubsystemTime>(throwOnError: true);
        m_subsystemGameInfo = project.FindSubsystem<SubsystemGameInfo>(throwOnError: true);
        m_subsystemTimeOfDay = project.FindSubsystem<SubsystemTimeOfDay>(throwOnError: true);
    }

    public bool CorrectClocks(double delta) {
        return m_subsystemTime.CorrectClocks(delta);
    }

    public void SetTotalElapsedGameTime(double time) {
        m_subsystemGameInfo.SetTotalElapsedGameTime(time);
    }

    public void SetEnvironment(float timeOfYear, double timeOfDayOffset, float startsTimeOfYear) {
        m_subsystemGameInfo.WorldSettings.TimeOfYear = timeOfYear;
        m_subsystemTimeOfDay.TimeOfDayOffset = timeOfDayOffset;
        if (m_subsystemTimeOfDay.StartsTimeOfYear != startsTimeOfYear) {
            m_subsystemTimeOfDay.SetStartsTimeOfYear(startsTimeOfYear);
        }
    }
}
