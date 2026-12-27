using System;
using System.Collections.Generic;
using GameEntitySystem;

namespace Game;

public class GamePickableHost : IPickableHost {
    private readonly SubsystemPickables m_subsystemPickables;

    private readonly GameEntityHost m_entityHost;

    private readonly ServerWorldLink m_world;

    public IEnumerable<Pickable> Pickables => m_subsystemPickables.Pickables;

    public event Action<Pickable> Added {
        add {
            m_subsystemPickables.PickableAdded += value;
        }
        remove {
            m_subsystemPickables.PickableAdded -= value;
        }
    }

    public event Action<Pickable> Removed {
        add {
            m_subsystemPickables.PickableRemoved += value;
        }
        remove {
            m_subsystemPickables.PickableRemoved -= value;
        }
    }

    public GamePickableHost(Project project, GameEntityHost entityHost, ServerWorldLink world) {
        if (project == null) {
            throw new ArgumentNullException("project");
        }
        if (entityHost == null) {
            throw new ArgumentNullException("entityHost");
        }
        if (world == null) {
            throw new ArgumentNullException("world");
        }
        m_subsystemPickables = project.FindSubsystem<SubsystemPickables>(throwOnError: true);
        m_entityHost = entityHost;
        m_world = world;
    }

    public int GetCollectorNetId(Pickable pickable) {
        if (pickable != null && pickable.Collector != null) {
            GameReplicatedEntity gameReplicatedEntity = m_entityHost.Find(pickable.Collector.Entity);
            if (gameReplicatedEntity != null) {
                EntityReplicator entities = m_world.Entities;
                if (entities != null) {
                    return entities.GetNetId(gameReplicatedEntity);
                }
            }
        }
        return 0;
    }
}
