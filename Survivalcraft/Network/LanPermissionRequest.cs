namespace Game;

public sealed class LanPermissionRequest {
    private bool m_isStarted;

    private bool m_isRestart;

    private bool m_wentInactive;

    private bool m_isAsked;

    private double m_deniedSince = double.NaN;

    public bool IsAsked => m_isAsked;

    public static bool ShouldAsk(bool isRefused, double deniedDuration, bool wentInactive, bool isAsked, bool isRestart) {
        if (isRefused && deniedDuration >= 2.0 && !wentInactive && !isAsked) {
            return !isRestart;
        }
        return false;
    }

    public void EnterJoinScreen(bool isRestart) {
        if (!isRestart || !m_isStarted) {
            Begin(isRestart: false);
        }
    }

    public void BeginHosting(bool isRestart) {
        Begin(isRestart);
    }

    public void Deactivated() {
        m_wentInactive = true;
        m_deniedSince = double.NaN;
    }

    public LanPermissionAction Update(LanAccess access, double now) {
        if (!m_isStarted) {
            return LanPermissionAction.None;
        }
        if (access == LanAccess.Refused) {
            if (double.IsNaN(m_deniedSince)) {
                m_deniedSince = now;
            }
        }
        else {
            m_deniedSince = double.NaN;
        }
        if (access == LanAccess.Askable) {
            if (m_wentInactive || m_isAsked || m_isRestart) {
                return LanPermissionAction.None;
            }
            return LanPermissionAction.Request;
        }
        if (!ShouldAsk(access == LanAccess.Refused, (access == LanAccess.Refused) ? (now - m_deniedSince) : 0.0, m_wentInactive, m_isAsked, m_isRestart)) {
            return LanPermissionAction.None;
        }
        return LanPermissionAction.ShowDialog;
    }

    public void MarkAsked() {
        m_isAsked = true;
    }

    private void Begin(bool isRestart) {
        m_isStarted = true;
        m_isRestart = isRestart;
        m_wentInactive = false;
        m_isAsked = false;
        m_deniedSince = double.NaN;
    }
}
