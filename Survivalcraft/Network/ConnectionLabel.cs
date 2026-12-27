using System;
using Engine;

namespace Game;

public sealed class ConnectionLabel {
    public static readonly Color PingColor = new Color(160, 160, 160);

    public static readonly Color WaitingColor = new Color(255, 128, 0);

    public static readonly Color ProblemColor = new Color(255, 64, 64);

    private bool m_started;

    private int m_lastTick;

    private int m_lastOrderedSeq;

    private double m_tickTime;

    private double m_dataTime;

    public ConnectionLabelState State { get; private set; }

    public string Text { get; private set; } = string.Empty;

    public Color Color { get; private set; } = Color.White;

    public void Update(double time, float ping, int tick, int orderedSeq) {
        if (!m_started || tick != m_lastTick) {
            m_tickTime = (m_dataTime = time);
        }
        if (!m_started || orderedSeq != m_lastOrderedSeq) {
            m_dataTime = time;
        }
        m_started = true;
        m_lastTick = tick;
        m_lastOrderedSeq = orderedSeq;
        double num = time - m_dataTime;
        if (num >= 5.0) {
            Set(ConnectionLabelState.Problem, $"Connection problem ({(int)Math.Max(0.0, Math.Ceiling(10.0 - num))} sec)", ProblemColor);
        }
        else if (time - m_tickTime >= 1.5) {
            Set(ConnectionLabelState.Waiting, "Waiting for server...", WaitingColor);
        }
        else if (ping > 0.25f) {
            Set(ConnectionLabelState.Ping, $"Warning: ping {Math.Round((double)ping * 1000.0):0} ms", PingColor);
        }
        else {
            Set(ConnectionLabelState.Hidden, string.Empty, Color.White);
        }
    }

    public void Reset() {
        m_started = false;
        Set(ConnectionLabelState.Hidden, string.Empty, Color.White);
    }

    private void Set(ConnectionLabelState state, string text, Color color) {
        State = state;
        Text = text;
        Color = color;
    }
}
