using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Comms;
using Engine;

namespace Game;

public sealed class ServerSession : NetworkSession {
    private sealed class AttemptRecord {
        public long Minute;

        public long OverMinute = long.MinValue;

        public int Count;

        public int OverStreak;
    }

    private struct PendingRequest(PeerData peer, ConnectRequestData request) {
        public readonly PeerData Peer = peer;

        public readonly ConnectRequestData Request = request;

        public double Arrived;
    }

    private readonly Queue<PendingRequest> m_pendingRequests = new Queue<PendingRequest>();

    private readonly Queue<(IPEndPoint Address, byte[] Bytes)> m_discovery = new Queue<(IPEndPoint, byte[])>();

    private readonly Dictionary<IPAddress, AttemptRecord> m_attempts = new Dictionary<IPAddress, AttemptRecord>();

    private readonly List<NetworkClient> m_clients = new List<NetworkClient>();

    private readonly LocalIdentity m_identity;

    private readonly Func<int, Peer> m_createPeer;

    private readonly IServerWorld m_world;

    private ServerInfo m_info;

    private double m_infoTime;

    private ConnectNonces m_nonces = new ConnectNonces();

    private GuardTransmitter m_guard;

    private double m_nextPrune;

    private int m_pauseTick;

    private ServerSettings m_settings;

    private Guid m_instanceId;

    private AccessList m_access = new AccessList();

    private GuardPolicy m_policy = GuardPolicy.Empty;

    private ILanServiceAdvertiser m_advertiser;

    private Task<byte[]> m_textureRead;

    private byte[] m_texture;

    private IEnumerable<IPEndPoint> m_formerAddresses = new HashSet<IPEndPoint>();

    private readonly Dictionary<NetworkClient, double> m_stallGrace = new Dictionary<NetworkClient, double>();

    private ServerRoster m_roster;

    private double m_pauseStartedAt;

    private double m_restoreTimeoutAt = double.NaN;

    private HashSet<NetworkClient> pendingCaps;

    private byte[] cachedAnswer;

    private bool policyChanged;

    private HashSet<NetworkClient> m_reachedPlaying;

    public Func<DateTime> UtcClock { get; set; } = () => DateTime.UtcNow;

    public IServerWorldSnapshot SnapshotSource { get; set; }

    public Func<byte[]> TextureSource { get; set; }

    internal InternetServiceAddress InternetService { get; set; } = InternetServiceAddress.Default;
    internal InternetAdvertiser InternetAdvertiser { get; private set; }
    private string ShownWorldName => WordList.GetShownWorldName(m_world.WorldName, m_world.HostName);

    public override void OnPeerDiscovered(IPEndPoint address, byte[] bytes, double time) =>
        InternetAdvertiser?.HandleAnswer(address, bytes, time);

    private void UpdateInternetAdvertiser() {
        if (State != ServerState.Running || !Settings.IsInternetVisible || InternetService == null) {
            InternetAdvertiser = null;
            return;
        }
        InternetAdvertiser ??= new InternetAdvertiser(Transport.Peer, InternetService, InstanceId,
            m_identity.ProtocolVersion, ActualPort, Clock());
    }

    public ServerSettings Settings => m_settings;

    public ServerState State { get; private set; }

    public Guid InstanceId => m_instanceId;

    public int ActualPort { get; private set; }

    public int HostPlayerLimit { get; set; } = NetworkTuning.MaxPlayersHost;

    public int MaxPlayers => Math.Min(Settings.MaxPlayers, HostPlayerLimit);

    public int MaxJoinedViewDistance => Math.Min(Settings.MaxJoinedViewDistance, NetworkTuning.MaxTerrainRadius);

    public IReadOnlyList<NetworkClient> Clients => m_clients;

    public int PlayersCount => m_world.LocalPlayersCount + m_clients.Count;

    public long DiscoveryAnswersSent { get; private set; }

    public int AttemptRecordsCount => m_attempts.Count;

    public string WorldDirectory { get; set; }

    public AccessList Access => m_access;

    public GuardPolicy Policy => m_policy;

    public bool IsPaused { get; private set; }

    public int PauseTick => m_pauseTick;

    public Func<int, string, ILanServiceAdvertiser> AdvertiserFactory { get; set; }

    public bool IsAdvertising => m_advertiser != null;

    public LanAccess LanAccess {
        get {
            if (m_advertiser != null) {
                return LanServices.Access;
            }
            return LanAccess.Allowed;
        }
    }

    public bool IsLanServiceDenied => LanAccess == LanAccess.Refused;

    internal Func<PeerData, bool> AcceptFault { get; set; }

    public bool IsTextureReady => m_textureRead == null;

    public byte[] Texture => m_texture;

    public IEnumerable<IPEndPoint> FormerAddresses => m_formerAddresses.ToArray();

    protected override bool IsTickHeld => IsPaused;

    public static float PausedConnectionLostPeriod => 70f;

    public IAccessStorage AccessStorage { get; set; } = EngineAccessStorage.Instance;

    internal IPlayerRecordStore Records { get; set; }

    internal IAdminTarget Admin { get; }

    public ServerRoster Roster {
        get {
            return m_roster;
        }
        internal set {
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

    public event Action<string> Notice;

    public event Action<NetworkClient, Vector3> ClientSpawning;

    public event Action<NetworkClient> ClientPlaying;

    public event Action<NetworkClient> ClientRemoved;

    public event Action<NetworkClient, PlayerClass, string> PlayerSetupRequested;

    public ServerSession(ServerSettings settings, IServerWorld world, LocalIdentity identity, Func<int, Peer> createPeer) {
        m_settings = settings?.Clone() ?? throw new ArgumentNullException("settings");
        m_world = world ?? throw new ArgumentNullException("world");
        SnapshotSource = world as IServerWorldSnapshot;
        m_identity = identity ?? throw new ArgumentNullException("identity");
        m_createPeer = createPeer ?? throw new ArgumentNullException("createPeer");
        Clock = SleepCountingClock.CreateDefault();
        Admin = new ServerAdminTarget(this);
        pendingCaps = new HashSet<NetworkClient>();
        m_reachedPlaying = new HashSet<NetworkClient>();
    }

    public void RetryLanServiceNow() {
        try {
            m_advertiser?.RetryNow();
        }
        catch (Exception error) {
            StopAdvert(error);
        }
    }

    private void StartAdvert() {
        if (AdvertiserFactory == null || m_advertiser != null) {
            return;
        }
        try {
            m_advertiser = AdvertiserFactory(ActualPort, LanServices.GetInstanceName(InstanceId));
            if (m_advertiser != null) {
                Log.Information("Bonjour advert of port {0} started (Net/Session)", ActualPort);
            }
        }
        catch (Exception error) {
            StopAdvert(error);
        }
    }

    private void StopAdvert(Exception error = null) {
        if (m_advertiser != null) {
            if (error != null) {
                Log.Warning($"Bonjour advert failed: {error.Message} (Net/Session)");
            }
            LanServices.DisposeQuietly(m_advertiser);
            m_advertiser = null;
        }
    }

    public bool TryStart(out string error) {
        ClientFailure? failure;
        return TryStart(out error, out failure);
    }

    public bool TryStart(out string error, out ClientFailure? failure) {
        failure = null;
        if (State != ServerState.Stopped || Transport != null)
            throw new InvalidOperationException("Server session already started.");
        error = Settings.Validate();
        if (error != null) {
            return false;
        }
        NetworkRole role = NetworkManager.Role;
        Peer peer = null;
        bool flag = default;
        try {
            if (!MessageRegistry.IsInitialized) {
                MessageRegistry.Initialize();
            }
            if (Settings.ServerGuid == Guid.Empty)
                Settings.ServerGuid = Guid.NewGuid();
            m_access = (string.IsNullOrEmpty(WorldDirectory) ? new AccessList() : AccessList.Load(WorldDirectory, AccessStorage, UtcClock()));
            m_instanceId = Guid.NewGuid();
            m_nonces = new ConnectNonces();
            int lastPort = Settings.Port == 40200 ? 40209 : Settings.Port;
            for (int port = Settings.Port; port <= lastPort && peer == null; port++)
            {
                try {
                    peer = m_createPeer(port);
                    ActualPort = port;
                }
                catch (Exception ex) when (ex.GetBaseException() is SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse })
                {
                    // Only the default port has a fallback range.
                }
            }
            if (peer == null) {
                failure = ClientFailure.PortInUse;
                error = $"Port {Settings.Port} is already in use.";
                ActualPort = 0;
                return false;
            }
            ProtocolSettings.Apply(peer);
            Transport = new NetTransport(peer, NetworkRole.Server, Clock) {
                PausedRefusalData = new RefuseData {
                    Reason = RefuseReason.HostAway
                }.Write(),
                StoppingRefusalData = new RefuseData {
                    Reason = RefuseReason.ServerStopping
                }.Write(),
                BusyRefusalData = new RefuseData {
                    Reason = RefuseReason.ServerBusy
                }.Write()
            };
            m_guard = NetTransport.FindGuard(Transport.Peer);
            Transport.Dispatcher.SetHandler<PlayerReportMessage>(HandlePlayerReport);
            Transport.Dispatcher.SetHandler<ClientStateMessage>(HandleClientState);
            Transport.Dispatcher.SetHandler<ClientAckMessage>(HandleClientAck);
            Transport.Dispatcher.SetHandler<DisconnectReasonMessage>(HandleDisconnectReason);
            Transport.Dispatcher.SetHandler<CreatePlayerRequestMessage>(HandleCreatePlayerRequest);
            ModNetwork.ApplyHandlers(Transport.Dispatcher);
            peer.Start();
            MulticastLock.Acquire();
            flag = true;
            State = ServerState.Running;
            if (Settings.IsLanVisible) {
                StartAdvert();
            }
            UpdateInternetAdvertiser();
            StartTextureRead();
            RefreshInfo(Clock());
            Log.Information($"Server started on port {ActualPort}: \"{m_world.WorldName}\", {Settings}, instance {InstanceId}, {Access.Count} bans (Net/Session)");
            return true;
        }
        catch (Exception ex) {
            if (flag) {
                MulticastLock.Release();
                State = ServerState.Stopped;
            }
            StopAdvert();
            InternetAdvertiser = null;
            peer?.Dispose();
            NetworkManager.Role = role;
            Transport = null;
            m_guard = null;
            ActualPort = 0;
            error = ex.Message;
            if (ex.GetBaseException() is SocketException ex2) {
                failure = ((ex2.SocketErrorCode == SocketError.AddressAlreadyInUse) ? ClientFailure.PortInUse : ClientFailure.NoNetwork);
            }
            return false;
        }
    }

    private void RenewInstance() {
        m_instanceId = Guid.NewGuid();
        m_nonces = new ConnectNonces();
        RefreshInfo(Clock());
    }

    internal ServerInfo BuildInfo() {
        int playersCount = PlayersCount;
        ServerInfo serverInfo = new ServerInfo();
        serverInfo.ProtocolVersion = m_identity.ProtocolVersion;
        serverInfo.GameVersion = m_identity.GameVersion;
        serverInfo.SerializationVersion = m_identity.SerializationVersion;
        serverInfo.InstanceId = InstanceId;
        serverInfo.HostName = WordList.GetShownHostName(m_world.HostName);
        serverInfo.WorldName = ShownWorldName;
        serverInfo.GameMode = m_world.GameMode;
        serverInfo.PlayersCount = playersCount;
        serverInfo.IsFull = playersCount >= (serverInfo.MaxPlayers = MaxPlayers);
        serverInfo.HasCustomContent = Texture != null;
        serverInfo.PasswordRequired = !string.IsNullOrEmpty(Settings.Password);
        return serverInfo;
    }

    private void RefreshInfo(double now) {
        m_infoTime = now;
        try {
            m_info = BuildInfo();
            cachedAnswer = m_info.Write();
        }
        catch (Exception arg) {
            Log.Error($"ServerInfo cannot be built: {arg} (Net/Session)");
            cachedAnswer = null;
        }
    }

    public override void OnDiscoveryRequest(IPEndPoint address, byte[] bytes) {
        if (State == ServerState.Running && m_discovery.Count < 256) {
            m_discovery.Enqueue((address, bytes));
        }
    }

    private void AnswerDiscovery(double now) {
        int num = default;
        while (num < 64) {
            num++;
            if (!m_discovery.TryDequeue(out (IPEndPoint, byte[]) result)) {
                break;
            }
            var (iPEndPoint, _) = result;
            if (Policy.IsTempBlocked(iPEndPoint.Address, now) || !DiscoveryQuery.TryRead(result.Item2, out var query) || State != ServerState.Running) {
                continue;
            }
            byte[] array = cachedAnswer;
            if (array != null && (!query.IsLanQuery || Settings.IsLanVisible)) {
                try {
                    Transport.Peer.RespondToDiscovery(iPEndPoint, DeliveryMode.Raw, ServerInfo.PatchAnswer(array, query.AskTime, IssueConnectNonce(iPEndPoint.Address)));
                    DiscoveryAnswersSent++;
                }
                catch (Exception) {
                }
            }
        }
    }

    internal byte[] IssueConnectNonce(IPAddress address) {
        return m_nonces.Issue(Clock(), address);
    }

    internal bool IsNonceValid(byte[] nonce, IPAddress address) {
        return m_nonces.IsValid(Clock(), nonce, address);
    }

    internal bool CountConnectAttempt(IPAddress ip, double now, byte[] nonce) {
        long num = (long)Math.Floor(now / 60.0);
        if (!m_attempts.TryGetValue(ip, out var value)) {
            if (m_attempts.Count >= 10000) {
                PruneAttempts(now);
            }
            if (m_attempts.Count >= 10000) {
                m_attempts.Remove(m_attempts.MinBy((KeyValuePair<IPAddress, AttemptRecord> pair) => Math.Max(pair.Value.Minute, pair.Value.OverMinute)).Key);
            }
            value = (m_attempts[ip] = new AttemptRecord {
                Minute = num
            });
        }
        if (value.Minute != num) {
            value.Minute = num;
            value.Count = 0;
        }
        if (++value.Count <= 20) {
            return true;
        }
        if (value.OverMinute != num && IsNonceValid(nonce, ip)) {
            value.OverStreak = ((value.OverMinute != num - 1) ? 1 : (value.OverStreak + 1));
            value.OverMinute = num;
            if (value.OverStreak >= 5) {
                m_policy = m_policy.WithTempBlock(ip, now + 600.0, now);
                policyChanged = true;
                PublishPolicy();
                Log.Warning($"Connect attempts from {ip} over the limit for {value.OverStreak} minutes: blocked for {600} s (Net/Security)");
            }
        }
        return false;
    }

    private void PruneAttempts(double now) {
        m_nextPrune = now + 60.0;
        long num = (long)Math.Floor(now / 60.0);
        KeyValuePair<IPAddress, AttemptRecord>[] array = m_attempts.ToArray();
        for (int i = 0; i < array.Length; i++)
        {
            KeyValuePair<IPAddress, AttemptRecord> keyValuePair = array[i];
            if (Math.Max(keyValuePair.Value.Minute, keyValuePair.Value.OverMinute) < num - 1) {
                m_attempts.Remove(keyValuePair.Key);
            }
        }
    }

    private void PublishPolicy() {
        if (!policyChanged) {
            return;
        }
        policyChanged = false;
        List<NetworkClient> list = new List<NetworkClient>();
        for (int i = 0; i < m_clients.Count; i++)
        {
            if (m_clients[i].State != ServerJoinState.Leaving) {
                list.Add(m_clients[i]);
            }
        }
        m_policy = m_policy.WithConnected(list.Select((NetworkClient c) => c.PeerData.Address));
        if (m_guard != null) {
            m_guard.Policy = Policy;
        }
    }

    private HandshakeContext BuildContext(IPEndPoint address, NetworkClient previous) {
        DateTime now = UtcClock();
        NetworkClient[] array = m_clients.Where((NetworkClient c) => c != previous).ToArray();
        return new HandshakeContext {
            State = State,
            ProtocolVersion = m_identity.ProtocolVersion,
            RegistryHash = (int)m_identity.RegistryHash,
            GameVersion = m_identity.GameVersion,
            SerializationVersion = m_identity.SerializationVersion,
            InstanceId = InstanceId,
            IsNonceValid = (byte[] nonce) => IsNonceValid(nonce, address.Address),
            Password = (Settings.Password ?? string.Empty),
            UtcNow = now,
            FindBan = (Guid guid) => Access.FindBan(guid, now),
            HostGuids = array.Select((NetworkClient c) => c.PlayerGuid).Concat(m_world.LocalPlayerGuids).ToArray(),
            NamesInUse = Enumerable.Concat(second: array.Select((NetworkClient c) => c.Name), first: m_world.LocalPlayerNames ?? Array.Empty<string>()).ToArray(),
            PlayersCount = m_world.LocalPlayersCount + array.Length,
            MaxPlayers = MaxPlayers
        };
    }

    public override void OnConnectRequest(PeerData peer, byte[] bytes, double time) {
        if (State != ServerState.Running || IsPaused) {
            Refuse(peer, IsPaused ? RefuseReason.HostAway : RefuseReason.ServerStopping);
        }
        else {
            if (Policy.IsTempBlocked(peer.Address.Address, time)) {
                return;
            }
            ConnectRequestData connectRequestData = PeekRequest(bytes);
            if (connectRequestData == null) {
                if (CountConnectAttempt(peer.Address.Address, time, null)) {
                    Refuse(peer, RefuseReason.InvalidRequest);
                }
            }
            else {
                m_pendingRequests.Enqueue(new PendingRequest(peer, connectRequestData) {
                    Arrived = time
                });
            }
        }
    }

    private static ConnectRequestData PeekRequest(byte[] bytes) {
        try {
            int protocolVersion;
            return ConnectRequestData.Read(bytes, out protocolVersion);
        }
        catch (Exception) {
            return null;
        }
    }

    private void ProcessConnectRequests() {
        PendingRequest[] array = m_pendingRequests.ToArray();
        m_pendingRequests.Clear();
        double num = Clock();
        int num2 = 0;
        int i;
        for (i = 0; i < array.Length; i++)
        {
            PendingRequest pendingRequest = array[i];
            double num3 = num - pendingRequest.Arrived;
            if (num3 > 8.0) {
                Log.Information($"Connect request from {pendingRequest.Peer.Address} dropped: {num3:0.0} s old (Net/Handshake)");
            }
            else if (CountConnectAttempt(pendingRequest.Peer.Address.Address, num, pendingRequest.Request.ConnectNonce)) {
                array[num2] = pendingRequest;
                num2++;
            }
        }
        for (i = 0; i < num2; i++)
        {
            Guid playerGuid = array[i].Request.PlayerGuid;
            if (playerGuid == Guid.Empty) {
                continue;
            }
            for (int j = i + 1; j < num2; j++)
            {
                if (array[j].Request.PlayerGuid == playerGuid) {
                    Refuse(array[i].Peer, RefuseReason.ServerBusy);
                    array[i] = default;
                    break;
                }
            }
        }
        i = 0;
        while (i < num2) {
            PendingRequest pendingRequest = array[i];
            i++;
            if (pendingRequest.Peer != null) {
                ProcessConnectRequest(pendingRequest, num);
            }
        }
    }

    private void ProcessConnectRequest(PendingRequest pending, double time) {
        PeerData peer = pending.Peer;
        ConnectRequestData request = pending.Request;
        if (State != ServerState.Running || IsPaused) {
            Refuse(peer, IsPaused ? RefuseReason.HostAway : RefuseReason.ServerStopping);
        }
        else {
            if (Policy.IsTempBlocked(peer.Address.Address, time)) {
                return;
            }
            NetworkClient networkClient = FindClient(request.PlayerGuid);
            if (networkClient != null && (!networkClient.PeerData.Address.Address.Equals(peer.Address.Address) || (!networkClient.IsSuspended && networkClient.State != ServerJoinState.Leaving))) {
                networkClient = null;
            }
            HandshakeResult handshakeResult = HandshakeValidator.Validate(request, BuildContext(peer.Address, networkClient));
            RefuseReason? refusal = handshakeResult.Refusal;
            if (refusal.HasValue) {
                RefuseReason valueOrDefault = refusal.GetValueOrDefault();
                Refuse(peer, valueOrDefault, handshakeResult.Detail);
                return;
            }
            if (!CanAccept(peer, networkClient)) {
                if (networkClient != null) {
                    Log.Warning($"{peer.Address} cannot be accepted, so it does not replace {networkClient} (Net/Handshake)");
                }
                Refuse(peer, RefuseReason.ServerBusy);
                return;
            }
            if (networkClient != null) {
                TakeOver(networkClient, peer);
            }
            NetworkClient networkClient2 = new NetworkClient(peer) {
                PlayerGuid = request.PlayerGuid,
                Name = handshakeResult.AssignedName,
                Kind = (ClientKind)request.Kind,
                ViewDistance = request.ViewDistance,
                RequestedRadius = Math.Clamp(request.ViewDistance, 64, 256),
                UsesMobileEntityLimit = ((request.Capabilities & 1) != 0),
                AcceptTime = time,
                JoinDeadline = time + 180.0,
                SessionKey = BitConverter.ToUInt32(Crypto.RandomBytes(4), 0)
            };
            networkClient2.AcceptedPlayerIndex = Math.Max(m_world.FindReturningPlayerIndex(networkClient2.PlayerGuid), -1);
            AcceptData acceptData = new AcceptData {
                PlayerIndex = networkClient2.AcceptedPlayerIndex,
                InstanceId = InstanceId,
                ServerGuid = Settings.ServerGuid,
                SessionKey = (int)networkClient2.SessionKey,
                AssignedName = networkClient2.Name,
                WorldName = ShownWorldName,
                MaxTerrainRadius = MaxJoinedViewDistance
            };
            try {
                Transport.Peer.AcceptConnect(peer, acceptData.Write());
            }
            catch (Exception ex) {
                Log.Warning((networkClient == null) ? $"Accepting {peer.Address} failed: {ex.Message} (Net/Handshake)" : $"Takeover accept of {peer.Address} failed after {networkClient} was replaced: {ex.Message} (Net/Handshake)");
                peer.Tag = null;
                return;
            }
            m_clients.Add(networkClient2);
            policyChanged = true;
            PublishPolicy();
            Log.Information(string.Format("Accepted {0} ({1}), {2} (Net/Handshake)", networkClient2, networkClient2.PlayerGuid, (networkClient2.AcceptedPlayerIndex < 0) ? "new player" : ("returning player " + networkClient2.AcceptedPlayerIndex)));
        }
    }

    private void Refuse(PeerData peer, RefuseReason reason, string detail = null) {
        Log.Information("Refused {0}: {1} {2} (Net/Handshake)", peer.Address, reason, detail);
        if (State == ServerState.Stopping) {
            RememberFormerAddress(peer);
        }
        try {
            Transport.RefuseConnect(peer, new RefuseData {
                Reason = reason,
                Detail = (detail ?? string.Empty)
            }.Write());
        }
        catch (Exception) {
        }
    }

    private bool CanAccept(PeerData peer, NetworkClient previous) {
        Func<PeerData, bool> acceptFault = AcceptFault;
        if (acceptFault != null && acceptFault(peer)) {
            return false;
        }
        try {
            PeerData peerData = Transport.Peer.FindPeer(peer.Address);
            if (peerData != null) {
                return peerData == previous.PeerData;
            }
            return true;
        }
        catch (Exception) {
            return false;
        }
    }

    private NetworkClient FindClient(Guid playerGuid) {
        if (!(playerGuid == Guid.Empty)) {
            foreach (NetworkClient client in m_clients) {
                if (client.PlayerGuid == playerGuid) {
                    return client;
                }
            }
        }
        return null;
    }

    private void TakeOver(NetworkClient previous, PeerData peer) {
        Log.Information($"{previous} ({previous.State}) replaced by a new connection of the same player from {peer.Address} (Net/Session)");
        if (previous.State != ServerJoinState.Leaving) {
            policyChanged = true;
            SendReasonAndDisconnect(previous, DisconnectReason.ReplacedByNewConnection, null);
        }
        RemoveClient(previous);
    }

    public override NetBundler GetBundler(PeerData peer) {
        return FindSender(peer)?.Bundler;
    }

    public int ReportsAccepted { get; private set; }
    public int ReportsIgnored { get; private set; }

    private void HandlePlayerReport(PlayerReportMessage message, NetworkClient sender) {
        var entries = new List<RosterEntry>();
        Roster?.GetEntries(entries);
        string notice = AcceptReport(sender, message.PlayerIndex, message.Category, entries, Records);
        if (notice == null) {
            ReportsIgnored++;
            Log.Verbose("Report from {0} about player {1} ({2}) ignored (Net/Session)", sender, message.PlayerIndex, message.Category);
            return;
        }
        ReportsAccepted++;
        RaiseNotice(notice);
    }

    internal static string AcceptReport(NetworkClient sender, int index, ReportCategory category,
        IList<RosterEntry> entries, IPlayerRecordStore records) {
        if (sender == null || sender.State != ServerJoinState.Playing || sender.PlayerGuid == Guid.Empty ||
            entries == null || records == null || !PlayerReports.IsValid(category) || index < 0)
            return null;
        foreach (RosterEntry entry in entries) {
            if (entry.PlayerIndex != index)
                continue;
            NetworkClient target = entry.Owner;
            if (target == null || target == sender || target.State == ServerJoinState.Leaving ||
                target.PlayerGuid == Guid.Empty || target.PlayerGuid == sender.PlayerGuid ||
                !records.AddReport(target.PlayerGuid, sender.PlayerGuid, category))
                return null;
            int count = records.GetReports(target.PlayerGuid)?.GetCount(category) ?? 1;
            return PlayerReports.GetNotice(sender.Name, entry.Name, category, count);
        }
        return null;
    }

    private void RaiseNotice(string message) {
        Log.Information("{0} (Net/Session)", PlayerReports.ToOneLine(message));
        Notice?.Invoke(message);
    }

    public override void OnProtocolError(NetworkClient client, string reason) {
        if (client != null) {
            Log.Warning("Protocol error from {0}: {1} (Net/Security)", client, reason);
            Kick(client, DisconnectReason.ProtocolError, string.Empty);
        }
    }

    protected override void OnDrained() {
        if (m_pendingRequests.Count > 0) {
            ProcessConnectRequests();
        }
    }

    public override void Update() {
        if (Transport == null) {
            return;
        }
        double num = Clock();
        AnswerDiscovery(num);
        try {
            m_advertiser?.Update();
        }
        catch (Exception error) {
            StopAdvert(error);
        }
        if (State == ServerState.Running && !IsPaused) {
            if (num >= m_restoreTimeoutAt) {
                m_restoreTimeoutAt = double.NaN;
                SetConnectionLostPeriod(Transport, 10f);
                if (State != ServerState.Running || IsPaused) {
                    goto IL_00e8;
                }
            }
            if (num >= m_infoTime + 1.0) {
                RefreshInfo(num);
            }
            TakeTextureRead(num);
            UpdateJoins(num);
            CheckStalls(num);
            if (num >= m_nextPrune) {
                PruneAttempts(num);
            }
            InternetAdvertiser?.Update(num);
        }
        goto IL_00e8;
        IL_00e8:
        PublishPolicy();
    }

    private void CheckStalls(double now) {
        NetworkClient[] array = m_clients.ToArray();
        foreach (NetworkClient client in array) {
            CheckStall(client, now);
        }
    }

    private void CheckStall(NetworkClient client, double now) {
        if (client.IsSuspended || client.State == ServerJoinState.SendingSnapshot) {
            return;
        }
        if (m_stallGrace.TryGetValue(client, out var value)) {
            if (now < value) {
                return;
            }
            m_stallGrace.Remove(client);
        }
        if (client.State != ServerJoinState.Leaving && client.Bundler.TryGetOldestUnappliedSendTime(out var time) && now - time > 15.0) {
            Log.Warning("{0} has not applied Ordered data for {1:0.0} s (Net/Session)", client, now - time);
            Kick(client, DisconnectReason.ConnectionLost, "");
        }
    }

    private void UpdateJoins(double now) {
        byte[] array = null;
        NetworkClient[] array2 = m_clients.ToArray();
        WorldSnapshot worldSnapshot = default;
        byte[] array3 = default;
        foreach (NetworkClient networkClient in array2) {
            if (networkClient.State == ServerJoinState.Leaving) {
                continue;
            }
            if (networkClient.IsSuspended) {
                if (now - networkClient.SuspendTime > 60.0) {
                    Log.Information($"{networkClient} suspended for {now - networkClient.SuspendTime:0.0} s (Net/Session)");
                    Kick(networkClient, DisconnectReason.SuspendedTooLong, "");
                }
                continue;
            }
            ServerJoinState state = networkClient.State;
            if (state != ServerJoinState.Accepted && state != ServerJoinState.SendingSnapshot && state != ServerJoinState.Spawning) {
                continue;
            }
            if (SnapshotSource != null && networkClient.JoinDeadline > 0.0 && now > networkClient.JoinDeadline) {
                string format;
                NetworkClient arg;
                object arg2;
                if (networkClient.AwaitsPlayerSetup) {
                    format = "{0} did not set up its player in {1} s (Net/Session)";
                    arg = networkClient;
                    arg2 = 600;
                }
                else {
                    format = "{0} did not finish joining in time ({1}) (Net/Session)";
                    arg = networkClient;
                    arg2 = networkClient.State;
                }
                Log.Information(string.Format(format, arg, arg2));
                Kick(networkClient, DisconnectReason.JoinTimedOut, (!networkClient.AwaitsPlayerSetup) ? "" : "PlayerSetup");
            }
            else if (state == ServerJoinState.Spawning) {
                if (networkClient.ReadyReceived && IsPlayerSpawned(networkClient)) {
                    EnterPlaying(networkClient, now);
                }
            }
            else {
                if (networkClient.State != ServerJoinState.Accepted || !networkClient.Bundler.HasReceived || SnapshotSource == null || !IsTextureReady) {
                    continue;
                }
                if (array == null) {
                    try {
                        worldSnapshot = SnapshotSource.BuildSnapshot() ?? throw new InvalidOperationException("No world snapshot available.");
                        array3 = worldSnapshot.Write();
                        array = WorldSnapshot.Deflate(array3);
                        if (array.Length > 16777216) {
                            throw new InvalidOperationException($"Deflated snapshot of {array.Length} bytes is larger than {16777216}.");
                        }
                    }
                    catch (Exception arg3) {
                        Log.Error($"World snapshot failed: {arg3} (Net/Session)");
                        Kick(networkClient, DisconnectReason.ContentTransferFailed, "");
                        worldSnapshot = null;
                        array = null;
                        continue;
                    }
                }
                SendSnapshot(networkClient, worldSnapshot, array3.Length, array);
            }
        }
    }

    private void SendSnapshot(NetworkClient client, WorldSnapshot snapshot, int inflatedBytes, byte[] compressed) {
        byte[] array = Texture ?? Array.Empty<byte>();
        int partsCount = WorldSnapshotBeginMessage.GetPartsCount(compressed.Length, array.Length);
        WorldSnapshotBeginMessage worldSnapshotBeginMessage = NetworkSession.Rent<WorldSnapshotBeginMessage>();
        worldSnapshotBeginMessage.TotalBytes = checked(compressed.Length + array.Length);
        worldSnapshotBeginMessage.InflatedBytes = inflatedBytes;
        worldSnapshotBeginMessage.TextureBytes = array.Length;
        worldSnapshotBeginMessage.PartsCount = partsCount;
        Transport.Send(client, worldSnapshotBeginMessage);
        for (int i = 0; i < partsCount; i++)
        {
            WorldSnapshotBeginMessage.GetPart(compressed.Length, array.Length, i, out var offset, out var count);
            WorldSnapshotPartMessage worldSnapshotPartMessage = NetworkSession.Rent<WorldSnapshotPartMessage>();
            worldSnapshotPartMessage.Index = i;
            worldSnapshotPartMessage.Bytes = ((offset < compressed.Length) ? compressed.AsSpan(offset, count).ToArray() : array.AsSpan(offset - compressed.Length, count).ToArray());
            Transport.Send(client, worldSnapshotPartMessage);
        }
        client.State = ServerJoinState.SendingSnapshot;
        client.PendingSpawn = snapshot.GlobalSpawnPosition;
        Log.Information("World snapshot to {0}: {1} bytes ({2} inflated) and a texture of {3} bytes in {4} parts (Net/Session)", client, compressed.Length, inflatedBytes, array.Length, partsCount);
    }

    private void StartTextureRead() {
        Func<byte[]> source = TextureSource;
        m_texture = null;
        m_textureRead = ((source == null) ? null : Task.Run(() => {
            byte[] array = source();
            if (array != null) {
                string text = TexturePng.Check(array);
                if (text != null) {
                    throw new InvalidOperationException(text);
                }
            }
            return array;
        }));
    }

    private void TakeTextureRead(double now) {
        Task<byte[]> textureRead = m_textureRead;
        if (textureRead == null || !textureRead.IsCompleted) {
            return;
        }
        m_textureRead = null;
        if (textureRead.IsCompletedSuccessfully) {
            m_texture = textureRead.Result;
            if (m_texture != null) {
                Log.Information($"Blocks texture for clients: {m_texture.Length} bytes (Net/Session)");
            }
        }
        else {
            AggregateException exception = textureRead.Exception;
            Log.Warning(string.Format("No blocks texture sent to clients: {0} (Net/Session)", (exception != null) ? exception.GetBaseException().Message : "cancelled"));
        }
        RefreshInfo(now);
    }

    private void HandleClientState(ClientStateMessage message, NetworkClient client) {
        if (client == null || !m_clients.Contains(client) || client.State == ServerJoinState.Leaving) {
            return;
        }
        double num = Clock();
        switch (message.State) {
        case 1:
            if (client.State == ServerJoinState.SendingSnapshot) {
                client.State = ServerJoinState.Spawning;
                m_stallGrace[client] = num + 15.0;
                if (client.AcceptedPlayerIndex < 0) {
                    client.AwaitsPlayerSetup = true;
                    client.JoinDeadline = num + 600.0;
                }
                Vector3 pendingSpawn = client.PendingSpawn;
                client.PendingSpawn = default;
                Log.Information(string.Format("{0} loaded the world{1} (Net/Session)", client, (!client.AwaitsPlayerSetup) ? "" : ", setting up its player"));
                ClientSpawning?.Invoke(client, pendingSpawn);
                ApplyCheatChecks(client);
                return;
            }
            break;
        case 2:
            if (client.State == ServerJoinState.Spawning && !client.AwaitsPlayerSetup && !client.ReadyReceived) {
                if (IsPlayerSpawned(client)) {
                    EnterPlaying(client, num);
                    return;
                }
                client.ReadyReceived = true;
                Log.Information($"{client} is ready; its player is still spawning on the server (Net/Session)");
                return;
            }
            break;
        case 3:
            if (!client.IsSuspended) {
                if (ClientRateLimits.Get(client, num).CountClientStateTransition(num)) {
                    client.IsSuspended = true;
                    client.SuspendTime = num;
                    Log.Information($"{client} suspended (Net/Session)");
                }
                return;
            }
            break;
        case 4:
            if (client.IsSuspended) {
                if (ClientRateLimits.Get(client, num).CountClientStateTransition(num)) {
                    client.IsSuspended = false;
                    m_stallGrace[client] = num + 15.0;
                    Log.Information($"{client} resumed after {num - client.SuspendTime:0.0} s (Net/Session)");
                }
                return;
            }
            break;
        }
        if (ClientRateLimits.Get(client, num).AllowClientState(num) && ClientRateLimits.Get(client, num).LogIgnoredClientState(num, out var skipped)) {
            Log.Information("{0}: ClientStateMessage {1} while {2}{3}{4} ignored{5} (Net/Session)", client, message.State, client.State, (!client.IsSuspended) ? "" : " (suspended)", (!client.AwaitsPlayerSetup) ? "" : " (setting up its player)", (skipped == 0) ? "" : $" ({skipped} more since the last line)");
        }
    }

    private void HandleCreatePlayerRequest(CreatePlayerRequestMessage message, NetworkClient client) {
        if (client == null || client.State == ServerJoinState.Leaving) {
            return;
        }
        string text;
        if (client.PlayerSetupReceived) {
            text = "a second CreatePlayerRequestMessage";
        }
        else if (client.State != ServerJoinState.Spawning || !client.AwaitsPlayerSetup || client.AcceptedPlayerIndex >= 0) {
            text = $"CreatePlayerRequestMessage while {client.State} (accepted player index {client.AcceptedPlayerIndex})";
        }
        else if (!NetworkSkins.IsBuiltInFor(message.PlayerClass, message.SkinName)) {
            text = $"CreatePlayerRequestMessage with skin \"{message.SkinName}\" for {message.PlayerClass}";
        }
        else {
            if (message.Name != null && PlayerData.VerifyName(message.Name)) {
                // The player index needed to assign a substitute is allocated during creation.
                if (!NameFilter.VerifyNewName(message.Name))
                    Log.Information("{0} chose a name this host refuses (WordList.md WL9), shown as Player N (Net/Session)", client);
                client.PlayerSetupReceived = true;
                double num = Clock();
                client.AwaitsPlayerSetup = false;
                client.JoinDeadline = num + 180.0;
                Log.Information("{0} set up its player: {1}, {2}, {3} (Net/Session)", client, message.Name, message.PlayerClass, message.SkinName);
                client.Name = message.Name;
                PlayerSetupRequested?.Invoke(client, message.PlayerClass, message.SkinName);
                return;
            }
            text = "CreatePlayerRequestMessage with the name \"" + message.Name + "\"";
        }
        string reason = text;
        client.PlayerSetupReceived = true;
        OnProtocolError(client, reason);
    }

    private bool IsPlayerSpawned(NetworkClient client) {
        return SubsystemNetwork?.ServerLink?.IsPlayerSpawned(client) ?? true;
    }

    public void EnterPlaying(NetworkClient client, double now) {
        client.State = ServerJoinState.Playing;
        client.ReadyReceived = false;
        m_reachedPlaying.Add(client);
        client.JoinDeadline = 0.0;
        pendingCaps.Add(client);
        Log.Information($"{client} is playing ({now - client.AcceptTime:0.0} s after the accept) (Net/Session)");
        ClientPlaying?.Invoke(client);
    }

    private void HandleClientAck(ClientAckMessage message, NetworkClient client) {
        client.Bundler.AcknowledgeOrdered(message.AppliedSeq);
        if (!IsPaused) {
            CheckStall(client, Clock());
        }
    }

    private void HandleDisconnectReason(DisconnectReasonMessage message, NetworkClient client) {
        client.ReceivedReason = (DisconnectReason)message.Reason;
    }

    private static void SetConnectionLostPeriod(NetTransport transport, float seconds) {
        try {
            transport.Peer.Settings.ConnectionLostPeriod = seconds;
        }
        catch (Exception ex) {
            Log.Warning($"Cannot set the connection-lost period: {ex.Message} (Net/Session)");
        }
    }

    public static void PrepareTransportForPause(NetTransport transport) {
        if (transport != null) {
            transport.PausedRefusalData = new RefuseData {
                Reason = RefuseReason.HostAway
            }.Write();
            transport.IsPaused = true;
            SetConnectionLostPeriod(transport, PausedConnectionLostPeriod);
        }
    }

    public void CancelPreparedPause() {
        if (State == ServerState.Running && !IsPaused && Transport != null && Transport.IsPaused) {
            Transport.IsPaused = false;
            SetConnectionLostPeriod(Transport, 10f);
        }
    }

    public void Pause() {
        if (State != ServerState.Running || IsPaused || Transport == null) {
            return;
        }
        PrepareTransportForPause(Transport);
        IsPaused = true;
        m_pauseStartedAt = Clock();
        m_pauseTick = Transport.Tick;
        m_restoreTimeoutAt = double.NaN;
        SendHostState(HostStateKind.Paused, 60);
        object arg = m_pauseTick;
        int num = 0;
        for (int i = 0; i < m_clients.Count; i++)
        {
            if (m_clients[i].State != ServerJoinState.Leaving) {
                num++;
            }
        }
        Log.Information($"Server paused (app in the background) at tick {arg}, {num} clients told (Net/Session)");
    }

    public void Resume() {
        if (!IsPaused) {
            return;
        }
        double num = Clock();
        double num2 = Math.Max(0.0, num - m_pauseStartedAt);
        IsPaused = false;
        Transport.IsPaused = false;
        m_restoreTimeoutAt = num + 10.0;
        foreach (NetworkClient client in m_clients) {
            if (client.State != ServerJoinState.Leaving) {
                if (client.JoinDeadline > 0.0) {
                    client.JoinDeadline += num2;
                }
                if (client.IsSuspended) {
                    client.SuspendTime += num2;
                }
                m_stallGrace[client] = num + 15.0;
            }
        }
        RefreshInfo(num);
        SendHostState(HostStateKind.Resumed, 0);
        Log.Information($"Server resumed after {num2:0.0} s (Net/Session)");
    }

    private void SendHostState(HostStateKind kind, int graceSeconds) {
        foreach (NetworkClient client in m_clients) {
            if (client.State != ServerJoinState.Leaving) {
                for (int i = 0; i < 3; i++)
                {
                    HostStateMessage hostStateMessage = NetworkSession.Rent<HostStateMessage>();
                    hostStateMessage.Kind = (byte)kind;
                    hostStateMessage.PauseTick = PauseTick;
                    hostStateMessage.GraceSeconds = graceSeconds;
                    Transport.Send(client, hostStateMessage);
                    Transport.FlushImmediate(client);
                }
            }
        }
    }

    public bool Kick(NetworkClient client) {
        if (!m_clients.Contains(client)) {
            return false;
        }
        Kick(client, DisconnectReason.Kicked, RosterNotices.Left(client.Name, DisconnectReason.Kicked));
        return true;
    }

    public void Kick(NetworkClient client, DisconnectReason reason, string detail) {
        if (client == null) {
            throw new ArgumentNullException("client");
        }
        if (client.State != ServerJoinState.Leaving && m_clients.Contains(client)) {
            Log.Information($"Disconnecting {client}: {reason} {detail} (Net/Session)");
            SendReasonAndDisconnect(client, reason, detail);
            policyChanged = true;
        }
    }

    public override void OnPeerDisconnected(PeerData peer) {
        if (peer?.Tag is NetworkClient client) {
            RemoveClient(client);
        }
    }

    public static DisconnectReason GetLeaveReason(NetworkClient client) {
        ArgumentNullException.ThrowIfNull(client, "client");
        DisconnectReason? sentReason = client.SentReason;
        if (!sentReason.HasValue || (sentReason.GetValueOrDefault() - 2 > DisconnectReason.Cancelled && sentReason != DisconnectReason.ReplacedByNewConnection)) {
            if ((client.ReceivedReason ?? DisconnectReason.ConnectionLost) == DisconnectReason.Left) {
                return DisconnectReason.Left;
            }
            return DisconnectReason.ConnectionLost;
        }
        return sentReason.GetValueOrDefault();
    }

    private void RemoveClient(NetworkClient client) {
        if (!m_clients.Remove(client)) {
            return;
        }
        client.PendingSpawn = default;
        RememberFormerAddress(client.PeerData);
        m_stallGrace.Remove(client);
        policyChanged = true;
        pendingCaps.Remove(client);
        Log.Information($"Client {client} removed (sent {client.SentReason}, received {client.ReceivedReason}) (Net/Session)");
        if (m_reachedPlaying.Remove(client) || client.SentReason.GetValueOrDefault() - 2 <= DisconnectReason.Cancelled || SnapshotSource == null) {
            string text = RosterNotices.Left(client.Name, GetLeaveReason(client));
            if (text != null) {
                RaiseNotice(text);
            }
        }
        RaiseClientRemoved(client);
    }

    private void RaiseClientRemoved(NetworkClient client) {
        ClientRemoved?.Invoke(client);
    }

    internal void SendReasonAndDisconnect(NetworkClient client, DisconnectReason reason, string detail) {
        if (!m_clients.Contains(client)) {
            return;
        }
        client.State = ServerJoinState.Leaving;
        client.SentReason = reason;
        RememberFormerAddress(client.PeerData);
        try {
            NetTransport transport = Transport;
            DisconnectReasonMessage disconnectReasonMessage = NetworkSession.Rent<DisconnectReasonMessage>();
            disconnectReasonMessage.Reason = (byte)reason;
            disconnectReasonMessage.Text = detail ?? "";
            transport.Send(client, disconnectReasonMessage);
            Transport.FlushImmediate(client);
            lock (Transport.Peer.Lock) {
                if (Transport.Peer.FindPeer(client.PeerData.Address) == client.PeerData) {
                    Transport.Peer.DisconnectPeer(client.PeerData);
                }
            }
        }
        catch (Exception ex) {
            Log.Warning($"Disconnecting {client} failed: {ex.Message} (Net/Session)");
        }
        Transport.Forget(client);
    }

    public void TearDown() {
        if (State == ServerState.Running) {
            BeginStop(End?.Disconnect ?? DisconnectReason.HostStopped);
        }
    }

    public void BeginStop(DisconnectReason reason = DisconnectReason.HostStopped) {
        if (State != ServerState.Running) {
            return;
        }
        State = ServerState.Stopping;
        MulticastLock.Release();
        StopAdvert();
        UpdateInternetAdvertiser();
        Log.Information($"Server stopping: {reason} (Net/Session)");
        Transport.StoppingRefusalData = new RefuseData {
            Reason = RefuseReason.ServerStopping,
            Detail = ""
        }.Write();
        Transport.IsStopping = true;
        m_discovery.Clear();
        foreach (PendingRequest result in m_pendingRequests) {
            Refuse(result.Peer, RefuseReason.ServerStopping, "");
        }
        m_pendingRequests.Clear();
        try {
            NetworkClient[] array = m_clients.ToArray();
            foreach (NetworkClient networkClient in array) {
                if (networkClient.State != ServerJoinState.Leaving) {
                    SendReasonAndDisconnect(networkClient, reason, "");
                }
            }
            try {
                Transport.Peer.DisconnectAllPeers();
            }
            catch (Exception ex) {
                Log.Warning($"DisconnectAllPeers failed: {ex.Message} (Net/Session)");
            }
            array = m_clients.ToArray();
            m_clients.Clear();
            m_stallGrace.Clear();
            m_reachedPlaying.Clear();
            pendingCaps.Clear();
            m_textureRead = null;
            m_texture = null;
            policyChanged = true;
            PublishPolicy();
            for (int i = 0; i < array.Length; i++)
            {
                array[i].PendingSpawn = default;
                RaiseClientRemoved(array[i]);
            }
        }
        finally {
            try {
                SubsystemNetwork?.Detach();
            }
            finally {
                if (NetworkManager.Server != this) {
                    NetworkManager.AddDyingPeer(Transport.Peer, FormerAddresses, this);
                }
            }
        }
    }

    internal void MarkStopped() {
        if (State == ServerState.Stopping) {
            State = ServerState.Stopped;
            Log.Information("Server stopped (Net/Session)");
        }
    }

    public int GetMaxTerrainRadius() {
        return SubsystemNetwork?.ServerLink?.Terrain.MaxTerrainRadius ?? MaxJoinedViewDistance;
    }

    public AdminResult Ban(Guid id, int? minutes) {
        return AdminCommands.Execute(Admin, CommandSource.Host, AdminCommands.BanLine(id, minutes));
    }

    public void SaveAccess() {
        if (WorldDirectory != null) {
            Access.Save(WorldDirectory, AccessStorage);
        }
    }

    public string ApplySettings(ServerSettings settings) {
        ArgumentNullException.ThrowIfNull(settings, "settings");
        if (State != ServerState.Running) {
            return "The server is not running.";
        }
        ServerSettings serverSettings = settings.Clone();
        serverSettings.Port = Settings.Port;
        serverSettings.ServerGuid = Settings.ServerGuid;
        string text = serverSettings.Validate();
        if (text != null) {
            return text;
        }
        int num = PlayersCount;
        for (int i = 0; i < m_clients.Count; i++)
        {
            if (m_clients[i].State == ServerJoinState.Leaving) {
                num--;
            }
        }
        if (serverSettings.MaxPlayers < num) {
            return $"Max players cannot be below the {num} players in the game.";
        }
        int maxJoinedViewDistance = MaxJoinedViewDistance;
        bool cheatChecks = Settings.CheatChecks;
        bool flag = Settings.IsLanVisible != serverSettings.IsLanVisible;
        m_settings = serverSettings;
        if (flag) {
            if (Settings.IsLanVisible) {
                StartAdvert();
            }
            else {
                StopAdvert();
            }
        }
        UpdateInternetAdvertiser();
        Log.Information(string.Format("Server settings applied: {0}, cheat checks {1}, view distance {2}, explosives {3}, sign messages {4}, placing lava {5} (Net/Session)",
            serverSettings, serverSettings.CheatChecks ? "on" : "off", MaxJoinedViewDistance,
            serverSettings.AreExplosivesAllowed ? "allowed" : "disallowed",
            ServerSettings.GetSignMessageRangeText(serverSettings.SignMessageRange),
            serverSettings.IsLavaHostOnly ? "Host Only" : "Everyone"));
        if (maxJoinedViewDistance != MaxJoinedViewDistance) {
            if (SubsystemNetwork?.ServerLink != null) {
                SubsystemNetwork subsystemNetwork = SubsystemNetwork;
                if (subsystemNetwork != null) {
                    subsystemNetwork.ServerLink.Terrain.MaxTerrainRadius = MaxJoinedViewDistance;
                }
            }
            for (int j = 0; j < m_clients.Count; j++)
            {
                NetworkClient networkClient = m_clients[j];
                if (networkClient.State == ServerJoinState.Playing) {
                    pendingCaps.Add(networkClient);
                }
            }
        }
        if (cheatChecks != serverSettings.CheatChecks) {
            foreach (NetworkClient client in m_clients) {
                ApplyCheatChecks(client);
            }
        }
        RefreshInfo(Clock());
        string text2 = SaveSettings();
        if (text2 == null) {
            return null;
        }
        return "Applied, but could not be saved: " + text2;
    }

    internal string SaveSettings() {
        if (WorldDirectory == null) {
            return null;
        }
        try {
            ServerSettings serverSettings = Settings.Clone();
            ServerSettings serverSettings2 = ServerSettings.LoadFromWorld(WorldDirectory);
            if (serverSettings2 != null) {
                serverSettings.Port = serverSettings2.Port;
            }
            serverSettings.SaveToWorld(WorldDirectory);
            return null;
        }
        catch (Exception ex) {
            Log.Warning($"Cannot save server settings: {ex.Message} (Net/Session)");
            return ex.Message;
        }
    }

    internal void SendViewDistanceCaps() {
        if (pendingCaps.Count == 0 || Transport == null) {
            return;
        }
        foreach (NetworkClient client in m_clients) {
            if (pendingCaps.Contains(client) && client.State == ServerJoinState.Playing) {
                NetTransport transport = Transport;
                ViewDistanceCapMessage viewDistanceCapMessage = NetworkSession.Rent<ViewDistanceCapMessage>();
                viewDistanceCapMessage.MaxTerrainRadius = MaxJoinedViewDistance;
                transport.Send(client, viewDistanceCapMessage);
            }
        }
        pendingCaps.Clear();
    }

    private void ApplyCheatChecks(NetworkClient client) {
        RemotePlayerController remotePlayerController = SubsystemNetwork?.ServerLink?.GetController(client);
        RemotePlayerDriver remotePlayerDriver = remotePlayerController?.Driver;
        if (remotePlayerDriver != null) {
            remotePlayerDriver.ChecksEnabled = Settings.CheatChecks;
            if (remotePlayerController.Actions != null) {
                remotePlayerController.Actions.ChecksEnabled = Settings.CheatChecks;
            }
        }
    }

    internal void RememberFormerAddress(PeerData peerData) {
        ((HashSet<IPEndPoint>)m_formerAddresses).Add(peerData.Address);
    }

    internal IServerWorld GetNoticeWorld() {
        return m_world;
    }
}
