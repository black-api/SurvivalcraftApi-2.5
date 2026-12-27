using System;
using GameEntitySystem;

namespace Game;

public sealed class GameActionWorld : IActionWorld {
    private readonly ServerWorldLink m_link;

    private readonly ServerSession m_server;

    private readonly ISimulationClock m_clock;

    private readonly float m_resendPeriod;

    public ServerWorldLink Link => m_link;

    public double GameTime => m_clock.TotalElapsedGameTime;

    public double AimClock => m_clock.GameTime;

    public double RealTime => m_server.Clock();

    public float ResendPeriod => m_resendPeriod;

    public GameActionWorld(ServerWorldLink link, ServerSession server, ISimulationClock clock) {
        if (link == null) {
            throw new ArgumentNullException("link");
        }
        if (server == null) {
            throw new ArgumentNullException("server");
        }
        if (clock == null) {
            throw new ArgumentNullException("clock");
        }
        m_link = link;
        m_server = server;
        m_clock = clock;
        m_resendPeriod = ProtocolSettings.GetResendPeriods()[0];
    }

    public float Ping(NetworkClient client) {
        return m_link.GetController(client)?.GetPing() ?? 0f;
    }

    public double MaxReceiveGap(NetworkClient client) {
        return client?.MaxReceiveGap ?? 0.0;
    }

    public double MaxReceiveGapAfter(NetworkClient client, double time, out double atTime) {
        if (client == null) {
            atTime = time;
            return 0.0;
        }
        return client.ReceiveGaps.MaxGapAfter(time, out atTime);
    }

    public int Register(IReplicatedEntity entity) {
        EntityReplicator entities = m_link.Entities;
        if (entities == null || entity == null) {
            return 0;
        }
        return entities.Add(entity);
    }

    public void Recheck(IReplicatedEntity entity) {
        EntityReplicator entities = m_link.Entities;
        if (entities != null && entity != null) {
            entities.Recheck(entity);
        }
    }

    public void ProtocolError(NetworkClient client, string reason) {
        m_server.OnProtocolError(client, "Actions: " + reason);
    }

    public int GetNetId(Entity entity) {
        return m_link.GetNetId(entity);
    }

    public int GetNetId(IReplicatedEntity entity) {
        EntityReplicator entities = m_link.Entities;
        if (entities == null || entity == null) {
            return 0;
        }
        return entities.GetNetId(entity);
    }

    public IReplicatedEntity GetEntity(int netId) {
        return m_link.Entities?.GetEntity(netId);
    }

    public PoseHistory GetPoseHistory(int netId) {
        return m_link.Entities?.GetPoseHistory(netId);
    }

    public RemotePlayerActions GetActions(NetworkClient client) {
        return m_link.GetController(client)?.Actions;
    }

    public bool IsPanelOpen(NetworkClient client, IReplicatedEntity panelEntity) {
        return GetActions(client)?.IsPanelOpen(panelEntity) ?? false;
    }
}
