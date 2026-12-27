using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net;

namespace Game;

public sealed class GuardPolicy {
    public static readonly GuardPolicy Empty = new GuardPolicy();

    private readonly HashSet<IPEndPoint> m_connected;

    private readonly ReadOnlyDictionary<IPAddress, double> m_tempBlocks;

    private readonly IPEndPoint m_serverEndpoint;

    public int ConnectedCount => m_connected.Count;

    public IPEndPoint ServerEndpoint => m_serverEndpoint;

    public IReadOnlyDictionary<IPAddress, double> TempBlocks => m_tempBlocks;

    public GuardPolicy(IEnumerable<IPEndPoint> connected, IEnumerable<KeyValuePair<IPAddress, double>> tempBlocks)
        : this(connected, tempBlocks, null) {
    }

    public GuardPolicy(IEnumerable<IPEndPoint> connected = null, IEnumerable<KeyValuePair<IPAddress, double>> tempBlocks = null, IPEndPoint serverEndpoint = null) {
        m_connected = ((connected == null) ? new HashSet<IPEndPoint>() : new HashSet<IPEndPoint>(connected.Where((IPEndPoint endpoint) => endpoint != null)));
        m_serverEndpoint = serverEndpoint;
        if (serverEndpoint != null) {
            m_connected.Add(serverEndpoint);
        }
        Dictionary<IPAddress, double> dictionary = new Dictionary<IPAddress, double>();
        if (tempBlocks != null) {
            foreach (KeyValuePair<IPAddress, double> tempBlock in tempBlocks) {
                if (tempBlock.Key != null && (!dictionary.TryGetValue(tempBlock.Key, out var value) || tempBlock.Value > value)) {
                    dictionary[tempBlock.Key] = tempBlock.Value;
                }
            }
        }
        m_tempBlocks = new ReadOnlyDictionary<IPAddress, double>(dictionary);
    }

    public bool IsConnected(IPEndPoint endpoint) {
        if (endpoint != null) {
            return m_connected.Contains(endpoint);
        }
        return false;
    }

    public bool IsServerEndpoint(IPEndPoint endpoint) {
        if (endpoint != null) {
            return m_serverEndpoint?.Equals(endpoint) ?? false;
        }
        return false;
    }

    public bool IsTempBlocked(IPAddress address, double time) {
        if (address != null && m_tempBlocks.TryGetValue(address, out var value)) {
            return time < value;
        }
        return false;
    }

    public GuardPolicy WithConnected(IEnumerable<IPEndPoint> connected) {
        return new GuardPolicy(connected, m_tempBlocks);
    }

    public GuardPolicy WithServerEndpoint(IPEndPoint server) {
        if (server == null) {
            throw new ArgumentNullException("server");
        }
        return new GuardPolicy(null, m_tempBlocks, server);
    }

    public GuardPolicy WithTempBlock(IPAddress address, double until, double time) {
        ArgumentNullException.ThrowIfNull(address, "address");
        return new GuardPolicy(m_connected.Where((IPEndPoint endpoint) => !endpoint.Equals(m_serverEndpoint)), m_tempBlocks.Where((KeyValuePair<IPAddress, double> pair) => pair.Value > time).Append(new KeyValuePair<IPAddress, double>(address, until)), m_serverEndpoint);
    }
}
