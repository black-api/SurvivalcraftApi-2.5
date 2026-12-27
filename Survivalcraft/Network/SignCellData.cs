using System;
using System.Globalization;
using System.Text;
using Comms;
using Engine;

namespace Game;

public struct SignCellData {
    public const int LinesCount = 4;

    public const int MaxEncodedSize = 1302;

    public string[] Lines;

    public Color[] Colors;

    public string Url;

    public static SignCellData Sanitize(string[] lines, Color[] colors, string url) {
        string[] array = new string[4];
        Color[] array2 = new Color[4];
        string s;
        object obj;
        for (int i = 0; i < 4; s = StripCharacters((string)obj), array[i] = CutLine(s, 16), array2[i] = ((colors != null && i < colors.Length) ? colors[i] : Color.Black), i++) {
            if (lines != null && i < lines.Length) {
                obj = lines[i];
                if (obj != null) {
                    continue;
                }
            }
            obj = string.Empty;
        }
        string url2 = string.Empty;
        if (!string.IsNullOrEmpty(url) && url.Length <= 256 && StripCharacters(url) == url && WebBrowserManager.TryGetWebUrl(url, out var _)) {
            url2 = url;
        }
        return new SignCellData {
            Lines = array,
            Colors = array2,
            Url = url2
        };
    }

    public void Write(Writer writer) {
        for (int i = 0; i < 4; i++) {
            NetSerialization.WriteString(writer, (Lines != null && i < Lines.Length) ? (Lines[i] ?? string.Empty) : string.Empty, 16);
        }
        for (int j = 0; j < 4; j++) {
            writer.WriteUInt32((Colors != null && j < Colors.Length) ? Colors[j].PackedValue : Color.Black.PackedValue);
        }
        NetSerialization.WriteString(writer, Url ?? string.Empty, 256);
    }

    public static SignCellData Read(Reader reader) {
        if (reader == null) {
            throw new ArgumentNullException("reader");
        }
        SignCellData result = new SignCellData {
            Lines = new string[4],
            Colors = new Color[4]
        };
        for (int i = 0; i < 4; i++) {
            result.Lines[i] = NetSerialization.ReadString(reader, 16);
        }
        for (int j = 0; j < 4; j++) {
            result.Colors[j] = new Color((uint)reader.ReadInt32());
        }
        result.Url = NetSerialization.ReadString(reader, 256);
        if (result.Url.Length > 0 && !WebBrowserManager.TryGetWebUrl(result.Url, out var _)) {
            result.Url = string.Empty;
        }
        return result;
    }

    private static string StripCharacters(string s) {
        if (string.IsNullOrEmpty(s)) {
            return string.Empty;
        }
        StringBuilder stringBuilder = null;
        for (int i = 0; i < s.Length; i++) {
            char c = s[i];
            if (char.IsHighSurrogate(c)) {
                if (i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) {
                    stringBuilder?.Append(c).Append(s[i + 1]);
                    i++;
                    continue;
                }
            }
            else if (!char.IsLowSurrogate(c) && !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format) {
                stringBuilder?.Append(c);
                continue;
            }
            if (stringBuilder == null) {
                stringBuilder = new StringBuilder(s.Length);
                stringBuilder.Append(s, 0, i);
            }
        }
        if (stringBuilder == null) {
            return s;
        }
        return stringBuilder.ToString();
    }

    private static string CutLine(string s, int maxLen) {
        if (s.Length <= maxLen) {
            return s;
        }
        if (char.IsHighSurrogate(s[maxLen - 1])) {
            maxLen--;
        }
        return s.Substring(0, maxLen);
    }
}
