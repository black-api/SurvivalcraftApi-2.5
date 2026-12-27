using System;
using System.Globalization;

namespace Game;

public sealed class BanEntry {
    public readonly Guid Guid;

    public readonly string Name;

    public readonly DateTime Created;

    public readonly DateTime? Expires;

    public readonly string By;

    public BanEntry(Guid guid, string name, DateTime created, DateTime? expires, string by) {
        Guid = guid;
        Name = name ?? "";
        Created = created;
        Expires = expires;
        By = by ?? "";
    }

    public bool IsExpired(DateTime now) {
        if (!Expires.HasValue) {
            return false;
        }
        return Expires.Value <= now;
    }

    public int? GetRemainingMinutes(DateTime now) {
        DateTime? expires = Expires;
        if (expires.HasValue) {
            DateTime valueOrDefault = expires.GetValueOrDefault();
            return (int)Math.Max(1.0, Math.Min(2147483647.0, Math.Ceiling((valueOrDefault - now).TotalMinutes)));
        }
        return null;
    }

    public string GetReasonText(DateTime now) {
        int? remainingMinutes = GetRemainingMinutes(now);
        if (!remainingMinutes.HasValue) {
            return "";
        }
        return remainingMinutes.Value.ToString(CultureInfo.InvariantCulture);
    }

    public override string ToString() {
        return Name + " (" + Guid.ToString("N") + ") by " + By + " until " + (Expires.HasValue ? AccessList.FormatTime(Expires.Value) : "forever");
    }
}
