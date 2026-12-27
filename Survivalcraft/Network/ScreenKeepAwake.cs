using Engine;

namespace Game;

public static class ScreenKeepAwake {
    private static int m_count;

    private static bool m_isActive;

    public static int Count => m_count;

    public static bool IsActive => m_isActive;

    public static void Acquire() {
        if (++m_count == 1) {
            m_isActive = true;
        }
    }

    public static void Release() {
        if (m_count <= 0) {
            Log.Warning("Screen keep awake released more often than acquired (Net/Session)");
        }
        else if (--m_count == 0) {
            ReleasePlatform();
        }
    }

    public static void LogCount() {
        Log.Information("Screen keep awake count: {0} (Net/Session)", m_count);
    }

    public static void ResetForTests() {
        if (m_count > 0) {
            m_count = 0;
            ReleasePlatform();
        }
    }

    private static void ReleasePlatform() {
        m_isActive = false;
    }
}
