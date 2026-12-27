using System;
using System.Globalization;
using System.Text;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 112, Area = NetArea.Events, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 1024)]
public sealed class PlayerTextMessage : Message {
    private const byte BlinkingFlag = 1;

    private const byte PlaySoundFlag = 2;

    private const byte FromSignFlag = 4;
    private const byte AllFlags = BlinkingFlag | PlaySoundFlag | FromSignFlag;

    public string Text;

    public Color Color;

    public bool FromSign;
    public bool Blinking;

    public bool PlayNotificationSound;

    public override void Write(Writer writer) {
        string text = SanitizeText(Text, 256, allowNewline: true);
        if (text.Length == 0) {
            throw new InvalidOperationException("Player text is empty after sanitizing.");
        }
        NetSerialization.WriteString(writer, text, 256, allowNewline: true);
        writer.WriteUInt32(Color.PackedValue);
        writer.WriteByte((byte)((Blinking ? BlinkingFlag : 0)
            | (PlayNotificationSound ? PlaySoundFlag : 0)
            | (FromSign ? FromSignFlag : 0)));
    }

    public override void Read(Reader reader) {
        string text = NetSerialization.ReadString(reader, 256, allowNewline: true);
        if (text.Length == 0) {
            throw new InvalidOperationException("Empty player text.");
        }
        Text = text;
        Color = new Color(reader.ReadUInt32());
        byte b = reader.ReadByte();
        if ((b & ~AllFlags) != 0) {
            throw new InvalidOperationException($"Undefined player text flags 0x{b:X2}.");
        }
        FromSign = (b & FromSignFlag) != 0;
        Blinking = (b & BlinkingFlag) != 0;
        PlayNotificationSound = (b & PlaySoundFlag) != 0;
    }

    public override void Reset() {
        Text = null;
        Color = default;
        FromSign = false;
        Blinking = false;
        PlayNotificationSound = false;
    }

    public static string SanitizeText(string text, int maxChars, bool allowNewline) {
        if (maxChars < 0) {
            throw new ArgumentOutOfRangeException("maxChars");
        }
        if (string.IsNullOrEmpty(text)) {
            return string.Empty;
        }
        StringBuilder stringBuilder = new StringBuilder(Math.Min(text.Length, maxChars));
        bool flag = false;
        for (int i = 0; i < text.Length && stringBuilder.Length < maxChars; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c)) {
                if (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1])) {
                    continue;
                }
                if (stringBuilder.Length + 2 > maxChars) {
                    break;
                }
                stringBuilder.Append(c);
                i++;
                c = text[i];
                goto IL_00ff;
            }
            if (!allowNewline) {
                goto IL_00dc;
            }
            if (c != '\n') {
                if (c != '\r') {
                    goto IL_00dc;
                }
                c = '\n';
                if (i + 1 < text.Length && text[i + 1] == '\n') {
                    i++;
                }
            }
            goto IL_0104;
            IL_0104:
            stringBuilder.Append(c);
            continue;
            IL_00ff:
            flag = true;
            goto IL_0104;
            IL_00dc:
            if (char.IsLowSurrogate(c) || char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format) {
                continue;
            }
            goto IL_00ff;
        }
        if (!flag) {
            return "";
        }
        return stringBuilder.ToString();
    }
}
