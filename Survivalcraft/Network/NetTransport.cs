using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using Comms;
using Engine;

namespace Game;

public sealed class NetTransport {
    public static readonly byte[] ConnectRequestMagic = PayloadMagic.Make("SCCR");

    public const int MaxConnectRequestSize = 1024;

    public const int MaxPendingConnectRequests = 32;

    public const int MaxPendingConnectRequestsPerAddress = 4;

    public const int MaxPendingDiscoveryRequests = 256;

    public const int MaxPendingDiscoveredEvents = 256;

    private const long MaxQueuedEventBytes = 8388608L;

    private volatile Func<double> m_clock;

    private readonly ConcurrentQueue<NetEvent> m_events = new ConcurrentQueue<NetEvent>();

    private readonly List<NetBundler> m_heldBundlers = new List<NetBundler>();

    private readonly List<NetBundler> m_dirtyBundlers = new List<NetBundler>();

    private readonly Writer m_scratch = new Writer();

    private volatile bool m_isStopping;

    private volatile bool m_isPaused;

    private readonly object m_requestLock = new object();

    private readonly Dictionary<IPAddress, int> m_pendingConnectRequestsByAddress = new Dictionary<IPAddress, int>();

    private int m_pendingConnectRequests;

    private int m_pendingDiscoveryRequests;

    private int m_pendingDiscoveredEvents;

    private readonly Dictionary<IPAddress, TokenBucket> m_refusalBuckets = new Dictionary<IPAddress, TokenBucket>();

    private double m_refusalBucketsPruneTime;

    private double m_heldTime;

    private double m_lastDrainTime = double.NaN;

    private IBulkSource[] m_bulkSources = Array.Empty<IBulkSource>();

    private TokenBucket m_listenBucket;

    private readonly Queue<(NetworkClient Client, int AvailablePackets)> m_bulkCandidates = new Queue<(NetworkClient, int)>();

    private readonly List<NetworkClient> m_bulkClients = new List<NetworkClient>();

    private readonly HashSet<NetBundler> m_bulkBundlers = new HashSet<NetBundler>();

    private NetworkClient m_lastBulkClient;

    private long m_queuedEventBytes;

    private volatile bool m_capQueuedBytes;

    private volatile bool m_queueOverflowed;

    private Dictionary<Type, double> m_transportErrorTimesByType = new Dictionary<Type, double>();

    private Dictionary<Type, double> m_bulkErrorTimesByType = new Dictionary<Type, double>();

    private Queue<BandwidthBudget> m_candidateBudgets;

    private Queue<int> m_candidateWindows;

    public double ListenTokens => m_listenBucket?.Tokens ?? 262144.0;

    public Peer Peer { get; set; }

    public NetworkRole Role { get; set; }

    public Func<double> Clock {
        get {
            return m_clock;
        }
        set {
            m_clock = value ?? new Func<double>(Comm.GetTime);
        }
    }

    public MessageDispatcher Dispatcher { get; set; }

    public NetStats Stats { get; set; }

    public int LastDrainFrame { get; set; }

    public int Tick { get; set; }

    public NetBundler ServerBundler { get; set; }

    public bool IsStopping {
        get {
            return m_isStopping;
        }
        set {
            m_isStopping = value;
        }
    }

    public byte[] StoppingRefusalData { get; set; }

    public bool IsPaused {
        get {
            return m_isPaused;
        }
        set {
            m_isPaused = value;
        }
    }

    public byte[] PausedRefusalData { get; set; }

    public byte[] BusyRefusalData { get; set; }

    public int QueuedEventsCount => m_events.Count;

    public long QueuedEventBytes => Interlocked.Read(in m_queuedEventBytes);

    public bool CapQueuedBytes {
        get {
            return m_capQueuedBytes;
        }
        set {
            m_capQueuedBytes = value;
        }
    }

    public bool QueueOverflowed => m_queueOverflowed;

    public Func<NetworkClient, int> UnackedPacketsCounter { get; set; }

    public int BulkSourcesCount => m_bulkSources.Length;

    public int DirtyBundlersCount => m_dirtyBundlers.Count;

    public int HeldBundlersCount => m_heldBundlers.Count;

    internal static GuardTransmitter FindGuard(Peer peer) {
        ITransmitter transmitter = peer.Comm.Transmitter;
        while (!(transmitter is GuardTransmitter) && transmitter is IWrapperTransmitter wrapperTransmitter) {
            transmitter = wrapperTransmitter.BaseTransmitter;
        }
        return transmitter as GuardTransmitter;
    }

    public static int GetClientBytesPerSecond(NetworkClient client) {
        return BandwidthBudget.GetDefaultBytesPerSecond(client.IsLan);
    }

    public BandwidthBudget GetBudget(NetworkClient client) {
        if (client == null) {
            throw new ArgumentNullException("client");
        }
        if (client.Budget == null) {
            client.IsLan = BandwidthBudget.IsLanAddress(client.PeerData.Address?.Address);
            client.Budget = new BandwidthBudget(GetClientBytesPerSecond(client));
        }
        return client.Budget;
    }

    private BandwidthBudget GetBudgetOf(NetBundler bundler) {
        if (!(bundler.Remote?.Tag is NetworkClient networkClient) || networkClient.Bundler != bundler) {
            return null;
        }
        return GetBudget(networkClient);
    }

    private int GetUnackedPacketsCount(NetworkClient client) {
        Func<NetworkClient, int> unackedPacketsCounter = UnackedPacketsCounter;
        if (unackedPacketsCounter == null) {
            try {
                return Peer.Comm.GetUnackedPacketsCount(client.PeerData.Address);
            }
            catch (Exception) {
                return int.MaxValue;
            }
        }
        return unackedPacketsCounter(client);
    }

    private List<NetworkClient> GetAcceptedClients() {
        m_bulkClients.Clear();
        IReadOnlyList<PeerData> peers;
        try {
            peers = Peer.Peers;
        }
        catch (Exception) {
            goto IL_0074;
        }
        foreach (PeerData item2 in peers) {
            if (item2.Tag is NetworkClient item) {
                m_bulkClients.Add(item);
            }
        }
        goto IL_0074;
        IL_0074:
        return m_bulkClients;
    }

    private void RequeueIfPending(NetBundler bundler) {
        if (bundler.HasPendingData && !m_dirtyBundlers.Contains(bundler)) {
            m_dirtyBundlers.Add(bundler);
        }
    }

    private void FlushWithBulk() {
        double now = Clock();
        List<NetworkClient> acceptedClients = GetAcceptedClients();
        foreach (NetworkClient item in acceptedClients) {
            GetBudget(item).Refill(now);
        }
        NetBundler[] array = m_dirtyBundlers.ToArray();
        m_dirtyBundlers.Clear();
        foreach (NetBundler netBundler in array) {
            BandwidthBudget budgetOf = GetBudgetOf(netBundler);
            SendChannel(netBundler, 0, budgetOf);
            SendChannel(netBundler, 2, budgetOf);
            SendChannel(netBundler, 3, budgetOf);
            if (netBundler.HasReceived) {
                budgetOf?.Spend(netBundler.GetPendingBytes(1));
            }
        }
        m_bulkBundlers.Clear();
        FlushBulk(acceptedClients, now);
        foreach (NetBundler bundler in array) {
            SendChannel(bundler, 1);
            RequeueIfPending(bundler);
        }
        foreach (NetBundler bulkBundler in m_bulkBundlers) {
            if (Array.IndexOf(array, bulkBundler) < 0) {
                SendChannel(bulkBundler, 1);
                RequeueIfPending(bulkBundler);
            }
        }
        m_bulkBundlers.Clear();
    }

    private void FlushBulk(List<NetworkClient> clients, double now) {
        if (m_listenBucket == null) {
            m_listenBucket = new TokenBucket(1048576.0, 262144.0, now);
        }
        m_listenBucket.Refill(now);
        if (m_listenBucket.Tokens <= 0.0 || clients.Count == 0) {
            return;
        }
        if (m_candidateBudgets == null) {
            m_candidateWindows = new Queue<int>();
            m_candidateBudgets = new Queue<BandwidthBudget>();
        }
        m_candidateBudgets.Clear();
        m_candidateWindows.Clear();
        m_bulkCandidates.Clear();
        int num = clients.IndexOf(m_lastBulkClient);
        if (num < 0) {
            m_lastBulkClient = null;
        }
        int num2 = num + 1;
        for (int i = 0; i < clients.Count; i++)
        {
            NetworkClient networkClient = clients[(num2 + i) % clients.Count];
            NetBundler bundler = networkClient.Bundler;
            BandwidthBudget budget;
            if (!networkClient.IsSuspended && !bundler.IsForgotten && !bundler.HasProtocolError && bundler.HasReceived && !((budget = GetBudget(networkClient)).Tokens <= 0.0)) {
                int window = budget.GetWindow(networkClient.PeerData.Ping);
                int unackedPacketsCount = GetUnackedPacketsCount(networkClient);
                if (unackedPacketsCount < window) {
                    m_candidateBudgets.Enqueue(budget);
                    m_candidateWindows.Enqueue(window);
                    m_bulkCandidates.Enqueue((networkClient, unackedPacketsCount));
                }
            }
        }
        (NetworkClient, int) result;
        while (m_listenBucket.Tokens > 0.0 && m_bulkCandidates.TryDequeue(out result)) {
            NetworkClient item = result.Item1;
            BandwidthBudget budget = m_candidateBudgets.Dequeue();
            int window = m_candidateWindows.Dequeue();
            int num3 = TakeBulk(item, budget);
            if (num3 > 0) {
                m_lastBulkClient = item;
                int num4 = result.Item2 + BandwidthBudget.GetPackets(num3);
                if (!(budget.Tokens <= 0.0) && num4 < window) {
                    m_candidateBudgets.Enqueue(budget);
                    m_candidateWindows.Enqueue(window);
                    m_bulkCandidates.Enqueue((item, num4));
                }
            }
        }
        m_candidateBudgets.Clear();
        m_candidateWindows.Clear();
        m_bulkCandidates.Clear();
    }

    private int TakeBulk(NetworkClient client, BandwidthBudget budget) {
        NetBundler bundler = client.Bundler;
        int budgetBytes = (int)Math.Max(Math.Min(Math.Min(budget.Tokens, m_listenBucket.Tokens), NetBundler.GetBundleLimit(1) - 17), 1.0);
        IBulkSource[] bulkSources = m_bulkSources;
        int num = default;
        Message message = default;
        foreach (IBulkSource bulkSource in bulkSources) {
            try {
                num = 0;
                TerrainReplicator obj = bulkSource as TerrainReplicator;
                MessageInfo info;
                byte[] payload;
                int length;
                if (obj != null) {
                    if (!obj.HasData(client)) {
                        continue;
                    }
                    message = ((TerrainReplicator)bulkSource).TakeNext(client, budgetBytes);
                    if (message == null) {
                        continue;
                    }
                    num = 3;
                    info = MessageRegistry.Get(message.GetType());
                    if (info != null) {
                        if (info.IsBulk && info.Direction != NetDirection.ClientToServer) {
                            num = 1;
                            payload = Serialize(info, message);
                            length = payload.Length;
                            goto IL_019f;
                        }
                        info.Return(message);
                    }
                    LogBulkError(bulkSource, "Bulk source {0} returned {1}, not a registered server-to-client bulk message", bulkSource.GetType().Name, message.GetType().Name);
                    continue;
                }
                message = null;
                if (!bulkSource.TryTakeBulk(bundler, budgetBytes, out info, out payload, out length)) {
                    continue;
                }
                if (info == null || !info.IsBulk || info.Direction == NetDirection.ClientToServer) {
                    throw new InvalidDataException(string.Format("Bulk source {0} returned {1}, not a registered server-to-client bulk message", bulkSource.GetType().Name, (info != null) ? info.Type.Name : "<null>"));
                }
                goto IL_019f;
                IL_019f:
                int num2;
                if (message == null) {
                    num2 = AppendBulk(bundler, budget, info, payload, length);
                }
                else {
                    num = 2;
                    bundler.AppendBulk(info, payload, length, Tick);
                    num = 3;
                    num2 = NetBundler.GetPackedSize(info.Id) + NetBundler.GetPackedSize(length) + length;
                    budget.Spend(num2);
                    m_listenBucket.Take(BandwidthBudget.GetWireBytes(num2));
                    Stats.BulkSent.Add(length);
                    m_bulkBundlers.Add(bundler);
                }
                if (num2 <= 0) {
                    continue;
                }
                return num2;
            }
            catch (Exception ex) when (num < 3) {
                string format;
                object obj2;
                if (num != 0 && message != null) {
                    format = ((num == 1) ? "Bulk message {0} for {1} failed to serialize: {2}" : "Bulk message {0} for {1} not sent: {2}");
                    obj2 = message;
                }
                else {
                    format = "Bulk source {0} failed for {1}: {2}";
                    obj2 = bulkSource;
                }
                string name = obj2.GetType().Name;
                LogBulkError(bulkSource, format, name, client, ex.Message);
            }
        }
        return 0;
    }

    private int AppendBulk(NetBundler bundler, BandwidthBudget budget, MessageInfo info, byte[] payload, int length) {
        if (info == null || !info.IsBulk || info.Direction == NetDirection.ClientToServer || payload == null || length < 0 || length > payload.Length) {
            throw new InvalidDataException("Invalid server bulk payload.");
        }
        bundler.AppendBulk(info, payload, length, Tick);
        int num = NetBundler.GetPackedSize(info.Id) + NetBundler.GetPackedSize(length) + length;
        budget.Spend(num);
        m_listenBucket.Take(BandwidthBudget.GetWireBytes(num));
        Stats.BulkSent.Add(length);
        m_bulkBundlers.Add(bundler);
        return num;
    }

    private void LogBulkError(IBulkSource source, string format, params object[] args) {
        Stats.BulkErrors++;
        double num = Clock();
        Type type;
        if (!m_bulkErrorTimesByType.TryGetValue(type = source.GetType(), out var value) || !(num - value < 1.0)) {
            m_bulkErrorTimesByType[type] = num;
            Log.Error(string.Format(format + " (Net/Bulk)", args));
        }
    }

    public NetTransport(Peer peer, NetworkRole role, Func<double> clock, bool discoveryOnly = false)
        : this(peer, role) {
        if (!discoveryOnly) {
            NetworkManager.Role = role;
        }
        if (clock != null) {
            Clock = clock;
        }
    }

    public NetTransport(Peer peer, NetworkRole role) {
        Peer = peer ?? throw new ArgumentNullException("peer");
        if (role != NetworkRole.Server && role != NetworkRole.Client) {
            throw new ArgumentException("Role must be Server or Client.");
        }
        Role = role;
        m_clock = Comm.GetTime;
        Dispatcher = new MessageDispatcher(role);
        Stats = new NetStats();
        LastDrainFrame = -1;
        if (role == NetworkRole.Server) {
            Peer.ConnectRequest += (PeerPacket p) => {
                Guard(() => {
                    OnServerConnectRequest(p);
                });
            };
            Peer.PeerDiscoveryRequest += (Packet p) => {
                Guard(() => {
                    OnServerDiscoveryRequest(p);
                });
            };
        }
        else {
            Peer.ConnectRequest += (PeerPacket p) => {
                Interlocked.Increment(ref Stats.ConnectRequestsDropped);
            };
            Peer.PeerDiscoveryRequest += (Packet _) => {
            };
        }
        Peer.DataMessageReceived += (PeerPacket p) => {
            Guard(() => {
                OnDataMessageReceived(p);
            });
        };
        Peer.PeerDiscovered += (Packet p) => {
            Guard(() => {
                OnPeerDiscovered(p);
            });
        };
        Peer.ConnectAccepted += (PeerPacket p) => {
            Guard(() => {
                Enqueue(NetEvent.Create(NetEventKind.ConnectAccepted, p.PeerData, p.PeerData.Address, p.Bytes, m_clock()));
            });
        };
        Peer.ConnectRefused += (Packet p) => {
            Guard(() => {
                Enqueue(NetEvent.Create(NetEventKind.ConnectRefused, null, p.Address, p.Bytes, m_clock()));
            });
        };
        Peer.ConnectTimedOut += (IPEndPoint address) => {
            Guard(() => {
                Enqueue(NetEvent.Create(NetEventKind.ConnectTimedOut, null, address, null, m_clock()));
            });
        };
        Peer.Disconnected += () => {
            Guard(() => {
                Enqueue(NetEvent.Create(NetEventKind.Disconnected, null, null, null, m_clock()));
            });
        };
        Peer.PeerDisconnected += (PeerData p) => {
            Guard(() => {
                Enqueue(new NetEvent(NetEventKind.PeerDisconnected, p, p.Address, null, m_clock(), null));
            });
        };
        Peer.Error += (Exception ex) => {
            Guard(() => {
                OnError(ex);
            });
        };
    }

    private static void Guard(Action action) {
        try {
            action();
        }
        catch (Exception arg) {
            try {
                Log.Error($"Comms handler failed: {arg} (Net/Transport)");
            }
            catch {
            }
        }
    }

    public static Peer CreatePeer(int port, int limitBytesPerSecond = 0) {
        ITransmitter baseTransmitter = new GuardTransmitter(new UdpTransmitter(port));
        if (limitBytesPerSecond > 0) {
            baseTransmitter = new LimiterTransmitter(baseTransmitter, limitBytesPerSecond);
        }
        baseTransmitter = new DiagnosticTransmitter(baseTransmitter, new DiagnosticStats());
        Peer peer = new Peer(baseTransmitter);
        ProtocolSettings.Apply(peer);
        return peer;
    }

    public static DiagnosticStats GetWireStats(NetTransport transport) {
        return GetWireStats(transport?.Peer);
    }

    public static DiagnosticStats GetWireStats(Peer peer) {
        return (peer?.Comm.Transmitter as DiagnosticTransmitter)?.Stats;
    }

    public void AddBulkSource(IBulkSource source) {
        if (source == null) {
            throw new ArgumentNullException("source");
        }
        if (Role != NetworkRole.Server) {
            throw new InvalidOperationException("Bulk sources are for servers.");
        }
        if (Array.IndexOf(m_bulkSources, source) < 0) {
            List<IBulkSource> list = new List<IBulkSource>(m_bulkSources) { source };
            m_bulkSources = list.ToArray();
        }
    }

    public void RemoveBulkSource(IBulkSource source) {
        if (source != null && Array.IndexOf(m_bulkSources, source) >= 0) {
            List<IBulkSource> list = new List<IBulkSource>(m_bulkSources);
            list.Remove(source);
            m_bulkSources = list.ToArray();
        }
    }

    public void Drain(double maxSeconds, INetEventSink session) {
        if (session == null) {
            throw new ArgumentNullException("sink");
        }
        LastDrainFrame = Time.FrameIndex;
        double num = m_clock();
        if (!double.IsNaN(m_lastDrainTime)) {
            double num2 = Math.Clamp(num - m_lastDrainTime, 0.0, 1.0);
            m_heldTime += num2;
        }
        m_lastDrainTime = num;
        long messagesDispatched = Stats.MessagesDispatched;
        ProcessHeld(session, m_heldTime);
        if (Stats.MessagesDispatched != messagesDispatched && m_clock() - num >= maxSeconds) {
            return;
        }
        NetEvent result;
        while (m_events.TryDequeue(out result)) {
            if (result.Kind == NetEventKind.Data && result.Bytes != null) {
                Interlocked.Add(ref m_queuedEventBytes, -result.Bytes.Length);
            }
            try {
                HandleEvent(result, session);
            }
            catch (Exception arg) {
                Log.Error($"{result.Kind} event handling failed: {arg} (Net/Transport)");
            }
            if (m_clock() - num >= maxSeconds) {
                break;
            }
        }
    }

    internal void SendBundle(NetBundler bundler, Message message) {
        if (bundler != null && !bundler.IsForgotten && !bundler.HasProtocolError) {
            MessageInfo infoForSend = GetInfoForSend(message);
            Append(bundler, infoForSend, Serialize(infoForSend, message));
        }
    }

    public void Send(NetworkClient client, Message message) {
        NetBundler netBundler = ((client == null) ? ServerBundler : client.Bundler);
        if (netBundler == null) {
            throw new InvalidOperationException((client == null) ? "No server connection to send to." : "No bundler.");
        }
        MessageInfo infoForSend = GetInfoForSend(message);
        Append(netBundler, infoForSend, Serialize(infoForSend, message));
    }

    public void SendToAll(Message message) {
        if (Role != NetworkRole.Server) {
            throw new InvalidOperationException("SendToAll is for servers.");
        }
        MessageInfo infoForSend = GetInfoForSend(message);
        byte[] bytes = Serialize(infoForSend, message);
        foreach (PeerData peer in Peer.Peers) {
            if (peer.Tag is NetworkClient networkClient) {
                Append(networkClient.Bundler, infoForSend, bytes);
            }
        }
    }

    public void Flush() {
        Tick++;
        if (Role == NetworkRole.Server && m_bulkSources.Length != 0) {
            FlushWithBulk();
        }
        else if (m_dirtyBundlers.Count != 0) {
            NetBundler[] array = m_dirtyBundlers.ToArray();
            m_dirtyBundlers.Clear();
            NetBundler[] array2 = array;
            foreach (NetBundler bundler in array2) {
                FlushBundler(bundler);
            }
        }
    }

    public void FlushImmediate(NetworkClient client) {
        NetBundler netBundler = ((client == null) ? ServerBundler : client.Bundler);
        if (netBundler != null) {
            m_dirtyBundlers.Remove(netBundler);
            FlushBundler(netBundler);
        }
    }

    public void FlushBundler(NetBundler bundler) {
        for (int i = 0; i < 4; i++)
        {
            SendChannel(bundler, i);
        }
        RequeueIfPending(bundler);
    }

    private void SendChannel(NetBundler bundler, int channel, BandwidthBudget budget = null) {
        bool flag = Role == NetworkRole.Server && !bundler.HasReceived && channel != 0;
        if (flag && channel == 1) {
            return;
        }
        List<byte[]> list = bundler.TakeBundles(channel);
        if (list == null) {
            return;
        }
        if (flag) {
            Stats.O6Drops += list.Count;
            return;
        }
        try {
            Peer.SendDataMessages(bundler.Remote, NetBundler.GetDeliveryMode(channel), list);
            foreach (byte[] item in list) {
                Stats.BundlesSent[channel].Add(item.Length);
                budget?.Spend(item.Length);
            }
            if (channel == 0) {
                bundler.RecordOrderedSent(m_clock());
            }
        }
        catch (Exception) {
            Stats.SendFailures += list.Count;
        }
    }

    private void Append(NetBundler bundler, MessageInfo info, byte[] bytes) {
        if (!bundler.IsForgotten) {
            bundler.Append(info, bytes, bytes.Length, Role == NetworkRole.Client, Tick);
            if (!m_dirtyBundlers.Contains(bundler)) {
                m_dirtyBundlers.Add(bundler);
            }
        }
    }

    private MessageInfo GetInfoForSend(Message msg) {
        if (msg == null) {
            throw new ArgumentNullException("message");
        }
        MessageInfo messageInfo = MessageRegistry.Get(msg.GetType()) ?? throw new InvalidOperationException($"Message {msg.GetType().Name} is not registered.");
        if ((Role == NetworkRole.Server && messageInfo.Direction == NetDirection.ClientToServer) || (Role != NetworkRole.Server && messageInfo.Direction == NetDirection.ServerToClient)) {
            throw new InvalidOperationException(msg.GetType().Name + " cannot be sent in this direction.");
        }
        if (messageInfo.IsBulk) {
            throw new InvalidOperationException(msg.GetType().Name + " is bulk; it is scheduled by the bulk queue.");
        }
        return messageInfo;
    }

    private byte[] Serialize(MessageInfo info, Message msg) {
        m_scratch.Length = 0;
        msg.Write(m_scratch);
        byte[] bytes = m_scratch.GetBytes();
        info.Return(msg);
        return bytes;
    }

    public void Forget(NetworkClient client) {
        if (client != null) {
            Forget(client.Bundler);
        }
    }

    public void Forget(NetBundler bundler) {
        if (bundler != null) {
            bundler.IsForgotten = true;
            bundler.Discard();
            if (m_lastBulkClient != null && m_lastBulkClient.Bundler == bundler) {
                m_lastBulkClient = null;
            }
            m_dirtyBundlers.Remove(bundler);
            if (bundler.IsInHeldList) {
                bundler.IsInHeldList = false;
                m_heldBundlers.Remove(bundler);
            }
        }
    }

    private void ProcessHeld(INetEventSink session, double now) {
        if (m_heldBundlers.Count == 0) {
            return;
        }
        NetBundler[] array = m_heldBundlers.ToArray();
        int num = 0;
        do {
            NetBundler netBundler = array[num];
            if (netBundler.IsInHeldList) {
                try {
                    MessageDispatcher dispatcher = Dispatcher;
                    object remote2;
                    if (Role == NetworkRole.Server) {
                        PeerData remote = netBundler.Remote;
                        if (remote != null) {
                            remote2 = remote.Tag as NetworkClient;
                            goto IL_0063;
                        }
                    }
                    remote2 = null;
                    goto IL_0063;
                    IL_0063:
                    if (!dispatcher.ProcessHeld(netBundler, (NetworkClient)remote2, now, session, Stats)) {
                        goto IL_009b;
                    }
                }
                catch (Exception arg) {
                    Log.Error($"Held message processing failed: {arg} (Net/Transport)");
                    goto IL_009b;
                }
            }
            goto IL_00ba;
            IL_00ba:
            num++;
            continue;
            IL_009b:
            if (netBundler.IsInHeldList) {
                netBundler.IsInHeldList = false;
                m_heldBundlers.Remove(netBundler);
            }
            goto IL_00ba;
        }
        while (num < array.Length);
    }

    private void HandleEvent(NetEvent ev, INetEventSink session) {
        NetEventKind kind = ev.Kind;
        if (kind == NetEventKind.ConnectRequest || kind == NetEventKind.DiscoveryRequest || kind == NetEventKind.PeerDiscovered) {
            lock (m_requestLock) {
                switch (kind) {
                default:
                    m_pendingDiscoveredEvents--;
                    break;
                case NetEventKind.DiscoveryRequest:
                    m_pendingDiscoveryRequests--;
                    break;
                case NetEventKind.ConnectRequest: {
                    m_pendingConnectRequests--;
                    IPAddress address = ev.Address.Address;
                    if (m_pendingConnectRequestsByAddress.TryGetValue(address, out var value)) {
                        Dictionary<IPAddress, int> pendingConnectRequestsByAddress = m_pendingConnectRequestsByAddress;
                        if (value > 1) {
                            pendingConnectRequestsByAddress[address] = value - 1;
                        }
                        else {
                            pendingConnectRequestsByAddress.Remove(address);
                        }
                    }
                    break;
                }
                }
            }
        }
        switch (kind) {
        case NetEventKind.ConnectRequest:
            session.OnConnectRequest(ev.PeerData, ev.Bytes, ev.Time);
            break;
        case NetEventKind.ConnectAccepted:
            session.OnConnectAccepted(ev.PeerData, ev.Bytes);
            break;
        case NetEventKind.ConnectRefused:
            session.OnConnectRefused(ev.Bytes);
            break;
        case NetEventKind.ConnectTimedOut:
            session.OnConnectTimedOut();
            break;
        case NetEventKind.Disconnected:
            Forget(ServerBundler);
            session.OnDisconnected();
            break;
        case NetEventKind.PeerDisconnected:
            Forget(session.GetBundler(ev.PeerData));
            session.OnPeerDisconnected(ev.PeerData);
            break;
        case NetEventKind.DiscoveryRequest:
            session.OnDiscoveryRequest(ev.Address, ev.Bytes);
            break;
        case NetEventKind.PeerDiscovered:
            session.OnPeerDiscovered(ev.Address, ev.Bytes, ev.Time);
            break;
        case NetEventKind.Data:
        case NetEventKind.ProtocolError:
            {
                NetworkClient networkClient = null;
                if (Role == NetworkRole.Server) {
                    networkClient = session.FindSender(ev.PeerData);
                    if (networkClient == null) {
                        goto IL_01f1;
                    }
                }
                NetBundler bundler = session.GetBundler(ev.PeerData);
                if (bundler != null) {
                    uint sessionKey;
                    if (ev.Kind == NetEventKind.ProtocolError) {
                        if (Role == NetworkRole.Server && (!MessageDispatcher.TryGetSessionKey(ev.Bytes, out sessionKey) || sessionKey != bundler.SessionKey)) {
                            Stats.SessionKeyDrops++;
                        }
                        else {
                            Dispatcher.ReportProtocolError(bundler, networkClient, session, Stats, ev.Detail);
                        }
                        break;
                    }
                    if (networkClient != null && MessageDispatcher.TryGetSessionKey(ev.Bytes, out sessionKey) && sessionKey == bundler.SessionKey) {
                        networkClient.ReceiveGaps.Add(ev.Time);
                    }
                    Dispatcher.ReceiveBundle(ev.Bytes, bundler, networkClient, m_heldTime, session, Stats);
                    if ((bundler.HeldCount > 0 || bundler.PendingReliableCount > 0) && !bundler.IsInHeldList) {
                        bundler.IsInHeldList = true;
                        m_heldBundlers.Add(bundler);
                    }
                    break;
                }
                goto IL_01f1;
            }
            IL_01f1:
            Stats.UnknownSenderDrops++;
            break;
        }
    }

    private void OnDataMessageReceived(PeerPacket packet) {
        PeerData peerData = packet.PeerData;
        byte[] bytes = packet.Bytes;
        if (bytes == null || bytes.Length > 65536) {
            Interlocked.Increment(ref Stats.OversizeBundles);
            int num = default;
            byte[] array = default;
            if (bytes != null) {
                num = bytes.Length;
                array = new byte[Math.Min(num, 5)];
                if (num != 0) {
                    Array.Copy(bytes, array, array.Length);
                }
            }
            Enqueue(new NetEvent(NetEventKind.ProtocolError, peerData, peerData.Address, array, m_clock(), $"Bundle of {num} bytes exceeds {65536}"));
        }
        else if (m_queueOverflowed || (m_capQueuedBytes && Interlocked.Read(in m_queuedEventBytes) + bytes.Length > 8388608)) {
            m_queueOverflowed = true;
            Interlocked.Increment(ref Stats.SuspendedQueueDrops);
        }
        else {
            Interlocked.Add(ref m_queuedEventBytes, bytes.Length);
            Enqueue(NetEvent.Create(NetEventKind.Data, peerData, peerData.Address, bytes, m_clock()));
        }
    }

    private void OnServerConnectRequest(PeerPacket p) {
        if (HasConnectRequestMagic(p.Bytes)) {
            byte[] array;
            byte[] busyRefusalData;
            if (!m_isStopping) {
                if (!m_isPaused) {
                    IPAddress address = p.PeerData.Address.Address;
                    lock (m_requestLock) {
                        m_pendingConnectRequestsByAddress.TryGetValue(address, out var value);
                        if (m_pendingConnectRequests >= 32) {
                            goto IL_00c3;
                        }
                        if (value >= 4) {
                            busyRefusalData = BusyRefusalData;
                            if (busyRefusalData != null) {
                                RefuseConnect(p.PeerData, busyRefusalData);
                                return;
                            }
                            goto IL_00c3;
                        }
                        m_pendingConnectRequests++;
                        m_pendingConnectRequestsByAddress[address] = value + 1;
                        goto end_IL_0077;
                        IL_00c3:
                        Interlocked.Increment(ref Stats.ConnectRequestsDropped);
                        return;
                        end_IL_0077:;
                    }
                    Enqueue(NetEvent.Create(NetEventKind.ConnectRequest, p.PeerData, p.PeerData.Address, p.Bytes, m_clock()));
                    return;
                }
                array = PausedRefusalData;
            }
            else {
                array = StoppingRefusalData;
            }
            busyRefusalData = array;
            RefuseConnect(p.PeerData, busyRefusalData);
        }
        else {
            Interlocked.Increment(ref Stats.ConnectRequestsDropped);
        }
    }

    private void OnServerDiscoveryRequest(Packet p) {
        object requestLock = m_requestLock;
        bool lockTaken = default;
        try {
            Monitor.Enter(requestLock, ref lockTaken);
            if (m_pendingDiscoveryRequests >= 256) {
                Interlocked.Increment(ref Stats.DiscoveryRequestsDropped);
                return;
            }
            m_pendingDiscoveryRequests++;
        }
        finally {
            if (lockTaken) {
                Monitor.Exit(requestLock);
            }
        }
        Enqueue(NetEvent.Create(NetEventKind.DiscoveryRequest, null, p.Address, p.Bytes, m_clock()));
    }

    private void OnPeerDiscovered(Packet p) {
        object requestLock = m_requestLock;
        bool lockTaken = default;
        try {
            Monitor.Enter(requestLock, ref lockTaken);
            if (m_pendingDiscoveredEvents >= 256) {
                Interlocked.Increment(ref Stats.DiscoveredEventsDropped);
                return;
            }
            m_pendingDiscoveredEvents++;
        }
        finally {
            if (lockTaken) {
                Monitor.Exit(requestLock);
            }
        }
        Enqueue(NetEvent.Create(NetEventKind.PeerDiscovered, null, p.Address, p.Bytes, m_clock()));
    }

    public void RefuseConnect(PeerData peer, byte[] data) {
        if (!TakeRefusal(peer.Address.Address, m_clock())) {
            Interlocked.Increment(ref Stats.ConnectRequestsDropped);
            Interlocked.Increment(ref Stats.RefusalsDropped);
        }
        else {
            Interlocked.Increment(ref Stats.ConnectRequestsRefused);
            Peer.RefuseConnect(peer, data);
        }
    }

    private bool TakeRefusal(IPAddress ip, double now) {
        lock (m_requestLock) {
            Dictionary<IPAddress, TokenBucket> refusalBuckets = m_refusalBuckets;
            if (!m_refusalBuckets.TryGetValue(ip, out var value)) {
                if (refusalBuckets.Count >= 1024) {
                    if (now >= m_refusalBucketsPruneTime) {
                        m_refusalBucketsPruneTime = now + 1.0;
                        List<IPAddress> list = new List<IPAddress>();
                        IPAddress[] array = new IPAddress[refusalBuckets.Count];
                        refusalBuckets.Keys.CopyTo(array, 0);
                        for (int i = 0; i < array.Length; i++)
                        {
                            TokenBucket tokenBucket = refusalBuckets[array[i]];
                            tokenBucket.Refill(now);
                            if (tokenBucket.Tokens >= tokenBucket.Burst) {
                                list.Add(array[i]);
                            }
                        }
                        for (int i = 0; i < list.Count; i++)
                        {
                            refusalBuckets.Remove(list[i]);
                        }
                        if (refusalBuckets.Count < 1024) {
                            goto IL_014f;
                        }
                    }
                    return false;
                }
                goto IL_014f;
            }
            goto IL_0176;
            IL_014f:
            value = new TokenBucket(1.0, 8.0, now);
            m_refusalBuckets[ip] = value;
            goto IL_0176;
            IL_0176:
            return value.TryTake(now, 1.0);
        }
    }

    private void OnError(Exception ex) {
        Interlocked.Increment(ref Stats.Errors);
        if (ex != null && (object)((object)ex).GetType() == typeof(KeepAliveTimeoutException)) {
            return;
        }
        double num = m_clock();
        Type type;
        lock (m_transportErrorTimesByType) {
            if (m_transportErrorTimesByType.TryGetValue(type = ((object)ex).GetType(), out var value) && num - value < 1.0) {
                return;
            }
            m_transportErrorTimesByType[type] = num;
        }
        Log.Warning($"Comms error {type.Name}: {ex.Message} (Net/Transport)");
    }

    private void Enqueue(NetEvent ev) {
        m_events.Enqueue(ev);
    }

    public static bool HasConnectRequestMagic(byte[] bytes) {
        if (bytes == null || bytes.Length < ConnectRequestMagic.Length || bytes.Length > 1024) {
            return false;
        }
        for (int i = 0; i < ConnectRequestMagic.Length; i++)
        {
            if (bytes[i] != ConnectRequestMagic[i]) {
                return false;
            }
        }
        return true;
    }
}
