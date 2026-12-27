using System.Net;
using Comms;

namespace Game;

public readonly struct NetEvent(NetEventKind kind, PeerData peerData, IPEndPoint address, byte[] bytes, double time, string detail) {
    public readonly NetEventKind Kind = kind;

    public readonly PeerData PeerData = peerData;

    public readonly IPEndPoint Address = address;

    public readonly byte[] Bytes = bytes;

    public readonly double Time = time;

    public readonly string Detail = detail;

    public static NetEvent Create(NetEventKind kind, PeerData peerData, IPEndPoint address, byte[] bytes, double time) {
        return new NetEvent(kind, peerData, address, bytes, time, null);
    }
}
