#if !ANDROID
using System.Diagnostics;
#endif
using Engine;

namespace Game {
    public static class WebBrowserManager {
        public const int MaxWebUrlLength = 2048;

        public static bool TryGetWebUrl(string url, out string normalizedUrl) {
            normalizedUrl = null;
            string value = url?.Trim();
            if (string.IsNullOrEmpty(value) || value.Length > MaxWebUrlLength) return false;
            int colon = value.IndexOf(':');
            if (colon < 1 || !Uri.CheckSchemeName(value[..colon])
                || (colon + 1 < value.Length && char.IsAsciiDigit(value[colon + 1]))) {
                value = "http://" + value;
            }
            if (!Uri.TryCreate(value, UriKind.Absolute, out Uri uri)
                || uri.Scheme is not ("http" or "https") || uri.Host.Length == 0 || uri.UserInfo.Length != 0
                || uri.AbsoluteUri.Length > MaxWebUrlLength || !System.Text.Ascii.IsValid(uri.AbsoluteUri)) {
                return false;
            }
            normalizedUrl = uri.AbsoluteUri;
            return true;
        }

        public static void LaunchBrowser(string url) {
            if (string.IsNullOrEmpty(url)) {
                return;
            }
#if !BROWSER
            if (!url.Contains("://")) {
                url = $"https://{url}";
            }
#endif
            try {
#if ANDROID
                Window.Activity.OpenLink(url);
#elif BROWSER
                Engine.Browser.BrowserInterop.OpenUrlInNewTab(url);
#else
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
#endif
            }
            catch (Exception ex) {
                Log.Error($"Error launching web browser with URL \"{url}\". Reason: {ex.Message}");
            }
        }
    }
}