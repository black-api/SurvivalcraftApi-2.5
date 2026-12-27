using System;
using Comms;
using Engine;

namespace Game;

public struct FurnitureOpData {
    public FurnitureOp Op;

    public int Axis;

    public Point3 Delta;

    public int Value;

    public string Text;

    public void Write(Writer writer) {
        writer.WriteEnum(Op);
        FurnitureOp op = Op;
        string message;
        switch (op) {
        default:
            message = $"Undefined furniture operation {op}.";
            goto IL_006a;
        case FurnitureOp.Mirror:
        case FurnitureOp.Rotate:
            if ((uint)Axis > 2u) {
                message = $"Furniture axis {Axis} out of range.";
                goto IL_006a;
            }
            writer.WriteByte((byte)Axis);
            break;
        case FurnitureOp.Shift:
            if (Math.Abs(Delta.X) > 1 || Math.Abs(Delta.Y) > 1 || Math.Abs(Delta.Z) > 1) {
                message = $"Furniture shift {Delta} out of range.";
                goto IL_006a;
            }
            writer.WriteByte((byte)Delta.X);
            writer.WriteByte((byte)Delta.Y);
            writer.WriteByte((byte)Delta.Z);
            break;
        case FurnitureOp.Resize:
            if ((uint)(Value - 2) > 14u) {
                message = $"Furniture resolution {Value} out of range.";
                goto IL_006a;
            }
            writer.WriteByte((byte)Value);
            break;
        case FurnitureOp.SetName:
        case FurnitureOp.RenameSource:
            {
                if (!FurnitureDesign.IsValidName(Text ?? string.Empty)) {
                    message = "Invalid furniture design name.";
                    goto IL_006a;
                }
                NetSerialization.WriteString(writer, Text ?? string.Empty, 20);
                break;
            }
            IL_006a:
            throw new ArgumentException(message);
        }
    }

    private static int ReadUnitStep(Reader reader) {
        int num = (sbyte)reader.ReadByte();
        if (num < -1 || num > 1) {
            throw new InvalidOperationException("Furniture shift step " + num + " out of range.");
        }
        return num;
    }

    public static FurnitureOpData Read(Reader reader) {
        FurnitureOpData result = new FurnitureOpData {
            Op = reader.ReadEnum<FurnitureOp>()
        };
        switch (result.Op) {
        case FurnitureOp.Mirror:
        case FurnitureOp.Rotate:
            result.Axis = reader.ReadByte();
            if (result.Axis > 2) {
                throw new InvalidOperationException("Furniture axis " + result.Axis + " out of range.");
            }
            break;
        case FurnitureOp.Shift:
            result.Delta = new Point3(ReadUnitStep(reader), ReadUnitStep(reader), ReadUnitStep(reader));
            break;
        case FurnitureOp.Resize:
            result.Value = reader.ReadByte();
            if (result.Value < 2 || result.Value > 16) {
                throw new InvalidOperationException("Furniture resolution " + result.Value + " out of range.");
            }
            break;
        default:
            result.Text = NetSerialization.ReadString(reader, 20);
            if (!FurnitureDesign.IsValidName(result.Text)) {
                throw new InvalidOperationException("Invalid furniture design name.");
            }
            break;
        }
        return result;
    }
}
