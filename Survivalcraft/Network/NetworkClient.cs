using System;
using Comms;
using Engine;

namespace Game;

public class NetworkClient {
    public readonly PeerData PeerData;

    public readonly NetBundler Bundler;

    public ServerJoinState State = ServerJoinState.Accepted;

    public Guid PlayerGuid;

    public string Name = string.Empty;

    public DisconnectReason? ReceivedReason;

    public DisconnectReason? SentReason;

    public int ViewDistance;

    public ClientKind Kind;

    public bool UsesMobileEntityLimit;

    public double AcceptTime;

    public BandwidthBudget Budget;

    public bool IsLan;

    public bool IsSuspended;

    public double SuspendTime;

    public double JoinDeadline;

    public object TerrainState;

    public object RateLimits;

    public int RequestedRadius;

    public int AcceptedPlayerIndex = -1;

    public bool AwaitsPlayerSetup;

    public bool PlayerSetupReceived;

    public bool ReadyReceived;

    public object Player;

    public object Movement;

    public bool IsFrozen;

    public readonly ReceiveGaps ReceiveGaps = new ReceiveGaps();

    internal Vector3 PendingSpawn;

    public uint SessionKey {
        get {
            return Bundler.SessionKey;
        }
        set {
            Bundler.SessionKey = value;
        }
    }

    public double MaxReceiveGap => ReceiveGaps.MaxGap;

    public double MaxReceiveGapAfter(double time, out double endTime) {
        return ReceiveGaps.MaxGapAfter(time, out endTime);
    }

    public NetworkClient(PeerData peerData) {
        PeerData = peerData ?? throw new ArgumentNullException("peerData");
        PeerData.Tag = this;
        Bundler = new NetBundler(peerData);
    }

    public override string ToString() {
        return Name + " (" + PeerData.Address?.ToString() + ")";
    }
}
