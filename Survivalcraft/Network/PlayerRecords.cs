using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game;

public static class PlayerRecords {
    public const string SetName = "RemotePlayers";

    public const string PlayerIndexKey = "PlayerIndex";

    public const string LastSeenTimeKey = "LastSeenTime";

    public const string EntityKey = "Entity";

    public const string TemplateKey = "Template";

    public const string ComponentsKey = "Components";

    public const string ClothingComponentName = "Clothing";

    public static readonly string[] SlotsComponentNames = new string[3] { "Inventory", "CreativeInventory", "CraftingTable" };

    public static string KeyOf(Guid guid) {
        return guid.ToString("N");
    }

    public static ValuesDictionary MakeRecord(ValuesDictionary playerValues, int playerIndex, double lastSeenTime, string entityTemplate, ValuesDictionary entityComponents) {
        ArgumentNullException.ThrowIfNull(playerValues, "playerValues");
        if (playerIndex < 0) {
            throw new ArgumentOutOfRangeException("playerIndex");
        }
        if (!double.IsFinite(lastSeenTime)) {
            throw new ArgumentOutOfRangeException("lastSeenTime");
        }
        if (entityTemplate != null) {
            ArgumentNullException.ThrowIfNull(entityComponents, "entityComponents");
        }
        ValuesDictionary valuesDictionary = playerValues.Copy();
        valuesDictionary.DatabaseObject = null;
        valuesDictionary.SetValue("PlayerIndex", playerIndex);
        valuesDictionary.SetValue("LastSeenTime", lastSeenTime);
        if (entityTemplate != null) {
            ValuesDictionary valuesDictionary2 = entityComponents.Copy();
            valuesDictionary2.DatabaseObject = null;
            ValuesDictionary valuesDictionary3 = new ValuesDictionary();
            valuesDictionary3.SetValue("Template", entityTemplate);
            valuesDictionary3.SetValue("Components", valuesDictionary2);
            valuesDictionary.SetValue("Entity", valuesDictionary3);
        }
        else if (valuesDictionary.ContainsKey("Entity")) {
            throw new ArgumentException("The player values contain an Entity value.", "playerValues");
        }
        return valuesDictionary;
    }

    public static bool ReadRecord(ValuesDictionary record, out PlayerRecordInfo info, out string problem) {
        info = default;
        problem = null;
        if (record == null) {
            problem = "no record";
            return false;
        }
        if (!(record.GetValue<object>("PlayerIndex", null) is int num) || num < 0) {
            problem = "no valid PlayerIndex";
            return false;
        }
        info.PlayerIndex = num;
        if (record.GetValue<object>("LastSeenTime", null) is double num2 && double.IsFinite(num2)) {
            info.LastSeenTime = num2;
        }
        object value = record.GetValue<object>("Entity", null);
        if (value != null) {
            ValuesDictionary obj = value as ValuesDictionary;
            string text = obj?.GetValue<object>("Template", null) as string;
            ValuesDictionary valuesDictionary = obj?.GetValue<object>("Components", null) as ValuesDictionary;
            if (string.IsNullOrEmpty(text) || valuesDictionary == null) {
                problem = "malformed entity dropped";
            }
            else if (!(valuesDictionary.GetValue<object>("Player", null) is ValuesDictionary valuesDictionary2) || !(valuesDictionary2.GetValue<object>("PlayerIndex", null) is int num3) || num3 != num) {
                problem = "entity of another player index dropped";
            }
            else {
                info.EntityTemplate = text;
                info.EntityComponents = valuesDictionary;
            }
        }
        return true;
    }

    public static void ReadRecords(ValuesDictionary remotePlayers, IDictionary<Guid, ValuesDictionary> records, Action<string> warning) {
        ArgumentNullException.ThrowIfNull(records, "records");
        if (remotePlayers == null) {
            return;
        }
        foreach (KeyValuePair<string, object> remotePlayer in remotePlayers) {
            string obj;
            if (Guid.TryParseExact(remotePlayer.Key, "N", out var result) && result != Guid.Empty) {
                string problem = null;
                ValuesDictionary valuesDictionary = remotePlayer.Value as ValuesDictionary;
                if (valuesDictionary != null && ReadRecord(valuesDictionary, out var _, out problem)) {
                    records[result] = valuesDictionary;
                    continue;
                }
                obj = string.Format(CultureInfo.InvariantCulture, "Dropping the player record \"{0}\": {1}", remotePlayer.Key, (valuesDictionary == null) ? "not a set" : problem);
            }
            else {
                obj = string.Format(CultureInfo.InvariantCulture, "Dropping the player record \"{0}\": not a player GUID", remotePlayer.Key);
            }
            warning?.Invoke(obj);
        }
    }

    public static ValuesDictionary WriteRecords(IDictionary<Guid, ValuesDictionary> records) {
        ArgumentNullException.ThrowIfNull(records, "records");
        ValuesDictionary valuesDictionary = new ValuesDictionary();
        foreach (KeyValuePair<Guid, ValuesDictionary> item in records.OrderBy((KeyValuePair<Guid, ValuesDictionary> pair) => KeyOf(pair.Key), StringComparer.Ordinal)) {
            valuesDictionary.SetValue(KeyOf(item.Key), item.Value);
        }
        return valuesDictionary;
    }

    private static void Warn(Action<string> warning, string message) {
        warning?.Invoke(message);
    }

    public static double LastSeenTimeOf(ValuesDictionary record) {
        if (!(record?.GetValue<object>("LastSeenTime", null) is double num) || !double.IsFinite(num)) {
            return 0.0;
        }
        return num;
    }

    public static List<Guid> Prune(IDictionary<Guid, ValuesDictionary> records, int maxRecords) {
        ArgumentNullException.ThrowIfNull(records, "records");
        if (maxRecords < 0) {
            throw new ArgumentOutOfRangeException("maxRecords");
        }
        List<Guid> list = new List<Guid>();
        if (records.Count > maxRecords) {
            List<Guid> list2 = (from pair in records.OrderByDescending((KeyValuePair<Guid, ValuesDictionary> pair) => LastSeenTimeOf(pair.Value)).ThenBy((KeyValuePair<Guid, ValuesDictionary> pair) => KeyOf(pair.Key), StringComparer.Ordinal)
                select pair.Key).ToList();
            for (int num = maxRecords; num < list2.Count; num++)
            {
                records.Remove(list2[num]);
                list.Add(list2[num]);
            }
        }
        return list;
    }

    public static int RemoveEntities(EntityDataList entityDataList, ICollection<int> playerIndices) {
        ArgumentNullException.ThrowIfNull(playerIndices, "playerIndices");
        if (entityDataList?.EntitiesData == null || playerIndices.Count == 0) {
            return 0;
        }
        return entityDataList.EntitiesData.RemoveAll((EntityData entity) => entity?.ValuesDictionary?.GetValue<object>("Player", null) is ValuesDictionary valuesDictionary && valuesDictionary.GetValue<object>("PlayerIndex", null) is int item && playerIndices.Contains(item));
    }

    public static IEnumerable<PlayerRecordItem> EnumerateItemValues(ValuesDictionary record) {
        if (!ReadRecord(record, out var info, out var _) || info.EntityComponents == null) {
            yield break;
        }
        string[] slotsComponentNames = SlotsComponentNames;
        foreach (string key in slotsComponentNames) {
            if (!(info.EntityComponents.GetValue<object>(key, null) is ValuesDictionary valuesDictionary) || !(valuesDictionary.GetValue<object>("Slots", null) is ValuesDictionary valuesDictionary2)) {
                continue;
            }
            foreach (KeyValuePair<string, object> item in valuesDictionary2) {
                if (item.Value is ValuesDictionary valuesDictionary3 && valuesDictionary3.GetValue<object>("Contents", null) is int num && num != 0 && valuesDictionary3.GetValue("Count", (object)1) is int num2 && num2 > 0) {
                    yield return new PlayerRecordItem {
                        Value = num,
                        Count = num2
                    };
                }
            }
        }
        if (!(info.EntityComponents.GetValue<object>("Clothing", null) is ValuesDictionary valuesDictionary4) || !(valuesDictionary4.GetValue<object>("Clothes", null) is ValuesDictionary valuesDictionary5)) {
            yield break;
        }
        foreach (KeyValuePair<string, object> item2 in valuesDictionary5) {
            if (!(item2.Value is string { Length: not 0 } text))
            {
                continue;
            }
            slotsComponentNames = text.Split(';');
            for (int i = 0; i < slotsComponentNames.Length; i++)
            {
                if (int.TryParse(slotsComponentNames[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) && result != 0) {
                    yield return new PlayerRecordItem {
                        Value = result,
                        Count = 1
                    };
                }
            }
        }
    }
}
