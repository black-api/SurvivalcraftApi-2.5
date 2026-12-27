namespace Game;

public static class LanAccessRules {
    public static LanAccess FromAndroid(bool isAvailable, bool isGranted, bool canAsk, bool alreadyAsked) {
        if (!isAvailable | isGranted) {
            return LanAccess.Allowed;
        }
        if (!(canAsk & !alreadyAsked)) {
            return LanAccess.Askable;
        }
        return LanAccess.Refused;
    }
}
