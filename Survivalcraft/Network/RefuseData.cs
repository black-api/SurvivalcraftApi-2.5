using System;
using Comms;

namespace Game;

public sealed class RefuseData {
    public static readonly byte[] Magic = PayloadMagic.Make("SCRF");

    public const int MaxDetailLength = 200;

    public RefuseReason Reason;

    public string Detail = string.Empty;

    public int RetryAfter;

    public byte[] Write() {
        Writer writer = new Writer();
        writer.WriteFixedBytes(Magic);
        writer.WriteByte((byte)Reason);
        NetSerialization.WriteString(writer, PayloadMagic.Sanitize(Detail, 200), 200);
        writer.WritePackedInt32(Math.Max(0, RetryAfter));
        return writer.GetBytes();
    }

    public static RefuseData Read(byte[] data) {
        if (data == null) {
            throw new ArgumentNullException("data");
        }
        Reader reader = new Reader(data);
        PayloadMagic.Expect(reader, Magic, "refusal");
        return new RefuseData {
            Reason = (RefuseReason)reader.ReadByte(),
            Detail = NetSerialization.ReadString(reader, 200),
            RetryAfter = reader.ReadPackedInt32(0, int.MaxValue)
        };
    }
}
