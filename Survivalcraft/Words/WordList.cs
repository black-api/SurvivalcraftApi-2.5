using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Engine;

namespace Game;

internal static class WordList {
    private const string Punctuation = ".,!?:;-+/=%'()[]{}<>^";
    private static readonly string[] Smileys = [":)", ":(", ";)", ":D", ":P"];
    private static readonly string[] Endings = ["s", "re", "ll", "ve", "d", "m", "t"];
    private static IList<string> m_words;
    private static HashSet<string> m_lowerWords;
    private static HashSet<string> m_badWords;
    private static List<string[]> m_badPhrases;

    public static bool IsInUse => NetworkManager.Role != NetworkRole.None;
    public static IList<string> Words {
        get {
            Load();
            return m_words;
        }
    }

    public static List<string> ReadLines(string data) =>
        data.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim()).Where(s => s.Length > 0 && s[0] != '#').ToList();

    private static void Load() {
        if (m_words != null)
            return;
        LoadBuiltIn();
        SetLists(m_builtInWords, BuiltInBadWords, m_signBadWords);
    }

    private static List<string> m_builtInWords;
    private static List<string> m_signBadWords;
    private static IList<string> m_builtInBadWords;
    public static IList<string> BuiltInBadWords {
        get {
            LoadBuiltIn();
            return m_builtInBadWords;
        }
    }

    public static void ApplyChanges(WordChanges changes) {
        LoadBuiltIn();
        if (changes == null) {
            SetLists(m_builtInWords, BuiltInBadWords, m_signBadWords);
            NameFilter.SetBadWords(BuiltInBadWords);
            return;
        }
        HashSet<string> removed = new(changes.Removed, StringComparer.OrdinalIgnoreCase);
        List<string> words = m_builtInWords.Where(w => !removed.Contains(w))
            .Concat(changes.Added).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        List<string> bad = BuiltInBadWords.Concat(changes.BadWords).ToList();
        SetLists(words, bad, m_signBadWords);
        NameFilter.SetBadWords(bad);
    }

    public static void LoadBuiltIn() {
        if (m_builtInWords != null)
            return;
        List<string> words = ReadLines(ContentManager.Get<string>("Words"));
        List<string> bad = ReadLines(ContentManager.Get<string>("BadWords"));
        List<string> signs;
        try {
            signs = ReadLines(ContentManager.Get<string>("SignBadWords"));
        }
        catch (Exception ex) {
            Log.Warning("Sign bad words not loaded: {0}", ex.Message);
            signs = [];
        }
        SetBuiltInLists(words, bad, signs);
    }

    internal static void SetBuiltInLists(IList<string> words, IEnumerable<string> badWords, IEnumerable<string> signBadWords) {
        m_builtInWords = words.ToList();
        m_builtInBadWords = badWords.ToList();
        m_signBadWords = signBadWords.ToList();
    }

    public static void SetLists(IList<string> words, IEnumerable<string> badWords, IEnumerable<string> signBadWords = null) {
        m_words = words;
        m_lowerWords = new HashSet<string>(words.Select(w => w.ToLowerInvariant()));
        m_badWords = [];
        m_badPhrases = [];
        foreach (string word in badWords.Concat(signBadWords ?? [])) {
            string lower = word.ToLowerInvariant();
            if (lower.Contains(' '))
                m_badPhrases.Add(lower.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            else if (lower.Length > 0)
                m_badWords.Add(lower);
        }
    }

    public static bool IsAllowed(string text) {
        if (string.IsNullOrEmpty(text))
            return true;
        Load();
        foreach (string line in text.Split('\n')) {
            if (line.Length > 0 && !line.Split(' ').All(token => IsTokenAllowed(token, m_lowerWords)))
                return false;
        }
        return CheckCombinations(text.Replace('\n', ' ')) == null;
    }

    private readonly record struct Unit(string Text, string Before, char First, char Last);

    private static List<Unit> SplitUnits(string token) {
        List<Unit> result = new();
        int pos = 0;
        while (pos < token.Length) {
            int before = pos;
            while (pos < token.Length && Punctuation.Contains(token[pos]))
                pos++;
            if (pos == token.Length)
                break;
            int start = pos;
            while (pos < token.Length && IsUnitChar(token[pos]))
                pos++;
            if (pos == start)
                return null;
            result.Add(new Unit(UnitText(token, start, pos), token[before..start], token[start], token[pos-1]));
        }
        return result;
    }

    public static bool IsTokenAllowed(string token, HashSet<string> words) {
        if ((token.Length == 1 && "<>^-".Contains(token[0])) || Smileys.Contains(token))
            return true;
        List<Unit> units = SplitUnits(token);
        if (units == null || units.Count == 0)
            return false;
        for (int i = 0; i < units.Count; i++) {
            Unit unit = units[i];
            if (i > 0 && unit.Before.Contains('.') && !char.IsAsciiDigit(units[i - 1].Last) && !char.IsAsciiDigit(unit.First))
                return false;
            if (i + 1 < units.Count && units[i + 1].Before == "'" && IsContraction(unit.Text, units[i + 1].Text, words)) {
                i++;
                continue;
            }
            if (!IsUnitAllowed(unit.Text, words))
                return false;
        }
        return true;
    }

    public static bool IsUnitChar(char c) => char.IsAsciiLetterOrDigit(c) || "|*#_".Contains(c);

    private static string UnitText(string text, int start, int end) {
        StringBuilder result = new(end - start);
        for (int i = start; i < end; i++) {
            char c = text[i];
            if ("*#_".Contains(c))
                c = '*';
            else if (c == '|' && ((i > start && char.IsAsciiLetter(text[i - 1])) || (i+1 < end && char.IsAsciiLetter(text[i + 1]))))
                c = 'i';
            result.Append(char.ToLowerInvariant(c));
        }
        return result.ToString();
    }

    private static bool IsUnitAllowed(string unit, HashSet<string> words) {
        if (unit.Any(char.IsAsciiDigit))
            return unit.All(char.IsAsciiDigit);
        return unit.Split('*').All(part => part.Length == 0 || words.Contains(part))
            && (!unit.Contains('*') || !ContainsBadWord(unit));
    }

    private static bool IsContraction(string stem, string suffix, HashSet<string> words) =>
        Endings.Contains(suffix) && stem.All(char.IsAsciiLetter)
        && (words.Contains(stem) || (suffix == "t" && stem.Length > 1 && stem.EndsWith('n') && words.Contains(stem[..^1])));

    private static bool Matches(string text, int offset, string pattern) {
        for (int i = 0; i < pattern.Length; i++)
            if (text[offset + i] != '*' && text[offset + i] != pattern[i])
                return false;
        return true;
    }

    public static bool ContainsBadWord(string text) {
        Load();
        foreach (string word in m_badWords)
            for (int i = 0; i <= text.Length - word.Length; i++)
                if (Matches(text, i, word))
                    return true;
        return false;
    }

    private static bool IsBadWord(string text) => text.Contains('*')
        ? m_badWords.Any(word => word.Length == text.Length && Matches(text, 0, word))
        : m_badWords.Contains(text);

    public static string CheckCombinations(string text) {
        Load();
        List<string> units = new();
        for (int i = 0; i < text.Length;) {
            if (!IsUnitChar(text[i])) {
                i++;
                continue;
            }
            int start = i++;
            while (i < text.Length && IsUnitChar(text[i]))
                i++;
            string unit = UnitText(text, start, i);
            if (!unit.Any(char.IsAsciiDigit))
                units.Add(unit);
        }
        for (int i = 0; i < units.Count; i++) {
            string combined = units[i];
            for (int j = i + 1; j < units.Count && j <= i + 2; j++) {
                combined += units[j];
                if (IsBadWord(combined))
                    return "Choose other words";
            }
            foreach (string[] phrase in m_badPhrases) {
                if (i + phrase.Length > units.Count)
                    continue;
                int j = 0;
                while (j < phrase.Length && phrase[j].Length == units[i + j].Length && Matches(units[i + j], 0, phrase[j]))
                    j++;
                if (j == phrase.Length)
                    return "Choose other words";
            }
        }
        return null;
    }

    public static string Clean(string text) => CleanName(text, "");
    public static string CleanName(string text, string fallback) =>
        !string.IsNullOrEmpty(text) && !text.Contains('\n') && IsAllowed(text) ? text : fallback;
    public static string GetShownName(string text, string fallback) => IsInUse ? CleanName(text, fallback) : text;
    public static string GetShownHostName(string text) => !string.IsNullOrEmpty(text) && NameFilter.IsAllowed(text) ? text : "";
    public static string GetShownWorldName(string world, string host) =>
        CleanName(world, null) ?? (GetShownHostName(host) is { Length: > 0 } name ? name : "Game");
}
