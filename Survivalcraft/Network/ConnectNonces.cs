using System;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Comms;

namespace Game;

public sealed class ConnectNonces {
    public const int NonceSize = 16;

    public const int KeySize = 32;

    private readonly byte[] m_nonceKey;

    public ConnectNonces()
        : this(Crypto.RandomBytes(32)) {
    }

    public ConnectNonces(byte[] key) {
        if (key == null) {
            throw new ArgumentNullException("nonceKey");
        }
        if (key.Length == 0) {
            throw new ArgumentException("Nonce key is empty.", "nonceKey");
        }
        m_nonceKey = (byte[])key.Clone();
    }

    public static byte[] ComputePasswordProof(byte[] nonce, Guid instanceId, string password) {
        ArgumentNullException.ThrowIfNull(nonce, "connectNonce");
        if (nonce.Length != 16) {
            throw new ArgumentException("Connect nonce must be 16 bytes.", "connectNonce");
        }
        if (string.IsNullOrEmpty(password)) {
            return Array.Empty<byte>();
        }
        byte[] bytes = Encoding.UTF8.GetBytes(password);
        byte[] array = new byte[32 + bytes.Length];
        nonce.CopyTo(array, 0);
        instanceId.TryWriteBytes(array.AsSpan(16, 16));
        bytes.CopyTo(array, 32);
        try {
            return SHA256.HashData(array);
        }
        finally {
            CryptographicOperations.ZeroMemory(array);
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    public byte[] Issue(IPAddress address) {
        return Issue(Comm.GetTime(), address);
    }

    public byte[] Issue(double time, IPAddress address) {
        return Compute(GetAddressBytes(address), GetMinute(time));
    }

    public bool IsValid(byte[] nonce, IPAddress address) {
        return IsValid(Comm.GetTime(), nonce, address);
    }

    public bool IsValid(double time, byte[] nonce, IPAddress address) {
        if (nonce == null || nonce.Length != 16) {
            return false;
        }
        byte[] addressBytes = GetAddressBytes(address);
        long minute = GetMinute(time);
        if (!Crypto.FixedTimeEquals(nonce, Compute(addressBytes, minute))) {
            return Crypto.FixedTimeEquals(nonce, Compute(addressBytes, minute - 1));
        }
        return true;
    }

    private static long GetMinute(double time) {
        if (!double.IsFinite(time)) {
            throw new ArgumentOutOfRangeException("time");
        }
        return (long)Math.Floor(time / 60.0);
    }

    internal static byte[] GetAddressBytes(IPAddress address) {
        ArgumentNullException.ThrowIfNull(address, "address");
        byte[] addressBytes = address.GetAddressBytes();
        if (addressBytes.Length == 16 && IsIPv4Mapped(addressBytes)) {
            byte[] array = new byte[4];
            Array.Copy(addressBytes, 12, array, 0, 4);
            return array;
        }
        return addressBytes;
    }

    private static bool IsIPv4Mapped(byte[] bytes) {
        if (bytes[0] != 0) {
            return false;
        }
        for (int i = 1; i < 10; i++)
        {
            if (bytes[i] != 0) {
                return false;
            }
        }
        if (bytes[10] == byte.MaxValue) {
            return bytes[11] == byte.MaxValue;
        }
        return false;
    }

    private byte[] Compute(byte[] addrBytes, long minute) {
        byte[] array = new byte[addrBytes.Length + 8];
        Array.Copy(addrBytes, array, addrBytes.Length);
        for (int i = 0; i < 8; i++)
        {
            array[addrBytes.Length + i] = (byte)(minute >> i * 8);
        }
        byte[] sourceArray = Crypto.HmacSha256(m_nonceKey, array);
        byte[] array2 = new byte[16];
        Array.Copy(sourceArray, array2, 16);
        return array2;
    }
}
