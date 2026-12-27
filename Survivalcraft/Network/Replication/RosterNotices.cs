using System;
using System.Globalization;

namespace Game;

public static class RosterNotices {
    private static string Format(string format, string name) {
        try {
            return string.Format(CultureInfo.InvariantCulture, format, name ?? string.Empty);
        }
        catch (FormatException) {
            return name ?? string.Empty;
        }
    }

    public static string Joined(string name) {
        return Format(NetworkUi.Text("NetworkUi.PlayerJoined", "{0} joined the game") ?? string.Empty, name);
    }

    public static string Left(string name, DisconnectReason reason) {
        return reason switch {
            DisconnectReason.Kicked => Format(NetworkUi.Text("NetworkUi.PlayerKicked", "{0} was kicked") ?? string.Empty, name),
            DisconnectReason.Banned => Format(NetworkUi.Text("NetworkUi.PlayerBanned", "{0} was banned") ?? string.Empty, name),
            DisconnectReason.ConnectionLost => Format(NetworkUi.Text("NetworkUi.PlayerLostConnection", "{0} lost connection") ?? string.Empty, name),
            DisconnectReason.ReplacedByNewConnection => null,
            _ => Format(NetworkUi.Text("NetworkUi.PlayerLeft", "{0} left the game") ?? string.Empty, name),
        };
    }
}
