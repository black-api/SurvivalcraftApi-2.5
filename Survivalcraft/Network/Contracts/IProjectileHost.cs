using System.Collections.Generic;

namespace Game;

public interface IProjectileHost {
    IEnumerable<Projectile> Projectiles { get; }

    int GetOwnerNetId(Projectile projectile);

    ProjectileTrail GetTrail(Projectile projectile);
}
