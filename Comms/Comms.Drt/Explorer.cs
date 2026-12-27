using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace Comms.Drt;

public class Explorer : IDisposable {
    private class DnsCache {
        private Dictionary<string, IPAddress[]> Cache = new Dictionary<string, IPAddress[]>();

        public IPAddress[] Query(string host) {
            lock (Cache) {
                Cache.TryGetValue(host, out var value);
                return value;
            }
        }

        public void Add(string host, IPAddress[] addresses) {
            lock (Cache) {
                Cache[host] = addresses;
            }
        }

        public void Clear() {
            lock (Cache) {
                Cache.Clear();
            }
        }
    }

    private bool IsDisposed;

    private int[] ServerPorts;

    private bool LocalBroadcast;

    private string[] InternetHosts;

    private double LocalLastTime;

    private double InternetLastTime;

    private Dictionary<IPEndPoint, double> InternetRequestTimes = new Dictionary<IPEndPoint, double>();

    private Alarm Alarm;

    private DnsCache Cache = new DnsCache();

    private List<ServerDescription> ServersList = new List<ServerDescription>();

    private IReadOnlyList<ServerDescription> ServersReadonlyList;

    internal MessageSerializer MessageSerializer;

    public int GameTypeID => MessageSerializer.GameTypeID;

    public Peer Peer { get; }

    public IPEndPoint Address => Peer.Address;

    public ExplorerSettings Settings { get; } = new ExplorerSettings();

    public bool IsDiscoveryStarted => Alarm != null;

    public IReadOnlyList<ServerDescription> DiscoveredServers {
        get {
            lock (Peer.Lock) {
                CheckNotDisposed();
                if (ServersReadonlyList == null) {
                    ServersReadonlyList = ServersList.ToArray();
                }
                return ServersReadonlyList;
            }
        }
    }

    public event Action<ResourceData> ResourceReceived;

    public event Action<Exception> Error;

    public event Action<string> Debug;

    public event Action<ServerDescription> ServerDiscovered;

    public Explorer(int gameTypeID, int serverPort, int localPort = 0)
        : this(gameTypeID, new int[1] { serverPort }, localPort)
    {
    }

    public Explorer(int gameTypeID, IEnumerable<int> serverPorts, int localPort = 0)
        : this(gameTypeID, serverPorts, new UdpTransmitter(localPort)) {
    }

    public Explorer(int gameTypeID, int serverPort, ITransmitter transmitter)
        : this(gameTypeID, new int[1] { serverPort }, transmitter)
    {
    }

    public Explorer(int gameTypeID, IEnumerable<int> serverPorts, ITransmitter transmitter) {
        if (transmitter == null) {
            throw new ArgumentNullException("transmitter");
        }
        if (serverPorts.Any((int p) => p < 0 || p > 65535)) {
            throw new ArgumentOutOfRangeException("serverPorts");
        }
        MessageSerializer = new MessageSerializer(gameTypeID);
        ServerPorts = serverPorts.ToArray();
        Peer = new Peer(transmitter);
        Peer.Error += (Exception e) => {
            if (!(e is MalformedMessageException)) {
                InvokeError(e);
            }
        };
        Peer.PeerDiscoveryRequest += delegate {
        };
        Peer.PeerDiscovered += (Packet p) => {
            if (!IsDisposed) {
                Message message = MessageSerializer.Read(p.Bytes, p.Address);
                if (!(message is ServerDiscoveryResponseMessage message2)) {
                    if (!(message is ServerResourceMessage message3)) {
                        throw new ProtocolViolationException($"Unexpected message type {message.GetType()}.");
                    }
                    Handle(message3, p.Address);
                }
                else {
                    Handle(message2, p.Address);
                }
            }
        };
        Peer.Start();
    }

    public void Dispose() {
        lock (Peer.Lock) {
            if (IsDisposed) {
                return;
            }
            IsDisposed = true;
        }
        if (Alarm != null) {
            Alarm.Dispose();
            Alarm = null;
        }
        Peer.Dispose();
    }

    public void StartDiscovery(bool localBroadcast = true, IEnumerable<string> internetHosts = null) {
        lock (Peer.Lock) {
            CheckNotDisposed();
            LocalBroadcast = localBroadcast;
            InternetHosts = ((internetHosts != null) ? internetHosts.ToArray() : Array.Empty<string>());
            LocalLastTime = double.MinValue;
            InternetLastTime = double.MinValue;
            Cache.Clear();
            if (Alarm != null) {
                Alarm.Dispose();
                Alarm = null;
            }
            Alarm = new Alarm(AlarmFunction);
            Alarm.Error += (Exception e) => {
                InvokeError(e);
            };
            Alarm.Set(0.0);
        }
    }

    public void StopDiscovery() {
        lock (Peer.Lock) {
            CheckNotDisposed();
            ServersList.Clear();
            ServersReadonlyList = null;
            if (Alarm != null) {
                Alarm.Dispose();
                Alarm = null;
            }
        }
    }

    public void RequestResource(IPEndPoint serverAddress, string name, int minimumVersion) {
        lock (Peer.Lock) {
            CheckNotDisposed();
            Peer.DiscoverPeer(serverAddress, MessageSerializer.Write(new ClientResourceRequestMessage {
                Name = name,
                MinimumVersion = minimumVersion
            }));
        }
    }

    public void RequestResource(string host, int port, string name, int minimumVersion) {
        Task.Run(() => {
            IPAddress[] array = DnsQueryHost(host);
            foreach (IPAddress address in array) {
                RequestResource(new IPEndPoint(address, port), name, minimumVersion);
            }
        });
    }

    private void AlarmFunction() {
        lock (Peer.Lock) {
            if (IsDisposed || Alarm == null) {
                return;
            }
            double waitTime = default;
            try {
                double time = Comm.GetTime();
                if (time >= LocalLastTime + (double)Settings.LocalDiscoveryPeriod) {
                    LocalLastTime = time;
                    DiscoverLocalServers();
                }
                if (time >= InternetLastTime + (double)Settings.InternetDiscoveryPeriod) {
                    InternetLastTime = time;
                    DiscoverInternetServers(InternetHosts);
                }
                double val = (LocalBroadcast ? ((double)Settings.LocalDiscoveryPeriod - (time - LocalLastTime)) : double.MaxValue);
                double val2 = ((InternetHosts.Count() > 0) ? ((double)Settings.InternetDiscoveryPeriod - (time - InternetLastTime)) : double.MaxValue);
                waitTime = Math.Min(val, val2);
                if (ServersList.RemoveAll((ServerDescription s) => {
                    double num = Math.Max((double)(s.IsLocal ? Settings.LocalRemoveTime : Settings.InternetRemoveTime) - (time - s.DiscoveryTime), 0.0);
                    waitTime = Math.Min(waitTime, num);
                    return num <= 0.0;
                }) > 0)
                {
                    ServersReadonlyList = null;
                }
            }
            finally {
                if (!IsDisposed && Alarm != null) {
                    Alarm.Set(waitTime);
                }
            }
        }
    }

    private void DiscoverLocalServers() {
        if (!LocalBroadcast) {
            return;
        }
        int[] serverPorts = ServerPorts;
        foreach (int peerPort in serverPorts) {
            try {
                Peer.DiscoverLocalPeers(peerPort, MessageSerializer.Write(new ClientDiscoveryRequestMessage()));
            }
            catch (Exception error) {
                InvokeError(error);
            }
        }
    }

    private void DiscoverInternetServers(IEnumerable<string> hosts) {
        foreach (string host in hosts) {
            Task.Run(() => {
                IPAddress[] array = DnsQueryHost(host);
                if (array != null) {
                    lock (Peer.Lock) {
                        IPAddress[] array2 = array;
                        foreach (IPAddress address in array2) {
                            int[] serverPorts = ServerPorts;
                            foreach (int port in serverPorts) {
                                try {
                                    IPEndPoint iPEndPoint = new IPEndPoint(address, port);
                                    InternetRequestTimes[iPEndPoint] = Comm.GetTime();
                                    Peer.DiscoverPeer(iPEndPoint, MessageSerializer.Write(new ClientDiscoveryRequestMessage()));
                                }
                                catch (Exception error) {
                                    InvokeError(error);
                                }
                            }
                        }
                    }
                }
            });
        }
    }

    private void CheckNotDisposed() {
        if (Peer == null) {
            throw new ObjectDisposedException("Server");
        }
    }

    private IPAddress[] DnsQueryHost(string host) {
        IPAddress[] array = Cache.Query(host);
        if (array == null) {
            try {
                array = Dns.GetHostEntry(host).AddressList.Where((IPAddress a) => a.AddressFamily == AddressFamily.InterNetwork || a.AddressFamily == AddressFamily.InterNetworkV6).ToArray();
                Cache.Add(host, array);
            }
            catch {
            }
        }
        return array ?? Array.Empty<IPAddress>();
    }

    private void Handle(ServerDiscoveryResponseMessage message, IPEndPoint address) {
        if (!IsDisposed && Alarm != null) {
            double time = Comm.GetTime();
            bool isLocal;
            float ping;
            if (InternetRequestTimes.TryGetValue(address, out var value)) {
                isLocal = false;
                ping = (float)(time - value);
            }
            else {
                isLocal = true;
                ping = (float)(time - LocalLastTime);
            }
            ServersList.RemoveAll((ServerDescription s) => object.Equals(s.Address, address));
            ServerDescription serverDescription = new ServerDescription {
                Address = address,
                Name = message.Name,
                Priority = message.Priority,
                IsLocal = isLocal,
                Ping = ping,
                DiscoveryTime = time,
                GameDescriptions = message.GamesDescriptions
            };
            GameDescription[] gameDescriptions = serverDescription.GameDescriptions;
            for (int num = 0; num < gameDescriptions.Length; num++)
            {
                gameDescriptions[num].ServerDescription = serverDescription;
            }
            ServersList.Add(serverDescription);
            ServersReadonlyList = null;
            ServerDiscovered?.Invoke(serverDescription);
        }
    }

    private void Handle(ServerResourceMessage message, IPEndPoint address) {
        if (!IsDisposed) {
            ResourceReceived?.Invoke(new ResourceData {
                Name = message.Name,
                Version = message.Version,
                Bytes = message.Bytes
            });
        }
    }

    internal void InvokeError(Exception error) {
        try {
            Error?.Invoke(error);
        }
        catch (Exception ex) {
            Platform.Trace($"Explorer {Address} Error handler threw {ex.GetType().Name}: {ex.Message}");
        }
    }

    [Conditional("DEBUG")]
    internal void InvokeDebug(string format, params object[] args) {
        if (Debug != null) {
            Debug?.Invoke(string.Format(format, args));
        }
    }
}
