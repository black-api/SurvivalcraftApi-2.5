using System;

namespace Game;

public sealed class SendUpdateable : IUpdateable {
    private readonly NetworkSession m_session;

    private readonly Action m_beforeTick;

    public UpdateOrder UpdateOrder => UpdateOrder.NetworkSend;

    public SendUpdateable(NetworkSession session) {
        m_session = session;
        m_beforeTick = null;
    }

    public SendUpdateable(NetworkSession session, Action beforeTick) {
        m_session = session ?? throw new ArgumentNullException("session");
        m_beforeTick = beforeTick;
    }

    public void Update(float dt) {
        m_beforeTick?.Invoke();
        m_session.Tick();
    }
}
