using System;
using Comms;

namespace Game;

public sealed class ConnectRequestData {
    public const int MaxSize = 1024;

    public const int MaxNameLength = 14;

    public const int PasswordProofSize = 32;

    public const int MinViewDistance = 32;

    public const int MaxViewDistance = 1024;

    public const int CapabilityMobileEntityLimit = 1;

    public static readonly bool IsMobileClient = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

    public string GameVersion = string.Empty;

    public string SerializationVersion = string.Empty;

    public byte[] ConnectNonce = new byte[16];

    public string PlayerName = string.Empty;

    public byte[] PasswordProof = new byte[0];

    public int ProtocolVersion;

    public int RegistryHash;

    public int Capabilities;

    public int ViewDistance = 128;

    public byte Kind;

    public Guid InstanceId;

    public Guid PlayerGuid;

    public static ConnectRequestData Create(LocalIdentity identity, ServerInfo info, JoinRequest request) {
        ArgumentNullException.ThrowIfNull(identity, "identity");
        ArgumentNullException.ThrowIfNull(info, "info");
        ArgumentNullException.ThrowIfNull(request, "request");
        return new ConnectRequestData {
            ProtocolVersion = identity.ProtocolVersion,
            RegistryHash = (int)identity.RegistryHash,
            GameVersion = identity.GameVersion,
            SerializationVersion = identity.SerializationVersion,
            InstanceId = info.InstanceId,
            ConnectNonce = info.ConnectNonce,
            PlayerGuid = request.PlayerGuid,
            PlayerName = ((!PlayerData.VerifyName(request.PlayerName?.Trim() ?? string.Empty)) ? string.Empty : (request.PlayerName?.Trim() ?? string.Empty)),
            PasswordProof = ConnectNonces.ComputePasswordProof(info.ConnectNonce, info.InstanceId, request.Password),
            ViewDistance = Math.Clamp(request.ViewDistance, 32, 1024),
            Kind = request.Kind,
            Capabilities = 0
        };
    }

    public byte[] Write() {
        Writer writer = new Writer();
        writer.WriteFixedBytes(PayloadMagic.Make("SCCR"));
        writer.WritePackedInt32(ProtocolVersion);
        writer.WriteInt32(RegistryHash);
        NetSerialization.WriteString(writer, PayloadMagic.Sanitize(GameVersion, 16), 16);
        NetSerialization.WriteString(writer, SerializationVersion, 8);
        NetSerialization.WriteGuid(writer, InstanceId);
        PayloadMagic.CheckSize(ConnectNonce, 16, "ConnectNonce");
        writer.WriteFixedBytes(ConnectNonce);
        NetSerialization.WriteGuid(writer, PlayerGuid);
        NetSerialization.WriteString(writer, PlayerName, 14);
        NetSerialization.WriteBytes(writer, PasswordProof ?? Array.Empty<byte>(), 32);
        writer.WritePackedInt32(Capabilities);
        writer.WritePackedInt32(ViewDistance);
        writer.WriteByte(Kind);
        byte[] bytes = writer.GetBytes();
        if (bytes.Length > 1024) {
            throw new InvalidOperationException("Connect request of " + bytes.Length + " bytes exceeds " + 1024 + ".");
        }
        return bytes;
    }

    public static ConnectRequestData Read(byte[] data, out int protocolVersion) {
        protocolVersion = -1;
        ArgumentNullException.ThrowIfNull(data, "data");
        if (data.Length > 1024) {
            throw new InvalidOperationException("Connect request of " + data.Length + " bytes exceeds " + 1024 + ".");
        }
        Reader reader = new Reader(data);
        PayloadMagic.Expect(reader, PayloadMagic.Make("SCCR"), "connect request");
        ConnectRequestData connectRequestData = new ConnectRequestData();
        connectRequestData.ProtocolVersion = NetSerialization.ReadCount(reader, int.MaxValue);
        protocolVersion = connectRequestData.ProtocolVersion;
        connectRequestData.RegistryHash = reader.ReadInt32();
        connectRequestData.GameVersion = NetSerialization.ReadString(reader, 16);
        connectRequestData.SerializationVersion = NetSerialization.ReadString(reader, 8);
        connectRequestData.InstanceId = NetSerialization.ReadGuid(reader);
        connectRequestData.ConnectNonce = reader.ReadFixedBytes(16);
        connectRequestData.PlayerGuid = NetSerialization.ReadGuid(reader);
        connectRequestData.PlayerName = NetSerialization.ReadString(reader, 14);
        connectRequestData.PasswordProof = NetSerialization.ReadBytes(reader, 32);
        connectRequestData.Capabilities = reader.ReadPackedInt32();
        connectRequestData.ViewDistance = reader.ReadPackedInt32();
        connectRequestData.Kind = reader.ReadByte();
        if (reader.Position != reader.Length) {
            throw new InvalidOperationException("Trailing bytes after the connect request.");
        }
        return connectRequestData;
    }
}
