using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Engine;

namespace Game;

internal static class AdminCommands {
    public const int MinGuidPrefix = 8;

    public static string KickLine(Guid id) {
        return "kick " + id.ToString("N");
    }

    public static string BanLine(Guid id, int? minutes) {
        return "ban " + id.ToString("N") + (minutes.HasValue ? (" " + minutes.Value.ToString(CultureInfo.InvariantCulture)) : "");
    }

    public static string UnbanLine(Guid id) {
        return "unban " + id.ToString("N");
    }

    public static string ForgetLine(Guid id) {
        return "forget " + id.ToString("N");
    }

    public static AdminResult Execute(IAdminTarget server, CommandSource by, string line) {
        ArgumentNullException.ThrowIfNull(server, "server");
        AdminResult adminResult = Run(server, by, line);
        if (!adminResult.Success) {
            Log.Warning("Admin {0}: \"{1}\" failed: {2} (Net/Security)", by, line, adminResult.Text);
        }
        else {
            Log.Information("Admin {0}: \"{1}\": {2} (Net/Security)", by, line, adminResult.Text);
        }
        return adminResult;
    }

    private static AdminResult Run(IAdminTarget target, CommandSource by, string line) {
        if (!Tokenize(line, out var tokens)) {
            return Fail("Unclosed quote.");
        }
        if (tokens.Count == 0) {
            return Fail("Empty command.");
        }
        switch (tokens[0].ToLowerInvariant()) {
        case "kick":
            if (tokens.Count != 2) {
                return Fail("Usage: kick <player>");
            }
            return Kick(target, tokens[1]);
        case "ban": {
            int minutes = 0;
            if (tokens.Count == 3 && !TryParseMinutes(tokens[2], out minutes)) {
                return Fail("Minutes must be a whole number above 0.");
            }
            int count = tokens.Count;
            if (count < 2 || count > 3) {
                return Fail("Usage: ban <player> [minutes]");
            }
            return Ban(target, by, tokens[1], (tokens.Count == 3) ? new int?(minutes) : ((int?)null));
        }
        case "unban":
            if (tokens.Count != 2) {
                return Fail("Usage: unban <player>");
            }
            return Unban(target, tokens[1]);
        case "forget":
            if (tokens.Count != 2) {
                return Fail("Usage: forget <player>");
            }
            return Forget(target, tokens[1]);
        case "list":
            if (tokens.Count != 1) {
                return Fail("Usage: list");
            }
            return List(target);
        default:
            return Fail("Unknown command " + tokens[0] + ".");
        }
    }

    private static AdminResult Kick(IAdminTarget target, string key) {
        string text = Resolve(target, key, out var player, out var online);
        if (text != null) {
            return Fail(text);
        }
        if (online && target.Disconnect(player.Guid, DisconnectReason.Kicked, "")) {
            return new AdminResult(success: true, "Kicked " + player.Name + ".");
        }
        return Fail(player.Name + " is not online.");
    }

    private static AdminResult Ban(IAdminTarget target, CommandSource by, string key, int? minutes) {
        string text = Resolve(target, key, out var player, out var online);
        if (text != null) {
            return Fail(text);
        }
        DateTime utcNow = target.UtcNow;
        BanEntry banEntry = target.Access.Ban(player.Guid, player.Name, minutes, by.ToString(), utcNow);
        if (banEntry == null) {
            return Fail("The ban list is full (" + 1024 + ").");
        }
        string text2 = "Banned " + player.Name + (minutes.HasValue ? (" for " + minutes.Value.ToString(CultureInfo.InvariantCulture) + " minutes.") : ".");
        string text3 = Save(target);
        if (online) {
            target.Disconnect(player.Guid, DisconnectReason.Banned, banEntry.GetReasonText(utcNow));
        }
        if (text3 != null) {
            return new AdminResult(success: false, text2 + " " + text3);
        }
        return new AdminResult(success: true, text2);
    }

    private static AdminResult Unban(IAdminTarget target, string key) {
        BanEntry[] source = target.Access.GetBans(target.UtcNow).ToArray();
        BanEntry[] array = source.Where((BanEntry b) => b.Name == key).ToArray();
        if (array.Length == 0) {
            string prefix = NormalizeGuidPrefix(key);
            if (prefix != null) {
                array = source.Where((BanEntry b) => b.Guid.ToString("N").StartsWith(prefix, StringComparison.Ordinal)).ToArray();
            }
        }
        if (array.Length == 0) {
            return Fail("No ban of " + key + ".");
        }
        if (array.Length > 1) {
            return Fail(Ambiguous(key, array.Length));
        }
        target.Access.Unban(array[0].Guid);
        string text = "Unbanned " + array[0].Name + ".";
        string text2 = Save(target);
        if (text2 != null) {
            return new AdminResult(success: false, text + " " + text2);
        }
        return new AdminResult(success: true, text);
    }

    private static AdminResult Forget(IAdminTarget target, string key) {
        string text = Resolve(target, key, out var player, out var online);
        if (text != null) {
            return Fail(text);
        }
        if (online) {
            return Fail(player.Name + " is online.");
        }
        if (target.ForgetRecord(player.Guid)) {
            return new AdminResult(success: true, "Forgot " + player.Name + ".");
        }
        return Fail("No record of " + player.Name + ".");
    }

    private static AdminResult List(IAdminTarget target) {
        AdminPlayer[] array = target.GetOnlinePlayers().ToArray();
        StringBuilder stringBuilder = new StringBuilder();
        stringBuilder.Append(array.Length.ToString(CultureInfo.InvariantCulture));
        stringBuilder.Append((array.Length == 1) ? " player online" : " players online");
        AdminPlayer[] array2 = array;
        for (int i = 0; i < array2.Length; i++)
        {
            AdminPlayer adminPlayer = array2[i];
            stringBuilder.Append('\n');
            stringBuilder.Append(adminPlayer.Name);
            stringBuilder.Append(' ');
            stringBuilder.Append((adminPlayer.PingMs >= 0) ? (adminPlayer.PingMs + " ms") : "? ms");
            stringBuilder.Append(' ');
            stringBuilder.Append(adminPlayer.Guid.ToString("N").Substring(0, 8));
        }
        return new AdminResult(success: true, stringBuilder.ToString());
    }

    private static string Resolve(IAdminTarget target, string key, out AdminPlayer player, out bool online) {
        AdminPlayer[] onlinePlayers = target.GetOnlinePlayers().ToArray();
        AdminPlayer[] array = (from p in target.GetOfflineRecords()
            where !onlinePlayers.Any((AdminPlayer q) => q.Guid == p.Guid)
            select p).ToArray();
        player = default;
        online = false;
        AdminPlayer[] array2 = onlinePlayers.Where((AdminPlayer p) => p.Name == key).ToArray();
        if (array2.Length == 0) {
            array2 = array.Where((AdminPlayer p) => p.Name == key).ToArray();
        }
        if (array2.Length == 0) {
            string prefix = NormalizeGuidPrefix(key);
            if (prefix != null) {
                array2 = (from p in onlinePlayers.Concat(array)
                    where p.Guid.ToString("N").StartsWith(prefix, StringComparison.Ordinal)
                    select p).ToArray();
            }
        }
        if (array2.Length == 0) {
            return "No player " + key + ".";
        }
        if (array2.Length > 1) {
            return Ambiguous(key, array2.Length);
        }
        AdminPlayer match = array2[0];
        player = match;
        online = onlinePlayers.Any((AdminPlayer q) => q.Guid == match.Guid);
        return null;
    }

    internal static string NormalizeGuidPrefix(string text) {
        string text2 = text.Replace("-", "").ToLowerInvariant();
        if (text2.Length < 8 || text2.Length > 32) {
            return null;
        }
        string text3 = text2;
        foreach (char c in text3) {
            if ((c < '0' || c > '9') && (c < 'a' || c > 'f')) {
                return null;
            }
        }
        return text2;
    }

    private static bool TryParseMinutes(string text, out int minutes) {
        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out minutes)) {
            return minutes > 0;
        }
        return false;
    }

    internal static bool Tokenize(string line, out List<string> tokens) {
        tokens = new List<string>();
        int i = 0;
        while (i < line.Length) {
            char c = line[i];
            if (char.IsWhiteSpace(c)) {
                i++;
                continue;
            }
            if (c == '"') {
                int num = i + 1;
                int num2 = line.IndexOf('"', num);
                if (num2 < 0) {
                    return false;
                }
                tokens.Add(line.Substring(num, num2 - num));
                i = num2 + 1;
                continue;
            }
            int num3 = i;
            for (; i < line.Length; i++)
            {
                char c2 = line[i];
                if (char.IsWhiteSpace(c2) || c2 == '"') {
                    break;
                }
            }
            tokens.Add(line.Substring(num3, i - num3));
        }
        return true;
    }

    private static string Save(IAdminTarget target) {
        try {
            target.SaveAccess();
            return null;
        }
        catch (Exception ex) {
            return "The ban list could not be saved and holds only until the server stops: " + ex.Message;
        }
    }

    private static string Ambiguous(string key, int count) {
        return count.ToString(CultureInfo.InvariantCulture) + " players match " + key + "; use a longer GUID prefix.";
    }

    private static AdminResult Fail(string text) {
        return new AdminResult(success: false, text);
    }
}
