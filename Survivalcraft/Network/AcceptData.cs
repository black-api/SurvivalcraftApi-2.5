using System;
using Comms;

namespace Game;

public sealed class AcceptData {
    public Guid InstanceId;

    public Guid ServerGuid;

    public int SessionKey;

    public int PlayerIndex = -1;

    public int QueuePosition;

    public int MaxTerrainRadius;

    public string AssignedName = string.Empty;

    public string WorldName = string.Empty;

    public byte[] Write() {
        Writer writer = new Writer();
        writer.WriteFixedBytes(PayloadMagic.Make("SCCA"));
        NetSerialization.WriteGuid(writer, InstanceId);
        writer.WriteInt32(SessionKey);
        writer.WritePackedInt32(PlayerIndex);
        NetSerialization.WriteString(writer, AssignedName, 14);
        NetSerialization.WriteString(writer, PayloadMagic.Sanitize(WorldName, 32), 32);
        writer.WritePackedInt32(QueuePosition);
        if (!IsValidMaxTerrainRadius(MaxTerrainRadius)) {
            throw new ArgumentException("Invalid MaxTerrainRadius " + MaxTerrainRadius + ".");
        }
        writer.WritePackedInt32(MaxTerrainRadius);
        if (ServerGuid == Guid.Empty) {
            throw new ArgumentException("Empty ServerGuid.");
        }
        NetSerialization.WriteGuid(writer, ServerGuid);
        return writer.GetBytes();
    }

    public static bool IsValidMaxTerrainRadius(int radius) {
        if (radius != 0) {
            if (radius >= 64) {
                return radius <= 256;
            }
            return false;
        }
        return true;
    }

    public static AcceptData Read(byte[] data) {
        ArgumentNullException.ThrowIfNull(data, "data");
        Reader reader = new Reader(data);
        PayloadMagic.Expect(reader, PayloadMagic.Make("SCCA"), "accept");
        AcceptData acceptData = new AcceptData {
            InstanceId = NetSerialization.ReadGuid(reader),
            SessionKey = reader.ReadInt32()
        };
        int playerIndex;
        if ((playerIndex = reader.ReadPackedInt32()) < -1) {
            throw new InvalidOperationException("Invalid PlayerIndex " + playerIndex + ".");
        }
        acceptData.PlayerIndex = playerIndex;
        acceptData.AssignedName = NetSerialization.ReadString(reader, 14);
        acceptData.WorldName = NetSerialization.ReadString(reader, 32);
        acceptData.QueuePosition = NetSerialization.ReadCount(reader, int.MaxValue);
        if (!IsValidMaxTerrainRadius(playerIndex = reader.ReadPackedInt32())) {
            throw new InvalidOperationException("Invalid MaxTerrainRadius " + playerIndex + ".");
        }
        acceptData.MaxTerrainRadius = playerIndex;
        acceptData.ServerGuid = NetSerialization.ReadGuid(reader);
        AcceptData acceptData2 = acceptData;
        if (acceptData2.ServerGuid == Guid.Empty) {
            throw new InvalidOperationException("Empty ServerGuid.");
        }
        return acceptData2;
    }
}
