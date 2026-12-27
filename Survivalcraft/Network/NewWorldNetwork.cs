using System;

namespace Game;

public sealed class NewWorldNetwork {
    public ServerSettings Settings { get; private set; }

    public bool IsHostOnly {
        get {
            ServerSettings settings = Settings;
            if (settings != null && settings.HostOnStart) {
                return settings.HostOnly;
            }
            return false;
        }
    }

    public void Reset() {
        Settings = null;
    }

    public void Set(ServerSettings settings) {
        if (settings == null) {
            throw new ArgumentNullException("settings");
        }
        Settings = settings.Clone();
    }

    public ServerSettings GetDialogSettings() {
        return Settings ?? new ServerSettings();
    }

    public string GetButtonText() {
        return NetworkUi.GetNetworkButtonText(Settings);
    }

    public string GetCreateText() {
        if (!IsHostOnly) {
            return "Setup Players";
        }
        return "Host!";
    }

    public string WriteToWorld(string directory, Func<string, ServerSettings, string> save) {
        if (Settings != null) {
            return save(directory, Settings.Clone());
        }
        return null;
    }
}
