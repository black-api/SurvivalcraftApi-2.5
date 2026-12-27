using System;
using GameEntitySystem;

namespace Game;

public class GameProjectileSink : IProjectileSink, IDisposable {
    private readonly SubsystemProjectiles m_projectiles;

    private Func<int, ComponentBody> m_bodyOfNetId;

    public GameProjectileSink(Project project, Func<int, Entity> entityOfNetId) {
        m_projectiles = project.FindSubsystem<SubsystemProjectiles>(throwOnError: true);
        if (entityOfNetId != null) {
            m_bodyOfNetId = (int netId) => entityOfNetId(netId)?.FindComponent<ComponentBody>();
            m_projectiles.NetworkBodyOfNetId = m_bodyOfNetId;
        }
    }

    public void Dispose() {
        if (m_bodyOfNetId != null && m_projectiles.NetworkBodyOfNetId == m_bodyOfNetId) {
            m_projectiles.NetworkBodyOfNetId = null;
        }
        m_bodyOfNetId = null;
    }

    public void Add(ProjectileAddEntry entry) {
        m_projectiles.AddNetworkProjectile(entry);
    }

    public void Update(ProjectileUpdateEntry entry) {
        m_projectiles.UpdateNetworkProjectile(entry);
    }

    public void Remove(int netId, ProjectileRemoveReason reason) {
        m_projectiles.RemoveNetworkProjectile(netId);
    }
}
