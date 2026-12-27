using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game;

public sealed class ParkedPlayers {
    private readonly List<ParkedPlayer> m_players = new List<ParkedPlayer>();

    public readonly object SyncRoot = new object();

    public int Count {
        get {
            lock (SyncRoot) {
                return m_players.Count;
            }
        }
    }

    public void Park(IEnumerable<ParkedPlayer> players) {
        if (players == null) {
            throw new ArgumentNullException("players");
        }
        lock (SyncRoot) {
            foreach (ParkedPlayer player in players) {
                if (player == null) {
                    throw new ArgumentException("A parked player is null.", "players");
                }
                if (m_players.Any((ParkedPlayer p) => p.PlayerIndex == player.PlayerIndex)) {
                    throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture, "PlayerIndex {0} is already parked.", player.PlayerIndex));
                }
                m_players.Add(player);
            }
        }
    }

    public List<ParkedPlayer> Snapshot() {
        lock (SyncRoot) {
            return m_players.OrderBy((ParkedPlayer p) => p.PlayerIndex).ToList();
        }
    }

    public static void WritePlayers(IEnumerable<ParkedPlayer> players, ValuesDictionary playersSet) {
        if (players == null) {
            throw new ArgumentNullException("players");
        }
        if (playersSet == null) {
            throw new ArgumentNullException("playersSet");
        }
        foreach (ParkedPlayer player in players) {
            playersSet.SetValue(player.PlayerIndex.ToString(CultureInfo.InvariantCulture), player.Values.Copy());
        }
    }

    public static int WriteEntities(IEnumerable<ParkedPlayer> players, EntityDataList entityDataList) {
        if (players == null) {
            throw new ArgumentNullException("players");
        }
        if (entityDataList == null) {
            throw new ArgumentNullException("entityDataList");
        }
        List<ParkedPlayer> list = (from p in players
            where p.EntityTemplate != null
            orderby p.PlayerIndex
            select p).ToList();
        if (list.Count == 0) {
            return 0;
        }
        if (entityDataList.EntitiesData == null) {
            entityDataList.EntitiesData = new List<EntityData>();
        }
        int num = 0;
        foreach (EntityData entitiesDatum in entityDataList.EntitiesData) {
            if (entitiesDatum != null && num < entitiesDatum.Id) {
                num = entitiesDatum.Id;
            }
        }
        foreach (ParkedPlayer item in list) {
            List<EntityData> entitiesData = entityDataList.EntitiesData;
            EntityData entityData = new EntityData();
            num = (entityData.Id = num + 1);
            entityData.ValuesDictionary = item.EntityComponents;
            entitiesData.Add(entityData);
        }
        return list.Count;
    }

    public static IEnumerable<ValuesDictionary> MakeScanRecords(IEnumerable<ParkedPlayer> players) {
        ArgumentNullException.ThrowIfNull(players, "players");
        foreach (ParkedPlayer player in players) {
            if (player.EntityTemplate != null) {
                yield return PlayerRecords.MakeRecord(player.Values, player.PlayerIndex, 0.0, player.EntityTemplate, player.EntityComponents);
            }
        }
    }

    public bool TryRestore(int playerIndex, out ParkedPlayer player) {
        lock (SyncRoot) {
            for (int i = 0; i < m_players.Count; i++)
            {
                if (m_players[i].PlayerIndex == playerIndex) {
                    player = m_players[i];
                    m_players.RemoveAt(i);
                    return true;
                }
            }
            player = null;
            return false;
        }
    }

    public static bool ShouldSaveOnLastLeave(bool hosting, bool lastLeave, bool saving) {
        if (hosting & lastLeave) {
            return !saving;
        }
        return false;
    }

    public static bool ShouldAutosave(bool hosting, bool hasPlayers) {
        return !hosting | hasPlayers;
    }

    public static WorldSaveDecision DecideSave(bool isHostOnly, bool hadClients, bool hasClients, bool autosaveDue) {
        if ((isHostOnly & hadClients) && !hasClients) {
            return WorldSaveDecision.LastLeave;
        }
        if (!autosaveDue) {
            return WorldSaveDecision.None;
        }
        if (!(!isHostOnly | hasClients)) {
            return WorldSaveDecision.AutosaveSkipped;
        }
        return WorldSaveDecision.Autosave;
    }

    internal static ParkedPlayer[] Extract(ProjectData data) {
        ValuesDictionary value = data.ValuesDictionary.GetValue<ValuesDictionary>("Players").GetValue<ValuesDictionary>("Players");
        Dictionary<int, ValuesDictionary> dictionary = new Dictionary<int, ValuesDictionary>();
        foreach (EntityData item in data.EntityDataList?.EntitiesData ?? new List<EntityData>()) {
            if (item.ValuesDictionary.GetValue<object>("Player", null) is ValuesDictionary valuesDictionary && valuesDictionary.GetValue<object>("PlayerIndex", null) is int key) {
                dictionary.Add(key, item.ValuesDictionary);
            }
        }
        List<ParkedPlayer> list = new List<ParkedPlayer>();
        HashSet<int> hashSet = new HashSet<int>();
        foreach (KeyValuePair<string, object> item2 in value) {
            int num = int.Parse(item2.Key, CultureInfo.InvariantCulture);
            if (!hashSet.Add(num)) {
                throw new InvalidOperationException("Duplicate local player index.");
            }
            ValuesDictionary valueOrDefault = dictionary.GetValueOrDefault(num);
            list.Add(new ParkedPlayer(num, (ValuesDictionary)item2.Value, valueOrDefault?.DatabaseObject?.Name, valueOrDefault));
        }
        if (data.EntityDataList != null) {
            PlayerRecords.RemoveEntities(data.EntityDataList, hashSet);
        }
        value.Clear();
        return list.ToArray();
    }
}
