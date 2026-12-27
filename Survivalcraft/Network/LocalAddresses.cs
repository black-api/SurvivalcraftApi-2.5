using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Engine;

namespace Game;

public static class LocalAddresses {
    public static IReadOnlyList<IPAddress> Arrange(IEnumerable<IPAddress> addresses) {
        List<IPAddress> list = new List<IPAddress>();
        if (addresses == null) {
            return list;
        }
        int num = default;
        foreach (IPAddress address in addresses) {
            if (address == null || address.AddressFamily != AddressFamily.InterNetwork) {
                continue;
            }
            byte[] addressBytes = address.GetAddressBytes();
            if (addressBytes.Length >= 2 && addressBytes[0] != 127 && (addressBytes[0] != 169 || addressBytes[1] != 254) && !list.Contains(address)) {
                if (IsPrivate(address)) {
                    list.Insert(num, address);
                    num++;
                }
                else {
                    list.Add(address);
                }
            }
        }
        return list;
    }

    public static bool IsPrivate(IPAddress address) {
        byte[] addressBytes = address.GetAddressBytes();
        if (addressBytes.Length != 4) {
            return false;
        }
        if (addressBytes[0] != 10 && (addressBytes[0] != 172 || addressBytes[1] < 16 || addressBytes[1] > 31)) {
            if (addressBytes[0] == 192) {
                return addressBytes[1] == 168;
            }
            return false;
        }
        return true;
    }

    public static bool IsLinkLocal(IPAddress address) {
        byte[] addressBytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork) {
            if (addressBytes.Length >= 2 && addressBytes[0] == 169) {
                return addressBytes[1] == 254;
            }
            return false;
        }
        if (address.AddressFamily == AddressFamily.InterNetworkV6) {
            if (addressBytes.Length >= 2 && addressBytes[0] == 254) {
                return (addressBytes[1] & 0xC0) == 128;
            }
            return false;
        }
        return false;
    }

    public static bool IsUniqueLocal(IPAddress address) {
        byte[] addressBytes = address.GetAddressBytes();
        if (addressBytes.Length == 16) {
            return (addressBytes[0] & 0xFE) == 252;
        }
        return false;
    }

    public static bool IsLocalNetwork(IPAddress address) {
        if (address != null) {
            if (address.AddressFamily == AddressFamily.InterNetwork) {
                if (!IsPrivate(address)) {
                    return IsLinkLocal(address);
                }
            }
            else if (!IsUniqueLocal(address) && (!IsLinkLocal(address) || address.ScopeId == 0L)) {
                goto IL_0047;
            }
            return true;
        }
        goto IL_0047;
        IL_0047:
        return false;
    }

    public static bool IsOnSubnet(IPAddress address, LocalSubnet subnet) {
        if (address == null || subnet?.Address == null) {
            return false;
        }
        if (IsLinkLocal(subnet.Address)) {
            return false;
        }
        byte[] addressBytes = address.GetAddressBytes();
        byte[] addressBytes2 = subnet.Address.GetAddressBytes();
        if (addressBytes.Length != addressBytes2.Length || subnet.PrefixLength <= 0 || subnet.PrefixLength > addressBytes.Length * 8) {
            return false;
        }
        int num = subnet.PrefixLength / 8;
        int num2 = subnet.PrefixLength % 8;
        for (int i = 0; i < num; i++)
        {
            if (addressBytes[i] != addressBytes2[i]) {
                return false;
            }
        }
        if (num2 > 0) {
            int num3 = 255 << 8 - num2;
            if ((addressBytes[num] & num3) != (addressBytes2[num] & num3)) {
                return false;
            }
        }
        return true;
    }

    public static IReadOnlyList<IPAddress> GetIPv4Addresses() {
        List<IPAddress> list = new List<IPAddress>();
        try {
            NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
            foreach (NetworkInterface networkInterface in allNetworkInterfaces) {
                if (networkInterface.OperationalStatus != OperationalStatus.Up || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback) {
                    continue;
                }
                foreach (UnicastIPAddressInformation unicastAddress in networkInterface.GetIPProperties().UnicastAddresses) {
                    list.Add(unicastAddress.Address);
                }
            }
        }
        catch (Exception ex) {
            Log.Warning("Cannot list local addresses: {0} (Net/Session)", ex.Message);
        }
        return Arrange(list);
    }

    public static IReadOnlyList<LocalSubnet> GetSubnets() {
        List<LocalSubnet> list = new List<LocalSubnet>();
        try {
            NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
            foreach (NetworkInterface networkInterface in allNetworkInterfaces) {
                if (networkInterface.OperationalStatus != OperationalStatus.Up || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback) {
                    continue;
                }
                foreach (UnicastIPAddressInformation unicastAddress in networkInterface.GetIPProperties().UnicastAddresses) {
                    int num;
                    try {
                        int prefixLength;
                        if (unicastAddress.Address.AddressFamily != AddressFamily.InterNetwork) {
                            prefixLength = unicastAddress.PrefixLength;
                            goto IL_008d;
                        }
                        if (unicastAddress.IPv4Mask == null) {
                            continue;
                        }
                        prefixLength = GetPrefixLength(unicastAddress.IPv4Mask);
                        goto IL_008d;
                        IL_008d:
                        num = prefixLength;
                        goto IL_009c;
                    }
                    catch (Exception) {
                    }
                    continue;
                    IL_009c:
                    if (num > 0) {
                        list.Add(new LocalSubnet(unicastAddress.Address, num));
                    }
                }
            }
        }
        catch (Exception ex2) {
            Log.Warning("Cannot list local subnets: {0} (Net/Session)", ex2.Message);
        }
        return list;
    }

    public static int GetPrefixLength(IPAddress mask) {
        if (mask == null || mask.AddressFamily != AddressFamily.InterNetwork) {
            return 0;
        }
        byte[] addressBytes = mask.GetAddressBytes();
        int num = 0;
        foreach (byte b in addressBytes) {
            int num2 = 7;
            while (num2 >= 0 && (b & (1 << num2)) != 0) {
                num++;
                num2--;
            }
        }
        return num;
    }

    public static IPAddress GetIPv4BroadcastAddress(IPAddress address, int prefixLength) {
        if (address == null || address.AddressFamily != AddressFamily.InterNetwork || prefixLength <= 0 || prefixLength >= 31) {
            return null;
        }
        byte[] addressBytes = address.GetAddressBytes();
        for (int i = 0; i < addressBytes.Length; i++) {
            int hostBits = prefixLength - i * 8;
            if (hostBits < 8) {
                addressBytes[i] |= (byte)(255 >> Math.Max(hostBits, 0));
            }
        }
        return new IPAddress(addressBytes);
    }

    public static IReadOnlyList<IPAddress> GetIPv4BroadcastAddresses() {
        List<IPAddress> list = new List<IPAddress>();
        foreach (LocalSubnet subnet in GetSubnets()) {
            if (subnet == null) {
                continue;
            }
            IPAddress broadcast = GetIPv4BroadcastAddress(subnet.Address, subnet.PrefixLength);
            if (broadcast != null && broadcast.GetAddressBytes()[0] != 127 && !list.Contains(broadcast)) {
                list.Add(broadcast);
            }
        }
        return list;
    }

    internal static bool IsLocalEndpoint(IPEndPoint endpoint) {
        if (endpoint != null && endpoint.Port > 0) {
            return IsLocalNetwork(endpoint.Address);
        }
        return false;
    }
}
