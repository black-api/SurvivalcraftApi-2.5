namespace Game;

public static class ActionScope {
    public static ComponentPlayer Predicted { get; set; }

    public static bool IsRemoteAim(ComponentPlayer player) {
        if (player != null) {
            return Predicted == player;
        }
        return false;
    }

    public static SubsystemNetworkEvents.Scope Site(ComponentMiner miner) {
        ComponentPlayer predicted = Predicted;
        if (predicted == null || miner == null || miner.ComponentPlayer != predicted) {
            return default;
        }
        return predicted.Project.FindSubsystem<SubsystemNetworkEvents>(throwOnError: false)?.PredictedBy(predicted) ?? default(SubsystemNetworkEvents.Scope);
    }
}
