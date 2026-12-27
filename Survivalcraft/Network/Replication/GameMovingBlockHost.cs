using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public sealed class GameMovingBlockHost : IMovingBlockHost {
    private readonly SubsystemMovingBlocks m_subsystem;

    public IEnumerable<IMovingBlockSet> Sets => m_subsystem.MovingBlockSetEnumerable;

    public event Action<IMovingBlockSet> Added {
        add {
            m_subsystem.MovingBlockSetAdded += value;
        }
        remove {
            m_subsystem.MovingBlockSetAdded -= value;
        }
    }

    public event Action<IMovingBlockSet> Removed {
        add {
            m_subsystem.MovingBlockSetRemoved += value;
        }
        remove {
            m_subsystem.MovingBlockSetRemoved -= value;
        }
    }

    public event Action<IMovingBlockSet, Point3, int> BlockChanged {
        add {
            m_subsystem.MovingBlockSetBlockChanged += value;
        }
        remove {
            m_subsystem.MovingBlockSetBlockChanged -= value;
        }
    }

    public GameMovingBlockHost(SubsystemMovingBlocks subsystem) {
        m_subsystem = subsystem;
    }

    public MovingBlockSetAddMessage Capture(IMovingBlockSet set, int netId) {
        return m_subsystem.CaptureMovingBlockSet(set, netId);
    }
}
