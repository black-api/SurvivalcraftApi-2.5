using System;
using System.Collections.Generic;

namespace Game;

public sealed class SimulationRateSync : ISimulationRateSync {
    private readonly ISimulationRate m_rate;

    private readonly HashSet<NetworkClient> m_sent = new HashSet<NetworkClient>();

    private double m_windowTime;

    private double m_windowGameTime;

    private byte m_lastMode;

    private float m_lastFactor;

    private float m_lastRate;

    private bool m_hasState;

    private List<NetworkClient> expiredRecipients = new List<NetworkClient>();

    private HashSet<NetworkClient> cleanupClients;

    public long RatesSent { get; private set; }

    public long RatesReceived { get; private set; }

    public SimulationRateSync(ISimulationRate rate) {
        m_rate = rate ?? throw new ArgumentNullException("rate");
    }

    public void ServerTick(double now, Action<NetworkClient, SimulationRateMessage> send, IReadOnlyList<NetworkClient> clients) {
        ArgumentNullException.ThrowIfNull(send, "transport");
        ArgumentNullException.ThrowIfNull(clients, "clients");
        float gameTimeFactor = m_rate.GameTimeFactor;
        gameTimeFactor = (float.IsNaN(gameTimeFactor) ? 1f : Math.Clamp(gameTimeFactor, 0f, 1024f));
        byte b = (byte)((gameTimeFactor == 0f) ? 2u : (m_rate.IsFastForward ? 1u : 0u));
        bool flag = !m_hasState || b != m_lastMode || gameTimeFactor != m_lastFactor;
        double num = now - m_windowTime;
        bool flag2 = default;
        if (flag || (b == 1 && num >= 1.0)) {
            double gameTime = m_rate.GameTime;
            float num2;
            if (b != 1) {
                num2 = 0f;
            }
            else {
                num2 = (flag ? EstimateFastForwardRate(gameTimeFactor) : BoundFastForwardRate((gameTime - m_windowGameTime) / num));
            }
            m_windowTime = now;
            m_windowGameTime = gameTime;
            if (flag || Math.Abs(num2 - m_lastRate) > 0.25f) {
                m_lastMode = b;
                m_lastFactor = gameTimeFactor;
                m_lastRate = num2;
                m_hasState = true;
                flag2 = true;
            }
        }
        for (int i = 0; i < clients.Count; i++) {
            NetworkClient networkClient = clients[i];
            if (networkClient.State == ServerJoinState.Playing && (m_sent.Add(networkClient) | flag2)) {
                SimulationRateMessage simulationRateMessage = (SimulationRateMessage)MessageRegistry.Get(typeof(SimulationRateMessage)).Rent();
                simulationRateMessage.Mode = b;
                simulationRateMessage.GameTimeFactor = gameTimeFactor;
                simulationRateMessage.FastForwardRate = m_lastRate;
                send(networkClient, simulationRateMessage);
                RatesSent++;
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
        for (int i = 0; i < list.Count; i++) {
            m_sent.Remove(list[i]);
        }
        list.Clear();
    }

    private float EstimateFastForwardRate(float factor) {
        double num = m_rate.FrameDuration;
        if (!(num > 0.0) || double.IsInfinity(num)) {
            num = 1.0 / 60.0;
        }
        float num2 = SubsystemTime.CalculateGameTimeDelta(0.05f, factor);
        return BoundFastForwardRate((double)((float)SubsystemTime.GetHostFastForwardUpdatesPerFrame((float)num, factor, hasRemoteClients: true) * num2) / num);
    }

    private static float BoundFastForwardRate(double rate) {
        if (double.IsNaN(rate)) {
            return 0f;
        }
        if (rate < 0.0) {
            return 0f;
        }
        if (rate > 60.0) {
            return 60f;
        }
        return (float)rate;
    }

    public void RemoveClient(NetworkClient client) {
        m_sent.Remove(client);
    }

    public void OnRate(SimulationRateMessage message) {
        ArgumentNullException.ThrowIfNull(message, "message");
        RatesReceived++;
        m_rate.ApplyServerRate(message.Mode, message.GameTimeFactor, message.FastForwardRate);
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
