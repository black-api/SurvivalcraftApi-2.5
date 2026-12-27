using System;
using System.Collections.Generic;

namespace Game;

internal interface IPlayerRecordStore {
    IEnumerable<AdminPlayer> GetOfflineRecords();

    bool AddReport(Guid target, Guid reporter, ReportCategory category);

    PlayerReports GetReports(Guid target);

    bool ForgetRecord(Guid guid);
}
