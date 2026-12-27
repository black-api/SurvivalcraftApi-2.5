using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Game;

public sealed class ServerAddress {
    public IPAddress Address { get; private set; }

    public int Port { get; private set; }

    public IPEndPoint EndPoint => new IPEndPoint(Address, Port);

    public ServerAddress(IPAddress address, int port) {
        if (address == null) {
            throw new ArgumentNullException("address");
        }
        if (port < 1 || port > 65535) {
            throw new ArgumentOutOfRangeException("port");
        }
        Address = address;
        Port = port;
    }

    public ServerAddress(IPEndPoint endPoint)
        : this(endPoint.Address, endPoint.Port) {
    }

    public override string ToString() {
        string text = Port.ToString(CultureInfo.InvariantCulture);
        if (Address.AddressFamily != AddressFamily.InterNetworkV6) {
            return Address?.ToString() + ":" + text;
        }
        return "[" + Address?.ToString() + "]:" + text;
    }

    public override bool Equals(object obj) {
        if (obj is ServerAddress serverAddress && serverAddress.Port == Port) {
            return serverAddress.Address.Equals(Address);
        }
        return false;
    }

    public override int GetHashCode() {
        return Address.GetHashCode() ^ Port;
    }

    public static bool TryParse(string text, out ServerAddress result) {
        result = null;
        if (string.IsNullOrWhiteSpace(text)) {
            return false;
        }
        text = text.Trim();
        if (text.Length > 128) {
            return false;
        }
        int port = 40200;
        IPAddress address;
        if (text[0] == '[') {
            int num = text.IndexOf(']');
            if (num < 0 || !TryParseIPv6(text.Substring(1, num - 1), out address)) {
                return false;
            }
            if (num + 1 < text.Length && (text[num + 1] != ':' || !TryParsePort(text.Substring(num + 2), out port))) {
                return false;
            }
        }
        else if (CountOf(text, ':') > 1) {
            if (!TryParseIPv6(text, out address)) {
                return false;
            }
        }
        else {
            int num2 = text.IndexOf(':');
            if (num2 >= 0) {
                if (!TryParsePort(text.Substring(num2 + 1), out port)) {
                    return false;
                }
                text = text.Substring(0, num2);
            }
            if (!TryParseIPv4(text, out address)) {
                return false;
            }
        }
        result = new ServerAddress(address, port);
        return true;
    }

    private static bool TryParseIPv4(string text, out IPAddress address) {
        address = null;
        string[] array = text.Split('.');
        if (array.Length != 4) {
            return false;
        }
        byte[] array2 = new byte[4];
        for (int i = 0; i < 4; i++)
        {
            string text2 = array[i];
            int length = text2.Length;
            if (length < 1 || length > 3) {
                return false;
            }
            int num = 0;
            string text3 = text2;
            foreach (char c in text3) {
                if (c < '0' || c > '9') {
                    return false;
                }
                num = num * 10 + (c - 48);
            }
            if (num > 255) {
                return false;
            }
            array2[i] = (byte)num;
        }
        address = new IPAddress(array2);
        return true;
    }

    private static bool TryParseIPv6(string text, out IPAddress address) {
        address = null;
        if (!text.Contains(':')) {
            return false;
        }
        bool flag = false;
        foreach (char c in text) {
            if (c == '%') {
                flag = true;
            }
            else if ((!flag || (uint)((c | 0x20) - 97) > 25u) && (c < '0' || c > '9') && (c < 'a' || c > 'f') && (c < 'A' || c > 'F') && c != ':' && c != '.') {
                return false;
            }
        }
        if (IPAddress.TryParse(text, out IPAddress address2) && address2.AddressFamily == AddressFamily.InterNetworkV6) {
            address = address2;
            return true;
        }
        return false;
    }

    private static bool TryParsePort(string text, out int port) {
        port = 0;
        int length = text.Length;
        if (length < 1 || length > 5) {
            return false;
        }
        foreach (char c in text) {
            if (c < '0' || c > '9') {
                return false;
            }
            port = port * 10 + (c - 48);
        }
        if (port >= 1) {
            return port <= 65535;
        }
        return false;
    }

    private static int CountOf(string text, char value) {
        int num = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == value) {
                num++;
            }
        }
        return num;
    }
}
