namespace Game;

public interface IClientActionHost {
    IClientActor Actor { get; }

    SubsystemFurnitureBlockBehavior FurnitureSets { get; }

    GamePickableSink PickableSink { get; }

    void SetActions(ClientActions actions);

    void OnOwnEntity();

    string OpenUi(OpenUiMessage message);

    string OpenFurnitureBuild(OpenFurnitureBuildMessage message);
}
