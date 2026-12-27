using System;
using System.Collections.Generic;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 33, Area = NetArea.Terrain, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 65000)]
public sealed class CellChangesMessage : Message {
    public struct DesignUpdate {
        public int Index;

        public bool Present;

        public FurnitureDesignRecord Record;
    }

    public struct CellChange {
        public int Index;

        public int Value;
    }

    public readonly List<DesignUpdate> DesignUpdates = new List<DesignUpdate>();

    public readonly List<CellChangeGroup> Groups = new List<CellChangeGroup>();

    public readonly List<CellChange> Cells = new List<CellChange>();

    public readonly List<CellDataEntry> CellData = new List<CellDataEntry>();

    public readonly List<Point2> Unloads = new List<Point2>();

    public bool IsEmpty {
        get {
            if (DesignUpdates.Count == 0 && Groups.Count == 0 && CellData.Count == 0) {
                return Unloads.Count == 0;
            }
            return false;
        }
    }

    public static int PackIndex(int x, int y, int z) {
        return ((x & 0xF) << 12) | ((z & 0xF) << 8) | (y & 0xFF);
    }

    public static int UnpackX(int packed) {
        return (packed >> 12) & 0xF;
    }

    public static int UnpackY(int packed) {
        return packed & 0xFF;
    }

    public static int UnpackZ(int packed) {
        return (packed >> 8) & 0xF;
    }

    public override void Write(Writer writer) {
        if (DesignUpdates.Count > 64 || Groups.Count > 1024 || CellData.Count > 1024 || Unloads.Count > 1024) {
            throw new ArgumentException("CellChangesMessage count above its cap.");
        }
        writer.WritePackedInt32(DesignUpdates.Count);
        List<DesignUpdate>.Enumerator enumerator = DesignUpdates.GetEnumerator();
        while (enumerator.MoveNext()) {
            DesignUpdate current = enumerator.Current;
            if ((uint)current.Index > 1023u) {
                throw new ArgumentException($"Design index {current.Index} out of range.");
            }
            if (current.Present && current.Record.Index != current.Index) {
                throw new ArgumentException($"Design record {current.Record.Index} under index {current.Index}.");
            }
            writer.WritePackedInt32(current.Index);
            writer.WriteByte(current.Present ? ((byte)1) : ((byte)0));
            if (current.Present) {
                current.Record.Write(writer);
            }
        }
        writer.WritePackedInt32(Groups.Count);
        List<CellChangeGroup>.Enumerator enumerator2 = Groups.GetEnumerator();
        while (enumerator2.MoveNext()) {
            CellChangeGroup current2 = enumerator2.Current;
            if (Math.Abs((long)current2.Chunk.X) > 65536 || Math.Abs((long)current2.Chunk.Y) > 65536) {
                throw new ArgumentException($"Chunk coordinates {current2.Chunk} out of range.");
            }
            if (current2.Count < 1 || current2.Count > 4096 || current2.StartIndex < 0 || current2.StartIndex > Cells.Count - current2.Count) {
                throw new ArgumentException($"Cell group of {current2.Count} cells at {current2.StartIndex}.");
            }
            NetSerialization.WritePoint2(writer, current2.Chunk);
            writer.WritePackedInt32(current2.Count);
            for (int i = 0; i < current2.Count; i++)
            {
                CellChange cellChange = Cells[current2.StartIndex + i];
                writer.WriteUInt16(checked((ushort)cellChange.Index));
                NetSerialization.WriteCellValue(writer, cellChange.Value);
            }
        }
        writer.WritePackedInt32(CellData.Count);
        List<CellDataEntry>.Enumerator enumerator3 = CellData.GetEnumerator();
        while (enumerator3.MoveNext()) {
            enumerator3.Current.Write(writer);
        }
        writer.WritePackedInt32(Unloads.Count);
        List<Point2>.Enumerator enumerator4 = Unloads.GetEnumerator();
        while (enumerator4.MoveNext()) {
            Point2 current3 = enumerator4.Current;
            if (Math.Abs((long)current3.X) > 65536 || Math.Abs((long)current3.Y) > 65536) {
                throw new ArgumentException($"Chunk coordinates {current3} out of range.");
            }
            NetSerialization.WritePoint2(writer, current3);
        }
    }

    public override void Read(Reader reader) {
        int num = reader.ReadPackedInt32(0, 64);
        for (int i = 0; i < num; i++)
        {
            int num2 = reader.ReadPackedInt32(0, 1023);
            byte b = reader.ReadByte();
            if (b > 1) {
                throw new InvalidOperationException($"Invalid bool {b}.");
            }
            FurnitureDesignRecord record = default;
            if (b != 0) {
                record = FurnitureDesignRecord.Read(reader);
                if (record.Index != num2) {
                    throw new InvalidOperationException($"Design record {record.Index} under index {num2}.");
                }
            }
            DesignUpdates.Add(new DesignUpdate {
                Index = num2,
                Present = (b != 0),
                Record = record
            });
        }
        int num3 = reader.ReadPackedInt32(0, 1024);
        for (int j = 0; j < num3; j++)
        {
            Point2 chunk = NetSerialization.ReadPoint2(reader, 65536);
            int num4 = reader.ReadPackedInt32(1, 4096);
            int count = Cells.Count;
            for (int k = 0; k < num4; k++)
            {
                ushort index = reader.ReadUInt16();
                int value = NetSerialization.ReadCellValue(reader);
                Cells.Add(new CellChange {
                    Index = index,
                    Value = value
                });
            }
            Groups.Add(new CellChangeGroup {
                Chunk = chunk,
                StartIndex = count,
                Count = num4
            });
        }
        int num5 = reader.ReadPackedInt32(0, 1024);
        for (int l = 0; l < num5; l++)
        {
            CellData.Add(CellDataEntry.Read(reader));
        }
        int num6 = reader.ReadPackedInt32(0, 1024);
        for (int m = 0; m < num6; m++)
        {
            Unloads.Add(NetSerialization.ReadPoint2(reader, 65536));
        }
    }

    public override void Reset() {
        DesignUpdates.Clear();
        Groups.Clear();
        Cells.Clear();
        CellData.Clear();
        Unloads.Clear();
    }
}
