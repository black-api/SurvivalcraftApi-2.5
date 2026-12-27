namespace Game;

public struct ChaseFallTracker {
    public bool IsTracking;

    public bool IsGrounded;

    public float HighestY;

    public bool WasImmersed;

    public void Reset(float y, bool grounded) {
        IsTracking = true;
        IsGrounded = grounded;
        HighestY = y;
        WasImmersed = false;
    }
}
