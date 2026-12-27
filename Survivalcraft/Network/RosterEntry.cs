using Engine;

namespace Game;

public struct RosterEntry {
    public int PlayerIndex;

    public string Name;

    public PlayerClass Class;

    public string SkinName;

    public byte Flags;

    public NetworkClient Owner;

    public bool IsPlaying;

    public float Level;

    public int PingMs;

    public Vector3 SpawnPosition;
}
