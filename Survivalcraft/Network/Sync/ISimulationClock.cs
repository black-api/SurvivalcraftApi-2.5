namespace Game;

public interface ISimulationClock {
    double GameTime { get; }

    double TotalElapsedGameTime { get; }

    float TimeOfYear { get; }

    double TimeOfDayOffset { get; }

    float StartsTimeOfYear { get; }

    float GameTimeDelta { get; }

    bool CorrectClocks(double delta);

    void SetTotalElapsedGameTime(double time);

    void SetEnvironment(float timeOfYear, double timeOfDayOffset, float startsTimeOfYear);
}
