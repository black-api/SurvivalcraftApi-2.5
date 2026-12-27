using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Engine;

namespace Game;

internal static class NameFilter {
    private readonly record struct Run(char Letter, int Count);
    private static List<Run[]> m_patterns;

    public static void SetBadWords(IEnumerable<string> words) {
        m_patterns = words.Select(Normalize).Where(s => s.Length > 0).Select(GetRuns).ToList();
    }

    public static string Normalize(string text) {
        StringBuilder result = new();
        foreach (char c in (text ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD)) {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;
            char letter = c switch {
                '0' or 'ø' => 'o',
                '1' or 'ı' => 'i',
                '3' => 'e',
                '4' or '@' => 'a',
                '5' or '$' => 's',
                '7' => 't',
                '8' => 'b',
                'đ' => 'd',
                'ł' => 'l',
                _ => c
            };
            if (letter is >= 'a' and <= 'z')
                result.Append(letter);
        }
        return result.ToString();
    }

    private static Run[] GetRuns(string text) {
        List<Run> runs = new();
        for (int i = 0; i < text.Length;) {
            int start = i++;
            while (i < text.Length && text[i] == text[start])
                i++;
            runs.Add(new Run(text[start], i - start));
        }
        return runs.ToArray();
    }

    private static bool ContainsRuns(Run[] text, Run[] pattern) {
        for (int i = 0; i <= text.Length - pattern.Length; i++) {
            int j = 0;
            while (j < pattern.Length && text[i + j].Letter == pattern[j].Letter && text[i + j].Count >= pattern[j].Count)
                j++;
            if (j == pattern.Length)
                return true;
        }
        return false;
    }

    public static bool IsAllowed(string name) {
        if (m_patterns == null) {
            try {
                SetBadWords(WordList.ReadLines(ContentManager.Get<string>("BadWords")));
            }
            catch (Exception ex) {
                Log.Warning("Bad words not loaded, names unfiltered: {0}", ex.Message);
                m_patterns = [];
            }
        }
        Run[] runs = GetRuns(Normalize(name));
        return !m_patterns.Any(pattern => ContainsRuns(runs, pattern));
    }

    public static bool VerifyNewName(string name) =>
        name is { Length: <= 11 } && PlayerData.VerifyName(name) && IsAllowed(name) && !IsSubstituteName(name);

    public static bool IsSubstituteName(string name) {
        string[] parts = (name ?? "").Split(' ');
        return parts.Length >= 2 && parts[0].Equals("Player", StringComparison.OrdinalIgnoreCase)
            && parts.Skip(1).All(part => part.Length > 0 && part.All(char.IsAsciiDigit));
    }

    public static string GetSubstituteName(int index) => "Player " + index.ToString(CultureInfo.InvariantCulture);

    public static string CheckPlayerName(string name) {
        name ??= "";
        for (int i = 0; i < name.Length; i++) {
            if (!char.IsLetterOrDigit(name[i]) && !(name[i] == ' ' && i > 0 && name[i-1] != ' '))
                return NetworkUi.Text("NetworkUi.NameAllowedCharacters", "Letters, digits and single spaces only");
        }
        if (name.Length > 11)
            return NetworkUi.Text("NetworkUi.NameTooLong", "At most 11 characters");
        if (name.EndsWith(' '))
            return "";
        return IsAllowed(name) && !IsSubstituteName(name) ? null : NetworkUi.Text("NetworkUi.ChooseName", "Choose another name");
    }

    public static string GetShownName(string name, int index) =>
        IsAllowed(name) ? name : index < 0 ? "New player" : GetSubstituteName(index);

    public static string GetShownName(PlayerData player) =>
        WordList.IsInUse ? GetShownName(player.Name, player.PlayerIndex) : player.Name;
}
