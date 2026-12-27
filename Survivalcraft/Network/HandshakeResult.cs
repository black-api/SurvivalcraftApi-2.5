namespace Game;

public sealed class HandshakeResult {
    public RefuseReason? Refusal;

    public string Detail = string.Empty;

    public string AssignedName;

    public static HandshakeResult Refuse(RefuseReason reason, string detail = null) {
        return new HandshakeResult {
            Refusal = reason,
            Detail = (detail ?? string.Empty)
        };
    }
}
