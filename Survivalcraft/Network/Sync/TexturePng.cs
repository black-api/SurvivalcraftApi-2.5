namespace Game;

public static class TexturePng {
    private static readonly byte[] Signature = new byte[8] { 137, 80, 78, 71, 13, 10, 26, 10 };

    private const int IhdrLength = 13;

    private const int HeaderBytes = 33;

    private const int MaxBytes = 4718592;

    private const uint MaxDimension = 1024u;

    public static string Check(byte[] bytes) {
        if (bytes == null || bytes.Length == 0) {
            return "No texture bytes.";
        }
        if (bytes.Length > 4718592) {
            return $"Texture of {bytes.Length} bytes is larger than {4718592}.";
        }
        if (bytes.Length < 33) {
            return $"Texture of {bytes.Length} bytes is shorter than a PNG header.";
        }
        for (int i = 0; i < Signature.Length; i++) {
            if (bytes[i] != Signature[i]) {
                return "Texture is not a PNG.";
            }
        }
        if (ReadUInt32(bytes, 8) != 13 || bytes[12] != 73 || bytes[13] != 72 || bytes[14] != 68 || bytes[15] != 82) {
            return "Texture PNG does not start with IHDR.";
        }
        uint num = ReadUInt32(bytes, 16);
        uint num2 = ReadUInt32(bytes, 20);
        if (!IsValidSize(num) || !IsValidSize(num2)) {
            return $"Texture PNG of {num}x{num2} pixels is not a power of two of at most {1024u}.";
        }
        int num3 = Signature.Length;
        bool flag;
        do {
            if (bytes.Length - num3 < 12) {
                return "Texture PNG has a truncated chunk or no IEND.";
            }
            uint num4 = ReadUInt32(bytes, num3);
            if ((uint)(bytes.Length - num3 - 12) < num4) {
                return $"Texture PNG chunk of {num4} bytes runs past the end.";
            }
            flag = bytes[num3 + 4] == 73 && bytes[num3 + 5] == 69 && bytes[num3 + 6] == 78 && bytes[num3 + 7] == 68;
            num3 += (int)(num4 + 12);
        }
        while (!flag);
        if (num3 == bytes.Length) {
            return null;
        }
        return "Texture PNG has bytes after IEND.";
    }

    public static bool IsValidSize(uint size) {
        if (size != 0 && size <= 1024) {
            return (size & (size - 1)) == 0;
        }
        return false;
    }

    public static uint ReadUInt32(byte[] bytes, int offset) {
        return (uint)((bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3]);
    }
}
