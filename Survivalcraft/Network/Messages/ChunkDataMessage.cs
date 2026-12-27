using System;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 34, Area = NetArea.Terrain, Delivery = DeliveryMode.Reliable, Direction = NetDirection.ServerToClient, MaxSize = 65000, IsBulk = true)]
public sealed class ChunkDataMessage : Message {
    public const int MaxChunkCoordinate = 65536;

    public const int MaxPartPayloadBytes = 61440;

    public const int MaxTotalPayloadBytes = 6144000;

    public Point2 Coords;

    public int Stamp;

    public int PartIndex;

    public int PartsCount;

    public int TotalPayloadBytes;

    public byte[] Data;

    public int DataOffset;

    public int DataCount;

    public static int GetPartsCount(int totalBytes) {
        return (totalBytes + 61440 - 1) / 61440;
    }

    public static int GetPartSize(int totalBytes, int partIndex) {
        int num = GetPartsCount(totalBytes) - 1;
        if (partIndex >= num) {
            return totalBytes - num * 61440;
        }
        return 61440;
    }

    public override void Write(Writer writer) {
        if (Math.Abs((long)Coords.X) > 65536 || Math.Abs((long)Coords.Y) > 65536) {
            throw new ArgumentException($"Chunk coordinates {Coords} out of range.");
        }
        if (Stamp < 0) {
            throw new ArgumentException("Negative stamp.");
        }
        if (TotalPayloadBytes < 1 || TotalPayloadBytes > 6144000) {
            throw new ArgumentException($"Chunk payload of {TotalPayloadBytes} bytes outside 1..{6144000}.");
        }
        if (PartsCount != GetPartsCount(TotalPayloadBytes) || PartIndex < 0 || PartIndex >= PartsCount) {
            throw new ArgumentException($"Chunk part {PartIndex} of {PartsCount} does not fit a payload of {TotalPayloadBytes} bytes.");
        }
        if (Data == null || DataCount != GetPartSize(TotalPayloadBytes, PartIndex) || DataOffset < 0 || DataOffset > Data.Length - DataCount) {
            throw new ArgumentException($"Chunk part {PartIndex} has {DataCount} bytes, expected {GetPartSize(TotalPayloadBytes, PartIndex)}.");
        }
        NetSerialization.WritePoint2(writer, Coords);
        writer.WritePackedInt32(Stamp);
        writer.WritePackedInt32(PartIndex);
        writer.WritePackedInt32(PartsCount);
        writer.WritePackedInt32(TotalPayloadBytes);
        writer.WritePackedInt32(DataCount);
        writer.WriteFixedBytes(Data, DataOffset, DataCount);
    }

    public override void Read(Reader reader) {
        Coords = NetSerialization.ReadPoint2(reader, 65536);
        Stamp = reader.ReadPackedInt32(0, int.MaxValue);
        PartIndex = reader.ReadPackedInt32(0, 99);
        PartsCount = reader.ReadPackedInt32(1, 100);
        TotalPayloadBytes = reader.ReadPackedInt32(1, 6144000);
        if (PartsCount != GetPartsCount(TotalPayloadBytes)) {
            throw new InvalidOperationException($"{PartsCount} parts for a payload of {TotalPayloadBytes} bytes.");
        }
        if (PartIndex >= PartsCount) {
            throw new InvalidOperationException($"Part index {PartIndex} of {PartsCount} parts.");
        }
        int partSize = GetPartSize(TotalPayloadBytes, PartIndex);
        int num = reader.ReadPackedInt32(1, 61440);
        if (num != partSize) {
            throw new InvalidOperationException($"Part {PartIndex} has {num} bytes, expected {partSize}.");
        }
        if (reader.Length - reader.Position < num) {
            throw new InvalidOperationException("Part bytes beyond end of data.");
        }
        Data = reader.ReadFixedBytes(num);
        DataOffset = 0;
        DataCount = num;
    }

    public override void Reset() {
        Coords = Point2.Zero;
        Stamp = 0;
        PartIndex = 0;
        PartsCount = 0;
        TotalPayloadBytes = 0;
        Data = null;
        DataOffset = 0;
        DataCount = 0;
    }
}
