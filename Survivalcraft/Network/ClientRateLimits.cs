using System;

namespace Game;

public sealed class ClientRateLimits {
    private readonly TokenBucket m_terrainSettings;

    private readonly TokenBucket m_clientStates;

    private readonly TokenBucket m_terrainChecks;

    private readonly TokenBucket m_bodyStates;

    private readonly TokenBucket m_respawnRequests;

    private readonly TokenBucket m_digCompletes;

    private readonly TokenBucket m_interacts;

    private readonly TokenBucket m_hits;

    private readonly TokenBucket m_drops;

    private readonly TokenBucket m_pickBlocks;

    private readonly TokenBucket m_inventoryOperations;

    private readonly TokenBucket m_edits;

    private readonly TokenBucket m_furnitureBuilds;

    private readonly TokenBucket m_worldRequests;

    private readonly TokenBucket m_sleepRequests;

    private readonly TokenBucket m_stateRequests;

    private readonly TokenBucket m_uiClosed;

    private readonly TokenBucket m_aimRequests;

    private readonly TokenBucket m_aimRays;

    private readonly TokenBucket m_mountRequests;

    private readonly TokenBucket m_furnitureSetRequests;

    private double m_lastIgnoredStateLogTime = double.NegativeInfinity;

    private int m_unloggedIgnoredStates;

    public long TerrainSettingsDropped { get; private set; }

    public long ClientStatesDropped { get; private set; }

    public long TerrainChecksDropped { get; private set; }

    public long RespawnRequestsDropped { get; private set; }

    private readonly TokenBucket m_chokeRequests;
    public long ChokeRequestsDropped { get; private set; }

    public long WakeUpRequestsDropped { get; private set; }

    public long AimRaysDropped { get; private set; }

    public long BodyStatesOverRate { get; private set; }

    public long DigCompletesRefused { get; private set; }

    public long InteractsRefused { get; private set; }

    public long HitsRefused { get; private set; }

    public long DropsRefused { get; private set; }

    public long PickBlocksRefused { get; private set; }

    public long InventoryOperationsRefused { get; private set; }

    public long EditsRefused { get; private set; }

    public long FurnitureBuildsRefused { get; private set; }

    public long WorldRequestsRefused { get; private set; }

    public long SleepRequestsRefused { get; private set; }

    public long AimRequestsRefused { get; private set; }

    public long MountRequestsRefused { get; private set; }

    public long FurnitureSetRequestsRefused { get; private set; }

    public long StateRequestsOverRate { get; private set; }

    public long UiClosedOverRate { get; private set; }

    public long ClientStateTransitionsOverRate { get; private set; }

    public bool HasPendingTerrainSettings { get; private set; }

    public int PendingRequestedRadius { get; private set; }

    public long TotalDropped => TerrainSettingsDropped + ClientStatesDropped + TerrainChecksDropped + RespawnRequestsDropped + WakeUpRequestsDropped + AimRaysDropped + ChokeRequestsDropped;

    public long TotalRefused => DigCompletesRefused + InteractsRefused + HitsRefused + DropsRefused + PickBlocksRefused + InventoryOperationsRefused + EditsRefused + FurnitureBuildsRefused + WorldRequestsRefused + SleepRequestsRefused + AimRequestsRefused + MountRequestsRefused + FurnitureSetRequestsRefused;

    public ClientRateLimits(double now) {
        m_terrainSettings = new TokenBucket(1.0, 1.0, now);
        m_clientStates = new TokenBucket(10.0, 10.0, now);
        m_terrainChecks = new TokenBucket(0.2, 1.0, now);
        m_bodyStates = new TokenBucket(30.0, 40.0, now);
        m_respawnRequests = new TokenBucket(2.0, 2.0, now);
        m_digCompletes = new TokenBucket(20.0, 40.0, now);
        m_interacts = new TokenBucket(10.0, 20.0, now);
        m_hits = new TokenBucket(10.0, 20.0, now);
        m_drops = new TokenBucket(10.0, 20.0, now);
        m_pickBlocks = new TokenBucket(10.0, 20.0, now);
        m_inventoryOperations = new TokenBucket(30.0, 60.0, now);
        m_edits = new TokenBucket(2.0, 5.0, now);
        m_furnitureBuilds = new TokenBucket(0.2, 3.0, now);
        m_worldRequests = new TokenBucket(5.0, 10.0, now);
        m_sleepRequests = new TokenBucket(2.0, 4.0, now);
        m_stateRequests = new TokenBucket(30.0, 60.0, now);
        m_uiClosed = new TokenBucket(10.0, 20.0, now);
        m_aimRequests = new TokenBucket(10.0, 20.0, now);
        m_aimRays = new TokenBucket(40.0, 40.0, now);
        m_mountRequests = new TokenBucket(10.0, 20.0, now);
        m_chokeRequests = new TokenBucket(10.0, 20.0, now);
        m_furnitureSetRequests = new TokenBucket(2.0, 5.0, now);
    }

    public static ClientRateLimits Get(NetworkClient client, double now) {
        if (client == null) {
            throw new ArgumentNullException("client");
        }
        ClientRateLimits clientRateLimits = client.RateLimits as ClientRateLimits;
        if (clientRateLimits == null) {
            clientRateLimits = (ClientRateLimits)(client.RateLimits = new ClientRateLimits(now));
        }
        return clientRateLimits;
    }

    public bool AllowTerrainSettings(double now, int requestedRadius) {
        if (m_terrainSettings.TryTake(now, 1.0)) {
            HasPendingTerrainSettings = false;
            return true;
        }
        TerrainSettingsDropped++;
        HasPendingTerrainSettings = true;
        PendingRequestedRadius = requestedRadius;
        return false;
    }

    public bool TryTakePendingTerrainSettings(double now, out int requestedRadius) {
        requestedRadius = PendingRequestedRadius;
        if (!HasPendingTerrainSettings || !m_terrainSettings.TryTake(now, 1.0)) {
            return false;
        }
        HasPendingTerrainSettings = false;
        return true;
    }

    public bool AllowBodyState(double now) {
        if (m_bodyStates.TryTake(now, 1.0)) {
            return true;
        }
        BodyStatesOverRate++;
        return false;
    }

    public bool AllowRespawnRequest(double now) {
        if (m_respawnRequests.TryTake(now, 1.0)) {
            return true;
        }
        RespawnRequestsDropped++;
        return false;
    }

    public bool AllowClientState(double now) {
        if (m_clientStates.TryTake(now, 1.0)) {
            return true;
        }
        ClientStatesDropped++;
        return false;
    }

    public bool CountClientStateTransition(double now) {
        if (m_clientStates.TryTake(now, 1.0)) {
            return true;
        }
        ClientStateTransitionsOverRate++;
        return false;
    }

    public bool AllowTerrainCheck(double now) {
        if (m_terrainChecks.TryTake(now, 1.0)) {
            return true;
        }
        TerrainChecksDropped++;
        return false;
    }

    public bool AllowDigComplete(double now) {
        if (m_digCompletes.TryTake(now, 1.0)) {
            return true;
        }
        DigCompletesRefused++;
        return false;
    }

    public bool AllowInteract(double now) {
        if (m_interacts.TryTake(now, 1.0)) {
            return true;
        }
        InteractsRefused++;
        return false;
    }

    public bool AllowHit(double now) {
        if (m_hits.TryTake(now, 1.0)) {
            return true;
        }
        HitsRefused++;
        return false;
    }

    public bool AllowDrop(double now) {
        if (m_drops.TryTake(now, 1.0)) {
            return true;
        }
        DropsRefused++;
        return false;
    }

    public bool AllowPickBlock(double now) {
        if (m_pickBlocks.TryTake(now, 1.0)) {
            return true;
        }
        PickBlocksRefused++;
        return false;
    }

    public bool AllowInventoryOperation(double now) {
        if (m_inventoryOperations.TryTake(now, 1.0)) {
            return true;
        }
        InventoryOperationsRefused++;
        return false;
    }

    public bool AllowEdit(double now) {
        if (m_edits.TryTake(now, 1.0)) {
            return true;
        }
        EditsRefused++;
        return false;
    }

    public bool AllowFurnitureBuild(double now) {
        if (m_furnitureBuilds.TryTake(now, 1.0)) {
            return true;
        }
        FurnitureBuildsRefused++;
        return false;
    }

    public bool AllowWorldRequest(double now) {
        if (m_worldRequests.TryTake(now, 1.0)) {
            return true;
        }
        WorldRequestsRefused++;
        return false;
    }

    public bool AllowSleepRequest(double now) {
        if (m_sleepRequests.TryTake(now, 1.0)) {
            return true;
        }
        SleepRequestsRefused++;
        return false;
    }

    public bool AllowChokeRequest(double now) {
        if (m_chokeRequests.TryTake(now, 1.0))
            return true;
        ChokeRequestsDropped++;
        return false;
    }

    public bool AllowWakeUpRequest(double now) {
        if (m_sleepRequests.TryTake(now, 1.0)) {
            return true;
        }
        WakeUpRequestsDropped++;
        return false;
    }

    public bool AllowAimRequest(double now) {
        if (m_aimRequests.TryTake(now, 1.0)) {
            return true;
        }
        AimRequestsRefused++;
        return false;
    }

    public bool AllowMountRequest(double now) {
        if (m_mountRequests.TryTake(now, 1.0)) {
            return true;
        }
        MountRequestsRefused++;
        return false;
    }

    public bool AllowFurnitureSetRequest(double now) {
        if (m_furnitureSetRequests.TryTake(now, 1.0)) {
            return true;
        }
        FurnitureSetRequestsRefused++;
        return false;
    }

    public bool AllowAimRay(double now) {
        if (m_aimRays.TryTake(now, 1.0)) {
            return true;
        }
        AimRaysDropped++;
        return false;
    }

    public void CountStateRequest(double now) {
        if (!m_stateRequests.TryTake(now, 1.0)) {
            StateRequestsOverRate++;
        }
    }

    public void CountUiClosed(double now) {
        if (!m_uiClosed.TryTake(now, 1.0)) {
            UiClosedOverRate++;
        }
    }

    public bool LogIgnoredClientState(double now, out int skipped) {
        double lastIgnoredStateLogTime = m_lastIgnoredStateLogTime;
        if (now - lastIgnoredStateLogTime >= 1.0 || lastIgnoredStateLogTime > now) {
            m_lastIgnoredStateLogTime = now;
            skipped = m_unloggedIgnoredStates;
            m_unloggedIgnoredStates = 0;
            return true;
        }
        m_unloggedIgnoredStates++;
        skipped = 0;
        return false;
    }
}
