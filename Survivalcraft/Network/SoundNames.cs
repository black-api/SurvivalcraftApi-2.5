using System;

namespace Game;

public static class SoundNames {
    public const string Prefix = "Audio/";

    public static bool IsValid(string name) {
        if (name == null || name.Length < 7 || name.Length > 64 || !name.StartsWith("Audio/", StringComparison.Ordinal)) {
            return false;
        }
        for (int i = "Audio/".Length; i < name.Length; i++) {
            char c = name[i];
            if ((c < 'a' || c > 'z') && (c < 'A' || c > 'Z') && (c < '0' || c > '9') && c != '/' && c != '_') {
                return false;
            }
        }
        return true;
    }
}
