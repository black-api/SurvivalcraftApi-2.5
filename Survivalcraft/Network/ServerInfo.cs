using System;
using System.Globalization;
using Comms;

namespace Game;

public sealed class ServerInfo {
    public string GameVersion = string.Empty;

    public string SerializationVersion = string.Empty;

    public string HostName = string.Empty;

    public string WorldName = string.Empty;

    public byte[] ConnectNonce = new byte[16];

    public double EchoTime;

    public int InfoVersion = 1;

    public int ProtocolVersion;

    public GameMode GameMode;

    public int PlayersCount;

    public int MaxPlayers;

    public bool PasswordRequired;

    public bool IsDedicated;

    public bool IsFull;

    public bool HasCustomContent;

    public Guid InstanceId;

    public const int MaxSize = 512;

    public string GetMismatchDetail(RefuseReason reason) {
        return reason switch {
            RefuseReason.ProtocolMismatch => ProtocolVersion.ToString(CultureInfo.InvariantCulture),
            RefuseReason.SerializationMismatch => SerializationVersion,
            _ => GameVersion,
        };
    }

    public byte[] Write() {
        Writer writer = new Writer();
        writer.WriteFixedBytes(PayloadMagic.Make("SCSI"));
        writer.WriteByte(1);
        writer.WriteDouble(EchoTime);
        writer.WritePackedInt32(ProtocolVersion);
        NetSerialization.WriteString(writer, PayloadMagic.Sanitize(GameVersion, 16), 16);
        NetSerialization.WriteString(writer, PayloadMagic.Sanitize(SerializationVersion, 8), 8);
        NetSerialization.WriteGuid(writer, InstanceId);
        NetSerialization.WriteString(writer, PayloadMagic.Sanitize(HostName, 32), 32);
        NetSerialization.WriteString(writer, PayloadMagic.Sanitize(WorldName, 32), 32);
        writer.WriteEnum(GameMode);
        writer.WriteByte((byte)Math.Clamp(PlayersCount, 0, 255));
        writer.WriteByte((byte)Math.Clamp(MaxPlayers, 0, 255));
        writer.WriteByte((byte)((PasswordRequired ? 1u : 0u) | (uint)(IsDedicated ? 2 : 0) | (uint)(IsFull ? 4 : 0) | (uint)(HasCustomContent ? 8 : 0)));
        PayloadMagic.CheckSize(ConnectNonce, 16, "ConnectNonce");
        writer.WriteFixedBytes(ConnectNonce);
        byte[] bytes = writer.GetBytes();
        int num;
        if ((num = bytes.Length) <= 512) {
            return bytes;
        }
        throw new InvalidOperationException("ServerInfo of " + num + " bytes exceeds " + 512 + ".");
    }

    public static bool TryRead(byte[] data, out ServerInfo info) {
        try {
            info = Read(data);
            return true;
        }
        catch (Exception) {
            info = null;
            return false;
        }
    }

    public static ServerInfo Read(byte[] data) {
        ArgumentNullException.ThrowIfNull(data, "data");
        if (data.Length > 512) {
            throw new InvalidOperationException("ServerInfo of " + data.Length + " bytes exceeds " + 512 + ".");
        }
        Reader reader = new Reader(data);
        if (!PayloadMagic.Read(reader, PayloadMagic.Make("SCSI"))) {
            throw new InvalidOperationException("Not a ServerInfo.");
        }
        ServerInfo serverInfo = new ServerInfo();
        serverInfo.InfoVersion = reader.ReadByte();
        if (serverInfo.InfoVersion <= 0) {
            throw new InvalidOperationException("Invalid InfoVersion " + serverInfo.InfoVersion + ".");
        }
        serverInfo.EchoTime = reader.ReadDouble();
        if (!double.IsFinite(serverInfo.EchoTime)) {
            throw new InvalidOperationException("EchoTime is not finite.");
        }
        serverInfo.ProtocolVersion = NetSerialization.ReadCount(reader, int.MaxValue);
        serverInfo.GameVersion = NetSerialization.ReadString(reader, 16);
        serverInfo.SerializationVersion = NetSerialization.ReadString(reader, 8);
        serverInfo.InstanceId = NetSerialization.ReadGuid(reader);
        serverInfo.HostName = NetSerialization.ReadString(reader, 32);
        serverInfo.WorldName = NetSerialization.ReadString(reader, 32);
        serverInfo.GameMode = reader.ReadEnum<GameMode>();
        serverInfo.PlayersCount = reader.ReadByte();
        serverInfo.MaxPlayers = reader.ReadByte();
        byte b = reader.ReadByte();
        serverInfo.PasswordRequired = (b & 1) != 0;
        serverInfo.IsDedicated = (b & 2) != 0;
        serverInfo.IsFull = (b & 4) != 0;
        serverInfo.HasCustomContent = (b & 8) != 0;
        serverInfo.ConnectNonce = reader.ReadFixedBytes(16);
        return serverInfo;
    }

    public static byte[] PatchAnswer(byte[] cached, double echoTime, byte[] connectNonce) {
        ArgumentNullException.ThrowIfNull(cached, "cached");
        if (connectNonce == null || connectNonce.Length != 16) {
            throw new ArgumentException("Connect nonce must be " + 16 + " bytes.", "connectNonce");
        }
        byte[] array = (byte[])cached.Clone();
        Writer writer = new Writer();
        writer.WriteDouble(echoTime);
        Buffer.BlockCopy(writer.GetBytes(), 0, array, 5, 8);
        Buffer.BlockCopy(connectNonce, 0, array, array.Length - 16, 16);
        return array;
    }
}
