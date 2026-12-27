using System;
using System.Collections.Generic;

namespace Game;

public sealed class SimulationSync {
    private readonly ISimulationClock m_clock;

    private readonly Func<double> m_receiptClock;

    private readonly ISimulationRateSync m_rate;

    private readonly HashSet<NetworkClient> m_environmentSent = new HashSet<NetworkClient>();

    private readonly HashSet<NetworkClient> m_timeSyncSent = new HashSet<NetworkClient>();

    private double m_timeSyncReceivedAt;

    private double m_nextTimeSyncTime = double.MinValue;

    private (long Season, double Offset, float Starts)? m_environment;

    private List<NetworkClient> expiredRecipients = new List<NetworkClient>();

    private HashSet<NetworkClient> cleanupClients;

    public IWeatherSync Weather { get; }

    public long TimeSyncsSent { get; private set; }

    public long EnvironmentsSent { get; private set; }

    public long TimeSyncsReceived { get; private set; }

    public long EnvironmentsReceived { get; private set; }

    public long ClockJumps { get; private set; }

    public double EstimatedServerGameTime { get; private set; } = double.NaN;

    public double SimulationTime => m_clock.GameTime;

    public double ClockOffset => EstimatedServerGameTime - SimulationTime;

    public SimulationSync(ISimulationClock clock, IWeatherSync weather = null, ISimulationRateSync rate = null, Func<double> receiptClock = null) {
        m_clock = clock ?? throw new ArgumentNullException("clock");
        Weather = weather;
        m_rate = rate;
        m_receiptClock = receiptClock;
    }

    public double EstimateServerGameTimeNow() {
        double num = EstimatedServerGameTime;
        if (!double.IsNaN(num)) {
            Func<double> receiptClock = m_receiptClock;
            if (receiptClock == null) {
                return num;
            }
            num += Math.Max(receiptClock() - m_timeSyncReceivedAt, 0.0);
        }
        return num;
    }

    public static bool GetsWorldMessages(NetworkClient client) {
        ServerJoinState state = client.State;
        return state == ServerJoinState.SendingSnapshot || state == ServerJoinState.Spawning || state == ServerJoinState.Playing;
    }

    public static double SanitizeTimeOfDayOffset(double offset) {
        if (!double.IsNaN(offset)) {
            return Math.Max(-1000000000.0, Math.Min(1000000000.0, offset));
        }
        return 0.0;
    }

    public void ServerTick(double now, NetTransport transport, IReadOnlyList<NetworkClient> clients) {
        ArgumentNullException.ThrowIfNull(transport, "transport");
        ServerTick(now, (NetworkClient client, Message message) => {
            transport.Send(client, message);
        }, clients);
    }

    internal void ServerTick(double now, Action<NetworkClient, Message> send, IReadOnlyList<NetworkClient> clients) {
        ArgumentNullException.ThrowIfNull(send, "send");
        ArgumentNullException.ThrowIfNull(clients, "clients");
        float num = WorldSnapshot.WrapTimeOfYear(m_clock.TimeOfYear);
        double num2 = SanitizeTimeOfDayOffset(m_clock.TimeOfDayOffset);
        float num3 = WorldSnapshot.WrapTimeOfYear(m_clock.StartsTimeOfYear);
        (long, double, float) tuple = ((long)Math.Round((double)num / 0.0001), num2, num3);
        (long, double, float)? environment = m_environment;
        (long, double, float) tuple2 = tuple;
        bool hasValue = environment.HasValue;
        int num4;
        if (!hasValue) {
            num4 = 0;
        }
        else if (!hasValue) {
            num4 = 0;
        }
        else {
            (long, double, float) valueOrDefault = environment.GetValueOrDefault();
            num4 = ((valueOrDefault.Item1 != tuple2.Item1 || valueOrDefault.Item2 != tuple2.Item2 || valueOrDefault.Item3 != tuple2.Item3) ? 1 : 0);
        }
        bool flag = (byte)num4 != 0;
        m_environment = tuple;
        for (int i = 0; i < clients.Count; i++) {
            NetworkClient networkClient = clients[i];
            if (GetsWorldMessages(networkClient) && (m_environmentSent.Add(networkClient) | flag)) {
                NetworkClient arg = networkClient;
                EnvironmentMessage environmentMessage = (EnvironmentMessage)MessageRegistry.Get(typeof(EnvironmentMessage)).Rent();
                environmentMessage.TimeOfYear = num;
                environmentMessage.TimeOfDayOffset = num2;
                environmentMessage.StartsTimeOfYear = num3;
                send(arg, environmentMessage);
                EnvironmentsSent++;
            }
        }
        bool flag2 = false;
        HashSet<NetworkClient> hashSet = m_environmentSent;
        while (true) {
            HashSet<NetworkClient> hashSet2 = hashSet;
            if (hashSet2.Count > clients.Count) {
                HashSet<NetworkClient> hashSet3 = IndexClients(clients, hashSet2.Count, cleanupClients);
                expiredRecipients.Clear();
                IEnumerator<NetworkClient> enumerator = ((IEnumerable<NetworkClient>)hashSet2).GetEnumerator();
                try {
                    while (enumerator.MoveNext()) {
                        NetworkClient current = enumerator.Current;
                        if (!CleanupContains(clients, current, hashSet3)) {
                            expiredRecipients.Add(current);
                        }
                    }
                }
                finally {
                    if (hashSet3 != null) {
                        hashSet3.Clear();
                        cleanupClients = hashSet3;
                    }
                    enumerator.Dispose();
                }
                for (int j = 0; j < expiredRecipients.Count; j++) {
                    hashSet2.Remove(expiredRecipients[j]);
                }
                expiredRecipients.Clear();
            }
            if (flag2) {
                break;
            }
            flag2 = true;
            hashSet = m_timeSyncSent;
        }
        bool flag3;
        if (flag3 = now >= m_nextTimeSyncTime) {
            m_nextTimeSyncTime = Math.Max(now, m_nextTimeSyncTime + 0.5);
        }
        double gameTime = NetSerialization.ClampTime(m_clock.GameTime);
        double totalElapsedGameTime = NetSerialization.ClampTime(m_clock.TotalElapsedGameTime);
        for (int i = 0; i < clients.Count; i++) {
            NetworkClient networkClient = clients[i];
            if ((uint)(networkClient.State - 5) <= 1u && (m_timeSyncSent.Add(networkClient) | flag3)) {
                NetworkClient arg2 = networkClient;
                TimeSyncMessage timeSyncMessage = (TimeSyncMessage)MessageRegistry.Get(typeof(TimeSyncMessage)).Rent();
                timeSyncMessage.GameTime = gameTime;
                timeSyncMessage.TotalElapsedGameTime = totalElapsedGameTime;
                send(arg2, timeSyncMessage);
                TimeSyncsSent++;
            }
        }
        Weather?.ServerTick(now, send, clients);
        m_rate?.ServerTick(now, send, clients);
    }

    public void RemoveClient(NetworkClient client) {
        m_environmentSent.Remove(client);
        m_timeSyncSent.Remove(client);
        Weather?.RemoveClient(client);
        m_rate?.RemoveClient(client);
    }

    public bool OnTimeSync(TimeSyncMessage message, float delay) {
        ArgumentNullException.ThrowIfNull(message, "message");
        TimeSyncsReceived++;
        double num = ((!float.IsFinite(delay) || delay < 0f) ? 0.0 : ((double)delay * 0.5));
        m_timeSyncReceivedAt = m_receiptClock?.Invoke() ?? 0.0;
        EstimatedServerGameTime = message.GameTime + num;
        bool flag = m_clock.CorrectClocks(EstimatedServerGameTime - m_clock.GameTime);
        if (flag) {
            ClockJumps++;
        }
        double num2 = message.TotalElapsedGameTime - message.GameTime;
        double gameTime;
        double num3 = m_clock.TotalElapsedGameTime + (double)m_clock.GameTimeDelta - (gameTime = m_clock.GameTime);
        if (Math.Abs(num2 - num3) > 0.01) {
            m_clock.SetTotalElapsedGameTime(gameTime + num2 - (double)m_clock.GameTimeDelta);
        }
        return flag;
    }

    public void OnEnvironment(EnvironmentMessage message) {
        ArgumentNullException.ThrowIfNull(message, "message");
        EnvironmentsReceived++;
        m_clock.SetEnvironment(message.TimeOfYear, message.TimeOfDayOffset, message.StartsTimeOfYear);
    }

    public void OnWeather(WeatherMessage message) {
        Weather?.OnWeather(message);
    }

    public void OnRate(SimulationRateMessage message) {
        m_rate?.OnRate(message);
    }

    private static bool Contains(IReadOnlyList<NetworkClient> list, NetworkClient client) {
        for (int i = 0; i < list.Count; i++) {
            if (list[i] == client) {
                return true;
            }
        }
        return false;
    }

    internal static HashSet<NetworkClient> IndexClients(IReadOnlyList<NetworkClient> clients, int trackedCount, HashSet<NetworkClient> reusableIndex) {
        if (trackedCount >= 16 && clients != null && ((object)clients.GetType() == typeof(List<NetworkClient>) || (object)clients.GetType() == typeof(NetworkClient[]))) {
            int count = clients.Count;
            if (count >= 16) {
                if (reusableIndex == null) {
                    reusableIndex = new HashSet<NetworkClient>(count, ReferenceEqualityComparer.Instance);
                }
                else {
                    reusableIndex.Clear();
                }
                int num = 0;
                do {
                    reusableIndex.Add(clients[num]);
                    num++;
                }
                while (num < count);
                return reusableIndex;
            }
        }
        return null;
    }

    internal static bool CleanupContains(IReadOnlyList<NetworkClient> clients, NetworkClient targetClient, HashSet<NetworkClient> activeIndex) {
        return activeIndex?.Contains(targetClient) ?? Contains(clients, targetClient);
    }
}
