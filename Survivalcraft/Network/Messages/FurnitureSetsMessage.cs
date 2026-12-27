using System;
using System.Collections.Generic;
using Comms;

namespace Game;

[NetMessage(Id = 36, Area = NetArea.Terrain, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 8175)]
public sealed class FurnitureSetsMessage : Message {
    public const int MaxBodySize = 8175;

    private const int MaxHeaderSize = 6;

    public int PartIndex;

    public int PartsCount = 1;

    public readonly List<FurnitureSetRecord> Sets = new List<FurnitureSetRecord>();

    public static List<FurnitureSetsMessage> Split(IList<FurnitureSetRecord> sets) {
        string text = FurnitureSetRecord.CheckTable(sets);
        if (text != null) {
            throw new ArgumentException(text);
        }
        List<FurnitureSetsMessage> list = new List<FurnitureSetsMessage> {
            new FurnitureSetsMessage()
        };
        int num = 6;
        Writer writer = new Writer();
        foreach (FurnitureSetRecord set in sets) {
            writer.Length = 0;
            set.Write(writer);
            if (num + writer.Length > 8175) {
                list.Add(new FurnitureSetsMessage());
                num = 6;
            }
            list[list.Count - 1].Sets.Add(set);
            num += writer.Length;
        }
        for (int i = 0; i < list.Count; i++)
        {
            list[i].PartIndex = i;
            list[i].PartsCount = list.Count;
        }
        return list;
    }

    public override void Write(Writer writer) {
        if (PartsCount < 1 || PartsCount > 256 || PartIndex < 0 || PartIndex >= PartsCount) {
            throw new ArgumentException($"Furniture sets part {PartIndex} of {PartsCount}.");
        }
        if (Sets.Count > 256) {
            throw new ArgumentException($"{Sets.Count} furniture sets in a part.");
        }
        writer.WritePackedInt32(PartIndex);
        writer.WritePackedInt32(PartsCount);
        writer.WritePackedInt32(Sets.Count);
        List<FurnitureSetRecord>.Enumerator enumerator = Sets.GetEnumerator();
        while (enumerator.MoveNext()) {
            enumerator.Current.Write(writer);
        }
    }

    public override void Read(Reader reader) {
        PartIndex = reader.ReadPackedInt32(0, 255);
        PartsCount = reader.ReadPackedInt32(1, 256);
        if (PartIndex >= PartsCount) {
            throw new InvalidOperationException($"Furniture sets part {PartIndex} of {PartsCount}.");
        }
        int num = reader.ReadPackedInt32(0, 256);
        for (int i = 0; i < num; i++)
        {
            Sets.Add(FurnitureSetRecord.Read(reader));
        }
        string text = FurnitureSetRecord.CheckTable(Sets);
        if (text != null) {
            throw new InvalidOperationException(text);
        }
    }

    public override void Reset() {
        PartIndex = 0;
        PartsCount = 1;
        Sets.Clear();
    }
}
