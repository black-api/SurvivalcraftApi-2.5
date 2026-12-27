using System;
using System.Globalization;
using System.IO;
using System.Text;
using Comms;

namespace Game;

public static class PayloadMagic {
    public static byte[] Make(string text) {
        return Encoding.UTF8.GetBytes(text);
    }

    public static bool Read(Reader reader, byte[] magic) {
        if (reader.Length - reader.Position < magic.Length) {
            return false;
        }
        byte[] array = reader.ReadFixedBytes(magic.Length);
        for (int i = 0; i < magic.Length; i++)
        {
            if (array[i] != magic[i]) {
                return false;
            }
        }
        return true;
    }

    public static void Expect(Reader reader, byte[] magic, string name) {
        if (!Read(reader, magic)) {
            throw new InvalidDataException("Invalid " + name + " magic.");
        }
    }

    public static byte[] CheckSize(byte[] bytes, int size, string name) {
        if (bytes == null || bytes.Length != size) {
            throw new InvalidOperationException(name + " must be " + size + " bytes.");
        }
        return bytes;
    }

    public static string Sanitize(string text, int maxLength) {
        if (string.IsNullOrEmpty(text)) {
            return string.Empty;
        }
        StringBuilder stringBuilder = new StringBuilder(Math.Min(text.Length, maxLength));
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c)) {
                if (i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) {
                    if (stringBuilder.Length + 2 > maxLength) {
                        break;
                    }
                    stringBuilder.Append(c);
                    stringBuilder.Append(text[i + 1]);
                    i++;
                }
            }
            else if (!char.IsLowSurrogate(c) && !char.IsControl(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format) {
                if (stringBuilder.Length + 1 > maxLength) {
                    break;
                }
                stringBuilder.Append(c);
            }
        }
        return stringBuilder.ToString();
    }
}
