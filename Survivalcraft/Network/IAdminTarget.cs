using System;
using System.Collections.Generic;

namespace Game;

internal interface IAdminTarget {
    AccessList Access { get; }

    DateTime UtcNow { get; }

    IEnumerable<AdminPlayer> GetOnlinePlayers();

    IEnumerable<AdminPlayer> GetOfflineRecords();

    bool Disconnect(Guid guid, DisconnectReason reason, string detail);

    bool ForgetRecord(Guid guid);

    void SaveAccess();
}
