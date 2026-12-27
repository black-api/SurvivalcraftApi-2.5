using System;
using System.IO;
using System.Net;
using System.Threading;
using Comms;
using Engine;

namespace Game;

public sealed class ClientSession : NetworkSession, IDisposable {
    private readonly LocalIdentity m_identity;

    private readonly Func<int, Peer> m_createPeer;

    private DisconnectReason? m_receivedReason;

    private string m_receivedText;

    private bool m_disconnectedByServer;

    private int m_queriesSent;

    private double m_queryStartTime;

    private NetBundler m_bundler;

    private double m_deadline;

    private static readonly double[] QueryRetryTimes = new double[2] { 1.0, 2.0 };

    private bool m_hostPaused;

    private double m_hostAwayDeadline;

    private int m_hostPauseTick;

    private int m_lastEndedPauseTick = -1;

    private long m_bundlesReceived;

    private bool m_suspended;

    private ClientRoster m_roster;

    private RefuseReason? m_pendingRetry;

    private bool m_createPlayerSent;

    private PeerData m_server;

    private byte[] m_snapshotBuffer;

    private byte[] m_snapshotTexture;

    private int m_snapshotInflatedBytes;

    private int m_snapshotPartsCount;

    private int m_snapshotNextPart;

    private int m_snapshotReceivedBytes;

    private double m_restoreTimeoutAt = double.NaN;

    private double m_lastJoinSample = double.MinValue;

    public ClientJoinState State { get; private set; }

    public JoinRequest Request { get; private set; }

    public ServerInfo Info { get; private set; }

    public AcceptData Accept { get; private set; }

    public LastServer LastServer { get; private set; }

    public float Ping { get; private set; }

    public double AcceptTime { get; private set; } = double.NaN;

    public RefuseReason? RetriedFor { get; private set; }

    public bool IsAccepted => (uint)(State - 2) <= 6u;

    public bool IsNewPlayer {
        get {
            if (Accept != null) {
                return Accept.PlayerIndex < 0;
            }
            return false;
        }
    }

    public bool IsHostPaused => m_hostPaused;

    public int HostAwaySecondsLeft {
        get {
            if (!m_hostPaused) {
                return 0;
            }
            return (int)Math.Ceiling(Math.Max(0.0, m_hostAwayDeadline - Clock()));
        }
    }

    public int HostPausesCount { get; private set; }

    protected override bool IsTickHeld => m_hostPaused;

    public float Progress {
        get {
            if (State != ClientJoinState.ReceivingSnapshot) {
                if (!IsAccepted || State <= ClientJoinState.ReceivingSnapshot) {
                    return 0f;
                }
                return 1f;
            }
            int snapshotTotalBytes;
            if ((snapshotTotalBytes = SnapshotTotalBytes) <= 0) {
                return 0f;
            }
            return (float)SnapshotReceivedBytes / (float)snapshotTotalBytes;
        }
    }

    public float InterpolationDelay => Ping;

    public IClientWorld World { get; private set; }

    public WorldSnapshot Snapshot { get; private set; }

    public byte[] SnapshotTextureBytes { get; private set; }

    public Func<bool[]> KnownContentsProvider { get; set; }

    public bool IsPaused {
        get {
            if (!m_hostPaused) {
                return m_suspended;
            }
            return true;
        }
    }

    public bool HasSentCreatePlayer => m_createPlayerSent;

    public int SnapshotReceivedBytes => m_snapshotReceivedBytes;

    public int SnapshotTotalBytes { get; private set; }

    public ClientRoster Roster {
        get {
            return m_roster;
        }
        set {
            if (m_roster != value) {
                if (m_roster != null) {
                    m_roster.Notice -= RaiseNotice;
                }
                m_roster = value;
                if (m_roster != null) {
                    m_roster.Notice += RaiseNotice;
                }
            }
        }
    }

    public event Action ResumedFromBackground;

    public event Action<string> Notice;

    public ClientSession(JoinRequest request, LocalIdentity identity, Func<int, Peer> createPeer) {
        ArgumentNullException.ThrowIfNull(request, "request");
        ArgumentNullException.ThrowIfNull(identity, "identity");
        ArgumentNullException.ThrowIfNull(createPeer, "createPeer");
        Request = request;
        LastServer = new LastServer(request.Address, request.Password);
        m_identity = identity;
        m_createPeer = createPeer;
        Clock = SleepCountingClock.CreateDefault();
        State = ClientJoinState.Querying;
    }

    public void Start() {
        if (Transport != null) {
            throw new InvalidOperationException("Client session already started.");
        }
        StartQuerying();
    }

    private void StartQuerying() {
        Peer peer;
        try {
            peer = m_createPeer(0);
        }
        catch (Exception ex) {
            EndSession(SessionEnd.FromFailure(ClientFailure.NoNetwork, ex.Message));
            return;
        }
        try {
            Transport = new NetTransport(peer, NetworkRole.Client, Clock);
            Transport.Dispatcher.SetHandler<WorldSnapshotBeginMessage>(HandleSnapshotBegin);
            Transport.Dispatcher.SetHandler<WorldSnapshotPartMessage>(HandleSnapshotPart);
            Transport.Dispatcher.SetHandler<DisconnectReasonMessage>(HandleDisconnectReason);
            Transport.Dispatcher.SetHandler<HostStateMessage>(HandleHostState);
            ModNetwork.ApplyHandlers(Transport.Dispatcher);
            Transport.Peer.Start();
        }
        catch (Exception ex) {
            Transport = null;
            peer.Dispose();
            EndSession(SessionEnd.FromFailure(ClientFailure.NoNetwork, ex.Message));
            return;
        }
        m_disconnectedByServer = false;
        GuardTransmitter guardTransmitter = NetTransport.FindGuard(Transport.Peer);
        if (guardTransmitter != null) {
            guardTransmitter.Policy = GuardPolicy.Empty.WithServerEndpoint(Request.Address.EndPoint);
        }
        State = ClientJoinState.Querying;
        Info = null;
        m_queriesSent = 0;
        m_queryStartTime = Clock();
        SendQuery(m_queryStartTime);
        Log.Information($"Contacting {Request.Address} (Net/Handshake)");
    }

    private long GetBundlesReceived() {
        long num = 0L;
        if (Transport != null) {
            NetStats.Counter[] bundlesReceived = Transport.Stats.BundlesReceived;
            foreach (NetStats.Counter counter in bundlesReceived) {
                num += Interlocked.Read(in counter.Count);
            }
        }
        return num;
    }

    private void SendQuery(double now) {
        m_queriesSent++;
        try {
            Transport.Peer.DiscoverPeer(Request.Address.EndPoint, new DiscoveryQuery {
                AskTime = now,
                IsLanQuery = false
            }.Write());
        }
        catch (Exception) {
        }
    }

    protected override void OnDrained() {
        RefuseReason? pendingRetry = m_pendingRetry;
        if (pendingRetry.HasValue) {
            RefuseReason valueOrDefault = pendingRetry.GetValueOrDefault();
            if (End == null) {
                Retry(valueOrDefault);
            }
        }
        m_pendingRetry = null;
    }

    public override void Update() {
        if (End != null || Transport == null) {
            return;
        }
        double num = Clock();
        if (State == ClientJoinState.Querying) {
            double num2 = num - m_queryStartTime;
            if (num2 >= 5.0) {
                EndSession(SessionEnd.FromFailure(ClientFailure.NotResponding, Request.Address.ToString()));
            }
            else if (m_queriesSent >= 1 && m_queriesSent <= QueryRetryTimes.Length && num2 >= QueryRetryTimes[m_queriesSent - 1]) {
                SendQuery(num);
            }
        }
        else {
            if (!IsAccepted) {
                return;
            }
            if (num >= m_lastJoinSample + 1.0) {
                m_lastJoinSample = num;
                if (m_server != null) {
                    Ping = m_server.Ping;
                }
            }
            if (Transport.QueueOverflowed) {
                EndSession(LostInBackground());
                return;
            }
            if (!m_hostPaused) {
                if (num >= m_restoreTimeoutAt) {
                    m_restoreTimeoutAt = double.NaN;
                    SetConnectionLostPeriod(10f);
                }
            }
            else {
                if (m_bundler?.LastReceivedTick > m_hostPauseTick) {
                    EndHostPause("its traffic");
                }
                if (m_hostPaused && num >= m_hostAwayDeadline + 2.0) {
                    Log.Information("The host did not come back within its grace (Net/Session)");
                    EndSession(SessionEnd.FromDisconnect(DisconnectReason.HostSuspended));
                    return;
                }
                if (m_hostPaused) {
                    m_deadline = num;
                }
            }
            long bundlesReceived = GetBundlesReceived();
            if (bundlesReceived != m_bundlesReceived) {
                m_bundlesReceived = bundlesReceived;
                m_deadline = num;
            }
            if (State >= ClientJoinState.Playing || SubsystemNetwork != null || !(num - m_deadline > 30.0)) {
                if (State == ClientJoinState.ReceivingWorld) {
                    IClientWorld world = World;
                    if (world != null && world.IsPlayerSpawned && (!IsNewPlayer || HasSentCreatePlayer)) {
                        State = ClientJoinState.Playing;
                        SendState(ClientStateKind.Ready);
                        Log.Information("Playing (Net/Session)");
                    }
                }
            }
            else {
                Log.Warning($"Nothing received for {num - m_deadline:0.0} s while {State} (Net/Session)");
                EndSession(SessionEnd.FromDisconnect(DisconnectReason.JoinTimedOut));
            }
        }
    }

    protected override void OnTick() {
        if (IsAccepted && End == null && m_bundler != null && !m_bundler.HasProtocolError) {
            ClientAckMessage clientAckMessage = NetworkSession.Rent<ClientAckMessage>();
            clientAckMessage.AppliedSeq = m_bundler.AppliedSeq;
            clientAckMessage.LastServerTick = m_bundler.LastReceivedTick;
            clientAckMessage.DrainBacklog = Transport.QueuedEventsCount;
            Transport.Send(null, clientAckMessage);
        }
    }

    private void SendState(ClientStateKind kind, bool immediate = false) {
        ClientStateMessage clientStateMessage = NetworkSession.Rent<ClientStateMessage>();
        clientStateMessage.State = (byte)kind;
        Transport.Send(null, clientStateMessage);
        if (immediate) {
            Transport.FlushImmediate(null);
        }
    }

    private static bool SameEndPoint(IPEndPoint left, IPEndPoint right) {
        if (left != null && right != null && left.Port == right.Port) {
            if (!left.Address.Equals(right.Address)) {
                byte[] addressBytes = ConnectNonces.GetAddressBytes(left.Address);
                byte[] addressBytes2 = ConnectNonces.GetAddressBytes(right.Address);
                if ((nint)addressBytes.LongLength != (nint)addressBytes2.LongLength) {
                    goto IL_001d;
                }
                int num = default;
                while (num < addressBytes.Length) {
                    if (addressBytes[num] == addressBytes2[num]) {
                        num++;
                        continue;
                    }
                    goto IL_001d;
                }
            }
            return true;
        }
        goto IL_001d;
        IL_001d:
        return false;
    }

    public override void OnPeerDiscovered(IPEndPoint address, byte[] bytes, double time) {
        if (End != null || State != ClientJoinState.Querying || m_pendingRetry.HasValue || !SameEndPoint(Request.Address.EndPoint, address) || !ServerInfo.TryRead(bytes, out var info)) {
            return;
        }
        Info = info;
        (bool, RefuseReason) incompatibility = m_identity.GetIncompatibility(info);
        if (incompatibility.Item1) {
            RefuseReason item;
            EndSession(SessionEnd.FromRefusal(item = incompatibility.Item2, info.GetMismatchDetail(item)));
            return;
        }
        if (info.PasswordRequired && string.IsNullOrEmpty(Request.Password)) {
            EndSession(SessionEnd.FromRefusal(RefuseReason.PasswordRequired));
            return;
        }
        byte[] connectRequestData;
        try {
            connectRequestData = ConnectRequestData.Create(m_identity, info, Request).Write();
        }
        catch (Exception ex) {
            EndSession(SessionEnd.FromRefusal(RefuseReason.InvalidRequest, ex.Message));
            return;
        }
        try {
            Transport.Peer.Connect(Request.Address.EndPoint, connectRequestData);
        }
        catch (Exception ex) {
            EndSession(SessionEnd.FromFailure(ClientFailure.NoNetwork, ex.Message));
            return;
        }
        State = ClientJoinState.Connecting;
        Log.Information($"Connecting to {address} (\"{info.WorldName}\", instance {info.InstanceId}) (Net/Handshake)");
    }

    public override void OnConnectAccepted(PeerData peer, byte[] bytes) {
        if (State == ClientJoinState.Connecting && End == null && !m_pendingRetry.HasValue && peer != null && SameEndPoint(Request.Address.EndPoint, peer.Address)) {
            AcceptData acceptData;
            try {
                acceptData = AcceptData.Read(bytes);
                if (Info != null && acceptData.InstanceId != Info.InstanceId) {
                    throw new InvalidOperationException("Accept from another server instance.");
                }
            }
            catch (Exception ex) {
                EndSession(SessionEnd.FromDisconnect(DisconnectReason.ProtocolError, ex.Message));
                goto IL_004d;
            }
            if (!(Request.ExpectedServerGuid != Guid.Empty) || !(acceptData.ServerGuid != Request.ExpectedServerGuid)) {
                LastServer.ServerGuid = acceptData.ServerGuid;
                Accept = acceptData;
                m_server = peer;
                m_bundler = new NetBundler(peer) {
                    SessionKey = (uint)acceptData.SessionKey
                };
                Transport.ServerBundler = m_bundler;
                GuardTransmitter guardTransmitter = NetTransport.FindGuard(Transport.Peer);
                if (guardTransmitter != null) {
                    guardTransmitter.Policy = guardTransmitter.Policy.WithServerEndpoint(peer.Address);
                }
                State = ClientJoinState.Accepted;
                Ping = peer.Ping;
                AcceptTime = (m_deadline = (m_lastJoinSample = Clock()));
                m_bundlesReceived = GetBundlesReceived();
                Log.Information($"Accepted by {Request.Address} as \"{acceptData.AssignedName}\" (Net/Handshake)");
                return;
            }
            Log.Information(string.Format("{0} now runs server {1}, not {2} (Net/Handshake)", Request.Address, acceptData.ServerGuid.ToString("N"), Request.ExpectedServerGuid.ToString("N")));
            EndSession(SessionEnd.FromFailure(ClientFailure.DifferentServer));
        }
        goto IL_004d;
        IL_004d:
        DisconnectUnwanted(peer);
    }

    private void DisconnectUnwanted(PeerData peer) {
        try {
            NetTransport transport;
            if ((transport = Transport) != null && transport.Peer.ConnectedTo == peer) {
                transport.Peer.Disconnect();
            }
        }
        catch (Exception) {
        }
    }

    public override void OnConnectRefused(byte[] bytes) {
        if (State != ClientJoinState.Connecting || End != null || m_pendingRetry.HasValue) {
            return;
        }
        RefuseData refuseData;
        try {
            refuseData = RefuseData.Read(bytes);
        }
        catch (Exception ex) {
            EndSession(SessionEnd.FromDisconnect(DisconnectReason.ProtocolError, "Invalid refusal: " + ex.Message));
            return;
        }
        Log.Information($"Refused by {Request.Address}: {refuseData.Reason} {refuseData.Detail} (Net/Handshake)");
        if (!RetriedFor.HasValue) {
            RefuseReason reason = refuseData.Reason;
            if (reason == RefuseReason.ServerRestarted || reason == RefuseReason.ServerStopping) {
                m_pendingRetry = refuseData.Reason;
                return;
            }
        }
        EndSession(SessionEnd.FromRefusal(refuseData.Reason, refuseData.Detail));
    }

    private void Retry(RefuseReason reason) {
        RetriedFor = reason;
        Log.Information("Retrying {0} after {1} (Net/Handshake)", Request.Address, reason);
        Peer peer = Transport.Peer;
        Transport = null;
        NetworkManager.AddDyingPeer(peer, new IPEndPoint[1] { Request.Address.EndPoint });
        StartQuerying();
    }

    private void HandleSnapshotBegin(WorldSnapshotBeginMessage message, NetworkClient sender) {
        if (End != null) {
            return;
        }
        if (State != ClientJoinState.Accepted) {
            Violation("WorldSnapshotBeginMessage while " + State);
            return;
        }
        try {
            BeginSnapshot(message);
            State = ClientJoinState.ReceivingSnapshot;
            Log.Information("Receiving the world: {0} bytes in {1} parts, {2} bytes inflated, a texture of {3} bytes (Net/Session)", message.TotalBytes, message.PartsCount, message.InflatedBytes, message.TextureBytes);
        }
        catch (InvalidDataException ex) {
            Violation(ex.Message);
        }
    }

    private void HandleSnapshotPart(WorldSnapshotPartMessage message, NetworkClient sender) {
        if (End != null) {
            return;
        }
        if (State != ClientJoinState.ReceivingSnapshot) {
            Violation("WorldSnapshotPartMessage while " + State);
            return;
        }
        try {
            AddSnapshotPart(message);
            if (m_snapshotNextPart == m_snapshotPartsCount) {
                CompleteSnapshot();
            }
        }
        catch (InvalidDataException ex) {
            Violation(ex.Message);
        }
    }

    private void CompleteSnapshot() {
        (WorldSnapshot, byte[], string) tuple;
        try {
            tuple = ReadSnapshot();
        }
        catch (Exception ex) {
            Violation("Invalid world snapshot: " + ex.Message);
            return;
        }
        if (tuple.Item3 != null) {
            Log.Warning($"Server's blocks texture refused, the default is used: {tuple.Item3} (Net/Security)");
        }
        Snapshot = tuple.Item1;
        SnapshotTextureBytes = tuple.Item2;
        State = ClientJoinState.BuildingProject;
        Log.Information(string.Format("World received: {0} furniture designs, {1} magnets, {2} (Net/Session)", tuple.Item1.Designs.Count, tuple.Item1.Magnets.Count, (tuple.Item2 == null) ? "no texture" : $"a texture of {tuple.Item2.Length} bytes"));
    }

    public void OnWorldBuilt(IClientWorld world) {
        ArgumentNullException.ThrowIfNull(world, "world");
        if (State != ClientJoinState.BuildingProject || End != null) {
            throw new InvalidOperationException($"No world is being built ({State}).");
        }
        World = world;
        Snapshot = null;
        SnapshotTextureBytes = null;
        State = ClientJoinState.ReceivingWorld;
        SendState(ClientStateKind.SnapshotLoaded);
        Log.Information("Client world built (Net/Session)");
    }

    private readonly System.Collections.Generic.HashSet<int> m_reported = [];

    public bool HasReported(int index) => m_reported.Contains(index);

    public bool SendReport(int index, ReportCategory category) {
        if (!PlayerReports.IsValid(category))
            throw new ArgumentOutOfRangeException(nameof(category));
        if (index < 0 || State != ClientJoinState.Playing || End != null || Transport == null ||
            Accept == null || !m_reported.Add(index))
            return false;
        var message = NetworkSession.Rent<PlayerReportMessage>();
        message.PlayerIndex = index;
        message.Category = category;
        Transport.Send(null, message);
        Log.Information("Reported player {0}: {1} (Net/Session)", index, category);
        return true;
    }

    public bool SendCreatePlayer(PlayerClass playerClass, string skinName, string name) {
        if (!Enum.IsDefined(playerClass)) {
            throw new ArgumentOutOfRangeException("playerClass");
        }
        name = (name ?? "").Trim();
        if (!NameFilter.VerifyNewName(name)) {
            throw new ArgumentException("Invalid player name.", "name");
        }
        if (HasSentCreatePlayer || !IsNewPlayer || State != ClientJoinState.ReceivingWorld || End != null || Transport == null || m_bundler == null) {
            return false;
        }
        m_createPlayerSent = true;
        NetTransport transport = Transport;
        CreatePlayerRequestMessage createPlayerRequestMessage = NetworkSession.Rent<CreatePlayerRequestMessage>();
        createPlayerRequestMessage.PlayerClass = playerClass;
        string text = (createPlayerRequestMessage.SkinName = NetworkSkins.Sanitize(playerClass, skinName));
        createPlayerRequestMessage.Name = name;
        transport.Send(null, createPlayerRequestMessage);
        Log.Information($"Player set up: {name}, {playerClass}, {NetworkSkins.Sanitize(playerClass, skinName)} (Net/Session)");
        return true;
    }

    internal void UpdateConnectionLabel(ConnectionLabel label) {
        NetBundler bundler;
        if (End != null || IsHostPaused || (bundler = m_bundler) == null) {
            label.Reset();
        }
        else {
            label.Update(Time.RealTime, Ping, bundler.LastReceivedTick, bundler.OrderedSeqReceived);
        }
    }

    public void OnBackground() {
        if (End == null && IsAccepted && m_bundler != null && Transport != null) {
            m_suspended = true;
            SendState(ClientStateKind.Suspended, immediate: true);
        }
    }

    private static SessionEnd LostInBackground() {
        SessionEnd sessionEnd = SessionEnd.FromDisconnect(DisconnectReason.ConnectionLost);
        sessionEnd.DetectedByClient = true;
        return sessionEnd;
    }

    public void OnForeground() {
        m_suspended = false;
        NetTransport transport = Transport;
        if (transport == null) {
            return;
        }
        transport.CapQueuedBytes = false;
        if (End == null) {
            if (Transport.QueueOverflowed) {
                Log.Warning($"Data from the server was dropped in the background ({Transport.Stats.SuspendedQueueDrops} bundles) (Net/Session)");
                EndSession(LostInBackground());
            }
            else if (IsAccepted && m_bundler != null) {
                m_deadline = Clock();
                SendState(ClientStateKind.Resumed, immediate: true);
                ResumedFromBackground?.Invoke();
            }
        }
    }

    private void HandleHostState(HostStateMessage message, NetworkClient sender) {
        if (End != null || !IsAccepted || m_bundler == null) {
            return;
        }
        if (message.Kind == 0 && !m_hostPaused && message.PauseTick > m_lastEndedPauseTick && message.PauseTick >= m_bundler.LastReceivedTick) {
            m_hostPaused = true;
            m_hostPauseTick = message.PauseTick;
            m_hostAwayDeadline = Clock() + (double)message.GraceSeconds;
            m_restoreTimeoutAt = double.NaN;
            SetConnectionLostPeriod((float)((double)message.GraceSeconds + 2.0 + 10.0));
            HostPausesCount++;
            Log.Information($"The host is away (tick {message.PauseTick}): waiting up to {message.GraceSeconds} s (Net/Session)");
        }
        else if (message.Kind != 0) {
            if (m_hostPaused && message.PauseTick == m_hostPauseTick) {
                EndHostPause("its Resumed");
            }
            else {
                m_lastEndedPauseTick = Math.Max(m_lastEndedPauseTick, message.PauseTick);
            }
        }
    }

    private void SetConnectionLostPeriod(float seconds) {
        try {
            NetTransport transport;
            if ((transport = Transport) != null) {
                transport.Peer.Settings.ConnectionLostPeriod = seconds;
            }
        }
        catch (Exception ex) {
            Log.Warning("Cannot set the connection-lost period: {0} (Net/Session)", ex.Message);
        }
    }

    private void EndHostPause(string reason) {
        double num = Clock();
        m_hostPaused = false;
        m_lastEndedPauseTick = Math.Max(m_lastEndedPauseTick, m_hostPauseTick);
        m_deadline = num;
        m_restoreTimeoutAt = num + 10.0;
        Log.Information("The host is back ({0}) (Net/Session)", reason);
    }

    private void HandleDisconnectReason(DisconnectReasonMessage message, NetworkClient sender) {
        m_receivedReason = (DisconnectReason)message.Reason;
        m_receivedText = message.Text ?? string.Empty;
    }

    public override NetBundler GetBundler(PeerData peer) {
        return m_bundler;
    }

    public override void OnConnectTimedOut() {
        if (State == ClientJoinState.Connecting && End == null && !m_pendingRetry.HasValue) {
            EndSession(SessionEnd.FromFailure(ClientFailure.NotResponding, Request.Address.ToString()));
        }
    }

    public override void OnDisconnected() {
        m_disconnectedByServer = true;
        if (IsAccepted) {
            SessionEnd sessionEnd = SessionEnd.FromDisconnect(m_receivedReason ?? DisconnectReason.ConnectionLost, m_receivedText);
            sessionEnd.DetectedByClient = !m_receivedReason.HasValue;
            EndSession(sessionEnd);
        }
    }

    public override NetworkClient FindSender(PeerData peer) {
        return null;
    }

    public override void OnProtocolError(NetworkClient client, string reason) {
        Log.Warning("Protocol error from server {0}: {1} (Net/Security)", Request.Address, reason);
        EndSession(SessionEnd.FromDisconnect(DisconnectReason.ProtocolError, reason));
    }

    internal void Violation(string reason) {
        m_snapshotBuffer = null;
        m_snapshotTexture = null;
        OnProtocolError(null, reason);
    }

    public void Leave() {
        EndSession(SessionEnd.FromDisconnect((!IsAccepted) ? DisconnectReason.Cancelled : DisconnectReason.Left));
    }

    internal void TearDown() {
        if (State == ClientJoinState.Disconnected) {
            return;
        }
        State = ClientJoinState.Disconnected;
        m_snapshotBuffer = null;
        m_snapshotTexture = null;
        Snapshot = null;
        SnapshotTextureBytes = null;
        if (Transport != null) {
            Peer peer = Transport.Peer;
            IPEndPoint endPoint = Request.Address.EndPoint;
            if (!m_disconnectedByServer) {
                try {
                    if (m_bundler != null) {
                        SessionEnd end = End;
                        int num;
                        DisconnectReason disconnectReason;
                        if (end == null) {
                            num = 0;
                        }
                        else {
                            DisconnectReason? disconnect = end.Disconnect;
                            disconnectReason = DisconnectReason.Left;
                            num = (int)disconnect.GetValueOrDefault();
                        }
                        disconnectReason = (DisconnectReason)num;
                        NetTransport transport = Transport;
                        DisconnectReasonMessage disconnectReasonMessage = NetworkSession.Rent<DisconnectReasonMessage>();
                        disconnectReasonMessage.Reason = (byte)disconnectReason;
                        disconnectReasonMessage.Text = "";
                        transport.Send(null, disconnectReasonMessage);
                        Transport.FlushImmediate(null);
                    }
                    peer.Disconnect();
                }
                catch (Exception ex) {
                    Log.Warning($"Disconnect from {endPoint} failed: {ex.Message} (Net/Session)");
                }
            }
            Transport.Forget(m_bundler);
            IPEndPoint[] array = new IPEndPoint[1];
            PeerData server = m_server;
            array[0] = ((server == null) ? endPoint : server.Address);
            NetworkManager.AddDyingPeer(peer, array);
            m_bundler = null;
            Transport.ServerBundler = null;
        }
        if (NetworkManager.Role == NetworkRole.Client) {
            NetworkManager.Role = NetworkRole.None;
        }
        SubsystemNetwork?.Detach();
        SubsystemNetwork = null;
        Roster = null;
    }

    private void RaiseNotice(string message) {
        Notice?.Invoke(message);
    }

    public void Dispose() {
        if (State != ClientJoinState.Disconnected) {
            if (End == null) {
                Leave();
            }
            TearDown();
            World?.Dispose();
            World = null;
        }
    }

    private void BeginSnapshot(WorldSnapshotBeginMessage message) {
        ArgumentNullException.ThrowIfNull(message, "message");
        if (m_snapshotBuffer != null) {
            throw new InvalidDataException("Snapshot transfer already in progress.");
        }
        m_snapshotBuffer = new byte[message.WorldBytes];
        m_snapshotTexture = ((message.TextureBytes > 0) ? new byte[message.TextureBytes] : null);
        m_snapshotInflatedBytes = message.InflatedBytes;
        m_snapshotPartsCount = message.PartsCount;
        m_snapshotNextPart = 0;
        m_snapshotReceivedBytes = 0;
        SnapshotTotalBytes = message.TotalBytes;
    }

    private void AddSnapshotPart(WorldSnapshotPartMessage message) {
        ArgumentNullException.ThrowIfNull(message, "message");
        if (m_snapshotBuffer == null || m_snapshotNextPart >= m_snapshotPartsCount) {
            throw new InvalidDataException("Snapshot part outside an active transfer.");
        }
        if (message.Index != m_snapshotNextPart) {
            int snapshotNextPart = m_snapshotNextPart;
            throw new InvalidDataException($"Snapshot part {message.Index}, expected {snapshotNextPart}");
        }
        WorldSnapshotBeginMessage.GetPart(m_snapshotBuffer.Length, m_snapshotTexture?.Length ?? 0, message.Index, out var offset, out var count);
        int num = message.Bytes.Length;
        if (num != count) {
            throw new InvalidDataException($"Snapshot part {message.Index} of {num} bytes, expected {count}");
        }
        int num2 = m_snapshotBuffer.Length;
        if (offset < num2) {
            message.Bytes.AsSpan().CopyTo(m_snapshotBuffer.AsSpan(offset, count));
        }
        else {
            message.Bytes.AsSpan().CopyTo(m_snapshotTexture.AsSpan(offset - num2, count));
        }
        m_snapshotReceivedBytes += count;
        m_snapshotNextPart++;
    }

    private (WorldSnapshot Snapshot, byte[] Texture, string TextureError) ReadSnapshot(bool[] knownBlocks = null) {
        if (m_snapshotBuffer == null || m_snapshotNextPart != m_snapshotPartsCount || m_snapshotReceivedBytes != SnapshotTotalBytes) {
            throw new InvalidDataException("Snapshot transfer is incomplete.");
        }
        byte[] snapshotBuffer = m_snapshotBuffer;
        byte[] snapshotTexture = m_snapshotTexture;
        int snapshotInflatedBytes = m_snapshotInflatedBytes;
        m_snapshotBuffer = null;
        m_snapshotTexture = null;
        byte[] inflated = WorldSnapshot.Inflate(snapshotBuffer, 0, snapshotBuffer.Length, snapshotInflatedBytes);
        if (knownBlocks == null) {
            Func<bool[]> knownContentsProvider = KnownContentsProvider;
            knownBlocks = ((knownContentsProvider != null) ? knownContentsProvider() : ChunkCodec.GetKnownContents());
        }
        WorldSnapshot worldSnapshot = WorldSnapshot.Read(inflated, knownBlocks);
        if (worldSnapshot.UnknownContentsCount > 0) {
            object arg = worldSnapshot.UnknownContentsCount;
            Log.Warning($"World snapshot: {arg} design values of unknown contents became air (Net/Security)");
        }
        string text = ((snapshotTexture == null) ? null : TexturePng.Check(snapshotTexture));
        return (Snapshot: worldSnapshot, Texture: (text == null) ? snapshotTexture : null, TextureError: text);
    }

    private void ResetSnapshot() {
        m_snapshotBuffer = null;
        m_snapshotTexture = null;
        m_snapshotInflatedBytes = 0;
        m_snapshotPartsCount = 0;
        m_snapshotNextPart = 0;
        m_snapshotReceivedBytes = 0;
    }
}
