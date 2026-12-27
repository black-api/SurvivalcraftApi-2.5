using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;

namespace Game;

internal sealed class LanAdverts {
    private sealed class Advert {
        public string Name;

        public Guid? InstanceId;

        public IPEndPoint IPv4;

        public IPEndPoint IPv6;

        public double LastAnswerTime;
    }

    private sealed class Target {
        public IPEndPoint Endpoint;

        public double LastAnswerTime;

        public double LastQueryTime = double.NegativeInfinity;
    }

    private readonly List<Advert> m_adverts = new List<Advert>();

    private List<Target> m_targets = new List<Target>();

    private IReadOnlyList<LocalSubnet> m_subnets;

    public int EndpointsCount => m_targets.Count;

    public IReadOnlyList<LocalSubnet> Subnets {
        get {
            return m_subnets;
        }
        set {
            m_subnets = value ?? new LocalSubnet[0];
        }
    }

    public LanAdverts(IReadOnlyList<LocalSubnet> subnets) {
        Subnets = subnets;
    }

    private int Rank(IPAddress address) {
        if (!Subnets.Any((LocalSubnet s) => s?.Address != null && s.PrefixLength > 0 && !LocalAddresses.IsLinkLocal(s.Address) && LocalAddresses.IsOnSubnet(address, s))) {
            if (!LocalAddresses.IsLinkLocal(address)) {
                return 1;
            }
            return 2;
        }
        return 0;
    }

    private IPEndPoint Choose(IPEndPoint previous, List<IPEndPoint> endpoints, AddressFamily family) {
        int num = int.MaxValue;
        List<IPEndPoint>.Enumerator enumerator = endpoints.GetEnumerator();
        bool flag = default;
        IPEndPoint result = default;
        while (enumerator.MoveNext()) {
            IPEndPoint current = enumerator.Current;
            if (current.Address.AddressFamily == family) {
                if (current.Equals(previous)) {
                    flag = true;
                }
                int num2 = Rank(current.Address);
                if (num2 < num) {
                    result = current;
                    num = num2;
                }
            }
        }
        if (flag && (Rank(previous.Address) == 0 || num != 0)) {
            return previous;
        }
        return result;
    }

    public void Sync(IReadOnlyList<LanServiceAdvert> services, double time) {
        Dictionary<string, List<IPEndPoint>> endpoints = new Dictionary<string, List<IPEndPoint>>(StringComparer.Ordinal);
        foreach (LanServiceAdvert item in services ?? Array.Empty<LanServiceAdvert>()) {
            if (item == null || string.IsNullOrEmpty(item.Name)) {
                continue;
            }
            if (!endpoints.TryGetValue(item.Name, out var value)) {
                endpoints.Add(item.Name, value = new List<IPEndPoint>());
            }
            foreach (IPEndPoint endpoint in item.Endpoints) {
                if (endpoint != null && LocalAddresses.IsLocalEndpoint(endpoint) && !value.Contains(endpoint)) {
                    value.Add(endpoint);
                }
            }
        }
        LanAdverts owner = this;
        HashSet<string> visited = new HashSet<string>();
        m_adverts.RemoveAll((Advert a) => {
            if (a.Name != null) {
                if (endpoints.TryGetValue(a.Name, out var value2)) {
                    visited.Add(a.Name);
                    a.IPv4 = owner.Choose(a.IPv4, value2, AddressFamily.InterNetwork);
                    a.IPv6 = owner.Choose(a.IPv6, value2, AddressFamily.InterNetworkV6);
                    if (a.IPv4 == null) {
                        return a.IPv6 == null;
                    }
                    return false;
                }
                return true;
            }
            return time - a.LastAnswerTime >= 600.0;
        });
        foreach (KeyValuePair<string, List<IPEndPoint>> pair in endpoints) {
            if (m_adverts.Count < 32 && !visited.Contains(pair.Key)) {
                Advert advert = new Advert {
                    Name = pair.Key
                };
                advert.IPv4 = Choose(advert.IPv4, pair.Value, AddressFamily.InterNetwork);
                advert.IPv6 = Choose(advert.IPv6, pair.Value, AddressFamily.InterNetworkV6);
                if (advert.IPv4 != null || advert.IPv6 != null) {
                    m_adverts.Add(advert);
                }
            }
        }
        UpdateTargets(time);
    }

    public void TakeDue(double time, List<IPEndPoint> due) {
        foreach (Target target in m_targets) {
            if (!(time - target.LastAnswerTime >= 60.0) || !(time - target.LastQueryTime < 10.0)) {
                target.LastQueryTime = time;
                due.Add(target.Endpoint);
            }
        }
    }

    public void OnAnswer(IPEndPoint endpoint, Guid instanceId, double time) {
        if (endpoint == null) {
            return;
        }
        foreach (Advert advert in m_adverts) {
            if (advert.Name != null && (Matches(advert.IPv4, endpoint) || Matches(advert.IPv6, endpoint))) {
                advert.InstanceId = instanceId;
            }
        }
        AddHeard(endpoint, instanceId, time);
        foreach (Advert advert2 in m_adverts) {
            if (!(advert2.InstanceId == instanceId)) {
                continue;
            }
            advert2.LastAnswerTime = Math.Max(advert2.LastAnswerTime, time);
            foreach (Target target in m_targets) {
                if (target.Endpoint.Equals(advert2.IPv4) || target.Endpoint.Equals(advert2.IPv6)) {
                    target.LastAnswerTime = Math.Max(target.LastAnswerTime, time);
                }
            }
        }
        foreach (Target target2 in m_targets) {
            if (Matches(target2.Endpoint, endpoint)) {
                target2.LastAnswerTime = Math.Max(target2.LastAnswerTime, time);
            }
        }
    }

    private void AddHeard(IPEndPoint endpoint, Guid instanceId, double time) {
        if (!LocalAddresses.IsLocalEndpoint(endpoint) || m_adverts.Any((Advert a) => a.InstanceId == instanceId && ((endpoint.AddressFamily == AddressFamily.InterNetwork) ? a.IPv4 : a.IPv6) != null)) {
            return;
        }
        Advert advert = m_adverts.Find((Advert a) => a.Name == null && a.InstanceId == instanceId);
        if (advert == null) {
            if (m_adverts.Count >= 32) {
                return;
            }
            m_adverts.Add(advert = new Advert {
                InstanceId = instanceId
            });
        }
        if (endpoint.AddressFamily == AddressFamily.InterNetwork) {
            advert.IPv4 = endpoint;
        }
        else {
            advert.IPv6 = endpoint;
        }
        UpdateTargets(time);
    }

    private bool HasAdvertAddress(Guid? id, AddressFamily family) {
        return m_adverts.Any((Advert a) => a.Name != null && a.InstanceId == id && ((family == AddressFamily.InterNetwork) ? a.IPv4 : a.IPv6) != null);
    }

    private void UpdateTargets(double time) {
        List<Target> list = new List<Target>();
        foreach (Advert advert in m_adverts) {
            if (advert.Name != null || !HasAdvertAddress(advert.InstanceId, AddressFamily.InterNetwork)) {
                AddTarget(list, advert.IPv4, time);
            }
            if (advert.Name != null || !HasAdvertAddress(advert.InstanceId, AddressFamily.InterNetworkV6)) {
                AddTarget(list, advert.IPv6, time);
            }
        }
        m_targets = list;
    }

    private void AddTarget(List<Target> next, IPEndPoint endpoint, double time) {
        if (endpoint != null && !next.Any((Target t) => t.Endpoint.Equals(endpoint))) {
            next.Add(m_targets.Find((Target t) => t.Endpoint.Equals(endpoint)) ?? new Target {
                LastQueryTime = double.NegativeInfinity,
                Endpoint = endpoint,
                LastAnswerTime = time
            });
        }
    }

    private static bool Matches(IPEndPoint left, IPEndPoint right) {
        if (left != null && left.Port == right.Port) {
            return ((ReadOnlySpan<byte>)left.Address.GetAddressBytes().AsSpan()).SequenceEqual((ReadOnlySpan<byte>)right.Address.GetAddressBytes());
        }
        return false;
    }
}
