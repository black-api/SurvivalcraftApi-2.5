using System;
using System.Collections.Generic;

namespace Game;

public sealed class HandshakeContext {
    public ServerState State = ServerState.Running;

    public int ProtocolVersion;

    public int RegistryHash;

    public string GameVersion = string.Empty;

    public string SerializationVersion = string.Empty;

    public Guid InstanceId;

    public Func<byte[], bool> IsNonceValid;

    public string Password = string.Empty;

    public IEnumerable<Guid> HostGuids = new Guid[0];

    public Func<Guid, BanEntry> FindBan;

    public DateTime UtcNow;

    public IEnumerable<string> NamesInUse = new string[0];

    public int PlayersCount;

    public int MaxPlayers;
}
