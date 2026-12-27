using System;

namespace Game;

public sealed class ReceiveUpdateable : IUpdateable {
    private readonly NetworkSession m_session;

    private readonly Action m_afterDrain;

    public UpdateOrder UpdateOrder => UpdateOrder.NetworkReceive;

    public ReceiveUpdateable(NetworkSession session) {
        m_session = session;
        m_afterDrain = null;
    }

    public ReceiveUpdateable(NetworkSession session, Action afterDrain) {
        m_session = session ?? throw new ArgumentNullException("session");
        m_afterDrain = afterDrain;
    }

    public void Update(float dt) {
        m_session.Drain();
        m_afterDrain?.Invoke();
    }
}
