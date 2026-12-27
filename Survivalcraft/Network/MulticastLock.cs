using Engine;
#if ANDROID
using Android.Net.Wifi;
#endif

namespace Game;

public static class MulticastLock {
    private static readonly object m_sync = new();
    private static int m_count;
#if ANDROID
    private static WifiManager.MulticastLock m_wifiLock;
#endif

    public static int Count => m_count;

    public static void Acquire() {
        lock (m_sync) {
            if (++m_count != 1) {
                return;
            }
#if ANDROID
            try {
                Android.Content.Context context = Android.App.Application.Context;
                WifiManager manager = context.GetSystemService(Android.Content.Context.WifiService) as WifiManager;
                m_wifiLock = manager?.CreateMulticastLock("Survivalcraft.LAN");
                m_wifiLock?.Acquire();
            }
            catch (System.Exception ex) {
                // A device without multicast can still join by IP address.
                m_wifiLock?.Dispose();
                m_wifiLock = null;
                Log.Warning($"Could not acquire Wi-Fi multicast lock: {ex.Message} (Net/Session)");
            }
#endif
        }
    }

    public static void Release() {
        lock (m_sync) {
            if (m_count <= 0) {
                Log.Warning("Multicast lock released more often than acquired (Net/Session)");
                return;
            }
            if (--m_count == 0) {
                ReleaseNative();
            }
        }
    }

    private static void ReleaseNative() {
#if ANDROID
        try {
            m_wifiLock?.Release();
        }
        catch (System.Exception ex) {
            Log.Warning($"Could not release Wi-Fi multicast lock: {ex.Message} (Net/Session)");
        }
        finally {
            m_wifiLock?.Dispose();
            m_wifiLock = null;
        }
#endif
    }

    internal static void ResetForTests() {
        lock (m_sync) {
            m_count = 0;
            ReleaseNative();
        }
    }
}
