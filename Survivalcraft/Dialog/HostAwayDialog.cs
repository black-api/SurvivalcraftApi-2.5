using System;

namespace Game;

public sealed class HostAwayDialog : MessageDialog {
    private readonly Func<string> m_text;

    private readonly LabelWidget m_textWidget;

    private readonly ButtonWidget m_leaveWidget;

    public HostAwayDialog(Func<string> text)
        : base(NetworkUi.GetHostAwayTitle(), text(), NetworkUi.Text("NetworkUi.Leave", "Leave"), null, null) {
        m_text = text;
        m_textWidget = Children.Find<LabelWidget>("MessageDialog.SmallLabel");
        m_leaveWidget = Children.Find<ButtonWidget>("MessageDialog.Button1");
    }

    public override void Update() {
        m_textWidget.Text = m_text();
        if (m_leaveWidget.IsClicked) {
            NetworkManager.Leave();
        }
    }
}
