using System;
using Comms;
using Engine;

namespace Game;

public struct CellDataEntry {
    public const int TypeSign = 1;

    public const int MaxCellCoordinate = 1048591;

    public const int MaxEncodedSize = 1314;

    public int Type;

    public Point3 Point;

    public bool Present;

    public SignCellData Sign;

    public static CellDataEntry CreateSign(Point3 point, SignCellData sign) {
        return new CellDataEntry {
            Type = 1,
            Point = point,
            Present = true,
            Sign = sign
        };
    }

    public static CellDataEntry CreateRemoval(int type, Point3 point) {
        return new CellDataEntry {
            Type = type,
            Point = point,
            Present = false
        };
    }

    public void Write(Writer writer) {
        writer.WriteByte((byte)Type);
        NetSerialization.WritePoint3(writer, Point);
        writer.WriteByte(Present ? ((byte)1) : ((byte)0));
        if (Present) {
            Sign.Write(writer);
        }
    }

    public static CellDataEntry Read(Reader reader) {
        if (reader == null) {
            throw new ArgumentNullException("reader");
        }
        CellDataEntry result = new CellDataEntry {
            Type = reader.ReadByte()
        };
        if (result.Type != 1) {
            throw new InvalidOperationException($"Unknown cell data type {result.Type}.");
        }
        result.Point = NetSerialization.ReadPoint3(reader, 1048591);
        byte b = reader.ReadByte();
        if (b > 1) {
            throw new InvalidOperationException($"Invalid bool {b}.");
        }
        result.Present = b != 0;
        if (result.Present) {
            result.Sign = SignCellData.Read(reader);
        }
        return result;
    }
}
