namespace Game;

public sealed class SessionEnd {
    public const string PlayerSetupTimeoutDetail = "PlayerSetup";

    public DisconnectReason? Disconnect;

    public RefuseReason? Refusal;

    public ClientFailure? Failure;

    public string Text = string.Empty;

    public bool DetectedByClient;

    public string Name {
        get {
            if (Disconnect.HasValue) {
                return Disconnect.Value.ToString();
            }
            if (Refusal.HasValue) {
                return Refusal.Value.ToString();
            }
            if (Failure.HasValue) {
                return Failure.Value.ToString();
            }
            return "Unknown";
        }
    }

    public string TitleKey => "NetworkError." + Name + ".Title";

    public string TextKey => "NetworkError." + Name + ".Text";

    public bool ShowsDialog {
        get {
            if (Disconnect != DisconnectReason.Left) {
                return Disconnect != DisconnectReason.Cancelled;
            }
            return false;
        }
    }

    public bool AsksPassword {
        get {
            if (Refusal != RefuseReason.PasswordRequired) {
                return Refusal == RefuseReason.WrongPassword;
            }
            return true;
        }
    }

    public static SessionEnd FromDisconnect(DisconnectReason reason, string text = null) {
        return new SessionEnd {
            Disconnect = reason,
            Text = (text ?? string.Empty)
        };
    }

    public static SessionEnd FromRefusal(RefuseReason reason, string text = null) {
        return new SessionEnd {
            Refusal = reason,
            Text = (text ?? string.Empty)
        };
    }

    public static SessionEnd FromFailure(ClientFailure failure, string text = null) {
        return new SessionEnd {
            Failure = failure,
            Text = (text ?? string.Empty)
        };
    }

    public override string ToString() {
        string text;
        if (Disconnect.HasValue) {
            text = "Disconnect";
        }
        else if (Refusal.HasValue) {
            text = "Refusal";
        }
        else {
            text = (Failure.HasValue ? "Failure" : "End");
        }
        if (!string.IsNullOrEmpty(Text)) {
            return text + " " + Name + " (" + Text + ")";
        }
        return text + " " + Name;
    }
}
