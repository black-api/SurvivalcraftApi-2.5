using System;
using System.Collections.Generic;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 114, Area = NetArea.Events, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 7395)]
public sealed class ExplosionMessage : Message {
    public const int SourceCellsCount = 27;

    public const int CellValueMaxSize = 4;

    public const int SourceMaxSize = 115;

    public const int PitchSteps = 64;

    public const int MaxBodySize = 7395;

    public double GameTime;

    public Point3 Center;

    public readonly List<ExplosionSource> Sources = new List<ExplosionSource>();

    public readonly List<int> SourceCells = new List<int>();

    public int CloudCells;

    public Point3 CloudMin;

    public Point3 CloudMax;

    public int SoundLevel;

    public float Pitch;

    public static bool IsSendableCenter(Point3 center) {
        if (Math.Abs((long)center.X) <= 1000000 && Math.Abs((long)center.Z) <= 1000000 && center.Y >= 0) {
            return center.Y <= 255;
        }
        return false;
    }

    public static Point3 GetSourceCellOffset(int index) {
        return new Point3(index % 3 - 1, index / 3 % 3 - 1, index / 9 - 1);
    }

    public static bool IsBox(Point3 min, Point3 max) {
        if (min.X >= -128 && min.X <= 127 && min.Y >= -128 && min.Y <= 127 && min.Z >= -128 && min.Z <= 127 && max.X >= -128 && max.X <= 127 && max.Y >= -128 && max.Y <= 127 && max.Z >= -128 && max.Z <= 127 && min.X <= max.X && min.Y <= max.Y) {
            return min.Z <= max.Z;
        }
        return false;
    }

    public bool IsInCloudBox(Point3 offset) {
        if (offset.X >= CloudMin.X && offset.X <= CloudMax.X && offset.Y >= CloudMin.Y && offset.Y <= CloudMax.Y && offset.Z >= CloudMin.Z) {
            return offset.Z <= CloudMax.Z;
        }
        return false;
    }

    public static bool IsOffset(int v) {
        if (v >= -128) {
            return v <= 127;
        }
        return false;
    }

    public static double MaxAge(float soundDelay) {
        return (double)((soundDelay > 0f) ? Math.Min(soundDelay, 1f) : 0f) + 1.0;
    }

    public bool IsStale(double currentGameTime, float soundDelay) {
        return currentGameTime - GameTime > MaxAge(soundDelay);
    }

    public void CopyFrom(ExplosionMessage other) {
        GameTime = other.GameTime;
        Center = other.Center;
        Sources.Clear();
        Sources.AddRange(other.Sources);
        SourceCells.Clear();
        SourceCells.AddRange(other.SourceCells);
        CloudCells = other.CloudCells;
        CloudMin = other.CloudMin;
        CloudMax = other.CloudMax;
        SoundLevel = other.SoundLevel;
        Pitch = other.Pitch;
    }

    private static void WriteOffsetComponent(Writer writer, int value, int limit) {
        int num = Math.Max(-128, -limit);
        int num2 = Math.Min(127, limit);
        if (value < num || value > num2) {
            throw new ArgumentException("Explosion offset " + value + " out of range.");
        }
        writer.WriteByte((byte)(sbyte)value);
    }

    private static void WriteOffset(Writer writer, Point3 offset, int limit) {
        WriteOffsetComponent(writer, offset.X, limit);
        WriteOffsetComponent(writer, offset.Y, limit);
        WriteOffsetComponent(writer, offset.Z, limit);
    }

    private static int ReadOffsetComponent(Reader reader, int limit) {
        int num = (sbyte)reader.ReadByte();
        if (num < -limit || num > limit) {
            throw new InvalidOperationException("Explosion offset " + num + " out of range.");
        }
        return num;
    }

    private static Point3 ReadOffset(Reader reader, int limit) {
        return new Point3(ReadOffsetComponent(reader, limit), ReadOffsetComponent(reader, limit), ReadOffsetComponent(reader, limit));
    }

    public override void Write(Writer writer) {
        if (!IsSendableCenter(Center)) {
            Point3 center = Center;
            throw new ArgumentException("Explosion centre " + center.ToString() + " out of range.");
        }
        if (Sources.Count < 1 || Sources.Count > 64) {
            throw new ArgumentException("Explosion source count " + Sources.Count + " out of range.");
        }
        if (SourceCells.Count != Sources.Count * 27) {
            throw new ArgumentException(string.Concat("Explosion source cells " + SourceCells.Count + " for ", Sources.Count.ToString(), " sources."));
        }
        if ((uint)CloudCells > 2000u) {
            throw new ArgumentException("Explosion cloud cell count " + CloudCells + " out of range.");
        }
        if (!IsBox(CloudMin, CloudMax)) {
            throw new ArgumentException(string.Concat("Explosion cloud box " + ((object)CloudMin).ToString() + " - ", ((object)CloudMax).ToString(), " out of range."));
        }
        if ((uint)SoundLevel > 7u) {
            throw new ArgumentException("Explosion sound level " + SoundLevel + " out of range.");
        }
        writer.WriteDouble(NetSerialization.ClampTime(GameTime));
        ActionSerialization.WriteCellPoint(writer, Center);
        writer.WritePackedInt32(Sources.Count);
        for (int i = 0; i < Sources.Count; i++)
        {
            ExplosionSource explosionSource = Sources[i];
            WriteOffset(writer, explosionSource.Offset, 4);
            if (explosionSource.Strength <= 0f || explosionSource.Strength > 10000f || float.IsNaN(explosionSource.Strength)) {
                throw new ArgumentException("Explosion pressure " + explosionSource.Strength + " out of range.");
            }
            writer.WriteSingle(explosionSource.Strength);
            for (int j = 0; j < 27; j++)
            {
                NetSerialization.WriteCellValue(writer, SourceCells[i * 27 + j]);
            }
        }
        writer.WritePackedInt32(CloudCells);
        WriteOffset(writer, CloudMin, 128);
        WriteOffset(writer, CloudMax, 128);
        writer.WriteByte((byte)SoundLevel);
        float num = (float.IsNaN(Pitch) ? 0f : Math.Clamp(Pitch, -1f, 1f));
        writer.WriteByte((byte)(sbyte)Math.Clamp((int)Math.Round(num * 64f), -64, 64));
    }

    public override void Read(Reader reader) {
        Reset();
        GameTime = NetSerialization.ReadFiniteDouble(reader, 0.0, 1000000000.0);
        Center = NetSerialization.ReadPoint3(reader);
        int num = reader.ReadPackedInt32(1, 64);
        for (int i = 0; i < num; i++)
        {
            Point3 offset = ReadOffset(reader, 4);
            float num2 = NetSerialization.ReadFinite(reader, 0f, 10000f);
            if (num2 <= 0f) {
                throw new InvalidOperationException("Explosion pressure 0.");
            }
            Sources.Add(new ExplosionSource {
                Offset = offset,
                Strength = num2
            });
            for (int j = 0; j < 27; j++)
            {
                SourceCells.Add(ActionSerialization.ReadValue(reader));
            }
        }
        CloudCells = reader.ReadPackedInt32(0, 2000);
        CloudMin = ReadOffset(reader, 128);
        CloudMax = ReadOffset(reader, 128);
        if (!IsBox(CloudMin, CloudMax)) {
            throw new InvalidOperationException("Explosion cloud box out of order.");
        }
        SoundLevel = reader.ReadByte();
        if (SoundLevel > 7) {
            throw new InvalidOperationException("Explosion sound level " + SoundLevel + " out of range.");
        }
        int num3 = (sbyte)reader.ReadByte();
        if (num3 < -64 || num3 > 64) {
            throw new InvalidOperationException("Explosion pitch out of range.");
        }
        Pitch = (float)num3 / 64f;
    }

    public override void Reset() {
        GameTime = 0.0;
        Center = Point3.Zero;
        Sources.Clear();
        SourceCells.Clear();
        CloudCells = 0;
        CloudMin = Point3.Zero;
        CloudMax = Point3.Zero;
        SoundLevel = 0;
        Pitch = 0f;
    }
}
