using System;
using System.Collections.Generic;
using System.Linq;

namespace Game;

internal sealed class ServerAdminTarget : IAdminTarget {
    private readonly ServerSession m_session;

    public AccessList Access => m_session.Access;

    public DateTime UtcNow => m_session.UtcClock();

    public ServerAdminTarget(ServerSession session) {
        m_session = session;
    }

    public IEnumerable<AdminPlayer> GetOnlinePlayers() {
        List<AdminPlayer> list = new List<AdminPlayer>();
        foreach (NetworkClient client in m_session.Clients) {
            if (client.State != ServerJoinState.Leaving) {
                list.Add(new AdminPlayer(client.PlayerGuid, client.Name, NetworkManager.GetPingMs(client),
                    reports: m_session.Records?.GetReports(client.PlayerGuid)));
            }
        }
        return list;
    }

    public IEnumerable<AdminPlayer> GetOfflineRecords() {
        IPlayerRecordStore records;
        if ((records = m_session.Records) == null) {
            return new AdminPlayer[0];
        }
        HashSet<Guid> online = new HashSet<Guid>();
        foreach (NetworkClient client in m_session.Clients) {
            if (client.State != ServerJoinState.Pending && client.State != ServerJoinState.Leaving) {
                online.Add(client.PlayerGuid);
            }
        }
        return (from p in records.GetOfflineRecords()
            where !online.Contains(p.Guid)
            select p).ToList();
    }

    public bool Disconnect(Guid guid, DisconnectReason reason, string detail) {
        foreach (NetworkClient client in m_session.Clients) {
            if (client.PlayerGuid == guid && client.State != ServerJoinState.Leaving) {
                m_session.Kick(client, reason, detail);
                return true;
            }
        }
        return false;
    }

    public bool ForgetRecord(Guid guid) {
        return m_session.Records?.ForgetRecord(guid) ?? false;
    }

    public void SaveAccess() {
        m_session.SaveAccess();
    }
}
