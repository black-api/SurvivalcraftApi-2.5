using System;
using System.Collections.Generic;

namespace Game;

public interface ISimulationRateSync {
    void OnRate(SimulationRateMessage message);

    void ServerTick(double now, Action<NetworkClient, SimulationRateMessage> send, IReadOnlyList<NetworkClient> clients);

    void RemoveClient(NetworkClient client);
}
