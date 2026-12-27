using System;
using Comms;

namespace Game;

public sealed class DiscoveryQuery {
    public int InfoVersion = 1;

    public bool IsLanQuery;

    public double AskTime;

    public byte[] Write() {
        Writer writer = new Writer();
        writer.WriteFixedBytes(PayloadMagic.Make("SCDQ"));
        writer.WriteByte((byte)InfoVersion);
        writer.WriteByte(IsLanQuery ? ((byte)1) : ((byte)0));
        writer.WriteDouble(AskTime);
        return writer.GetBytes();
    }

    public static bool TryRead(byte[] data, out DiscoveryQuery query) {
        query = null;
        bool result = default;
        try {
            if (data != null && data.Length >= 14 && ((ReadOnlySpan<byte>)data.AsSpan()).StartsWith("SCDQ"u8) && data[4] != 0) {
                double num = new Reader(data) {
                    Position = 6
                }.ReadDouble();
                if (double.IsFinite(num)) {
                    query = new DiscoveryQuery {
                        InfoVersion = data[4],
                        IsLanQuery = ((byte)(data[5] & 1) != 0),
                        AskTime = num
                    };
                    result = true;
                    return result;
                }
            }
        }
        catch (Exception) {
            query = null;
        }
        return result;
    }
}
