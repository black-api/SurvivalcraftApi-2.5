using System.Net;

namespace Comms;

public struct Packet(IPEndPoint address, byte[] bytes) {
    public IPEndPoint Address = address;

    public byte[] Bytes = bytes;
}
