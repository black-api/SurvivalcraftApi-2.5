using System;
using System.Collections.Generic;

namespace Game;

public sealed class ClientRoster {
    private readonly Action<string> m_protocolViolation;

    private readonly SortedDictionary<int, RosterEntry> m_entries = new SortedDictionary<int, RosterEntry>();

    private int m_ownIndex = -1;

    private bool m_failed;

    public int OwnPlayerIndex => m_ownIndex;

    public int Count => m_entries.Count;

    public bool HasFailed => m_failed;

    public Func<int, bool> IsEntityPresent { get; set; }

    public event Action<RosterEntry> Added;

    public event Action<RosterEntry> Changed;

    public event Action<RosterEntry, DisconnectReason> Removed;

    public event Action ListReceived;

    public event Action<string> Notice;

    public ClientRoster(Action<string> protocolViolation) {
        m_protocolViolation = protocolViolation ?? throw new ArgumentNullException("protocolViolation");
    }

    public bool TryGetEntry(int index, out RosterEntry entry) {
        return m_entries.TryGetValue(index, out entry);
    }

    public void GetEntries(List<RosterEntry> entries) {
        ArgumentNullException.ThrowIfNull(entries, "result");
        foreach (RosterEntry value in m_entries.Values) {
            entries.Add(value);
        }
    }

    public void OnInfo(PlayerInfoMessage message) {
        ArgumentNullException.ThrowIfNull(message, "message");
        if (m_failed) {
            return;
        }
        int playerIndex = message.PlayerIndex;
        if (playerIndex < 0 || string.IsNullOrEmpty(message.Name) || message.Name.Length > 14 || !Enum.IsDefined(message.PlayerClass) || (message.Flags & -8) != 0) {
            Violation($"Invalid roster entry {playerIndex}");
            return;
        }
        bool flag = (message.Flags & 1) != 0;
        byte flags = (byte)(message.Flags & 3);
        string shownName = NameFilter.GetShownName(message.Name, playerIndex);
        string skinName = (NetworkSkins.IsBuiltInFor(message.PlayerClass, message.SkinName) ? message.SkinName : NetworkSkins.DefaultFor(message.PlayerClass));
        if (m_entries.TryGetValue(playerIndex, out var value)) {
            if (value.Class != message.PlayerClass) {
                Violation($"Roster entry {playerIndex} changed its class from {value.Class} to {message.PlayerClass}");
                return;
            }
            if (playerIndex == m_ownIndex != flag) {
                Violation($"Roster entry {playerIndex} changed IsYou");
                return;
            }
            value.Name = shownName;
            value.SkinName = skinName;
            value.Flags = flags;
            value.SpawnPosition = message.SpawnPosition;
            m_entries[playerIndex] = value;
            Changed?.Invoke(value);
            return;
        }
        if (flag && m_ownIndex >= 0) {
            Violation($"A second own roster entry {playerIndex} (own is {m_ownIndex})");
            return;
        }
        if (m_entries.Count >= 64) {
            Violation($"More than {64} roster entries");
            return;
        }
        if (flag) {
            m_ownIndex = playerIndex;
        }
        RosterEntry rosterEntry = new RosterEntry {
            PlayerIndex = playerIndex,
            Class = message.PlayerClass,
            Name = shownName,
            SkinName = skinName,
            Flags = flags,
            Level = 1f,
            SpawnPosition = message.SpawnPosition
        };
        m_entries.Add(playerIndex, rosterEntry);
        rosterEntry.Flags = message.Flags;
        Added?.Invoke(rosterEntry);
        if (!m_failed && !flag && (message.Flags & 4) != 0) {
            RaiseNotice(RosterNotices.Joined(rosterEntry.Name));
        }
    }

    public void OnLeft(PlayerLeftMessage message) {
        ArgumentNullException.ThrowIfNull(message, "message");
        if (m_failed || !m_entries.TryGetValue(message.PlayerIndex, out var value)) {
            return;
        }
        ClientRoster clientRoster;
        string format;
        if (message.PlayerIndex == m_ownIndex) {
            clientRoster = this;
            format = "PlayerLeft for the own player {0}";
        }
        else {
            Func<int, bool> isEntityPresent = IsEntityPresent;
            if (isEntityPresent == null || !isEntityPresent(message.PlayerIndex)) {
                m_entries.Remove(message.PlayerIndex);
                DisconnectReason reason = (DisconnectReason)message.Reason;
                Removed?.Invoke(value, reason);
                string text = RosterNotices.Left(value.Name, (DisconnectReason)message.Reason);
                if (!m_failed && text != null) {
                    RaiseNotice(text);
                }
                return;
            }
            clientRoster = this;
            format = "PlayerLeft for player {0} whose entity is still present";
        }
        clientRoster.Violation(string.Format(format, message.PlayerIndex));
    }

    public void OnList(PlayerListMessage message) {
        ArgumentNullException.ThrowIfNull(message, "message");
        if (m_failed) {
            return;
        }
        foreach (PlayerListEntry entry in message.Entries) {
            if (m_entries.TryGetValue(entry.PlayerIndex, out var value)) {
                value.Level = entry.Level;
                value.PingMs = entry.PingMs;
                m_entries[entry.PlayerIndex] = value;
            }
        }
        ListReceived?.Invoke();
    }

    public void RaiseNotice(string text) {
        Notice?.Invoke(text);
    }

    private void Violation(string reason) {
        m_failed = true;
        m_protocolViolation(reason);
    }
}
