using System.Xml.Linq;

namespace Game;

public class JoinProgressDialog : FullScreenDialog {
    private readonly LabelWidget m_loadingLabel;

    private readonly LabelWidget m_detailLabel;

    private readonly ButtonWidget m_leaveButton;

    public JoinProgressDialog() {
        LoadContents(this, ContentManager.Get<XElement>("Screens/GameLoadingScreen"));
        m_loadingLabel = Children.Find<LabelWidget>("LoadingLabel");
        m_detailLabel = Children.Find<LabelWidget>("DetailLabel");
        m_leaveButton = Children.Find<ButtonWidget>("LeaveButton");
        m_detailLabel.IsVisible = true;
        Children.Find<Widget>("LeavePanel").IsVisible = true;
        UpdateStatus();
    }

    private bool UpdateStatus() {
        if (!NetworkManager.GetClientStatus(out string title, out string details)) {
            return false;
        }
        m_loadingLabel.Text = title ?? "";
        m_detailLabel.Text = details ?? "";
        return true;
    }

    protected override void UpdatePage() {
        if (!UpdateStatus() || NetworkManager.ClientHasOwnPlayer) {
            Close();
        }
        else if (m_leaveButton.IsClicked || Input.Back || Input.Cancel) {
            NetworkManager.Leave();
        }
    }
}
