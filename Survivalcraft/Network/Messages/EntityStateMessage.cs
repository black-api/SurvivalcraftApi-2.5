using System;
using System.Collections.Generic;
using Comms;

namespace Game;

[NetMessage(Id = 58, Area = NetArea.Entities, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 4096)]
public sealed class EntityStateMessage : Message {
    public double ServerGameTime;

    public readonly List<(int NetId, List<ComponentStateEntry> States)> Entries = new List<(int, List<ComponentStateEntry>)>();

    public static bool IsDefinedKind(byte kind) {
        if ((kind < 1 || kind > 10) && kind != 13 && kind != 17 && kind != 18) {
            return kind == 19;
        }
        return true;
    }

    public static int GetStatesSize(IList<ComponentStateEntry> states) {
        int num = 1;
        int num2 = states?.Count ?? 0;
        for (int i = 0; i < num2; i++)
        {
            num += 1 + NetBundler.GetPackedSize(states[i].Count) + states[i].Count;
        }
        return num;
    }

    public static int GetEntrySize(int netId, IList<ComponentStateEntry> states) {
        return NetBundler.GetPackedSize(netId) + GetStatesSize(states);
    }

    public static string CheckStates(IList<ComponentStateEntry> states, int minCount) {
        int num = states?.Count ?? 0;
        if (num < minCount || num > 8) {
            return $"{num} component states, not {minCount}..{8}";
        }
        for (int i = 0; i < num; i++)
        {
            ComponentStateEntry componentStateEntry = states[i];
            byte kind = (byte)componentStateEntry.Kind;
            if (!IsDefinedKind(kind)) {
                return $"Undefined component kind {(int)kind}";
            }
            for (uint num2 = 0u; (int)num2 < i; num2++)
            {
                if ((uint)states[(int)num2].Kind == kind) {
                    return $"Component kind {(NetComponentKind)kind} twice";
                }
            }
            if (componentStateEntry.Count < 0 || componentStateEntry.Count > 256) {
                return $"{(NetComponentKind)kind} state of {componentStateEntry.Count} bytes, more than {256}";
            }
            if (componentStateEntry.Count > 0 && (componentStateEntry.Bytes == null || componentStateEntry.Offset < 0 || componentStateEntry.Bytes.Length - componentStateEntry.Offset < componentStateEntry.Count)) {
                return $"{(NetComponentKind)kind} state outside its byte array";
            }
        }
        return null;
    }

    public static void WriteStates(Writer writer, IList<ComponentStateEntry> states, int minCount) {
        string text = CheckStates(states, minCount);
        if (text != null) {
            throw new InvalidOperationException(text);
        }
        int num = states?.Count ?? 0;
        writer.WriteByte((byte)num);
        for (int i = 0; i < num; i++)
        {
            ComponentStateEntry componentStateEntry = states[i];
            writer.WriteByte((byte)componentStateEntry.Kind);
            writer.WritePackedInt32(componentStateEntry.Count);
            if (componentStateEntry.Count > 0) {
                writer.WriteFixedBytes(componentStateEntry.Bytes, componentStateEntry.Offset, componentStateEntry.Count);
            }
        }
    }

    public static List<ComponentStateEntry> ReadStates(Reader reader, int minCount) {
        int num = reader.ReadByte();
        if (num < minCount || num > 8) {
            throw new InvalidOperationException($"{num} component states, not {minCount}..{8}.");
        }
        List<ComponentStateEntry> list = new List<ComponentStateEntry>(num);
        for (int i = 0; i < num; i++)
        {
            byte b = (byte)reader.ReadEnum<NetComponentKind>();
            if (!IsDefinedKind(b)) {
                throw new InvalidOperationException($"Component kind {(NetComponentKind)b} carries no state.");
            }
            for (int j = 0; j < list.Count; j++)
            {
                if ((uint)list[j].Kind == b) {
                    throw new InvalidOperationException($"Component kind {(NetComponentKind)b} twice.");
                }
            }
            int num2 = reader.ReadPackedInt32(0, 256);
            if (reader.Length - reader.Position < num2) {
                throw new InvalidOperationException("Component state beyond end of data.");
            }
            byte[] payload = ((num2 > 0) ? reader.ReadFixedBytes(num2) : Array.Empty<byte>());
            list.Add(new ComponentStateEntry((NetComponentKind)b, payload));
        }
        return list;
    }

    public override void Write(Writer writer) {
        if ((uint)(Entries.Count - 1) > 63u) {
            throw new ArgumentException($"EntityStateMessage with {Entries.Count} entries.");
        }
        writer.WriteDouble(NetSerialization.ClampTime(ServerGameTime));
        writer.WritePackedInt32(Entries.Count);
        foreach (var (num, states) in Entries) {
            if ((uint)(num - 1) >= 268435455u) {
                throw new InvalidOperationException($"NetId {num} out of range.");
            }
            writer.WritePackedInt32(num);
            WriteStates(writer, states, 1);
        }
    }

    public override void Read(Reader reader) {
        ServerGameTime = NetSerialization.ReadFiniteDouble(reader, 0.0, 1000000000.0);
        int num = reader.ReadPackedInt32(1, 64);
        for (int i = 0; i < num; i++)
        {
            int item = ActionSerialization.ReadNetId(reader);
            List<ComponentStateEntry> item2 = ReadStates(reader, 1);
            Entries.Add((item, item2));
        }
    }

    public override void Reset() {
        ServerGameTime = 0.0;
        Entries.Clear();
    }
}
