using System;
using System.Collections.Generic;

namespace Game;

public sealed class WeatherSync : IWeatherSync {
    private readonly IWeatherHost m_host;

    private readonly HashSet<NetworkClient> m_sent = new HashSet<NetworkClient>();

    private WeatherState m_lastBroadcast;

    private double m_nextPeriodicTime = double.MinValue;

    private List<NetworkClient> expiredRecipients = new List<NetworkClient>();

    private HashSet<NetworkClient> cleanupClients;

    public long WeathersSent { get; private set; }

    public long WeathersReceived { get; private set; }

    public WeatherSync(IWeatherHost host) {
        m_host = host ?? throw new ArgumentNullException("host");
    }

    public void ServerTick(double now, Action<NetworkClient, WeatherMessage> send, IReadOnlyList<NetworkClient> clients) {
        ArgumentNullException.ThrowIfNull(send, "transport");
        ArgumentNullException.ThrowIfNull(clients, "clients");
        WeatherState state = m_host.GetState();
        bool flag = default;
        if (now >= m_nextPeriodicTime || !state.SameSchedule(m_lastBroadcast)) {
            m_nextPeriodicTime = now + 10.0;
            m_lastBroadcast = state;
            flag = true;
        }
        for (int i = 0; i < clients.Count; i++) {
            NetworkClient networkClient = clients[i];
            if (networkClient.State == ServerJoinState.Playing && (m_sent.Add(networkClient) | flag)) {
                WeatherMessage weatherMessage = (WeatherMessage)MessageRegistry.Get(typeof(WeatherMessage)).Rent();
                weatherMessage.State = state.ToWire();
                send(networkClient, weatherMessage);
                WeathersSent++;
            }
        }
        if (m_sent.Count <= clients.Count) {
            return;
        }
        List<NetworkClient> list = expiredRecipients;
        list.Clear();
        HashSet<NetworkClient> hashSet = SimulationSync.IndexClients(clients, m_sent.Count, cleanupClients);
        IEnumerator<NetworkClient> enumerator = ((IEnumerable<NetworkClient>)m_sent).GetEnumerator();
        try {
            while (enumerator.MoveNext()) {
                NetworkClient current = enumerator.Current;
                if (!SimulationSync.CleanupContains(clients, current, hashSet)) {
                    list.Add(current);
                }
            }
        }
        finally {
            if (hashSet != null) {
                hashSet.Clear();
                cleanupClients = hashSet;
            }
            enumerator?.Dispose();
        }
        List<NetworkClient>.Enumerator enumerator2 = list.GetEnumerator();
        while (enumerator2.MoveNext()) {
            m_sent.Remove(enumerator2.Current);
        }
        list.Clear();
    }

    public void RemoveClient(NetworkClient client) {
        m_sent.Remove(client);
    }

    public void OnWeather(WeatherMessage message) {
        ArgumentNullException.ThrowIfNull(message, "message");
        WeathersReceived++;
        m_host.SetState(message.State);
    }

    private static bool Contains(IReadOnlyList<NetworkClient> list, NetworkClient client) {
        for (int i = 0; i < list.Count; i++) {
            if (list[i] == client) {
                return true;
            }
        }
        return false;
    }
}
