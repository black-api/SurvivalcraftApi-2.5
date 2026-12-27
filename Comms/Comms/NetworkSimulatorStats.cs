using System;
using System.Threading;

namespace Comms;

public class NetworkSimulatorStats : DiagnosticStats {
    internal int LastActivityTicks = -1;

    public long PacketsDropped;

    public override string ToString() {
        return string.Format("Sent: {0:N0} bytes ({1:N0} packets), received {2:N0} bytes ({3:N0} packets), dropped {4:N0} packets", new object[5] { BytesSent, PacketsSent, BytesReceived, PacketsReceived, PacketsDropped });
    }

    public float GetIdleTime() {
        if (LastActivityTicks < 0) {
            return 0f;
        }
        return (float)((Environment.TickCount & 0x7FFFFFFF) - LastActivityTicks) / 1000f;
    }

    public void WaitUntilIdle(float idleTime) {
        while (GetIdleTime() <= idleTime) {
            Thread.Sleep(10);
        }
    }
}
