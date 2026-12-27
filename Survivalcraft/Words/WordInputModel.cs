using System;
using System.Collections.Generic;
using System.Linq;

namespace Game;

internal readonly record struct TokenSpan(int Start, int Length, int WordStart, int WordLength, bool Valid);
internal readonly record struct Replacement(int Start, int Length, string ReplacementText, string Text, int Cursor);

internal sealed class WordInputModel {
    private readonly IList<string> m_words;
    private readonly string[] m_lowerWords;
    private readonly HashSet<string> m_wordSet;
    private readonly int m_maxLength;
    private readonly Func<string, string> m_check;
    private int[] m_previous = [], m_current = [], m_older = [];

    public string Text { get; private set; }
    public int Cursor { get; private set; }
    public IList<TokenSpan> Tokens { get; private set; }
    public string Result { get; private set; }
    public bool IsValid { get; private set; }
    public string Message { get; private set; }

    public WordInputModel(IList<string> words, int maximumLength, Func<string, string> check) {
        m_words = words;
        if (words != null) {
            m_lowerWords = words.Select(word => word.ToLowerInvariant()).ToArray();
            m_wordSet = new HashSet<string>(m_lowerWords);
        }
        m_maxLength = maximumLength;
        m_check = check;
        SetText("", 0);
    }

    public void SetText(string text, int cursor) {
        Text = text ?? "";
        Cursor = Math.Clamp(cursor, 0, Text.Length);
        Tokens = Split(Text);
        Result = m_words == null ? Text : string.Join(" ", Tokens.Select(t => Text.Substring(t.Start, t.Length)));
        Message = Result.Length > m_maxLength ? NetworkUi.Text("NetworkUi.InputTooLong", "Too long")
            : Tokens.Any(t => !t.Valid) ? NetworkUi.Text("NetworkUi.WordNotAllowed", "Not on the word list") : m_check?.Invoke(Result);
        IsValid = Result.Length > 0 && Message == null;
    }

    private IList<TokenSpan> Split(string text) {
        List<TokenSpan> tokens = new();
        for (int i = 0; i < text.Length;) {
            if (text[i] == ' ') {
                i++;
                continue;
            }
            int start = i++;
            while (i < text.Length && text[i] != ' ')
                i++;
            bool valid = m_wordSet == null || WordList.IsTokenAllowed(text[start..i], m_wordSet);
            tokens.Add(MakeSpan(text, start, i, Cursor, valid));
        }
        return tokens;
    }

    private static bool IsWordChar(char c) => WordList.IsUnitChar(c) || char.IsLetter(c);

    private static TokenSpan MakeSpan(string text, int start, int end, int cursor, bool valid) {
        int left = Math.Clamp(cursor, start, end);
        int right = left;
        while (left > start && IsWordChar(text[left - 1]))
            left--;
        while (right < end && IsWordChar(text[right]))
            right++;
        return new TokenSpan(start, end-start, left, right-left, valid);
    }

    public TokenSpan FindWordAt(int cursor) {
        cursor = Math.Clamp(cursor, 0, Text.Length);
        foreach (TokenSpan span in Tokens)
            if (cursor >= span.Start && cursor <= span.Start + span.Length)
                return MakeSpan(Text, span.Start, span.Start + span.Length, cursor, span.Valid);
        return new TokenSpan(cursor, 0, cursor, 0, false);
    }

    public IList<string> GetSuggestions(int cursor, int limit) {
        List<string> result = new();
        if (m_words == null || limit <= 0)
            return result;
        TokenSpan span = FindWordAt(cursor);
        string query = Text.Substring(span.WordStart, span.WordLength).ToLowerInvariant();
        if (query.Length == 0)
            return result;
        List<int> prefix = new();
        List<int> near = new();
        List<int> next = new();
        for (int i = 0; i < m_lowerWords.Length; i++) {
            string word = m_lowerWords[i];
            if (word == query)
                continue;
            if (word.StartsWith(query, StringComparison.Ordinal))
                prefix.Add(i);
            int distance = Distance(query, word, 2);
            if (distance == 1)
                near.Add(i);
            else if (distance == 2)
                next.Add(i);
        }
        HashSet<string> used = new(StringComparer.OrdinalIgnoreCase);
        foreach (int index in near.Concat(prefix.OrderBy(i => m_words[i].Length).ThenBy(i => i)).Concat(next)) {
            if (used.Add(m_words[index]))
                result.Add(m_words[index]);
            if (result.Count == limit)
                break;
        }
        return result;
    }

    public Replacement ApplySuggestion(int cursor, string suggestion) {
        TokenSpan span = FindWordAt(cursor);
        int end = span.WordStart + span.WordLength;
        string word = MatchCapitals(Text[span.WordStart..end], suggestion);
        if (end == Text.Length && end - span.WordLength + word.Length < m_maxLength)
            word += " ";
        string text = Text[..span.WordStart] + word + Text[end..];
        int caret = span.WordStart + word.Length;
        if (caret < text.Length && text[caret] == ' ')
            caret++;
        return new Replacement(span.WordStart, span.WordLength, word, text, caret);
    }

    internal static string MatchCapitals(string typed, string word) {
        int uppercase = 0;
        int lowercase = 0;
        foreach (char c in typed) {
            if (char.ToLowerInvariant(c) != c)
                uppercase++;
            else if (char.ToUpperInvariant(c) != c)
                lowercase++;
        }
        if (uppercase >= 2 && lowercase == 0)
            return word.ToUpperInvariant();
        if (typed.Length > 0 && word.Length > 0 && char.ToLowerInvariant(typed[0]) != typed[0])
            return word[..1].ToUpperInvariant() + word[1..];
        return word;
    }

    // Reuse three rows so transposed adjacent characters cost one edit.
    internal int Distance(string a, string b, int limit) {
        if (Math.Abs(a.Length - b.Length) > limit)
            return limit + 1;
        if (m_previous.Length <= b.Length) {
            m_older = new int[b.Length + 1];
            m_previous = new int[b.Length + 1];
            m_current = new int[b.Length + 1];
        }
        for (int j = 0; j <= b.Length; j++)
            m_previous[j] = j;
        for (int i = 1; i <= a.Length; i++) {
            int minimum = m_current[0] = i;
            for (int j = 1; j <= b.Length; j++) {
                int cost = m_previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1);
                cost = Math.Min(cost, 1 + Math.Min(m_current[j - 1], m_previous[j]));
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                    cost = Math.Min(cost, m_older[j - 2] + 1);
                m_current[j] = cost;
                minimum = Math.Min(minimum, cost);
            }
            if (minimum > limit)
                return limit + 1;
            (m_older, m_previous, m_current) = (m_previous, m_current, m_older);
        }
        return Math.Min(limit + 1, m_previous[b.Length]);
    }
}
