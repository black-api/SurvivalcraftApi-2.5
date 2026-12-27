using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public class GamePlayerDirectory : IPlayerDirectory {
    private readonly SubsystemPlayers m_subsystemPlayers;

    public GamePlayerDirectory(SubsystemPlayers subsystemPlayers) {
        m_subsystemPlayers = subsystemPlayers ?? throw new ArgumentNullException("subsystemPlayers");
    }

    public void GetPlayers(List<RosterEntry> entries) {
        if (entries == null) {
            throw new ArgumentNullException("result");
        }
        ReadOnlyList<PlayerData> playersData = m_subsystemPlayers.PlayersData;
        for (int i = 0; i < playersData.Count; i++) {
            PlayerData playerData = playersData[i];
            NetworkClient owner = playerData.Owner;
            PlayerClass playerClass = ServerRoster.SanitizeClass(playerData.PlayerClass);
            int playerIndex = playerData.PlayerIndex;
            string name = NameFilter.GetShownName(ServerRoster.SanitizeName(playerData.Name, playerClass), playerData.PlayerIndex);
            string characterSkinName = playerData.CharacterSkinName;
            byte flags = (byte)((owner == null) ? 2 : 0);
            bool isPlaying = owner == null || owner.State == ServerJoinState.Playing;
            float level = playerData.Level;
            int pingMs = ((owner != null) ? NetworkManager.GetPingMs(owner) : 0);
            Vector3 spawnPosition = playerData.SpawnPosition;
            entries.Add(new RosterEntry {
                Name = name,
                SkinName = characterSkinName,
                Owner = owner,
                PlayerIndex = playerIndex,
                Class = playerClass,
                Level = level,
                PingMs = pingMs,
                Flags = flags,
                IsPlaying = isPlaying,
                SpawnPosition = spawnPosition
            });
        }
    }

    public static List<string> GetLocalNames(SubsystemPlayers subsystemPlayers) {
        List<string> list = new List<string>();
        if (subsystemPlayers == null) {
            return list;
        }
        ReadOnlyList<PlayerData> playersData = subsystemPlayers.PlayersData;
        for (int i = 0; i < playersData.Count; i++) {
            PlayerData playerData = playersData[i];
            if (playerData.IsLocal) {
                list.Add(NameFilter.GetShownName(ServerRoster.SanitizeName(playerData.Name, playerData.PlayerClass), playerData.PlayerIndex));
            }
        }
        AddParkedNames(subsystemPlayers, list);
        return list;
    }

    public void GetReservedNames(List<string> names) {
        if (names == null) {
            throw new ArgumentNullException("result");
        }
        AddParkedNames(m_subsystemPlayers, names);
    }

    private static void AddParkedNames(SubsystemPlayers subsystemPlayers, List<string> names) {
        foreach (ParkedPlayer item in subsystemPlayers.ParkedPlayers.Snapshot()) {
            names.Add(ServerRoster.SanitizeName(item.Name, item.PlayerClass));
        }
    }
}
