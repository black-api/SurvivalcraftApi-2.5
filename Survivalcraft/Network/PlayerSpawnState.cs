using Engine;

namespace Game;

public struct PlayerSpawnState {
    public byte Mode;

    public byte Reason;

    public float Health;

    public int RespawnTicks;

    public Vector3 Position;

    public byte DeathKind;

    public string CauseOfDeath;
}
