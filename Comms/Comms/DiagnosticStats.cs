namespace Comms;

public class DiagnosticStats {
    public long PacketsReceived;

    public long PacketsSent;

    public long BytesSent;

    public long BytesReceived;

    public override string ToString() {
        return string.Format("Sent {0:N0} bytes ({1:N0} packets), received {2:N0} bytes ({3:N0} packets)", new object[4] { BytesSent, PacketsSent, BytesReceived, PacketsReceived });
    }
}
