namespace Comms;

public struct PeerPacket(PeerData peerData, byte[] bytes) {
    public PeerData PeerData = peerData;

    public byte[] Bytes = bytes;
}
