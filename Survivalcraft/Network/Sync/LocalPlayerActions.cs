using System;

namespace Game;

public sealed class LocalPlayerActions : IPlayerActionDriver {
    public LocalPlayerActions(SubsystemTime subsystemTime) {
        ArgumentNullException.ThrowIfNull(subsystemTime);
    }

    public void Update(ComponentPlayer componentPlayer, PlayerInput playerInput, float dt) {
        componentPlayer.UpdateLocalActions(playerInput);
    }
}
