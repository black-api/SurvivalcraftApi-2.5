using System;
using System.Net;
using Comms;

namespace Game;

public interface INetEventSink {
    NetworkClient FindSender(PeerData peer);

    void OnProtocolError(NetworkClient client, string reason);

    NetBundler GetBundler(PeerData peer);

    void OnConnectRequest(PeerData peer, byte[] bytes, double time);

    void OnConnectAccepted(PeerData peer, byte[] bytes);

    void OnConnectRefused(byte[] bytes);

    void OnConnectTimedOut();

    void OnDisconnected();

    void OnPeerDisconnected(PeerData peer);

    void OnDiscoveryRequest(IPEndPoint address, byte[] bytes);

    void OnPeerDiscovered(IPEndPoint address, byte[] bytes, double time);

    void OnError(Exception ex) {
    }
}
