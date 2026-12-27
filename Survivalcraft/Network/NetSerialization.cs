using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using Comms;
using Engine;

namespace Game;

public static class NetSerialization {
    private const float MinPositionY = -1000000f;

    private const float MaxPositionY = 1000000f;

    private const int Int24Min = -8388608;

    private const int Int24Max = 8388607;

    private const int Angle8Steps = 127;

    private const double MaxWrappedAngle = 1000000.0;

    private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public const int MaxPackedCellValue = 268435455;

    public const int MaxPositionXZ = 1000000;

    public const int SnapshotPositionScale = 4096;

    public const int VelocityScale = 1024;

    private static string CheckCharacters(string value, bool allowNewLine) {
        foreach (char c in value) {
            if (char.IsControl(c) && !(allowNewLine & (c == '\n'))) {
                return $"Control character U+{(int)c:X4} in string.";
            }
            if (char.GetUnicodeCategory(c) == UnicodeCategory.Format) {
                return $"Format character U+{(int)c:X4} in string.";
            }
        }
        return null;
    }

    public static bool IsWireString(string value, int maxLength, bool allowNewline = false) {
        if (value == null) {
            return true;
        }
        if (value.Length > maxLength || CheckCharacters(value, allowNewline) != null) {
            return false;
        }
        try {
            StrictUtf8.GetByteCount(value);
            return true;
        }
        catch (ArgumentException) {
            return false;
        }
    }

    public static void WriteString(Writer writer, string value, int maxLength, bool allowNewline = false) {
        if (value != null) {
            if (value.Length > maxLength) {
                throw new ArgumentException($"String of {value.Length} characters is longer than {maxLength}.");
            }
            string text = CheckCharacters(value, allowNewline);
            if (text != null) {
                throw new ArgumentException(text);
            }
            StrictUtf8.GetByteCount(value);
        }
        writer.WriteString(value);
    }

    public static string ReadString(Reader reader, int maxLength, bool allowNewline = false) {
        if (maxLength < 0) {
            throw new ArgumentOutOfRangeException("maxChars");
        }
        int num = reader.ReadPackedInt32(0, (int)Math.Min((long)maxLength * 4L, 2147483647L));
        if (reader.Length - reader.Position < num) {
            throw new InvalidOperationException("String length beyond end of data.");
        }
        if (num == 0) {
            return string.Empty;
        }
        string text = StrictUtf8.GetString(reader.ReadFixedBytes(num), 0, num);
        if (text.Length > maxLength) {
            throw new InvalidOperationException($"String of {text.Length} characters is longer than {maxLength}.");
        }
        string text2 = CheckCharacters(text, allowNewline);
        if (text2 != null) {
            throw new InvalidOperationException(text2);
        }
        return text;
    }

    public static int ReadCount(Reader reader, int maximum) {
        if (maximum < 0) {
            throw new ArgumentOutOfRangeException("max");
        }
        return reader.ReadPackedInt32(0, maximum);
    }

    public static byte[] ReadBytes(Reader reader, int maximum) {
        if (maximum < 0) {
            throw new ArgumentOutOfRangeException("maxLength");
        }
        int num = reader.ReadPackedInt32(0, maximum);
        if (reader.Length - reader.Position < num) {
            throw new InvalidOperationException("Byte array length beyond end of data.");
        }
        return reader.ReadFixedBytes(num);
    }

    public static void WriteBytes(Writer writer, byte[] data, int maximum) {
        if (data != null && data.Length > maximum) {
            throw new ArgumentException($"Byte array of {data.Length} bytes is longer than {maximum}.");
        }
        writer.WriteBytes(data);
    }

    public static void WriteGuid(Writer writer, Guid value) {
        writer.WriteFixedBytes(value.ToByteArray());
    }

    public static Guid ReadGuid(Reader reader) {
        return new Guid(reader.ReadFixedBytes(16));
    }

    public static void WriteZigZag(Writer writer, int value) {
        writer.WritePackedInt32((value << 1) ^ (value >> 31));
    }

    public static int ReadZigZag(Reader reader, int min, int max) {
        int num = reader.ReadPackedInt32();
        int num2 = -(num & 1) ^ (num >>> 1);
        if (num2 < min || num2 > max) {
            throw new InvalidOperationException($"Value {num2} outside {min}..{max}.");
        }
        return num2;
    }

    public static void WritePoint2(Writer writer, Point2 point) {
        WriteZigZag(writer, point.X);
        WriteZigZag(writer, point.Y);
    }

    public static Point2 ReadPoint2(Reader reader, int limit) {
        if (limit < 0) {
            throw new ArgumentOutOfRangeException("limit");
        }
        return new Point2(ReadZigZag(reader, -limit, limit), ReadZigZag(reader, -limit, limit));
    }

    public static void WritePoint3(Writer writer, Point3 point) {
        WriteZigZag(writer, point.X);
        WriteZigZag(writer, point.Y);
        WriteZigZag(writer, point.Z);
    }

    public static Point3 ReadPoint3(Reader reader, int limit = 1000000) {
        if (limit < 0) {
            throw new ArgumentOutOfRangeException("limitXZ");
        }
        return new Point3(ReadZigZag(reader, -limit, limit), ReadZigZag(reader, 0, 255), ReadZigZag(reader, -limit, limit));
    }

    public static float ReadFinite(Reader reader, float min, float max) {
        float num = reader.ReadSingle();
        if (float.IsNaN(num) || float.IsInfinity(num)) {
            throw new InvalidOperationException("Float is not finite.");
        }
        if (num < min || num > max) {
            throw new InvalidOperationException($"Float {num} outside {min}..{max}.");
        }
        return num;
    }

    public static double ReadFiniteDouble(Reader reader) {
        double num = reader.ReadDouble();
        if (!double.IsFinite(num)) {
            throw new InvalidDataException("Invalid network double.");
        }
        return num;
    }

    public static void WriteVector3(Writer writer, Vector3 value) {
        writer.WriteSingle(value.X);
        writer.WriteSingle(value.Y);
        writer.WriteSingle(value.Z);
    }

    public static Vector3 ReadVector3(Reader reader, float limit = 1000000f) {
        if (!(limit >= 0f) || !float.IsFinite(limit)) {
            throw new ArgumentOutOfRangeException("limit");
        }
        return new Vector3(ReadFinite(reader, 0f - limit, limit), ReadFinite(reader, 0f - limit, limit), ReadFinite(reader, 0f - limit, limit));
    }

    public static int RoundToInt(double value, int min, int max) {
        double num = Math.Floor(value + 0.5);
        if (num < (double)min) {
            return min;
        }
        if (num > (double)max) {
            return max;
        }
        return (int)num;
    }

    public static void WriteInt24(Writer writer, int value) {
        writer.WriteByte((byte)value);
        writer.WriteByte((byte)(value >> 8));
        writer.WriteByte((byte)(value >> 16));
    }

    public static int ReadInt24(Reader reader) {
        return (reader.ReadByte() | (reader.ReadByte() << 8) | (reader.ReadByte() << 16)) << 8 >> 8;
    }

    public static void WriteSnapshotPosition(Writer writer, Vector3 position, Point2 origin) {
        WriteInt24(writer, QuantizeInt24(((double)position.X - (double)origin.X) * 4096.0));
        WriteInt24(writer, QuantizeInt24((double)position.Y * 4096.0));
        WriteInt24(writer, QuantizeInt24(((double)position.Z - (double)origin.Y) * 4096.0));
    }

    public static Vector3 ReadSnapshotPosition(Reader reader, Point2 origin) {
        double num = (double)ReadInt24(reader) * (1.0 / 4096.0);
        double num2 = (double)ReadInt24(reader) * (1.0 / 4096.0);
        double num3 = (double)ReadInt24(reader) * (1.0 / 4096.0);
        return new Vector3((float)((double)origin.X + num), (float)num2, (float)(num3 + (double)origin.Y));
    }

    public static byte QuantizeUnit(float value) {
        return (byte)RoundToInt(Saturate(value) * 255f, 0, 255);
    }

    public static void WriteUnitByte(Writer writer, float value) {
        writer.WriteByte(QuantizeUnit(value));
    }

    public static float ReadUnitByte(Reader reader) {
        return (float)(int)reader.ReadByte() / 255f;
    }

    public static ushort QuantizeAngle16(float radians) {
        double num = radians;
        if (double.IsNaN(num) || double.IsInfinity(num) || Math.Abs(num) > 1000000.0) {
            num = 0.0;
        }
        num -= Math.Floor(num / (Math.PI * 2.0)) * (Math.PI * 2.0);
        return (ushort)(long)Math.Floor(num * 65536.0 / (Math.PI * 2.0) + 0.5);
    }

    public static void WriteAngle16(Writer writer, float radians) {
        writer.WriteUInt16(QuantizeAngle16(radians));
    }

    public static float ReadAngle16(Reader reader) {
        return (float)((double)(int)reader.ReadUInt16() * 9.587379924285257E-05);
    }

    public static sbyte QuantizeAngle8(float radians, float range) {
        return (sbyte)RoundToInt((float.IsNaN(radians) ? 0f : MathUtils.Clamp(radians / range, -1f, 1f)) * 127f, -127, 127);
    }

    public static void WriteAngle8(Writer writer, float value, float range) {
        if (!(range > 0f) || float.IsInfinity(range)) {
            throw new ArgumentOutOfRangeException("range");
        }
        writer.WriteByte((byte)QuantizeAngle8(value, range));
    }

    public static float ReadAngle8(Reader reader, float range) {
        if (!(range > 0f) || float.IsInfinity(range)) {
            throw new ArgumentOutOfRangeException("range");
        }
        return (float)Math.Max((int)(sbyte)reader.ReadByte(), -127) / 127f * range;
    }

    public static short QuantizeVelocity(float value) {
        return QuantizeShort((double)value * 1024.0);
    }

    public static void WriteVelocity16(Writer writer, Vector3 value) {
        writer.WriteInt16(QuantizeShort((double)value.X * 1024.0));
        writer.WriteInt16(QuantizeShort((double)value.Y * 1024.0));
        writer.WriteInt16(QuantizeShort((double)value.Z * 1024.0));
    }

    public static Vector3 ReadVelocity16(Reader reader) {
        return new Vector3(reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16()) / 1024f;
    }

    public static float Saturate(float value) {
        if (!float.IsNaN(value)) {
            return MathUtils.Clamp(value, 0f, 1f);
        }
        return 0f;
    }

    public static double ClampTime(double value) {
        if (!double.IsNaN(value)) {
            return MathUtils.Clamp(value, 0.0, 1000000000.0);
        }
        return 0.0;
    }

    public static float NormalizeYaw(float yaw) {
        if (!float.IsFinite(yaw)) {
            return 0f;
        }
        return MathUtils.NormalizeAngle(yaw);
    }

    public static double ReadFiniteDouble(Reader reader, double min, double max) {
        double num = reader.ReadDouble();
        if (double.IsNaN(num) || double.IsInfinity(num)) {
            throw new InvalidOperationException("Double is not finite.");
        }
        if (num < min || num > max) {
            throw new InvalidOperationException($"Double {num} outside {min}..{max}.");
        }
        return num;
    }

    public static int QuantizeInt24(double value) {
        if (double.IsNaN(value)) {
            return 0;
        }
        return RoundToInt(value, -8388608, 8388607);
    }

    public static short QuantizeShort(double value) {
        if (double.IsNaN(value)) {
            return 0;
        }
        return (short)RoundToInt(value, -32768, 32767);
    }

    public static void WriteCellValue(Writer writer, int value) {
        writer.WritePackedInt32((value & 0x3FF) | (value >>> 14 << 10));
    }

    public static int ReadCellValue(Reader reader, bool[] validContents, ref int invalidCount) {
        int num = reader.ReadPackedInt32(0, 268435455);
        int num2 = num & 0x3FF;
        if (validContents != null && (num2 >= validContents.Length || !validContents[num2])) {
            invalidCount++;
            return 0;
        }
        return Terrain.MakeBlockValue(num2, 0, num >> 10);
    }

    public static int ReadCellValue(Reader reader) {
        int invalidCount = 0;
        return ReadCellValue(reader, null, ref invalidCount);
    }

    public static void WritePosition(Writer writer, Vector3 position) {
        writer.WriteSingle(position.X);
        writer.WriteSingle(position.Y);
        writer.WriteSingle(position.Z);
    }

    public static bool IsReadablePosition(Vector3 position) {
        if (MathF.Abs(position.X) <= 1000000f && MathF.Abs(position.Z) <= 1000000f && position.Y >= -1000000f) {
            return position.Y <= 1000000f;
        }
        return false;
    }

    public static float ClampFinite(float value, float min, float max) {
        if (!float.IsNaN(value)) {
            return MathUtils.Clamp(value, min, max);
        }
        return MathUtils.Clamp(0f, min, max);
    }

    public static Vector3 ClampPosition(Vector3 position) {
        return new Vector3(ClampFinite(position.X, -1000000f, 1000000f), ClampFinite(position.Y, -1000000f, 1000000f), ClampFinite(position.Z, -1000000f, 1000000f));
    }

    public static Vector3 ReadPosition(Reader reader) {
        return ReadVector3(reader);
    }

    public static byte[] Deflate(byte[] data) {
        if (data == null) {
            throw new ArgumentNullException("data");
        }
        MemoryStream memoryStream = new MemoryStream();
        using (DeflateStream deflateStream = new DeflateStream(memoryStream, CompressionLevel.Fastest, leaveOpen: true)) {
            deflateStream.Write(data, 0, data.Length);
        }
        return memoryStream.ToArray();
    }

    public static byte[] InflateExact(byte[] buffer, int offset, int count, int uncompressedSize, string name) {
        try {
            using MemoryStream stream = new MemoryStream(buffer, offset, count, writable: false);
            using DeflateStream deflateStream = new DeflateStream(stream, CompressionMode.Decompress);
            byte[] array = new byte[Math.Min(uncompressedSize, 65536)];
            int num;
            for (int i = 0; i < uncompressedSize; i += num)
            {
                if (array.Length == i) {
                    int newSize = (int)Math.Min(uncompressedSize, (long)array.Length * 2L);
                    Array.Resize(ref array, newSize);
                }
                num = deflateStream.Read(array, i, array.Length - i);
                if (num <= 0) {
                    throw new InvalidOperationException($"{name} inflates to {i} bytes, declared {uncompressedSize}.");
                }
            }
            byte[] buffer2 = new byte[1];
            if (deflateStream.Read(buffer2, 0, 1) > 0) {
                throw new InvalidOperationException($"{name} inflates past the declared {uncompressedSize} bytes.");
            }
            return array;
        }
        catch (Exception ex) {
            if (ex is InvalidOperationException) {
                throw;
            }
            throw new InvalidOperationException("Corrupt " + name.ToLowerInvariant() + ": " + ex.Message, ex);
        }
    }

    public static void WriteDeflated(Writer writer, byte[] data) {
        byte[] array = Deflate(data);
        writer.WritePackedInt32(data.Length);
        writer.WritePackedInt32(array.Length);
        writer.WriteFixedBytes(array);
    }

    public static byte[] ReadDeflated(Reader reader, int maxCompressedBytes, int maxUncompressedBytes) {
        if (maxCompressedBytes < 0) {
            throw new ArgumentOutOfRangeException("maxCompressed");
        }
        if (maxUncompressedBytes < 0) {
            throw new ArgumentOutOfRangeException("maxInflated");
        }
        int uncompressedSize = reader.ReadPackedInt32(0, maxUncompressedBytes);
        int num = reader.ReadPackedInt32(0, maxCompressedBytes);
        if (reader.Length - reader.Position < num) {
            throw new InvalidDataException("Deflated data length beyond end of data.");
        }
        byte[] array = reader.ReadFixedBytes(num);
        return InflateExact(array, 0, array.Length, uncompressedSize, "Deflated data");
    }

    public static T ReadEnum<T>(this Reader reader) where T : struct {
        if (!typeof(T).GetTypeInfo().IsEnum) {
            throw new InvalidOperationException("Not an enum: " + typeof(T).Name);
        }
        byte value = reader.ReadByte();
        if (!Enum.IsDefined(typeof(T), Enum.ToObject(typeof(T), value))) {
            throw new InvalidOperationException("Undefined " + typeof(T).Name + " value " + value);
        }
        return (T)Enum.ToObject(typeof(T), value);
    }

    public static void WriteEnum<T>(this Writer writer, T value) where T : struct {
        if (!typeof(T).GetTypeInfo().IsEnum) {
            throw new InvalidOperationException("Not an enum: " + typeof(T).Name);
        }
        long num = Convert.ToInt64(value);
        if (num < 0 || num > 255) {
            throw new ArgumentOutOfRangeException("value", typeof(T).Name + " value " + num + " does not fit in a byte.");
        }
        writer.WriteByte((byte)num);
    }
}
