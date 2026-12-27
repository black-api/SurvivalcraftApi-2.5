using System.Collections.Generic;
using Engine;
using GameEntitySystem;

namespace Game;

public class GameProjectileHost : IProjectileHost {
    private readonly SubsystemProjectiles m_projectiles;

    private readonly GameEntityHost m_entityHost;

    private readonly ServerWorldLink m_world;

    public IEnumerable<Projectile> Projectiles => m_projectiles.Projectiles;

    public GameProjectileHost(Project project, GameEntityHost entityHost, ServerWorldLink world) {
        m_projectiles = project.FindSubsystem<SubsystemProjectiles>(throwOnError: true);
        m_entityHost = entityHost;
        m_world = world;
    }

    public int GetOwnerNetId(Projectile projectile) {
        if (projectile.Owner != null) {
            GameReplicatedEntity gameReplicatedEntity = m_entityHost.Find(projectile.Owner.Entity);
            if (gameReplicatedEntity != null) {
                return m_world.GetNetId(gameReplicatedEntity);
            }
        }
        return 0;
    }

    public ProjectileTrail GetTrail(Projectile projectile) {
        if (projectile.TrailParticleSystem is SmokeTrailParticleSystem smokeTrailParticleSystem) {
            return smokeTrailParticleSystem.GetTrail(projectile.TrailOffset);
        }
        if (projectile.TrailParticleSystem is FireworksTrailParticleSystem { IsStopped: false }) {
            return new ProjectileTrail {
                Mode = 2,
                Offset = projectile.TrailOffset,
                Count = 60,
                Size = 1f,
                Duration = 40f,
                Color = Color.White
            };
        }
        return default;
    }
}
