using System;
using System.Collections.Generic;
using System.Linq;
using Engine;

namespace Game;

public sealed class ServerRoster {
    private sealed class SentEntry {
        public NetworkClient Owner;

        public string Name;

        public PlayerClass Class;

        public string SkinName;

        public RosterFlags Flags;

        public Vector3 SpawnPosition;
    }

    private sealed class ClientView {
        public NetworkClient Client;

        public readonly Dictionary<int, SentEntry> Entries = new Dictionary<int, SentEntry>();

        public bool ListDue = true;

        public bool CapLogged;
    }

    private readonly IPlayerDirectory m_directory;

    private readonly NetTransport m_transport;

    private readonly List<ClientView> m_views = new List<ClientView>();

    private readonly Dictionary<int, DisconnectReason> m_removedReasons = new Dictionary<int, DisconnectReason>();

    private readonly HashSet<int> m_replaced = new HashSet<int>();

    private readonly List<int> m_expiredReasons = new List<int>();

    private readonly Dictionary<int, NetworkClient> m_playing = new Dictionary<int, NetworkClient>();

    private readonly HashSet<int> m_localPlayers = new HashSet<int>();

    private readonly List<RosterEntry> m_entries = new List<RosterEntry>();

    private readonly SortedDictionary<int, RosterEntry> m_current = new SortedDictionary<int, RosterEntry>();

    private readonly List<int> m_sentIndices = new List<int>();

    private readonly HashSet<int> m_warned = new HashSet<int>();

    private double m_nextListTime = double.MinValue;

    private bool m_ticked;

    public int InfoMessagesSent { get; private set; }

    public int LeftMessagesSent { get; private set; }

    public int ListMessagesSent { get; private set; }

    public int ClientsCount => m_views.Count;

    public event Action<string> Notice;

    public ServerRoster(IPlayerDirectory directory, NetTransport transport) {
        if (directory == null) {
            throw new ArgumentNullException("directory");
        }
        if (transport == null) {
            throw new ArgumentNullException("transport");
        }
        m_directory = directory;
        m_transport = transport;
    }

    public void AddClient(NetworkClient client) {
        if (client == null) {
            throw new ArgumentNullException("client");
        }
        if (FindView(client) == null) {
            m_views.Add(new ClientView {
                Client = client
            });
        }
    }

    public void RemoveClient(NetworkClient client) {
        ClientView clientView = FindView(client);
        if (clientView != null) {
            m_views.Remove(clientView);
        }
    }

    public void PlayerRemoved(int index, DisconnectReason reason) {
        m_removedReasons[index] = reason;
    }

    public bool HasEntry(NetworkClient client, int index) {
        return FindView(client)?.Entries.ContainsKey(index) ?? false;
    }

    public void Tick(double now) {
        ReadDirectory();
        HashSet<int> hashSet = new HashSet<int>();
        foreach (RosterEntry value2 in m_current.Values) {
            if (value2.Owner != null && value2.IsPlaying && (!m_playing.TryGetValue(value2.PlayerIndex, out var value) || value != value2.Owner)) {
                hashSet.Add(value2.PlayerIndex);
            }
        }
        m_playing.Clear();
        foreach (RosterEntry value3 in m_current.Values) {
            if (value3.Owner != null && value3.IsPlaying) {
                m_playing[value3.PlayerIndex] = value3.Owner;
            }
        }
        HashSet<int> hashSet2 = new HashSet<int>();
        foreach (RosterEntry value4 in m_current.Values) {
            if (value4.Owner == null && m_ticked && !m_localPlayers.Contains(value4.PlayerIndex)) {
                hashSet2.Add(value4.PlayerIndex);
            }
        }
        m_localPlayers.Clear();
        foreach (RosterEntry value5 in m_current.Values) {
            if (value5.Owner == null) {
                m_localPlayers.Add(value5.PlayerIndex);
            }
        }
        m_ticked = true;
        bool flag = now >= m_nextListTime;
        ClientView[] array = m_views.ToArray();
        foreach (ClientView clientView in array) {
            if (clientView.Client.State != ServerJoinState.Leaving && clientView.Client.Bundler != null && !clientView.Client.Bundler.IsForgotten) {
                SendRemovals(clientView);
                SendAdditions(clientView, hashSet, hashSet2);
                if (flag || clientView.ListDue) {
                    SendList(clientView);
                    clientView.ListDue = false;
                }
            }
        }
        Action<string> action;
        if ((action = Notice) != null) {
            IEnumerator<int> enumerator2 = ((IEnumerable<int>)hashSet).GetEnumerator();
            try {
                while (enumerator2.MoveNext()) {
                    action(RosterNotices.Joined(m_current[enumerator2.Current].Name));
                }
            }
            finally {
                enumerator2.Dispose();
            }
        }
        m_expiredReasons.Clear();
        foreach (int key in m_removedReasons.Keys) {
            if (!m_current.ContainsKey(key) || m_replaced.Contains(key)) {
                m_expiredReasons.Add(key);
            }
        }
        foreach (int expiredReason in m_expiredReasons) {
            m_removedReasons.Remove(expiredReason);
        }
        m_replaced.Clear();
        if (flag) {
            double num = m_nextListTime + 2.0;
            if (!(num > now)) {
                num = now + 2.0;
            }
            m_nextListTime = num;
        }
    }

    public void GetEntries(List<RosterEntry> entries) {
        if (entries == null) {
            throw new ArgumentNullException("result");
        }
        ReadDirectory();
        foreach (RosterEntry value in m_current.Values) {
            RosterEntry item = value;
            item.Flags = (byte)((value.Owner == null) ? 2 : 0);
            entries.Add(item);
        }
    }

    public static PlayerClass SanitizeClass(PlayerClass playerClass) {
        if (!Enum.IsDefined(typeof(PlayerClass), playerClass)) {
            return PlayerClass.Female;
        }
        return playerClass;
    }

    public static string SanitizeName(string name, PlayerClass playerClass) {
        string text = PlayerTextMessage.SanitizeText(name, 14, allowNewline: false);
        if (text.Length <= 0) {
            return CharacterSkinsManager.GetDisplayName(NetworkSkins.DefaultFor(SanitizeClass(playerClass)));
        }
        return text;
    }

    private void ReadDirectory() {
        m_entries.Clear();
        m_directory.GetPlayers(m_entries);
        m_current.Clear();
        foreach (RosterEntry entry in m_entries) {
            int playerIndex = entry.PlayerIndex;
            if (playerIndex < 0 || m_current.ContainsKey(playerIndex)) {
                if (m_warned.Add(playerIndex)) {
                    Log.Warning($"Roster: player {entry.PlayerIndex} (\"{entry.Name}\", {entry.Class}) skipped (Net/Session)");
                }
                continue;
            }
            RosterEntry value = entry;
            value.Class = SanitizeClass(entry.Class);
            value.Name = NameFilter.GetShownName(SanitizeName(entry.Name, value.Class), playerIndex);
            if ((value.Class != entry.Class || PlayerTextMessage.SanitizeText(entry.Name, 14, allowNewline: false).Length == 0) && m_warned.Add(playerIndex)) {
                Log.Warning($"Roster: player {entry.PlayerIndex} (\"{entry.Name}\", {entry.Class}) sanitized to \"{value.Name}\", {value.Class} (Net/Session)");
            }
            if (!NetworkSkins.IsBuiltInFor(value.Class, value.SkinName)) {
                value.SkinName = NetworkSkins.DefaultFor(value.Class);
            }
            if (value.Owner == null) {
                value.IsPlaying = true;
            }
            m_current.Add(playerIndex, value);
        }
    }

    private void SendRemovals(ClientView view) {
        m_sentIndices.Clear();
        m_sentIndices.AddRange(view.Entries.Keys);
        m_sentIndices.Sort();
        foreach (int sentIndex in m_sentIndices) {
            SentEntry sentEntry = view.Entries[sentIndex];
            bool flag = m_current.TryGetValue(sentIndex, out var value);
            if (!flag || value.Owner != sentEntry.Owner || value.Class != sentEntry.Class) {
                m_removedReasons.TryGetValue(sentIndex, out var value2);
                PlayerLeftMessage playerLeftMessage = (PlayerLeftMessage)MessageRegistry.Get(typeof(PlayerLeftMessage)).Rent();
                playerLeftMessage.PlayerIndex = sentIndex;
                playerLeftMessage.Reason = (byte)value2;
                m_transport.Send(view.Client, playerLeftMessage);
                LeftMessagesSent++;
                view.Entries.Remove(sentIndex);
                if (flag) {
                    m_replaced.Add(sentIndex);
                }
            }
        }
    }

    private void SendAdditions(ClientView view, HashSet<int> joined, HashSet<int> localJoined) {
        foreach (RosterEntry item in m_current.Values.Where((RosterEntry e) => e.Owner == view.Client).Concat(m_current.Values.Where((RosterEntry e) => e.Owner != view.Client))) {
            bool flag = view.Entries.TryGetValue(item.PlayerIndex, out var value);
            bool flag2 = item.Owner == view.Client;
            if (!flag && !flag2 && item.Owner != null && !item.IsPlaying) {
                continue;
            }
            RosterFlags rosterFlags = ((item.Owner == null) ? RosterFlags.IsHost : RosterFlags.None);
            if (flag2) {
                rosterFlags |= RosterFlags.IsYou;
            }
            if (flag) {
                if (!(value.Name == item.Name) || !(value.SkinName == item.SkinName) || value.Flags != rosterFlags || !(value.SpawnPosition == NetSerialization.ClampPosition(item.SpawnPosition))) {
                    SendInfo(view.Client, item, rosterFlags);
                    value.Name = item.Name;
                    value.SkinName = item.SkinName;
                    value.Flags = rosterFlags;
                    value.SpawnPosition = NetSerialization.ClampPosition(item.SpawnPosition);
                }
            }
            else if (view.Entries.Count >= 64) {
                if (!view.CapLogged) {
                    Log.Warning($"Roster of {view.Client}: more than {64} entries (Net/Session)");
                }
                view.CapLogged = true;
            }
            else {
                bool flag3 = !flag2 && (joined.Contains(item.PlayerIndex) || localJoined.Contains(item.PlayerIndex));
                SendInfo(view.Client, item, flag3 ? (rosterFlags | RosterFlags.IsJoin) : rosterFlags);
                view.Entries.Add(item.PlayerIndex, new SentEntry {
                    Owner = item.Owner,
                    Name = item.Name,
                    Class = item.Class,
                    SkinName = item.SkinName,
                    Flags = rosterFlags,
                    SpawnPosition = NetSerialization.ClampPosition(item.SpawnPosition)
                });
            }
        }
    }

    private void SendInfo(NetworkClient client, RosterEntry entry, RosterFlags flags) {
        PlayerInfoMessage playerInfoMessage = (PlayerInfoMessage)MessageRegistry.Get(typeof(PlayerInfoMessage)).Rent();
        playerInfoMessage.PlayerIndex = entry.PlayerIndex;
        playerInfoMessage.Name = entry.Name;
        playerInfoMessage.PlayerClass = entry.Class;
        playerInfoMessage.SkinName = entry.SkinName;
        playerInfoMessage.Flags = (byte)flags;
        playerInfoMessage.SpawnPosition = entry.SpawnPosition;
        m_transport.Send(client, playerInfoMessage);
        InfoMessagesSent++;
    }

    private void SendList(ClientView view) {
        PlayerListMessage playerListMessage = (PlayerListMessage)MessageRegistry.Get(typeof(PlayerListMessage)).Rent();
        playerListMessage.Entries.Clear();
        foreach (KeyValuePair<int, SentEntry> item in view.Entries.OrderBy((KeyValuePair<int, SentEntry> pair) => pair.Key)) {
            if (m_current.TryGetValue(item.Key, out var value)) {
                playerListMessage.Entries.Add(new PlayerListEntry(item.Key, ToWireLevel(value.Level), Math.Clamp(value.PingMs, 0, 65535)));
            }
        }
        m_transport.Send(view.Client, playerListMessage);
        ListMessagesSent++;
    }

    public static int ToWireLevel(float level) {
        if (float.IsNaN(level) || level <= 0f) {
            return 0;
        }
        if (level >= 65535f) {
            return 65535;
        }
        return (int)Math.Floor(level);
    }

    private ClientView FindView(NetworkClient client) {
        foreach (ClientView view in m_views) {
            if (view.Client == client) {
                return view;
            }
        }
        return null;
    }
}
