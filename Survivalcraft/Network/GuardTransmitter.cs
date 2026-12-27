using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using Comms;

namespace Game;

public sealed class GuardTransmitter : ITransmitter, IDisposable {
    private sealed class AddressEntry(double time) {
        public readonly TokenBucket Packets = new TokenBucket(50.0, 100.0, time);

        public readonly TokenBucket Bytes = new TokenBucket(16384.0, 32768.0, time);

        public readonly TokenBucket Raw = new TokenBucket(4.0, 8.0, time);

        public double LastSeen = time;

        public double OverBudgetStart = -1.0;

        public double LastOverBudget;

        public double BlockedUntil;

        public int BlocksCount;
    }

    private sealed class EndpointEntry(double time, bool server) {
        public readonly bool IsServer = server;

        public readonly TokenBucket Packets = (server ? new TokenBucket(2500.0, 5000.0, time) : new TokenBucket(400.0, 800.0, time));

        public readonly TokenBucket Bytes = (server ? new TokenBucket(2621440.0, 4194304.0, time) : new TokenBucket(65536.0, 1048576.0, time));

        public double LastSeen = time;
    }

    public const double UnknownPacketsRate = 50.0;

    public const double UnknownPacketsBurst = 100.0;

    public const double UnknownBytesRate = 16384.0;

    public const double UnknownBytesBurst = 32768.0;

    public const double GlobalPacketsRate = 2000.0;

    public const double GlobalPacketsBurst = 4000.0;

    public const double ConnectedPacketsRate = 400.0;

    public const double ConnectedPacketsBurst = 800.0;

    public const double ConnectedBytesRate = 65536.0;

    public const double ConnectedBytesBurst = 1048576.0;

    public const double RawPacketsRate = 4.0;

    public const double RawPacketsBurst = 8.0;

    public const double SustainedOverBudgetTime = 5.0;

    public const double OverBudgetGap = 1.0;

    public const double FirstTempBlockTime = 60.0;

    public const double RepeatTempBlockTime = 600.0;

    public const double EntryIdleTime = 60.0;

    public const double PrunePeriod = 10.0;

    public const int MaxEntries = 10000;

    private readonly Dictionary<IPAddress, AddressEntry> m_addresses = new Dictionary<IPAddress, AddressEntry>();

    private readonly Dictionary<IPEndPoint, EndpointEntry> m_endpoints = new Dictionary<IPEndPoint, EndpointEntry>();

    private readonly TokenBucket m_global;

    private readonly AddressEntry m_overflow;

    private readonly Func<double> m_clock;

    private volatile GuardPolicy m_policy = GuardPolicy.Empty;

    private volatile int m_entriesCount;

    private double m_lastPruneTime;

    public ITransmitter BaseTransmitter { get; set; }

    public GuardStats Stats { get; set; } = new GuardStats();

    public int MaxPacketSize => BaseTransmitter.MaxPacketSize;

    public IPEndPoint Address => BaseTransmitter.Address;

    public int EntriesCount => m_entriesCount;

    public GuardPolicy Policy {
        get {
            return m_policy;
        }
        set {
            m_policy = value ?? GuardPolicy.Empty;
        }
    }

    public event Action<Exception> Error;

    public event Action<string> Debug {
        add {
            BaseTransmitter.Debug += value;
        }
        remove {
            BaseTransmitter.Debug -= value;
        }
    }

    public event Action<Packet> PacketReceived;

    public GuardTransmitter(ITransmitter baseTransmitter, Func<double> clock = null) {
        BaseTransmitter = baseTransmitter ?? throw new ArgumentNullException("baseTransmitter");
        m_clock = clock ?? new Func<double>(Comm.GetTime);
        double num = (m_lastPruneTime = m_clock());
        m_global = new TokenBucket(2000.0, 4000.0, num);
        m_overflow = CreateAddressEntry(num);
        BaseTransmitter.Error += OnBaseError;
        BaseTransmitter.PacketReceived += OnPacket;
    }

    public void SendPacket(Packet packet) {
        BaseTransmitter.SendPacket(packet);
    }

    public void Dispose() {
        BaseTransmitter.Dispose();
    }

    private void OnBaseError(Exception error) {
        Action<Exception> action;
        if ((action = Error) != null) {
            action(error);
        }
    }

    private void OnPacket(Packet packet) {
        if (Filter(packet)) {
            Interlocked.Increment(ref Stats.Passed);
            PacketReceived?.Invoke(packet);
        }
    }

    private bool Filter(Packet packet) {
        if (packet.Address == null || packet.Bytes == null || packet.Bytes.Length > MaxPacketSize) {
            Interlocked.Increment(ref Stats.DroppedOversize);
            return false;
        }
        lock (m_addresses) {
            GuardPolicy policy = Policy;
            double num = m_clock();
            if (num - m_lastPruneTime >= 10.0) {
                Prune(num, policy);
            }
            IPAddress address = packet.Address.Address;
            if (policy.IsTempBlocked(address, num)) {
                Interlocked.Increment(ref Stats.DroppedBlocked);
                return false;
            }
            bool flag = policy.IsConnected(packet.Address);
            if (m_addresses.TryGetValue(address, out var value) && !flag && num < value.BlockedUntil) {
                Interlocked.Increment(ref Stats.DroppedBlocked);
                return false;
            }
            int num2 = packet.Bytes.Length;
            if (num2 > 0 && (packet.Bytes[0] & 0xF) == 1) {
                if (value == null) {
                    value = GetOrCreateAddressEntry(address, num);
                }
                value.LastSeen = num;
                if (!value.Raw.TryTake(num, 1.0)) {
                    Interlocked.Increment(ref Stats.DroppedRaw);
                    return false;
                }
                if (flag) {
                    return true;
                }
            }
            else {
                if (flag) {
                    bool flag2 = policy.IsServerEndpoint(packet.Address);
                    if (!m_endpoints.TryGetValue(packet.Address, out var value2) || value2.IsServer != flag2) {
                        value2 = new EndpointEntry(num, flag2);
                        m_endpoints[packet.Address] = value2;
                        UpdateEntriesCount();
                    }
                    value2.LastSeen = num;
                    if (TakeBoth(value2.Packets, value2.Bytes, num, num2)) {
                        return true;
                    }
                    Interlocked.Increment(ref Stats.DroppedConnected);
                    return false;
                }
                if (value == null) {
                    value = GetOrCreateAddressEntry(address, num);
                }
                value.LastSeen = num;
                if (!TakeBoth(value.Packets, value.Bytes, num, num2)) {
                    OverBudget(value, num);
                    Interlocked.Increment(ref Stats.DroppedUnknownRate);
                    return false;
                }
            }
            if (m_global.TryTake(num, 1.0)) {
                return true;
            }
            Interlocked.Increment(ref Stats.DroppedGlobalRate);
            return false;
        }
    }

    private static bool TakeBoth(TokenBucket packets, TokenBucket bytes, double time, int size) {
        packets.Refill(time);
        bytes.Refill(time);
        if (!packets.CanTake(1.0) || !bytes.CanTake(size)) {
            return false;
        }
        packets.Take(1.0);
        bytes.Take(size);
        return true;
    }

    private void OverBudget(AddressEntry entry, double time) {
        if (entry != m_overflow) {
            if (entry.OverBudgetStart < 0.0 || time - entry.LastOverBudget > 1.0) {
                entry.OverBudgetStart = time;
            }
            entry.LastOverBudget = time;
            if (time - entry.OverBudgetStart >= 5.0) {
                entry.BlockedUntil = time + ((entry.BlocksCount <= 0) ? 60.0 : 600.0);
                entry.BlocksCount++;
                entry.OverBudgetStart = -1.0;
                Interlocked.Increment(ref Stats.TempBlocks);
            }
        }
    }

    private AddressEntry GetOrCreateAddressEntry(IPAddress address, double time) {
        if (m_addresses.TryGetValue(address, out var value)) {
            return value;
        }
        if (EntriesCount >= 10000) {
            Interlocked.Increment(ref Stats.OverflowPackets);
            return m_overflow;
        }
        m_addresses.Add(address, value = CreateAddressEntry(time));
        UpdateEntriesCount();
        return value;
    }

    private static AddressEntry CreateAddressEntry(double time) {
        return new AddressEntry(time);
    }

    private void Prune(double time, GuardPolicy policy) {
        m_lastPruneTime = time;
        KeyValuePair<IPAddress, AddressEntry>[] array = m_addresses.ToArray();
        for (int i = 0; i < array.Length; i++)
        {
            KeyValuePair<IPAddress, AddressEntry> keyValuePair = array[i];
            AddressEntry value = keyValuePair.Value;
            if (time - value.LastSeen > 60.0 && value.BlockedUntil <= time && (value.BlocksCount == 0 || time - value.BlockedUntil > 600.0)) {
                m_addresses.Remove(keyValuePair.Key);
            }
        }
        KeyValuePair<IPEndPoint, EndpointEntry>[] array2 = m_endpoints.ToArray();
        for (int i = 0; i < array2.Length; i++)
        {
            KeyValuePair<IPEndPoint, EndpointEntry> keyValuePair2 = array2[i];
            if (!policy.IsConnected(keyValuePair2.Key) || time - keyValuePair2.Value.LastSeen > 60.0) {
                m_endpoints.Remove(keyValuePair2.Key);
            }
        }
        UpdateEntriesCount();
    }

    private void UpdateEntriesCount() {
        m_entriesCount = m_addresses.Count + m_endpoints.Count;
    }
}
