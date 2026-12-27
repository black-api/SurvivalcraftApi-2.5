using System;
using System.Collections.Generic;
using Comms;

namespace Game;

public sealed class FurnitureSetRecord {
    public string Name = string.Empty;

    public string ImportedFrom;

    public List<int> DesignIndices = new List<int>();

    public void Write(Writer writer) {
        if (writer == null) {
            throw new ArgumentNullException("writer");
        }
        string text = Validate();
        if (text != null) {
            throw new ArgumentException(text);
        }
        NetSerialization.WriteString(writer, Name ?? string.Empty, 20);
        NetSerialization.WriteString(writer, ImportedFrom ?? string.Empty, 128);
        writer.WritePackedInt32(DesignIndices.Count);
        foreach (int designIndex in DesignIndices) {
            writer.WritePackedInt32(designIndex);
        }
    }

    public static FurnitureSetRecord Read(Reader reader) {
        if (reader == null) {
            throw new ArgumentNullException("reader");
        }
        string name = NetSerialization.ReadString(reader, 20);
        string importedFrom = NetSerialization.ReadString(reader, 128);
        int num = NetSerialization.ReadCount(reader, 1024);
        List<int> list = new List<int>(num);
        HashSet<int> hashSet = new HashSet<int>();
        for (int i = 0; i < num; i++) {
            int num2 = reader.ReadPackedInt32(0, 1023);
            if (!hashSet.Add(num2)) {
                throw new InvalidOperationException($"Furniture design {num2} twice in a set.");
            }
            list.Add(num2);
        }
        return new FurnitureSetRecord {
            Name = name,
            ImportedFrom = importedFrom,
            DesignIndices = list
        };
    }

    public string Validate() {
        if (!NetSerialization.IsWireString(Name, 20)) {
            return "Invalid furniture set name.";
        }
        if (!NetSerialization.IsWireString(ImportedFrom, 128)) {
            return "Invalid furniture set ImportedFrom.";
        }
        if (DesignIndices == null || DesignIndices.Count > 1024) {
            return "Invalid furniture set design count.";
        }
        HashSet<int> hashSet = new HashSet<int>();
        foreach (int designIndex in DesignIndices) {
            if ((uint)designIndex >= 1024u || !hashSet.Add(designIndex)) {
                return $"Furniture set design index {designIndex} out of range or twice.";
            }
        }
        return null;
    }

    public static string CheckTable(IList<FurnitureSetRecord> sets) {
        if (sets == null) {
            return "No furniture set table.";
        }
        if (sets.Count > 256) {
            return $"{sets.Count} furniture sets, at most {256}.";
        }
        bool[] array = new bool[1024];
        foreach (FurnitureSetRecord set in sets) {
            string text = ((set == null) ? "No furniture set." : set.Validate());
            if (text != null) {
                return text;
            }
            foreach (int designIndex in set.DesignIndices) {
                if (array[designIndex]) {
                    return $"Furniture design {designIndex} in two sets.";
                }
                array[designIndex] = true;
            }
        }
        return null;
    }

    public static List<FurnitureSetRecord> SanitizeTable(IEnumerable<FurnitureSetRecord> sets) {
        List<FurnitureSetRecord> list = new List<FurnitureSetRecord>();
        bool[] array = new bool[1024];
        foreach (FurnitureSetRecord item in sets ?? Array.Empty<FurnitureSetRecord>()) {
            if (list.Count >= 256) {
                break;
            }
            if (item == null) {
                continue;
            }
            FurnitureSetRecord furnitureSetRecord = new FurnitureSetRecord {
                Name = WorldSnapshotBuilder.SanitizeString(item.Name, 20),
                ImportedFrom = WorldSnapshotBuilder.SanitizeString(item.ImportedFrom, 128)
            };
            if (furnitureSetRecord.ImportedFrom.Length == 0) {
                furnitureSetRecord.ImportedFrom = null;
            }
            foreach (int item2 in item.DesignIndices ?? new List<int>()) {
                if ((uint)item2 < 1024u && !array[item2]) {
                    array[item2] = true;
                    furnitureSetRecord.DesignIndices.Add(item2);
                }
            }
            list.Add(furnitureSetRecord);
        }
        return list;
    }
}
