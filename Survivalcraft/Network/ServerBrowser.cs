using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using Comms;
using Engine;

namespace Game;

public sealed class ServerBrowser : INetEventSink, IDisposable {
    public const double RefreshPeriod = 1.0;

    public const double AnswerTimeout = 10.0;

    public const int MaxEntries = 256;

    private readonly LocalIdentity m_identity;

    private NetTransport m_transport;

    private readonly List<ServerEntry> m_servers = new List<ServerEntry>();

    private readonly IReadOnlyList<ServerEntry> m_serversReadOnly;

    private Func<double> m_clock;

    private readonly List<IPEndPoint> m_dueEndpoints = new List<IPEndPoint>();

    private LanAdverts m_lanAdverts;

    private ILanServiceBrowser m_lanBrowser;

    private double m_nextRefreshTime = double.MinValue;

    private bool m_isDisposed;

    private double nextBrowseRestart;

    private bool restartArmed;

    private bool subnetsReady;

    private readonly List<IPAddress> m_broadcastAddresses = new List<IPAddress>();

    private double m_nextBroadcastRefresh = double.NegativeInfinity;

    private string m_loggedBroadcastAddresses;

    public IReadOnlyList<ServerEntry> Servers => m_serversReadOnly;

    internal InternetServers Internet { get; private set; }

    private void HandleInternetEndpointsChanged(IReadOnlyList<IPEndPoint> endpoints) {
        var guard = NetTransport.FindGuard(m_transport.Peer);
        if (guard != null)
            guard.Policy = guard.Policy.WithConnected(endpoints);
    }

    public string Error { get; private set; }

    public LanAccess LanAccess => LanServices.Access;

    public bool IsLanServiceDenied => LanAccess == LanAccess.Refused;

    public int LanEndpointsCount => m_lanAdverts?.EndpointsCount ?? 0;

    public bool HasLanBrowser => m_lanBrowser != null;

    public int QueuedEventsCount => m_transport?.QueuedEventsCount ?? 0;

    public IReadOnlyList<LocalSubnet> LocalSubnets { get; private set; }

    public Func<double> Clock {
        get {
            Func<double> clock = m_clock;
            if (clock == null) {
                NetTransport transport = m_transport;
                if (transport == null) {
                    return Comm.GetTime;
                }
                clock = transport.Clock;
            }
            return clock;
        }
        set {
            m_clock = value;
        }
    }

    public static IEnumerable<int> BroadcastPorts => Enumerable.Range(40200, 10);

    public static bool IsBroadcasting => LanServices.CanBroadcast;

    public ServerBrowser()
        : this(LocalIdentity.Create(), (int port) => NetTransport.CreatePeer(port)) {
    }

    public ServerBrowser(LocalIdentity identity, Func<int, Peer> createPeer)
        : this(identity, createPeer, NetworkManager.LanBrowserFactory) {
    }

    public ServerBrowser(LocalIdentity identity, Func<int, Peer> createPeer, Func<ILanServiceBrowser> lanBrowser) {
        m_identity = identity ?? throw new ArgumentNullException("identity");
        ArgumentNullException.ThrowIfNull(createPeer, "createPeer");
        m_serversReadOnly = m_servers.AsReadOnly();
        Peer peer = default;
        try {
            peer = createPeer(0);
            ProtocolSettings.Apply(peer);
            m_transport = new NetTransport(peer, NetworkRole.Client) {
                CapQueuedBytes = true
            };
            peer.Start();
            Internet = new InternetServers(identity, peer, InternetServiceAddress.Default, HandleInternetEndpointsChanged);
            MulticastLock.Acquire();
        }
        catch (Exception ex) {
            peer?.Dispose();
            m_transport = null;
            Error = ex.Message;
            Log.Warning($"Server browser unavailable: {ex.Message} (Net/Session)");
            return;
        }
        m_lanAdverts = new LanAdverts(null);
        LanServices.AccessChanged += HandleAccessChanged;
        try {
            m_lanBrowser = lanBrowser?.Invoke();
        }
        catch (Exception error) {
            DropLanBrowser(null, error);
        }
    }

    private IReadOnlyList<LocalSubnet> ReadSubnets() {
        return LocalSubnets ?? LocalAddresses.GetSubnets();
    }

    private void DropLanBrowser(ILanServiceBrowser browser, Exception error) {
        if (error != null) {
            Log.Warning("Bonjour browse failed: {0} (Net/Session)", error.Message);
        }
        LanServices.DisposeQuietly(browser);
        if (m_lanBrowser == browser) {
            m_lanBrowser = null;
        }
    }

    private void HandleAccessChanged() {
        if (LanServices.Access == LanAccess.Allowed) {
            RetryLanServicesAndRefresh();
        }
    }

    public void Update() {
        if (m_transport == null || m_isDisposed) {
            return;
        }
        Internet?.Update(Clock());
        ILanServiceBrowser lanBrowser = default;
        double num;
        try {
            if ((lanBrowser = m_lanBrowser) is LanServices.DnsSdBrowser dnsSdBrowser) {
                num = Clock();
                if (restartArmed && !double.IsNaN(nextBrowseRestart)) {
                    if (num >= nextBrowseRestart) {
                        nextBrowseRestart = num + 10.0;
                        dnsSdBrowser.Restart();
                    }
                }
                else {
                    nextBrowseRestart = num + 10.0;
                    restartArmed = true;
                }
            }
            lanBrowser?.Update();
        }
        catch (Exception error) {
            DropLanBrowser(lanBrowser, error);
        }
        m_transport.Drain(ProtocolSettings.DrainBudget, this);
        num = Clock();
        RemoveSilent(num);
        if (Clock() >= m_nextRefreshTime) {
            Refresh();
        }
    }

    public void Refresh() {
        if (m_transport == null || m_isDisposed) {
            return;
        }
        double num = Clock();
        RemoveSilent(num);
        m_nextRefreshTime = num + 1.0;
        if (LanAccess != LanAccess.Allowed) {
            LanServices.RefreshAccess();
            return;
        }
        byte[] discoveryQueryData = new DiscoveryQuery {
            IsLanQuery = true,
            AskTime = num
        }.Write();
        if (IsBroadcasting) {
            RefreshBroadcastAddresses(num);
            foreach (int broadcastPort in BroadcastPorts) {
                try {
                    m_transport.Peer.DiscoverLocalPeers(broadcastPort, discoveryQueryData);
                }
                catch (Exception) {
                }
            }
            foreach (IPAddress broadcastAddress in m_broadcastAddresses) {
                foreach (int broadcastPort in BroadcastPorts) {
                    try {
                        m_transport.Peer.DiscoverPeer(new IPEndPoint(broadcastAddress, broadcastPort), discoveryQueryData);
                    }
                    catch (Exception) {
                    }
                }
            }
        }
        LanAdverts lanAdverts = SyncLanAdverts(num);
        m_dueEndpoints.Clear();
        lanAdverts.TakeDue(num, m_dueEndpoints);
        foreach (IPEndPoint dueEndpoint in m_dueEndpoints) {
            try {
                m_transport.Peer.DiscoverPeer(dueEndpoint, discoveryQueryData);
            }
            catch (Exception) {
            }
        }
    }

    private void RefreshBroadcastAddresses(double now) {
        if (now < m_nextBroadcastRefresh) {
            return;
        }
        m_nextBroadcastRefresh = now + 10.0;
        m_broadcastAddresses.Clear();
        try {
            foreach (IPAddress address in LocalAddresses.GetIPv4BroadcastAddresses()) {
                if (!m_broadcastAddresses.Contains(address)) {
                    m_broadcastAddresses.Add(address);
                }
            }
        }
        catch (Exception ex) {
            Log.Warning($"Cannot list broadcast addresses: {ex.Message} (Net/Session)");
        }
        string text = string.Join(", ", m_broadcastAddresses);
        if (text != m_loggedBroadcastAddresses) {
            m_loggedBroadcastAddresses = text;
            if (text.Length > 0) {
                Log.Information($"LAN discovery also queries directed broadcasts: {text} (Net/Session)");
            }
        }
    }

    private LanAdverts SyncLanAdverts(double time) {
        LanAdverts lanAdverts = m_lanAdverts;
        IReadOnlyList<LanServiceAdvert> services = m_lanBrowser?.Adverts;
        if (m_lanBrowser != null && !subnetsReady) {
            m_lanAdverts.Subnets = ReadSubnets() ?? Array.Empty<LocalSubnet>();
            subnetsReady = true;
        }
        lanAdverts.Sync(services, time);
        return m_lanAdverts;
    }

    public void RetryLanServicesAndRefresh() {
        if (m_transport != null && !m_isDisposed) {
            ILanServiceBrowser lanBrowser = default;
            try {
                (lanBrowser = m_lanBrowser)?.RetryNow();
            }
            catch (Exception error) {
                DropLanBrowser(lanBrowser, error);
            }
            if (m_lanBrowser != null && m_lanAdverts != null) {
                m_lanAdverts.Subnets = ReadSubnets() ?? Array.Empty<LocalSubnet>();
                subnetsReady = true;
            }
            Refresh();
        }
    }

    private void RemoveSilent(double time) {
        m_servers.RemoveAll((ServerEntry s) => time - s.LastAnswerTime >= 10.0);
    }

    private static bool IsIPv4(IPEndPoint address) {
        return ConnectNonces.GetAddressBytes(address.Address).Length == 4;
    }

    internal void Merge(IPEndPoint address, ServerInfo info, double time) {
        double num = time - info.EchoTime;
        float num2 = ((num >= 0.0 && num < 60.0) ? ((float)num) : (-1f));
        ServerEntry serverEntry = m_servers.Find((ServerEntry s) => s.Info != null && s.Info.InstanceId == info.InstanceId);
        if (serverEntry == null) {
            if (m_servers.Count >= 256) {
                return;
            }
            m_servers.Add(serverEntry = new ServerEntry {
                Address = address,
                Ping = num2
            });
        }
        else {
            if (!address.Equals(serverEntry.Address)) {
                bool flag = IsIPv4(address);
                bool flag2 = IsIPv4(serverEntry.Address);
                if (!flag & flag2) {
                    return;
                }
                if ((flag && !flag2) || (num2 >= 0f && num2 < serverEntry.Ping)) {
                    serverEntry.Address = address;
                }
            }
            if (num2 >= 0f) {
                serverEntry.Ping = serverEntry.Ping * 0.7f + num2 * 0.3f;
            }
        }
        serverEntry.Info = info;
        serverEntry.LastAnswerTime = time;
        serverEntry.Status = (m_identity.IsCompatible(info) ? EntryStatus.Online : EntryStatus.Incompatible);
        m_servers.Sort((ServerEntry a, ServerEntry b) => string.Compare(a.Info.WorldName ?? string.Empty, b.Info.WorldName ?? string.Empty, StringComparison.OrdinalIgnoreCase));
    }

    void INetEventSink.OnPeerDiscovered(IPEndPoint address, byte[] bytes, double time) {
        if (address != null && Internet?.HandleAnswer(address, bytes, time) == true)
            return;
        if (address != null && ServerInfo.TryRead(bytes, out var info)) {
            m_lanAdverts?.OnAnswer(address, info.InstanceId, Clock());
            Merge(address, info, time);
        }
    }

    NetBundler INetEventSink.GetBundler(PeerData peer) {
        return null;
    }

    void INetEventSink.OnConnectRequest(PeerData peer, byte[] bytes, double time) {
    }

    void INetEventSink.OnConnectAccepted(PeerData peer, byte[] bytes) {
    }

    void INetEventSink.OnConnectRefused(byte[] bytes) {
    }

    void INetEventSink.OnConnectTimedOut() {
    }

    void INetEventSink.OnDisconnected() {
    }

    void INetEventSink.OnPeerDisconnected(PeerData peer) {
    }

    void INetEventSink.OnDiscoveryRequest(IPEndPoint address, byte[] bytes) {
    }

    NetworkClient INetEventSink.FindSender(PeerData peer) {
        return null;
    }

    void INetEventSink.OnProtocolError(NetworkClient remote, string reason) {
    }

    public void Dispose() {
        if (!m_isDisposed) {
            m_isDisposed = true;
            Internet = null;
            LanServices.AccessChanged -= HandleAccessChanged;
            ILanServiceBrowser lanBrowser = m_lanBrowser;
            m_lanBrowser = null;
            m_lanAdverts = null;
            LanServices.DisposeQuietly(lanBrowser);
            if (m_transport != null) {
                MulticastLock.Release();
                NetworkManager.AddDyingPeer(m_transport.Peer, new IPEndPoint[0]);
            }
            m_transport = null;
            m_servers.Clear();
        }
    }
}
