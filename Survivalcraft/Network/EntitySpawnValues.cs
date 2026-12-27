using System;
using System.Collections.Generic;
using Comms;
using Engine;
using TemplatesDatabase;

namespace Game;

public static class EntitySpawnValues {
    public const int MaxKeyCount = 14;

    public const float MaxSpawnDuration = 10f;

    public static readonly (string Component, string Value)[] Pairs = new (string, string)[15] {
        (null, null),
        ("Spawn", "SpawnTime"),
        ("Spawn", "DespawnTime"),
        ("Health", "DeathTime"),
        ("Body", "Velocity"),
        ("Body", "EmbeddedInIceCounter"),
        ("Health", "Health"),
        ("OnFire", "FireDuration"),
        ("Damage", "Hitpoints"),
        ("Creature", "ConstantSpawn"),
        ("Locomotion", "IsCreativeFlyEnabled"),
        ("Loot", "LootDropped"),
        ("Udder", "LastMilkingTime"),
        ("StubbornSteedBehavior", "StubbornEndTime"),
        ("Spawn", "SpawnDuration")
    };

    public static void Capture(ValuesDictionary source, List<EntitySpawnValue> values) {
        for (int i = 1; i < Pairs.Length; i++) {
            (string Component, string Value) tuple = Pairs[i];
            string item = tuple.Component;
            string item2 = tuple.Value;
            object obj = source.GetValue<ValuesDictionary>(item, null)?.GetValue<object>(item2, null);
            if (obj != null) {
                values.Add(new EntitySpawnValue((EntitySpawnValueId)i, Sanitize((EntitySpawnValueId)i, obj)));
            }
        }
    }

    public static bool TakeId(EntitySpawnValueId key, ref int seen) {
        if ((int)key <= 0 || (int)key >= Pairs.Length || (seen & (1 << (int)key)) != 0) {
            return false;
        }
        seen |= 1 << (int)key;
        return true;
    }

    public static bool IsValid(EntitySpawnValueId key, object value) {
        if (IsTime(key)) {
            if (value is double num && num >= MinTime(key)) {
                return num <= 1000000000.0;
            }
            return false;
        }
        if (IsBool(key)) {
            return value is bool;
        }
        switch (key) {
        case EntitySpawnValueId.Velocity:
            if (value is Vector3 { X: >=-50f, X: <=50f, Y: >=-50f, Y: <=50f, Z: >=-50f } vector) {
                return vector.Z <= 50f;
            }
            return false;
        case EntitySpawnValueId.EmbeddedInIceCounter:
            if (value is int num3) {
                return num3 >= 0;
            }
            return false;
        default:
            if (value is float num2 && num2 >= 0f) {
                return num2 <= MaxScalar(key);
            }
            return false;
        }
    }

    private static double MinTime(EntitySpawnValueId key) {
        return (key == EntitySpawnValueId.LastMilkingTime) ? (-1) : 0;
    }

    private static float MaxScalar(EntitySpawnValueId key) {
        return key switch {
            EntitySpawnValueId.FireDuration => 1E+09f,
            EntitySpawnValueId.SpawnDuration => 10f,
            _ => 1f,
        };
    }

    private static float Clamp(float value, float min, float max) {
        if (float.IsNaN(value)) {
            return 0f;
        }
        if (value < min) {
            return min;
        }
        if (!(value > max)) {
            return value;
        }
        return max;
    }

    public static object Sanitize(EntitySpawnValueId key, object value) {
        if (IsTime(key)) {
            double num = (double)value;
            return double.IsNaN(num) ? 0.0 : Math.Clamp(num, MinTime(key), 1000000000.0);
        }
        if (IsBool(key)) {
            return (bool)value;
        }
        switch (key) {
        case EntitySpawnValueId.Velocity: {
            Vector3 vector = (Vector3)value;
            return new Vector3(Clamp(vector.X, -50f, 50f), Clamp(vector.Y, -50f, 50f), Clamp(vector.Z, -50f, 50f));
        }
        case EntitySpawnValueId.EmbeddedInIceCounter:
            return Math.Max(0, (int)value);
        default:
            return Clamp((float)value, 0f, MaxScalar(key));
        }
    }

    public static string Check(IList<EntitySpawnValue> values, ValuesDictionary template = null) {
        if (values == null) {
            return null;
        }
        if (values.Count > 14) {
            return "Too many spawn values";
        }
        int seen = 0;
        foreach (EntitySpawnValue value2 in values) {
            EntitySpawnValueId id = value2.Id;
            object value = value2.Value;
            if (!TakeId(id, ref seen)) {
                return $"Unknown or duplicate spawn value {id}";
            }
            if (template != null && template.GetValue<ValuesDictionary>(Pairs[(uint)id].Component, null) == null) {
                return $"Spawn value {id} does not belong to this template";
            }
            if (!IsValid(id, value)) {
                return $"Invalid spawn value {id}";
            }
        }
        return null;
    }

    public static ValuesDictionary CreateOverrides(in EntitySpawnEntry entry) {
        ValuesDictionary valuesDictionary = new ValuesDictionary();
        if (entry.SpawnValues != null) {
            foreach (EntitySpawnValue spawnValue in entry.SpawnValues) {
                EntitySpawnValueId id = spawnValue.Id;
                object value = spawnValue.Value;
                (string Component, string Value) tuple = Pairs[(uint)id];
                string item = tuple.Component;
                string item2 = tuple.Value;
                ValuesDictionary valuesDictionary2 = valuesDictionary.GetValue<ValuesDictionary>(item, null);
                if (valuesDictionary2 == null) {
                    valuesDictionary2 = new ValuesDictionary();
                    valuesDictionary.SetValue(item, valuesDictionary2);
                }
                valuesDictionary2.SetValue(item2, value);
            }
        }
        ValuesDictionary valuesDictionary3 = valuesDictionary.GetValue<ValuesDictionary>("Body", null);
        if (valuesDictionary3 == null) {
            valuesDictionary3 = new ValuesDictionary();
            valuesDictionary.SetValue("Body", valuesDictionary3);
        }
        valuesDictionary3.SetValue("Position", NetSerialization.ClampPosition(entry.Position));
        valuesDictionary3.SetValue("Rotation", Quaternion.CreateFromAxisAngle(Vector3.UnitY, NetSerialization.NormalizeYaw(entry.Yaw)));
        return valuesDictionary;
    }

    public static bool IsTime(EntitySpawnValueId key) {
        if ((int)key <= 12) {
            return (0xFF1 & (1 << (int)key)) == 0;
        }
        return key == EntitySpawnValueId.StubbornEndTime;
    }

    public static bool IsBool(EntitySpawnValueId key) {
        if (key != EntitySpawnValueId.ConstantSpawn && key != EntitySpawnValueId.IsCreativeFlyEnabled) {
            return key == EntitySpawnValueId.LootDropped;
        }
        return true;
    }

    public static int GetSize(IList<EntitySpawnValue> values) {
        int num = 1;
        if (values == null) {
            return num;
        }
        foreach (EntitySpawnValue value2 in values) {
            EntitySpawnValueId id = value2.Id;
            object value = value2.Value;
            num = id switch {
                EntitySpawnValueId.Velocity => num + 13,
                EntitySpawnValueId.EmbeddedInIceCounter => num + (1 + NetBundler.GetPackedSize((int)value)),
                _ => num + (1 + (IsTime(id) ? 8 : (IsBool(id) ? 1 : 4))),
            };
        }
        return num;
    }

    public static void Write(Writer writer, IList<EntitySpawnValue> values) {
        string text = Check(values);
        if (text != null) {
            throw new ArgumentException(text);
        }
        int count = values.Count;
        writer.WriteByte((byte)count);
        foreach (EntitySpawnValue value2 in values) {
            EntitySpawnValueId id = value2.Id;
            object value = value2.Value;
            writer.WriteByte((byte)id);
            if (IsTime(id)) {
                writer.WriteDouble((double)value);
                continue;
            }
            if (IsBool(id)) {
                writer.WriteByte(((bool)value) ? ((byte)1) : ((byte)0));
                continue;
            }
            switch (id) {
            case EntitySpawnValueId.Velocity: {
                Vector3 vector = (Vector3)value;
                writer.WriteSingle(vector.X);
                writer.WriteSingle(vector.Y);
                writer.WriteSingle(vector.Z);
                break;
            }
            case EntitySpawnValueId.EmbeddedInIceCounter:
                writer.WritePackedInt32((int)value);
                break;
            default:
                writer.WriteSingle((float)value);
                break;
            }
        }
    }

    public static List<EntitySpawnValue> Read(Reader reader) {
        int num = reader.ReadByte();
        if (num > 14) {
            throw new InvalidOperationException("Too many spawn values.");
        }
        List<EntitySpawnValue> list = new List<EntitySpawnValue>(num);
        int seen = 0;
        for (int i = 0; i < num; i++) {
            EntitySpawnValueId entitySpawnValueId = (EntitySpawnValueId)reader.ReadByte();
            if (!TakeId(entitySpawnValueId, ref seen)) {
                throw new InvalidOperationException($"Unknown or duplicate spawn value {entitySpawnValueId}.");
            }
            object value;
            if (IsTime(entitySpawnValueId)) {
                value = NetSerialization.ReadFiniteDouble(reader, MinTime(entitySpawnValueId), 1000000000.0);
            }
            else if (IsBool(entitySpawnValueId)) {
                byte b = reader.ReadByte();
                if (b > 1) {
                    throw new InvalidOperationException($"Invalid boolean spawn value {entitySpawnValueId}.");
                }
                value = b != 0;
            }
            else {
                switch (entitySpawnValueId) {
                case EntitySpawnValueId.Velocity:
                    value = NetSerialization.ReadVector3(reader, 50f);
                    break;
                case EntitySpawnValueId.EmbeddedInIceCounter:
                    value = reader.ReadPackedInt32(0, int.MaxValue);
                    break;
                default: {
                    float max = MaxScalar(entitySpawnValueId);
                    value = NetSerialization.ReadFinite(reader, 0f, max);
                    break;
                }
                }
            }
            list.Add(new EntitySpawnValue(entitySpawnValueId, value));
        }
        return list;
    }
}
