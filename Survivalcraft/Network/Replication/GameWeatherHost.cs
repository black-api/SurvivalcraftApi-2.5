using System;

namespace Game;

public class GameWeatherHost : IWeatherHost {
    private readonly SubsystemWeather m_subsystemWeather;

    public GameWeatherHost(SubsystemWeather subsystemWeather) {
        m_subsystemWeather = subsystemWeather ?? throw new ArgumentNullException("subsystemWeather");
    }

    public WeatherState GetState() {
        return m_subsystemWeather.GetState();
    }

    public void SetState(WeatherState state) {
        m_subsystemWeather.SetState(state);
    }
}
