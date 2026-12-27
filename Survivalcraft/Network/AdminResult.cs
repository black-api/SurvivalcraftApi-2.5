namespace Game;

public sealed class AdminResult {
    public readonly string Text;

    public readonly bool Success;

    public AdminResult(bool success, string text) {
        Success = success;
        Text = text ?? "";
    }

    public override string ToString() {
        return (Success ? "OK: " : "Failed: ") + Text;
    }
}
