using System;
using System.Net;
using Comms;
using Engine;

namespace Game;

public abstract class NetworkSession : INetEventSink {
    private Func<double> m_clock;

    private double m_nextTick = double.MinValue;

    public NetTransport Transport { get; protected set; }

    public SubsystemNetwork SubsystemNetwork { get; internal set; }

    public SessionEnd End { get; private set; }

    public Func<double> Clock {
        get {
            Func<double> clock = m_clock;
            if (clock == null) {
                NetTransport transport = Transport;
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

    public int LastTickFrame { get; private set; }

    protected virtual bool IsTickHeld => false;

    public void EndSession(SessionEnd end) {
        if (end == null) {
            throw new ArgumentNullException("end");
        }
        if (End == null) {
            End = end;
            Log.Information("{0} ending: {1} (Net/Session)", GetType().Name, end);
        }
    }

    public void Drain() {
        NetTransport transport;
        if ((transport = Transport) != null) {
            transport.Drain(ProtocolSettings.DrainBudget, this);
            OnDrained();
        }
    }

    public void Flush() {
        if (Transport != null) {
            Transport.Flush();
        }
    }

    public bool Tick() {
        LastTickFrame = Time.FrameIndex;
        if (IsTickHeld) {
            return false;
        }
        double num = Clock();
        if (num < m_nextTick) {
            return false;
        }
        m_nextTick = Math.Max(m_nextTick + 0.05, num);
        try {
            OnTick();
            SubsystemNetwork?.OnNetworkTick();
        }
        finally {
            Flush();
        }
        return true;
    }

    protected static T Rent<T>() where T : Message {
        return (T)(MessageRegistry.Get(typeof(T)) ?? throw new InvalidOperationException("Message " + typeof(T).Name + " is not registered.")).Rent();
    }

    public virtual void Update() {
    }

    protected virtual void OnDrained() {
    }

    protected virtual void OnTick() {
    }

    public virtual void OnConnectRequest(PeerData peer, byte[] bytes, double time) {
    }

    public virtual void OnPeerDisconnected(PeerData peer) {
    }

    public virtual void OnDiscoveryRequest(IPEndPoint address, byte[] bytes) {
    }

    public virtual void OnConnectAccepted(PeerData peer, byte[] bytes) {
    }

    public virtual void OnConnectRefused(byte[] bytes) {
    }

    public virtual void OnConnectTimedOut() {
    }

    public virtual void OnDisconnected() {
    }

    public virtual void OnPeerDiscovered(IPEndPoint address, byte[] bytes, double time) {
    }

    public virtual NetworkClient FindSender(PeerData peer) {
        if (peer != null) {
            return peer.Tag as NetworkClient;
        }
        return null;
    }

    public abstract NetBundler GetBundler(PeerData peer);

    public virtual void OnError(Exception error) {
    }

    public abstract void OnProtocolError(NetworkClient client, string reason);
}
