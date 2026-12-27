using System;

namespace Game;

public sealed class LocalIdentity {
    public const int CurrentProtocolVersion = 7;

    public int ProtocolVersion;

    public uint RegistryHash;

    public string GameVersion = string.Empty;

    public string SerializationVersion = string.Empty;

    public static LocalIdentity Create() => Create(false);

    internal static LocalIdentity Create(bool hosting) {
        LocalIdentity identity = new LocalIdentity {
            ProtocolVersion = CurrentProtocolVersion,
            RegistryHash = MessageRegistry.Hash,
            GameVersion = (VersionsManager.Version ?? string.Empty),
            SerializationVersion = (VersionsManager.SerializationVersion ?? string.Empty)
        };
        NetworkModProfile.Apply(identity, hosting);
        return identity;
    }

    public bool IsCompatible(ServerInfo info) {
        return !GetIncompatibility(info).Incompatible;
    }

    public (bool Incompatible, RefuseReason Reason) GetIncompatibility(ServerInfo info) {
        if (info == null) {
            throw new ArgumentNullException("info");
        }
        if (info.ProtocolVersion != ProtocolVersion) {
            return (Incompatible: true, Reason: RefuseReason.ProtocolMismatch);
        }
        if (info.SerializationVersion != SerializationVersion) {
            return (Incompatible: true, Reason: RefuseReason.SerializationMismatch);
        }
        if (NetworkModProfile.Mismatch(GameVersion, info.GameVersion)) {
            return (true, RefuseReason.ContentMismatch);
        }
        return (Incompatible: false, Reason: RefuseReason.InvalidRequest);
    }
}
