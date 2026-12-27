using System.Threading;

namespace Game;

public sealed class NetStats {
    public sealed class Counter {
        public long Count;

        public long Bytes;

        public void Add(int bytes) {
            Interlocked.Increment(ref Count);
            Interlocked.Add(ref Bytes, bytes);
        }

        public override string ToString() {
            return Interlocked.Read(in Count) + " (" + Interlocked.Read(in Bytes) + " bytes)";
        }
    }

    public readonly Counter[] BundlesSent;

    public readonly Counter[] BundlesReceived;

    public long MessagesDispatched;

    public long MessagesHeld;

    public long SessionKeyDrops;

    public long UnknownSenderDrops;

    public long FailedSenderDrops;

    public long ProtocolErrors;

    public long HandlerExceptions;

    public long OversizeBundles;

    public long ConnectRequestsDropped;

    public long ConnectRequestsRefused;

    public long RefusalsDropped;

    public long DiscoveryRequestsDropped;

    public long DiscoveredEventsDropped;

    public long Errors;

    public long SendFailures;

    public long O6Drops;

    public readonly Counter BulkSent;

    public long BulkErrors;

    public long SuspendedQueueDrops;

    public NetStats() {
        BundlesSent = new Counter[4] {
            new Counter(),
            new Counter(),
            new Counter(),
            new Counter()
        };
        BundlesReceived = new Counter[4] {
            new Counter(),
            new Counter(),
            new Counter(),
            new Counter()
        };
        BulkSent = new Counter();
    }
}
