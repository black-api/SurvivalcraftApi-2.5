using System;
using System.Security.Cryptography;

namespace Game;

public static class Crypto {
    public const int Sha256Size = 32;

    public static byte[] Sha256(byte[] data) {
        if (data == null) {
            throw new ArgumentNullException("data");
        }
        return SHA256.HashData(data);
    }

    public static byte[] HmacSha256(byte[] key, byte[] data) {
        if (key == null) {
            throw new ArgumentNullException("key");
        }
        if (key.Length == 0) {
            throw new ArgumentException("HMAC key is empty.", "key");
        }
        if (data == null) {
            throw new ArgumentNullException("data");
        }
        return HMACSHA256.HashData(key, data);
    }

    public static byte[] RandomBytes(int length) {
        if (length < 0) {
            throw new ArgumentOutOfRangeException("count");
        }
        byte[] array = new byte[length];
        if (length > 0) {
            PlatformRandomBytes(array);
        }
        return array;
    }

    private static void PlatformRandomBytes(byte[] bytes) {
        RandomNumberGenerator.Fill(bytes);
    }

    private static byte[] PlatformSha256(byte[] data) {
        using SHA256 sHA = SHA256.Create();
        return sHA.ComputeHash(data);
    }

    private static byte[] PlatformHmacSha256(byte[] key, byte[] data) {
        using HMACSHA256 hMACSHA = new HMACSHA256(key);
        return hMACSHA.ComputeHash(data);
    }

    public static bool FixedTimeEquals(byte[] a, byte[] b) {
        if (a == null) {
            throw new ArgumentNullException("a");
        }
        if (b == null) {
            throw new ArgumentNullException("b");
        }
        if (a.Length != b.Length) {
            return false;
        }
        int num = 0;
        for (int i = 0; i < a.Length; i++)
        {
            num |= a[i] ^ b[i];
        }
        return num == 0;
    }
}
