using System;
using GameEntitySystem;

namespace Game;

public interface IClientWorld : IDisposable {
    Project Project { get; }

    PlayerData PlayerData { get; }

    bool IsPlayerSpawned { get; }

    bool HasOwnPlayer { get; }
}
