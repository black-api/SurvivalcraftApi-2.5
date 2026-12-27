using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using Comms;

namespace Game;

internal static class InternetPayload {
    public static Writer Begin(string magic) {
        var writer = new Writer();
        writer.WriteFixedBytes(PayloadMagic.Make(magic));
        writer.WriteByte(1);
        return writer;
    }

    public static bool TryRead<T>(byte[] data, string magic, Func<Reader, T> decode, out T result) where T : class {
        result = null;
        if (data == null || data.Length < 5)
            return false;
        try {
            var reader = new Reader(data);
            if (!PayloadMagic.Read(reader, PayloadMagic.Make(magic)) || reader.ReadByte() != 1)
                return false;
            T value = decode(reader);
            if (value == null || reader.Position != reader.Length)
                return false;
            result = value;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or IndexOutOfRangeException) {
            return false;
        }
    }

    public static void WriteAddress(Writer writer, IPEndPoint endpoint) {
        byte[] address = endpoint.Address.GetAddressBytes();
        writer.WriteByte((byte)(address.Length == 4 ? 4 : 6));
        writer.WriteFixedBytes(address);
        writer.WriteUInt16((ushort)endpoint.Port);
    }

    public static IPEndPoint ReadAddress(Reader reader) {
        int size = reader.ReadByte() switch {
            4 => 4,
            6 => 16,
            _ => throw new InvalidDataException("Invalid address family.")
        };
        return new IPEndPoint(new IPAddress(reader.ReadFixedBytes(size)), reader.ReadUInt16());
    }
}

internal sealed class InternetAdvert {
    public int ProtocolVersion;
    public Guid InstanceId;
    public int ListenPort;

    public byte[] Write() {
        Writer writer = InternetPayload.Begin("SCIA");
        writer.WriteByte((byte)ProtocolVersion);
        writer.WriteFixedBytes(InstanceId.ToByteArray());
        writer.WriteUInt16((ushort)ListenPort);
        return writer.GetBytes();
    }

    public static bool TryRead(byte[] data, out InternetAdvert value) =>
        InternetPayload.TryRead(data, "SCIA", r => new InternetAdvert {
            ProtocolVersion = r.ReadByte(),
            InstanceId = new Guid(r.ReadFixedBytes(16)),
            ListenPort = r.ReadUInt16()
        }, out value);
}

internal enum InternetListingStatus : byte { Checking, Listed, NotReachable, Full }

internal sealed class InternetStatus {
    public InternetListingStatus Status;
    public IPEndPoint Address;

    public byte[] Write() {
        Writer writer = InternetPayload.Begin("SCIS");
        writer.WriteByte((byte)Status);
        InternetPayload.WriteAddress(writer, Address);
        return writer.GetBytes();
    }

    public static bool TryRead(byte[] data, out InternetStatus value) =>
        InternetPayload.TryRead(data, "SCIS", r => {
            var status = (InternetListingStatus)r.ReadByte();
            return (byte)status > (byte)InternetListingStatus.Full ? null :
                new InternetStatus { Status = status, Address = InternetPayload.ReadAddress(r) };
        }, out value);
}

internal sealed class ListQuery {
    public int ProtocolVersion;

    public byte[] Write() {
        Writer writer = InternetPayload.Begin("SCIL");
        writer.WriteByte((byte)ProtocolVersion);
        return writer.GetBytes();
    }

    public static bool TryRead(byte[] data, out ListQuery value) =>
        InternetPayload.TryRead(data, "SCIL", r => new ListQuery { ProtocolVersion = r.ReadByte() }, out value);
}

internal readonly record struct InternetListEntry(IPEndPoint Address, byte[] Info);

internal sealed class InternetList {
    public int PageIndex;
    public int PagesCount;
    public readonly List<InternetListEntry> Entries = [];

    public static List<byte[]> WritePages(IEnumerable<InternetListEntry> entries, int maxSize) {
        var pages = new List<List<InternetListEntry>> { new() };
        int size = 9;
        foreach (var entry in entries) {
            int length = entry.Address.Address.GetAddressBytes().Length + 5 + entry.Info.Length;
            if (length + 9 > maxSize || entry.Info.Length > ushort.MaxValue)
                continue;
            if (size + length > maxSize) {
                if (pages.Count == byte.MaxValue)
                    break;
                pages.Add([]);
                size = 9;
            }
            pages[^1].Add(entry);
            size += length;
        }
        var output = new List<byte[]>(pages.Count);
        for (int i = 0; i < pages.Count; i++)
        {
            Writer writer = InternetPayload.Begin("SCIP");
            writer.WriteByte((byte)i);
            writer.WriteByte((byte)pages.Count);
            writer.WriteUInt16((ushort)pages[i].Count);
            foreach (var entry in pages[i]) {
                InternetPayload.WriteAddress(writer, entry.Address);
                writer.WriteUInt16((ushort)entry.Info.Length);
                writer.WriteFixedBytes(entry.Info);
            }
            output.Add(writer.GetBytes());
        }
        return output;
    }

    public static bool TryRead(byte[] data, out InternetList page) =>
        InternetPayload.TryRead(data, "SCIP", r => {
            var value = new InternetList { PageIndex = r.ReadByte(), PagesCount = r.ReadByte() };
            if (value.PageIndex >= value.PagesCount)
                return null;
            int count = r.ReadUInt16();
            for (int i = 0; i < count; i++)
            {
                var address = InternetPayload.ReadAddress(r);
                value.Entries.Add(new InternetListEntry(address, r.ReadFixedBytes(r.ReadUInt16())));
            }
            return value;
        }, out page);
}
