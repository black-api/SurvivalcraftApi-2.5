using System;
using System.Collections.Generic;

namespace Game;

public interface IWeatherSync {
    void OnWeather(WeatherMessage message);

    void ServerTick(double now, Action<NetworkClient, WeatherMessage> send, IReadOnlyList<NetworkClient> clients);

    void RemoveClient(NetworkClient client);
}
