using System;
using Engine;

namespace Game;

public interface IClientPlayerHost {
    GameEntitySink EntitySink { get; }

    GameLocalBody LocalBody { get; }

    ComponentPlayer OwnPlayer { get; }

    void AddPlayer(RosterEntry info, bool isLocal, Action respawnRequestSink);

    void ChangePlayer(RosterEntry info);

    void RemovePlayer(int playerIndex);

    void SetLevel(int playerIndex, float level);

    bool HasEntity(int netId);

    bool ApplySpawnState(PlayerSpawnState state);

    bool ApplyHud(PlayerHudLink state);

    void ShowText(string text, Color color, bool playSound, bool blinking);
}
