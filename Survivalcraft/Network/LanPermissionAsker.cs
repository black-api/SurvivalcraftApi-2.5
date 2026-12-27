namespace Game;

internal sealed class LanPermissionAsker {
    private readonly LanPermissionRequest m_request = new LanPermissionRequest();

    public LanPermissionRequest Request => m_request;

    public void EnterJoinScreen(object previousBrowser) {
        m_request.EnterJoinScreen(previousBrowser != null);
    }

    public LanPermissionAction Update(LanAccess access, double time, bool canAsk) {
        LanPermissionAction lanPermissionAction = m_request.Update(access, time);
        if (lanPermissionAction == LanPermissionAction.None || !canAsk) {
            return LanPermissionAction.None;
        }
        m_request.MarkAsked();
        return lanPermissionAction;
    }
}
