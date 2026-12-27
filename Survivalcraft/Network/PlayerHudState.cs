using System;

namespace Game;

public struct PlayerHudState {
    public float Food;

    public float Stamina;

    public float Sleep;

    public float Temperature;

    public float TargetTemperature;

    public float Wetness;

    public float Level;

    public float SleepFactor;

    public byte Flags;

    public float Blackout;

    public float Redout;

    public float Greenout;

    public float Ice;

    public static readonly string[] FloatingMessages = new string[4] { null, "Zzz...", "Aaa...", "Ugh..." };

    public static readonly string[] Messages = new string[3] { null, "Tap to wake up early", "You fell unconscious from lack of sleep" };

    public byte FloatingMessageIndex;

    public byte MessageIndex;

    public float FloatingMessageFactor;

    public float MessageFactor;

    public static byte IndexOf(string[] table, string text) {
        if (table == null) {
            throw new ArgumentNullException("table");
        }
        if (!string.IsNullOrEmpty(text)) {
            for (int i = 1; i < table.Length && i <= 255; i++) {
                if (string.Equals(table[i], text, StringComparison.Ordinal)) {
                    return (byte)i;
                }
            }
        }
        return 0;
    }
}
