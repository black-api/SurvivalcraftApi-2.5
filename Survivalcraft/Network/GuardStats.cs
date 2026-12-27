using System.Threading;

namespace Game;

public sealed class GuardStats {
    public long Passed;

    public long DroppedOversize;

    public long DroppedBlocked;

    public long DroppedUnknownRate;

    public long DroppedGlobalRate;

    public long DroppedRaw;

    public long DroppedConnected;

    public long TempBlocks;

    public long OverflowPackets;

    public override string ToString() {
        return string.Format("Passed {0}, oversize {1}, blocked {2}, unknown rate {3}, global rate {4}, raw {5}, connected {6}, temp-blocks {7}, overflow {8}", new object[9]
        {
            Interlocked.Read(in Passed),
            Interlocked.Read(in DroppedOversize),
            Interlocked.Read(in DroppedBlocked),
            Interlocked.Read(in DroppedUnknownRate),
            Interlocked.Read(in DroppedGlobalRate),
            Interlocked.Read(in DroppedRaw),
            Interlocked.Read(in DroppedConnected),
            Interlocked.Read(in TempBlocks),
            Interlocked.Read(in OverflowPackets)
        });
    }
}
