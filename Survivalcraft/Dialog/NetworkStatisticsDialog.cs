namespace Game;

public class NetworkStatisticsDialog : Dialog {
    private NetworkStatsRows m_networkStats;

    private ButtonWidget m_closeButton;

    public NetworkStatisticsDialog() {
        LoadContents(this, PlayersDialog.FindDialogLayout("Dialogs/NetworkStatisticsDialog"));
        m_closeButton = Children.Find<ButtonWidget>("NetworkStatisticsDialog.CloseButton");
        m_networkStats = new NetworkStatsRows(Children.Find<StackPanelWidget>("NetworkStatisticsDialog.Rows"));
        m_networkStats.Refresh();
    }

    public override void Update() {
        m_networkStats.Update();
        if (Input.Back || Input.Cancel || m_closeButton.IsClicked) {
            DialogsManager.HideDialog(this);
        }
    }
}
