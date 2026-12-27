using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Engine;

namespace Game;

public static class PackageDataFolder {
    private const uint MaxPackageFamilyNameLength = 256u;

    public static string LogMessage { get; private set; }

    [DllImport("kernel32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetCurrentPackageFamilyName(ref uint packageFamilyNameLength, StringBuilder packageFamilyName);

    public static string GetLocalStatePath(string packageFamilyName, string localApplicationDataPath) {
        if (string.IsNullOrEmpty(packageFamilyName) || string.IsNullOrEmpty(localApplicationDataPath) || !Path.IsPathRooted(localApplicationDataPath)) {
            return null;
        }
        return Path.Combine(localApplicationDataPath, "Packages", packageFamilyName, "LocalState");
    }

    public static string GetCurrentPackageFamilyName() {
        if (!OperatingSystem.IsWindows()) return null;
        uint packageFamilyNameLength = 256u;
        StringBuilder stringBuilder = new StringBuilder(256);
        if (GetCurrentPackageFamilyName(ref packageFamilyNameLength, stringBuilder) != 0 || packageFamilyNameLength == 0 || packageFamilyNameLength > 256) {
            return null;
        }
        return stringBuilder.ToString(0, (int)(packageFamilyNameLength - 1));
    }

    public static string GetApplicationDataLocalFolderPath() {
        return GetLocalStatePath(GetCurrentPackageFamilyName(), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
    }

    public static void Initialize() {
        string text = Choose(GetCurrentPackageFamilyName(), localApplicationDataPath: Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), getLocalFolderPath: GetApplicationDataLocalFolderPath, message: out var message);
        if (text != null) {
            try {
                Storage.DataDirectory = text;
            }
            catch (Exception ex) {
                message = $"{message} Cannot use it, default data folder. Reason: {ex.Message}";
            }
        }
        LogMessage = message;
    }

    public static string Choose(string packageFamilyName, Func<string> getLocalFolderPath, string localApplicationDataPath, out string message) {
        if (string.IsNullOrEmpty(packageFamilyName)) {
            message = "Not running from a package, default data folder.";
            return null;
        }
        string arg;
        try {
            string text = getLocalFolderPath();
            if (!string.IsNullOrEmpty(text) && Path.IsPathRooted(text)) {
                message = $"Package {packageFamilyName}, data folder is its LocalState: {text}";
                return text;
            }
            arg = "not an absolute path: \"" + text + "\"";
        }
        catch (Exception ex) {
            arg = ex.Message;
        }
        string localStatePath = GetLocalStatePath(packageFamilyName, localApplicationDataPath);
        if (localStatePath != null) {
            message = $"Package {packageFamilyName}, ApplicationData local folder unavailable ({arg}), data folder is {localStatePath}";
            return localStatePath;
        }
        message = $"Package {packageFamilyName}, ApplicationData local folder unavailable ({arg}) and no local application data folder, default data folder.";
        return null;
    }
}
