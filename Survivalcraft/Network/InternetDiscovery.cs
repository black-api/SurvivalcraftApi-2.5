using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Comms;
using Engine;

namespace Game;

public enum DirectQueryState { Waiting, Answered, NotResponding }
internal enum InternetHostState { Checking, Listed, NotReachable, ServiceFull, ServiceUnreachable }

internal sealed class InternetServiceAddress {
    private readonly Func<IPAddress[]> m_resolve;
    private readonly int m_port;
    private IPEndPoint[] m_endpoints = [];
    private bool m_resolving;
    private double m_nextLookup = double.MinValue;

    public static InternetServiceAddress Default => new(() => Dns.GetHostAddresses("survivalcraftid.kaalus.com"), 40220);

    public InternetServiceAddress(Func<IPAddress[]> resolver, int port) {
        m_resolve = resolver ?? throw new ArgumentNullException(nameof(resolver));
        m_port = port;
    }

    public InternetServiceAddress(IPEndPoint[] endpoints) => m_endpoints = endpoints;

    public IReadOnlyList<IPEndPoint> GetEndpoints(double now) {
        if (m_resolve != null && !m_resolving && now >= m_nextLookup) {
            m_resolving = true;
            m_nextLookup = now + 10;
            Task.Run(() => {
                IPAddress[] addresses = null;
                string error = null;
                try {
                    addresses = m_resolve();
                }
                catch (Exception ex) {
                    error = ex.Message;
                }
                Dispatcher.Dispatch(() => HandleResolved(addresses, error, now));
            });
        }
        return m_endpoints;
    }

    internal void HandleResolved(IPAddress[] addresses, string error, double lookupTime) {
        m_resolving = false;
        var endpoints = Choose(addresses ?? [], m_port);
        if (endpoints.Length > 0) {
            m_endpoints = endpoints;
            m_nextLookup = lookupTime + 300;
        }
    }

    internal static IPEndPoint[] Choose(IPAddress[] addresses, int port) =>
        new[] { AddressFamily.InterNetwork, AddressFamily.InterNetworkV6 }
            .Select(f => addresses.FirstOrDefault(a => a.AddressFamily == f))
            .Where(a => a != null).Select(a => new IPEndPoint(a, port)).ToArray();
}

internal sealed class InternetAdvertiser {
    private readonly Peer m_peer;
    private readonly InternetServiceAddress m_service;
    private readonly byte[] m_advert;
    private double m_startTime;
    private readonly Dictionary<IPEndPoint, (InternetStatus Status, double Time)> m_statuses = [];
    private IReadOnlyList<IPEndPoint> m_endpoints = [];
    private double m_nextAdvert = double.MinValue;
    private double m_nextSilentAdvert = double.MinValue;

    public InternetHostState State { get; private set; }
    public IPEndPoint PublicAddress { get; private set; }

    public InternetAdvertiser(Peer peer, InternetServiceAddress service, Guid instanceId, int protocol, int port, double now) {
        ArgumentNullException.ThrowIfNull(peer);
        ArgumentNullException.ThrowIfNull(service);
        m_peer = peer;
        m_service = service;
        m_startTime = now;
        m_advert = new InternetAdvert { InstanceId = instanceId, ProtocolVersion = protocol, ListenPort = port }.Write();
    }

    public void Update(double now) {
        if (now >= m_nextAdvert) {
            m_nextAdvert = now + 1;
            var endpoints = m_service.GetEndpoints(now);
            if (!m_endpoints.SequenceEqual(endpoints)) {
                m_endpoints = endpoints;
                m_startTime = now;
            }
            bool retry = now >= m_nextSilentAdvert;
            if (retry)
                m_nextSilentAdvert = now + 30;
            bool allSilent = m_endpoints.All(e => IsSilent(e, now));
            foreach (var endpoint in m_endpoints)
                if (retry || allSilent || !IsSilent(endpoint, now))
                    m_peer.DiscoverPeer(endpoint, m_advert);
        }
        UpdateState(now);
    }

    private bool IsSilent(IPEndPoint endpoint, double now) {
        double since = m_statuses.TryGetValue(endpoint, out var status)
            ? Math.Max(status.Time, m_startTime) : m_startTime;
        return now - since >= 10;
    }

    public void HandleAnswer(IPEndPoint endpoint, byte[] data, double now) {
        if (m_endpoints.Contains(endpoint) && InternetStatus.TryRead(data, out var status)) {
            m_statuses[endpoint] = (status, now);
            UpdateState(now);
        }
    }

    private void UpdateState(double now) {
        var previous = State;
        InternetStatus status = m_statuses.Where(pair => now - pair.Value.Time < 3 && m_endpoints.Contains(pair.Key))
            .Select(pair => pair.Value.Status)
            .OrderBy(s => GetRank(s.Status)).FirstOrDefault();
        if (status != null) {
            State = GetState(status.Status);
            PublicAddress = status.Address;
        }
        else if (now - m_startTime >= 3) {
            State = InternetHostState.ServiceUnreachable;
            PublicAddress = null;
        }
        if (previous != State)
            Log.Information($"Internet listing: {State} (Net/Session)");
    }

    private static int GetRank(InternetListingStatus status) => status switch {
        InternetListingStatus.Listed => 0,
        InternetListingStatus.Checking => 1,
        InternetListingStatus.NotReachable => 2,
        _ => 3
    };

    private static InternetHostState GetState(InternetListingStatus status) => status switch {
        InternetListingStatus.Checking => InternetHostState.Checking,
        InternetListingStatus.Listed => InternetHostState.Listed,
        InternetListingStatus.NotReachable => InternetHostState.NotReachable,
        _ => InternetHostState.ServiceFull
    };
}

internal sealed class InternetServers {
    private readonly LocalIdentity identity;
    private readonly Peer peer;
    private readonly InternetServiceAddress service;
    private readonly Action<IReadOnlyList<IPEndPoint>> endpointsChanged;

    public InternetServers(LocalIdentity identity, Peer peer, InternetServiceAddress service,
        Action<IReadOnlyList<IPEndPoint>> endpointsChanged) {
        this.identity = identity ?? throw new ArgumentNullException(nameof(identity));
        this.peer = peer ?? throw new ArgumentNullException(nameof(peer));
        this.service = service ?? throw new ArgumentNullException(nameof(service));
        this.endpointsChanged = endpointsChanged;
        Servers = m_servers.AsReadOnly();
    }

    private sealed class Host {
        public readonly ServerEntry Entry = new() { IsInternet = true, Ping = -1 };
        public readonly List<IPEndPoint> Addresses = [];
        public readonly Dictionary<IPEndPoint, float> Answered = [];
        public readonly List<(IPEndPoint Address, double Time)> Asks = [];
        public double ListedTime;
        public bool AnswerReceived;
        public bool Listed;
        public double NextAskTime;
        public int Attempts;
        public IPEndPoint Querying;
        public readonly HashSet<IPEndPoint> Queried = [];
    }

    private readonly Dictionary<Guid, Host> m_hosts = [];
    private readonly List<ServerEntry> m_servers = [];
    private readonly HashSet<int> m_pages = [];
    private IReadOnlyList<IPEndPoint> m_endpoints = [];
    private double m_activeTime;
    private double m_nextListTime = double.MinValue;
    private double m_lastPageTime = double.NaN;
    private IPEndPoint m_listEndpoint;

    private double m_pagesStartTime;
    private int m_pagesCount;
    private double m_budgetTime = double.NaN;
    private double m_queryBudget;
    private double m_nextRequeryTime = double.MinValue;
    private bool m_listAnswered;

    public IReadOnlyList<ServerEntry> Servers { get; }
    public bool HasList => !double.IsNaN(m_lastPageTime);
    public bool IsUnavailable { get; private set; }
    public bool IsActive { get; private set; }

    public void SetActive(bool active, double now) {
        if (active == IsActive)
            return;
        IsActive = active;
        if (active) {
            IsUnavailable = false;
            m_activeTime = now;
            if (now - m_lastPageTime >= 25)
                m_lastPageTime = double.NaN;
        }
    }

    public void Refresh(double now) {
        if (!IsActive)
            return;
        m_nextListTime = now;
        m_listAnswered = true;
        if (now < m_nextRequeryTime)
            return;
        m_nextRequeryTime = now + 5;
        foreach (Host host in m_hosts.Values) {
            host.Queried.Clear();
            host.Querying = null;
            host.Answered.Clear();
            host.AnswerReceived = false;
        }
    }

    public void Update(double now) {
        if (!IsActive)
            return;
        var endpoints = service.GetEndpoints(now);
        if (!m_endpoints.SequenceEqual(endpoints)) {
            m_endpoints = endpoints;
            m_nextListTime = now;
            endpointsChanged?.Invoke(endpoints);
        }
        if (now >= m_nextListTime && endpoints.Count > 0) {
            bool askAll = !m_listAnswered;
            m_listAnswered = false;
            m_nextListTime = now + 2;
            var preferred = endpoints.Contains(m_listEndpoint) ? m_listEndpoint : endpoints[0];
            var query = new ListQuery { ProtocolVersion = identity.ProtocolVersion }.Write();
            foreach (var endpoint in endpoints)
                if (askAll || endpoint.Equals(preferred))
                    peer.DiscoverPeer(endpoint, query);
        }
        IsUnavailable = HasList ? now - Math.Max(m_activeTime, m_lastPageTime) >= 25 : now - m_activeTime >= 8;
        foreach (Host host in m_hosts.Values)
            if (host.Listed && now - host.ListedTime >= 25)
                Unlist(host);
        double elapsed = double.IsNaN(m_budgetTime) ? 1 : now - m_budgetTime;
        m_queryBudget = Math.Min(8, m_queryBudget + elapsed * 32);
        m_budgetTime = now;
        bool resort = false;
        foreach (var entry in m_servers) {
            if (m_queryBudget < 1)
                break;
            resort |= Query(m_hosts[entry.Info.InstanceId], now);
        }
        if (resort)
            Sort();
    }

    private void Unlist(Host host) {
        host.Listed = false;
        m_servers.Remove(host.Entry);
    }

    private bool Query(Host host, double now) {
        if (host.Querying != null) {
            if (now < host.NextAskTime)
                return false;
            if (host.Attempts > 2)
                host.Querying = null;
        }
        if (host.Querying == null) {
            if (host.AnswerReceived)
                return false;
            host.Querying = host.Addresses.FirstOrDefault(a => !host.Queried.Contains(a));
            if (host.Querying == null) {
                if (host.Entry.DirectQuery == DirectQueryState.NotResponding)
                    return false;
                host.Entry.DirectQuery = DirectQueryState.NotResponding;
                return true;
            }
            host.Queried.Add(host.Querying);
            host.Attempts = 0;
            if (host.Entry.DirectQuery != DirectQueryState.Answered)
                host.Entry.Address = host.Querying;
        }
        var address = host.Querying;
        host.Attempts++;
        m_queryBudget--;
        host.Asks.Add((address, now));
        if (host.Asks.Count > 12)
            host.Asks.RemoveAt(0);
        host.NextAskTime = now + 3;
        peer.DiscoverPeer(address, new DiscoveryQuery { IsLanQuery = false, AskTime = now }.Write());
        return false;
    }

    public bool HandleAnswer(IPEndPoint address, byte[] bytes, double now) {
        if (address == null)
            return false;
        if (m_endpoints.Contains(address) && InternetList.TryRead(bytes, out var page)) {
            m_listEndpoint = address;
            HandlePage(page, now);
            return true;
        }
        if (!ServerInfo.TryRead(bytes, out var info) || !m_hosts.TryGetValue(info.InstanceId, out Host host)
            || !host.Asks.Contains((address, info.EchoTime)))
            return false;
        host.Answered[address] = (float)Math.Max(0, now - info.EchoTime);
        UseAnswered(host, address);
        host.Entry.LastAnswerTime = now;
        SetInfo(host.Entry, info);
        Sort();
        return true;
    }

    private void HandlePage(InternetList page, double now) {
        if (m_pagesCount != page.PagesCount || now - m_pagesStartTime >= 2 || m_pages.Contains(page.PageIndex)) {
            m_pages.Clear();
            m_pagesStartTime = now;
            m_pagesCount = page.PagesCount;
        }
        IsUnavailable = false;
        m_lastPageTime = now;
        m_pages.Add(page.PageIndex);
        if (!m_listAnswered) {
            m_listAnswered = true;
            m_nextListTime = now + 10;
        }
        foreach (var entry in page.Entries) {
            if (!ServerInfo.TryRead(entry.Info, out var info))
                continue;
            if (!m_hosts.TryGetValue(info.InstanceId, out var host)) {
                host = new Host();
                m_hosts.Add(info.InstanceId, host);
            }
            if (!host.Listed || host.ListedTime < m_pagesStartTime)
                host.Addresses.Clear();
            host.ListedTime = now;
            if (!host.Addresses.Contains(entry.Address)) {
                if (entry.Address.AddressFamily == AddressFamily.InterNetwork)
                    host.Addresses.Insert(0, entry.Address);
                else
                    host.Addresses.Add(entry.Address);
            }
            SetInfo(host.Entry, info);
            if (!host.Listed && m_servers.Count < ServerBrowser.MaxEntries) {
                m_servers.Add(host.Entry);
                host.Listed = true;
            }
        }
        bool complete = m_pages.Count == m_pagesCount;
        foreach (var host in m_hosts.Values) {
            if (!host.Listed)
                continue;
            if (host.ListedTime < m_pagesStartTime) {
                if (complete)
                    Unlist(host);
            }
            else
                UpdateAddress(host);
        }
        Sort();
    }

    private static void UseAnswered(Host host, IPEndPoint address) {
        host.Querying = null;
        host.AnswerReceived = true;
        host.Entry.Address = address;
        host.Entry.Ping = host.Answered[address];
        host.Entry.DirectQuery = DirectQueryState.Answered;
    }

    private static void UpdateAddress(Host host) {
        var answered = host.Addresses.FirstOrDefault(host.Answered.ContainsKey);
        if (answered != null)
            UseAnswered(host, answered);
        else if (!host.Addresses.Contains(host.Entry.Address)) {
            host.AnswerReceived = false;
            host.Entry.DirectQuery = DirectQueryState.Waiting;
            host.Entry.Address = host.Addresses[0];
        }
    }

    private void SetInfo(ServerEntry entry, ServerInfo info) {
        entry.Info = info;
        entry.Status = identity.IsCompatible(info) ? EntryStatus.Online : EntryStatus.Incompatible;
    }

    private void Sort() {
        var ordered = m_servers.OrderBy(s => s.DirectQuery switch {
            DirectQueryState.Answered => 0,
            DirectQueryState.Waiting => 1,
            _ => 2
        }).ThenByDescending(s => s.Info.PlayersCount).ThenBy(s => s.Ping)
          .ThenBy(s => s.Info.WorldName, StringComparer.OrdinalIgnoreCase).ToArray();
        m_servers.Clear();
        m_servers.AddRange(ordered);
    }
}
