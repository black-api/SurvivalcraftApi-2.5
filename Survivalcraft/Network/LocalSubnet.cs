using System.Net;

namespace Game;

public sealed class LocalSubnet {
    public IPAddress Address { get; set; }

    public int PrefixLength { get; set; }

    public LocalSubnet(IPAddress address, int prefixLength) {
        Address = address;
        PrefixLength = prefixLength;
    }

    public override string ToString() {
        string text = Address?.ToString();
        string text2 = PrefixLength.ToString();
        return text + "/" + text2;
    }
}
