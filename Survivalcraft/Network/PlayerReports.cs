using System;
using System.Collections.Generic;
using System.Linq;
using TemplatesDatabase;

namespace Game;

public enum ReportCategory { BadLanguage, Griefing, Cheating, Spam, Other }

public sealed class PlayerReports {
    public static readonly ReportCategory[] Categories = Enum.GetValues<ReportCategory>();
    private static readonly string[] Names = ["Bad language", "Griefing", "Cheating", "Spam", "Other"];
    private readonly List<Guid>[] m_reporters = new List<Guid>[Names.Length];

    public int Count { get; private set; }
    public static bool IsValid(ReportCategory category) => (uint)category < Names.Length;
    public static string GetName(ReportCategory category) => IsValid(category) ? Names[(int)category] : category.ToString();
    public int GetCount(ReportCategory category) => IsValid(category) ? m_reporters[(int)category]?.Count ?? 0 : 0;
    public bool HasReporter(Guid guid) => m_reporters.Any(list => list?.Contains(guid) == true);

    public bool Add(Guid reporter, ReportCategory category) {
        if (reporter == Guid.Empty || !IsValid(category) || Count >= 64 || HasReporter(reporter))
            return false;
        (m_reporters[(int)category] ??= []).Add(reporter);
        Count++;
        return true;
    }

    public static string GetNotice(string reporter, string target, ReportCategory category, int count) {
        string text = $"{reporter} reported {target}: {GetName(category)}";
        return count > 1 ? text + $"\n{target}: {count} reports for {GetName(category)}" : text;
    }

    public static string ToOneLine(string text) {
        if (text == null || !text.Contains('\n'))
            return text;
        string[] lines = text.Split('\n');
        return lines[0] + " (" + string.Join(", ", lines.Skip(1)) + ")";
    }

    public static string GetConfirmText(string target, ReportCategory category) =>
        $"Report {target} for {GetName(category).ToLowerInvariant()}?";

    public string GetCountsText() => Count == 0 ? "" : "Reported: " + string.Join(", ",
        Categories.Where(c => GetCount(c) > 0).OrderByDescending(GetCount).Select(c => $"{GetName(c)} x{GetCount(c)}"));

    public ValuesDictionary Write() {
        var data = new ValuesDictionary();
        foreach (ReportCategory category in Categories) {
            if (m_reporters[(int)category] is { } list)
                data.SetValue(category.ToString(), string.Join(";", list.Select(g => g.ToString("N"))));
        }
        return data;
    }

    public static PlayerReports Read(ValuesDictionary data) {
        var reports = new PlayerReports();
        if (data != null) {
            foreach (ReportCategory category in Categories) {
                if (data.GetValue<object>(category.ToString(), null) is not string text)
                    continue;
                foreach (string value in text.Split(';'))
                    if (Guid.TryParseExact(value.Trim(), "N", out Guid guid))
                        reports.Add(guid, category);
            }
        }
        return reports;
    }

    public static PlayerReports ReadFrom(ValuesDictionary record) =>
        Read(record?.GetValue<object>("Reports", null) as ValuesDictionary);
}
