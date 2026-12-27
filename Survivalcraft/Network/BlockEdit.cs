using System;
using Comms;
using Engine;

namespace Game;

public struct BlockEdit {
    public const int MaxNewData = 262143;

    public BlockEditKind Kind;

    public int NewData;

    public string Text;

    public string[] Lines;

    public Color[] Colors;

    public string Url;

    public readonly int MergeData(int data, int mask) {
        return (data & ~mask) | (NewData & mask);
    }

    public void Write(Writer writer) {
        writer.WriteEnum((EditKind)Kind);
        switch (Kind) {
        default:
            throw new ArgumentException($"Undefined edit kind {(EditKind)Kind}.");
        case BlockEditKind.Battery:
        case BlockEditKind.AdjustableDelayGate:
        case BlockEditKind.Piston:
        case BlockEditKind.Dispenser:
            if ((uint)NewData > 262143u) {
                throw new ArgumentException($"Edit data {NewData} out of range.");
            }
            writer.WritePackedInt32(NewData);
            break;
        case BlockEditKind.MemoryBank:
        case BlockEditKind.TruthTableCircuit:
            NetSerialization.WriteString(writer, Text ?? string.Empty, 512);
            break;
        case BlockEditKind.Sign: {
            if (Lines == null || Lines.Length != 4 || Colors == null || Colors.Length != 4) {
                throw new ArgumentException("A sign edit needs 4 lines and colors.");
            }
            for (int i = 0; i < 4; i++) {
                NetSerialization.WriteString(writer, Lines[i] ?? string.Empty, 16);
            }
            for (int j = 0; j < 4; j++) {
                writer.WriteUInt32(Colors[j].PackedValue);
            }
            NetSerialization.WriteString(writer, Url ?? string.Empty, 256);
            break;
        }
        }
    }

    public static BlockEdit Read(Reader reader) {
        BlockEditKind blockEditKind = (BlockEditKind)reader.ReadEnum<EditKind>();
        BlockEdit result = new BlockEdit {
            Kind = blockEditKind
        };
        if ((int)blockEditKind >= 1 && (int)blockEditKind <= 4) {
            result.NewData = reader.ReadPackedInt32(0, 262143);
        }
        else if (blockEditKind == BlockEditKind.MemoryBank || blockEditKind == BlockEditKind.TruthTableCircuit) {
            result.Text = NetSerialization.ReadString(reader, 512);
        }
        else {
            result.Lines = new string[4];
            for (int i = 0; i < 4; i++) {
                result.Lines[i] = NetSerialization.ReadString(reader, 16);
            }
            result.Colors = new Color[4];
            for (int j = 0; j < 4; j++) {
                result.Colors[j] = new Color(reader.ReadUInt32());
            }
            result.Url = NetSerialization.ReadString(reader, 256);
        }
        return result;
    }
}
