using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using Comms;
using Engine;

namespace Game;

public static class ChunkPayload {
    public const int MaxCellDataCount = 4096;

    public const int MaxPayloadBytes = 6144000;

    public static byte[] Build(int[] cells, int[] shafts, IReadOnlyList<CellDataEntry> cellData, byte[] rawScratch, byte[] compressedScratch) {
        int num = cellData?.Count ?? 0;
        if (num > 4096) {
            throw new ArgumentException($"{num} cell data entries, at most {4096}.");
        }
        int num2 = ChunkCodec.Encode(cells, shafts, rawScratch, compressedScratch);
        Writer writer = new Writer();
        writer.WritePackedInt32(num2);
        writer.WriteFixedBytes(compressedScratch, 0, num2);
        writer.WritePackedInt32(num);
        for (int i = 0; i < num; i++)
        {
            cellData[i].Write(writer);
        }
        byte[] bytes = writer.GetBytes();
        if (bytes.Length > 6144000) {
            throw new InvalidOperationException($"Chunk payload of {bytes.Length} bytes, at most {6144000}.");
        }
        return bytes;
    }

    internal static CellDataEntry[] Decode(byte[] payload, Point2 coords, byte[] rawBuffer, int[] cells, int[] shafts, bool[] knownContents, out int invalidCount) {
        if (payload == null) {
            throw new ArgumentNullException("payload");
        }
        try {
            Reader reader = new Reader(payload);
            int num = reader.ReadPackedInt32(1, Math.Min(payload.Length, 296224));
            if (reader.Length - reader.Position < num) {
                throw new InvalidOperationException("Codec bytes beyond the payload.");
            }
            ChunkCodec.Decode(payload, reader.Position, num, rawBuffer, cells, shafts, knownContents, out invalidCount);
            reader.Position += num;
            int num2 = reader.ReadPackedInt32(0, 4096);
            CellDataEntry[] array = new CellDataEntry[num2];
            for (int i = 0; i < num2; i++)
            {
                CellDataEntry cellDataEntry = CellDataEntry.Read(reader);
                if (cellDataEntry.Point.X >> 4 != coords.X || cellDataEntry.Point.Z >> 4 != coords.Y) {
                    throw new InvalidOperationException($"Cell data at {cellDataEntry.Point} outside chunk {coords}.");
                }
                array[i] = cellDataEntry;
            }
            if (reader.Position != reader.Length) {
                throw new InvalidOperationException($"{reader.Length - reader.Position} bytes after the cell data.");
            }
            return array;
        }
        catch (Exception ex) {
            if (ex is InvalidOperationException) {
                throw;
            }
            throw new InvalidOperationException(ex.GetType().Name + ": " + ex.Message, ex);
        }
    }

    public static void Decode(byte[] payload, int[] cells, int[] shafts, List<CellDataEntry> cellData, out int invalidCount) {
        byte[] array = ArrayPool<byte>.Shared.Rent(262401);
        try {
            Decode(payload, array, cells, shafts, ChunkCodec.GetKnownContents(), cellData, out invalidCount);
        }
        finally {
            ArrayPool<byte>.Shared.Return(array);
        }
    }

    internal static void Decode(byte[] payload, byte[] rawBuffer, int[] cells, int[] shafts, bool[] knownContents, List<CellDataEntry> cellData, out int invalidCount) {
        if (payload == null) {
            throw new ArgumentNullException("payload");
        }
        if (payload.Length > 6144000) {
            throw new InvalidDataException($"Chunk payload size {payload.Length} exceeds max {6144000}.");
        }
        Reader reader = new Reader(payload);
        int num = reader.ReadPackedInt32(1, Math.Min(payload.Length, 296224));
        if (num > reader.Length - reader.Position) {
            throw new InvalidDataException("Incomplete compressed chunk.");
        }
        ChunkCodec.Decode(payload, reader.Position, num, rawBuffer, cells, shafts, knownContents, out invalidCount);
        reader.Position += num;
        int num2 = reader.ReadPackedInt32(0, 4096);
        if (cellData != null) {
            cellData.Clear();
            for (int i = 0; i < num2; i++)
            {
                cellData.Add(CellDataEntry.Read(reader));
            }
        }
        else {
            for (int j = 0; j < num2; j++)
            {
                CellDataEntry.Read(reader);
            }
        }
        if (reader.Position != reader.Length) {
            throw new InvalidDataException("Unexpected trailing data in ChunkPayload.");
        }
    }
}
