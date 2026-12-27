using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using Comms;
using Engine;

namespace Game;

public sealed class NetworkStatsRows {
    public const double RefreshPeriod = 1.0;

    private StackPanelWidget m_networkPanel;

    private bool m_networkShown;

    private NetworkSession m_networkSession;

    private FontTextWidget m_playersLabel;

    private FontTextWidget m_pingLabel;

    private FontTextWidget m_receivedLabel;

    private FontTextWidget m_sentLabel;

    private double m_nextNetworkUpdateTime;

    public NetworkStatsRows(StackPanelWidget networkPanel) {
        m_networkPanel = networkPanel ?? throw new ArgumentNullException("networkPanel");
    }

    public void Update() {
        double frameStartTime = Time.FrameStartTime;
        if (frameStartTime >= m_nextNetworkUpdateTime) {
            m_nextNetworkUpdateTime = frameStartTime + 1.0;
            Refresh();
        }
    }

    public void Refresh() {
        NetworkSession networkSession = NetworkManager.Session;
        if (networkSession != null && (networkSession.End != null || networkSession.Transport?.Peer == null)) {
            networkSession = null;
        }
        if (!m_networkShown || networkSession != m_networkSession) {
            BuildNetworkRows(networkSession);
        }
        if (networkSession != null) {
            DiagnosticStats wireStats = NetTransport.GetWireStats(networkSession.Transport.Peer);
            if (wireStats != null) {
                m_receivedLabel.Text = NetworkUi.FormatTraffic(Interlocked.Read(in wireStats.BytesReceived), Interlocked.Read(in wireStats.PacketsReceived));
                m_sentLabel.Text = NetworkUi.FormatTraffic(Interlocked.Read(in wireStats.BytesSent), Interlocked.Read(in wireStats.PacketsSent));
            }
            if (networkSession is ClientSession clientSession && m_pingLabel != null) {
                m_pingLabel.Text = NetworkUi.FormatPing(clientSession.Ping);
            }
            if (m_playersLabel != null) {
                m_playersLabel.Text = GetPlayersText(networkSession);
            }
        }
    }

    private static string GetPlayersText(NetworkSession session) {
        if (session is ServerSession { PlayersCount: var playersCount, Clients: var clients } serverSession) {
            return NetworkUi.FormatPlayersCount(playersCount - Enumerable.Count(clients, (NetworkClient c) => c.State == ServerJoinState.Leaving), Math.Min(serverSession.Settings.MaxPlayers, serverSession.HostPlayerLimit));
        }
        ClientSession clientSession = (ClientSession)session;
        List<RosterEntry> list = new List<RosterEntry>();
        NetworkManager.GetPlayerList(list);
        return NetworkUi.FormatPlayersCount(list.Count, clientSession.Info?.MaxPlayers ?? 0);
    }

    private void BuildNetworkRows(NetworkSession current) {
        m_networkShown = true;
        m_networkSession = current;
        m_sentLabel = null;
        m_receivedLabel = null;
        m_pingLabel = null;
        m_playersLabel = null;
        ServerSession serverSession = current as ServerSession;
        ClientSession clientSession = current as ClientSession;
        m_networkPanel.Children.Clear();
        NetworkRole role = serverSession != null ? NetworkRole.Server : clientSession != null ? NetworkRole.Client : NetworkRole.None;
        AddStat(NetworkUi.Text("NetworkUi.StatRole", "Network Role"), NetworkUi.GetMenuRole(role));
        if (clientSession == null && serverSession == null) {
            return;
        }
        string worldName;
        ServerInfo info = default;
        if (serverSession != null) {
            worldName = serverSession.BuildInfo().WorldName;
        }
        else {
            info = clientSession.Info;
            AcceptData accept = clientSession.Accept;
            if (accept != null) {
                worldName = WordList.GetShownWorldName(accept.WorldName, info?.HostName);
            }
            else {
                if (info == null) {
                    goto IL_0137;
                }
                worldName = WordList.GetShownWorldName(info.WorldName, info.HostName);
            }
        }
        string text = worldName;
        if (!string.IsNullOrEmpty(text)) {
            AddStat(NetworkUi.Text("NetworkUi.StatWorld", "World"), text);
        }
        if (clientSession != null && info != null && !string.IsNullOrEmpty(WordList.GetShownHostName(info.HostName))) {
            AddStat(NetworkUi.Text("NetworkUi.Host", "Host"), info.HostName);
        }
        goto IL_0137;
        IL_0137:
        int port = serverSession?.ActualPort ?? current.Transport.Peer.Address?.Port ?? 0;
        IPAddress address = default;
        try {
            address = LocalAddresses.GetIPv4Addresses().FirstOrDefault();
        }
        catch (Exception) {
        }
        AddStat(NetworkUi.Text("NetworkUi.StatAddress", "Address"), NetworkUi.FormatMenuAddress(address, port));
        m_playersLabel = AddStat(NetworkUi.Text("NetworkUi.ShowPlayers", "Players"), GetPlayersText(current));
        if (clientSession != null) {
            if (clientSession.Request != null) {
                AddStat(NetworkUi.Text("NetworkUi.StatServer", "Server"), clientSession.Request.Address.ToString());
            }
            m_pingLabel = AddStat(NetworkUi.Text("NetworkUi.StatPing", "Ping"), NetworkUi.FormatPing(clientSession.Ping));
        }
        m_receivedLabel = AddStat(NetworkUi.Text("NetworkUi.StatReceived", "Received"), "-");
        m_sentLabel = AddStat(NetworkUi.Text("NetworkUi.StatSent", "Sent"), "-");
    }

    private FontTextWidget AddStat(string title, string value) {
        FontTextWidget label = new() { Text = value };
        GameMenuDialog.AddStatRow(m_networkPanel, title, label);
        return label;
    }

    // 已发布的模组接口返回 LabelWidget。动态网络值使用上方的纯文本入口，避免将房间名解析为本地化键。
    public static LabelWidget AddStat(ContainerWidget containerWidget, string title, string value1, string value2, Color color) {
        LabelWidget label = new() { Text = value1, Color = color };
        GameMenuDialog.AddStatRow(containerWidget, title, label, value2);
        return label;
    }
}
