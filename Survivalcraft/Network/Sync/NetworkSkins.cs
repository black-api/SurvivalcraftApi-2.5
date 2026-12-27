using System;

namespace Game;

public static class NetworkSkins {
    private static readonly string[] m_maleSkins = ["$Male1", "$Male2", "$Male3", "$Male4", "$Male5", "$Male6", "$Male7", "$Male8", "$Male9", "$Male10", "$Male11", "$Male12"];

    private static readonly string[] m_femaleSkins = ["$Female1", "$Female2", "$Female3", "$Female4", "$Female5", "$Female6", "$Female7", "$Female8"];

    public static string[] GetBuiltInSkins(PlayerClass playerClass) {
        string[] array = Skins(playerClass);
        if (array == null) {
            return new string[0];
        }
        return (string[])array.Clone();
    }

    public static bool IsBuiltInFor(PlayerClass playerClass, string skinName) {
        string[] array = Skins(playerClass);
        if (array != null && skinName != null) {
            for (int i = 0; i < array.Length; i++) {
                if (string.Equals(array[i], skinName, StringComparison.Ordinal)) {
                    return true;
                }
            }
        }
        return false;
    }

    public static string DefaultFor(PlayerClass playerClass) {
        return (Skins(playerClass) ?? throw new ArgumentOutOfRangeException("playerClass"))[0];
    }

    public static string Sanitize(PlayerClass playerClass, string skinName) {
        if (!IsBuiltInFor(playerClass, skinName)) {
            return DefaultFor(playerClass);
        }
        return skinName;
    }

    private static string[] Skins(PlayerClass playerClass) {
        return playerClass switch {
            PlayerClass.Male => m_maleSkins,
            PlayerClass.Female => m_femaleSkins,
            _ => null,
        };
    }
}
