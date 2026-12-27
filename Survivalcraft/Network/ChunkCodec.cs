using System;
using System.Buffers;
using System.IO;
using System.IO.Compression;

namespace Game;

public static class ChunkCodec {
    public const int MaxRawSize = 262400;

    public const int MaxEncodedSize = 296224;

    public const int RawBufferSize = 262401;

    public const int MaxRunLength = 271;

    private static readonly object m_contentsLock = new();
    private static volatile bool[] m_knownContents;

    // A mod can be remapped to a different block ID when another world is loaded.
    internal static void InvalidateKnownContents() {
        lock (m_contentsLock) {
            m_knownContents = null;
        }
    }

    public static int Encode(int[] cells, int[] shafts, byte[] rawScratch, byte[] compressedScratch) {
        if (cells == null || cells.Length < 65536) {
            throw new ArgumentException("cells");
        }
        if (shafts == null || shafts.Length < 256) {
            throw new ArgumentException("shafts");
        }
        if (rawScratch == null || rawScratch.Length < 262400) {
            throw new ArgumentException("rawBuffer");
        }
        if (compressedScratch == null) {
            throw new ArgumentNullException("output");
        }
        int num = 0;
        for (int i = 0; i < 16; i++)
        {
            for (int j = 0; j < 16; j++)
            {
                int value = shafts[i + j * 16];
                rawScratch[num++] = (byte)((Terrain.ExtractTemperature(value) << 4) | Terrain.ExtractHumidity(value));
            }
        }
        int num2 = 0;
        int num3 = -1;
        for (int k = 0; k < 256; k++)
        {
            for (int l = 0; l < 16; l++)
            {
                for (int m = 0; m < 16; m++)
                {
                    int num4 = Terrain.ReplaceLight(cells[TerrainChunk.CalculateCellIndex(m, k, l)], 0);
                    if (num2 == 0) {
                        num3 = num4;
                        num2 = 1;
                        continue;
                    }
                    if (num4 != num3) {
                        num = WriteRleValue(rawScratch, num, num3, num2);
                        num3 = num4;
                        num2 = 1;
                        continue;
                    }
                    num2++;
                    if (num2 == 271) {
                        num = WriteRleValue(rawScratch, num, num3, num2);
                        num2 = 0;
                    }
                }
            }
        }
        if (num2 > 0) {
            num = WriteRleValue(rawScratch, num, num3, num2);
        }
        MemoryStream memoryStream = new MemoryStream(rawScratch, 0, num);
        MemoryStream memoryStream2 = new MemoryStream(compressedScratch);
        using (DeflateStream destination = new DeflateStream(memoryStream2, CompressionLevel.Fastest, leaveOpen: true)) {
            memoryStream.CopyTo(destination);
        }
        return (int)memoryStream2.Position;
    }

    public static void Decode(byte[] payload, int offset, int length, byte[] rawBuffer, int[] cells, int[] shafts, bool[] knownContents, out int unknownContentsCount) {
        if (payload == null) {
            throw new ArgumentNullException("payload");
        }
        if ((offset | length) < 0 || payload.Length < offset || payload.Length - offset < length) {
            throw new ArgumentOutOfRangeException("length");
        }
        if (rawBuffer == null || rawBuffer.Length < 262401) {
            throw new ArgumentException("rawBuffer");
        }
        if (cells == null || cells.Length < 65536) {
            throw new ArgumentException("cells");
        }
        if (shafts == null || shafts.Length < 256) {
            throw new ArgumentException("shafts");
        }
        unknownContentsCount = 0;
        int num;
        try {
            MemoryStream stream = new MemoryStream(payload, offset, length, writable: false);
            MemoryStream memoryStream = new MemoryStream(rawBuffer, 0, 262401, writable: true);
            using (DeflateStream deflateStream = new DeflateStream(stream, CompressionMode.Decompress)) {
                deflateStream.CopyTo(memoryStream);
            }
            num = (int)memoryStream.Position;
        }
        catch (Exception ex) {
            throw new InvalidOperationException("Corrupt chunk data: " + ex.Message, ex);
        }
        if (num > 262400) {
            throw new InvalidOperationException("Corrupt chunk data: inflated size above " + 262400 + " bytes.");
        }
        if (num < 256) {
            throw new InvalidOperationException("Corrupt chunk data: shafts truncated.");
        }
        int num2 = 0;
        for (int i = 0; i < 16; i++)
        {
            for (int j = 0; j < 16; j++)
            {
                byte b = rawBuffer[num2++];
                int num3 = Terrain.ReplaceTemperature(Terrain.ReplaceHumidity(0, b & 0xF), b >> 4);
                shafts[i + j * 16] = num3;
            }
        }
        int num4 = 0;
        while (num2 < num) {
            if (num2 + 4 > num) {
                throw new InvalidOperationException("Corrupt chunk data: incomplete record.");
            }
            int value = rawBuffer[num2] | (rawBuffer[num2 + 1] << 8) | (rawBuffer[num2 + 2] << 16) | (rawBuffer[num2 + 3] << 24);
            int num5 = Terrain.ExtractLight(value);
            int num6 = Terrain.ReplaceLight(value, 0);
            if (num5 >= 15) {
                if (num2 + 5 > num) {
                    throw new InvalidOperationException("Corrupt chunk data: incomplete record.");
                }
                num5 = rawBuffer[num2 + 4] + 16;
                num2 += 5;
            }
            else {
                num5++;
                num2 += 4;
            }
            if (65536 - num4 < num5) {
                throw new InvalidOperationException("Corrupt chunk data: run past the last cell.");
            }
            if (knownContents != null) {
                int num7 = num6 & 0x3FF;
                if (num7 >= knownContents.Length || !knownContents[num7]) {
                    num6 = 0;
                    unknownContentsCount += num5;
                }
            }
            if (num5 > 0) {
                do {
                    cells[TerrainChunk.CalculateCellIndex(num4 & 0xF, num4 >> 8, (num4 >> 4) & 0xF)] = num6;
                    num4++;
                    num5--;
                }
                while (num5 != 0);
            }
            if (num4 == 65536 && num2 < num) {
                throw new InvalidOperationException("Corrupt chunk data: data after the last cell.");
            }
        }
        if (num4 != 65536) {
            throw new InvalidOperationException("Corrupt chunk data: " + num4 + " cells.");
        }
    }

    public static bool[] GetKnownContents() {
        bool[] array = m_knownContents;
        if (array != null) {
            return array;
        }
        lock (m_contentsLock) {
            if (m_knownContents != null) {
                return m_knownContents;
            }
            Block[] blocks = BlocksManager.Blocks;
            if (blocks == null) {
                throw new InvalidOperationException("BlocksManager is not initialized.");
            }
            array = new bool[blocks.Length];
            for (int i = 0; i < blocks.Length; i++) {
                Block block = blocks[i];
                array[i] = block != null && block.BlockIndex == i;
            }
            m_knownContents = array;
            return array;
        }
    }

    private static int WriteRleValue(byte[] buffer, int i, int value, int count) {
        int num;
        if (count < 16) {
            num = Terrain.ReplaceLight(value, count - 1);
        }
        else {
            if (count > 271) {
                throw new InvalidOperationException("Count too large.");
            }
            num = Terrain.ReplaceLight(value, 15);
        }
        buffer[i] = (byte)num;
        buffer[i + 1] = (byte)(num >> 8);
        buffer[i + 2] = (byte)(num >> 16);
        buffer[i + 3] = (byte)(num >> 24);
        if (count >= 16) {
            buffer[i + 4] = (byte)(count - 16);
            return i + 5;
        }
        return i + 4;
    }

    public static void Decode(byte[] encoded, int encodedLength, int[] cells, int[] shafts, out int invalidCount) {
        byte[] array = ArrayPool<byte>.Shared.Rent(262401);
        try {
            Decode(encoded, 0, encodedLength, array, cells, shafts, GetKnownContents(), out invalidCount);
        }
        finally {
            ArrayPool<byte>.Shared.Return(array);
        }
    }

    public static byte[] Encode(ReadOnlySpan<int> cells, ReadOnlySpan<int> shafts) {
        if (cells.Length != 65536 || shafts.Length != 256) {
            throw new ArgumentException("Invalid chunk dimensions.");
        }
        int[] array = ArrayPool<int>.Shared.Rent(65536);
        int[] array2 = ArrayPool<int>.Shared.Rent(256);
        byte[] array3 = ArrayPool<byte>.Shared.Rent(262401);
        byte[] array4 = ArrayPool<byte>.Shared.Rent(296224);
        try {
            cells.CopyTo(array);
            shafts.CopyTo(array2);
            int length = Encode(array, array2, array3, array4);
            return array4.AsSpan(0, length).ToArray();
        }
        finally {
            ArrayPool<int>.Shared.Return(array);
            ArrayPool<int>.Shared.Return(array2);
            ArrayPool<byte>.Shared.Return(array3);
            ArrayPool<byte>.Shared.Return(array4);
        }
    }

    public static void Decode(byte[] encoded, Span<int> cells, Span<int> shafts, Func<int, bool> knownContents = null) {
        if (encoded == null || encoded.Length > 296224 || cells.Length != 65536 || shafts.Length != 256) {
            throw new InvalidDataException("Invalid chunk dimensions.");
        }
        int[] array = ArrayPool<int>.Shared.Rent(65536);
        int[] array2 = ArrayPool<int>.Shared.Rent(256);
        byte[] array3 = ArrayPool<byte>.Shared.Rent(262401);
        try {
            try {
                Decode(encoded, 0, encoded.Length, array3, array, array2, null, out var _);
            }
            catch (InvalidOperationException ex) {
                throw new InvalidDataException(ex.Message, ex);
            }
            if (knownContents != null) {
                int num = 256;
                int num2;
                for (int i = 0; i < 65536; i += num2)
                {
                    int value = array[TerrainChunk.CalculateCellIndex(i & 0xF, i >> 8, (i >> 4) & 0xF)];
                    if (!knownContents(Terrain.ExtractContents(value))) {
                        throw new InvalidDataException("Invalid chunk run.");
                    }
                    num2 = ((array3[num + 1] >> 2) & 0xF) + 1;
                    num += 4;
                    if (num2 == 16) {
                        num2 += array3[num++];
                    }
                }
            }
            array.AsSpan(0, 65536).CopyTo(cells);
            array2.AsSpan(0, 256).CopyTo(shafts);
        }
        finally {
            ArrayPool<int>.Shared.Return(array);
            ArrayPool<int>.Shared.Return(array2);
            ArrayPool<byte>.Shared.Return(array3);
        }
    }
}
