using System;
using System.Net;
using System.Net.Sockets;

namespace Game;

public sealed class BandwidthBudget {
    public const int PacketBytes = 1024;

    private const int PacketOverheadBytes = 45;

    private int m_bytesPerSecond;

    private double m_tokens;

    private double m_lastTime;

    private bool m_hasTime;

    public int BytesPerSecond {
        get {
            return m_bytesPerSecond;
        }
        set {
            if (value < 1) {
                throw new ArgumentOutOfRangeException("value");
            }
            m_bytesPerSecond = value;
            m_tokens = Math.Min(m_tokens, Capacity);
        }
    }

    public double Tokens => m_tokens;

    public double Capacity => (double)m_bytesPerSecond * 0.25;

    public BandwidthBudget(int bytesPerSecond) {
        BytesPerSecond = bytesPerSecond;
        m_tokens = Capacity;
    }

    public void Refill(double now) {
        if (m_hasTime) {
            if (!(now > m_lastTime)) {
                goto IL_0046;
            }
            m_tokens = Math.Min(Capacity, m_tokens + (now - m_lastTime) * (double)m_bytesPerSecond);
        }
        m_lastTime = now;
        goto IL_0046;
        IL_0046:
        m_hasTime = true;
    }

    public void Spend(int payloadBytes) {
        if (payloadBytes > 0) {
            m_tokens -= GetWireBytes(payloadBytes);
        }
    }

    public int GetWindow(float rttSeconds) {
        if (rttSeconds <= 0f || float.IsInfinity(rttSeconds) || float.IsNaN(rttSeconds)) {
            rttSeconds = 0f;
        }
        double val = Math.Floor((double)m_bytesPerSecond * ((double)rttSeconds + 0.15) / 1024.0);
        return (int)Math.Max(16.0, Math.Min(256.0, val));
    }

    public static int GetWireBytes(int payloadBytes) {
        if (payloadBytes <= 0) {
            return 0;
        }
        return payloadBytes + GetPackets(payloadBytes) * 45;
    }

    public static int GetPackets(int payloadBytes) {
        if (payloadBytes <= 0) {
            return 0;
        }
        return (payloadBytes + 1024 - 1) / 1024;
    }

    public static int GetDefaultBytesPerSecond(bool isLan) {
        if (!isLan) {
            return 262144;
        }
        return 2097152;
    }

    public static bool IsLanAddress(IPAddress address) {
        if (address == null) {
            return false;
        }
        byte[] addressBytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetworkV6) {
            if (addressBytes.Length != 16) {
                return false;
            }
            bool flag = true;
            for (int i = 0; i < 10; i++)
            {
                if (addressBytes[i] != 0) {
                    flag = false;
                    break;
                }
            }
            if (flag && addressBytes[10] == byte.MaxValue && addressBytes[11] == byte.MaxValue) {
                byte[] array = new byte[4];
                Array.Copy(addressBytes, 12, array, 0, 4);
                return IsLanIPv4(array);
            }
            bool flag2 = addressBytes[15] == 1;
            for (int j = 0; (j < 15) & flag2; j++)
            {
                if (addressBytes[j] != 0) {
                    flag2 = false;
                }
            }
            if (flag2) {
                return true;
            }
            if (addressBytes[0] == 254 && (addressBytes[1] & 0xC0) == 128) {
                return true;
            }
            return (addressBytes[0] & 0xFE) == 252;
        }
        if (addressBytes.Length != 4) {
            return false;
        }
        return IsLanIPv4(addressBytes);
    }

    private static bool IsLanIPv4(byte[] bytes) {
        if (bytes[0] == 127) {
            return true;
        }
        if (bytes[0] == 169 && bytes[1] == 254) {
            return true;
        }
        return LocalAddresses.IsPrivate(new IPAddress(bytes));
    }
}
