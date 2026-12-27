namespace Game;

public interface IWeatherHost {
    WeatherState GetState();

    void SetState(WeatherState state);
}
