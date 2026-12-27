using System;
using Comms;

namespace Game;

[NetMessage(Id = 11, Area = NetArea.Session, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 32)]
public sealed class WorldSnapshotBeginMessage : Message {
    public const int MaxWorldBytes = 16777216;

    public const int MaxTextureBytes = 4718592;

    public const int MaxTotalBytes = 21495808;

    public const int MaxPartsCount = 1312;

    public int TotalBytes;

    public int InflatedBytes;

    public int PartsCount;

    public int TextureBytes;

    public int WorldBytes => TotalBytes - TextureBytes;

    public static int GetPartsCount(int bytes) {
        return (bytes + 16383) / 16384;
    }

    public static int GetPartsCount(int worldBytes, int textureBytes) {
        return GetPartsCount(worldBytes) + GetPartsCount(textureBytes);
    }

    public static void GetPart(int worldBytes, int textureBytes, int partIndex, out int offset, out int count) {
        int partsCount = GetPartsCount(worldBytes);
        if (partIndex < 0) {
            throw new ArgumentOutOfRangeException("index");
        }
        int num = partsCount + GetPartsCount(textureBytes);
        if (partIndex >= num) {
            throw new ArgumentOutOfRangeException("index");
        }
        if (partIndex < partsCount) {
            offset = partIndex * 16384;
            count = Math.Min(16384, worldBytes - offset);
        }
        else {
            int num2 = partIndex - partsCount;
            offset = worldBytes + num2 * 16384;
            count = Math.Min(16384, textureBytes - num2 * 16384);
        }
    }

    public override void Write(Writer writer) {
        writer.WritePackedInt32(TotalBytes);
        writer.WritePackedInt32(InflatedBytes);
        writer.WritePackedInt32(PartsCount);
        writer.WritePackedInt32(TextureBytes);
    }

    public override void Read(Reader reader) {
        TotalBytes = reader.ReadPackedInt32(1, 21495808);
        InflatedBytes = reader.ReadPackedInt32(1, 25165824);
        PartsCount = reader.ReadPackedInt32(1, 1312);
        TextureBytes = reader.ReadPackedInt32(0, 4718592);
        if (TextureBytes >= TotalBytes) {
            throw new InvalidOperationException($"{TextureBytes} texture bytes of {TotalBytes} snapshot bytes.");
        }
        if (WorldBytes > 16777216) {
            throw new InvalidOperationException($"{WorldBytes} deflated world bytes.");
        }
        if (PartsCount != GetPartsCount(WorldBytes, TextureBytes)) {
            throw new InvalidOperationException($"{PartsCount} snapshot parts for {TotalBytes} bytes ({TextureBytes} of texture).");
        }
    }

    public override void Reset() {
        TotalBytes = 0;
        InflatedBytes = 0;
        PartsCount = 0;
        TextureBytes = 0;
    }
}
