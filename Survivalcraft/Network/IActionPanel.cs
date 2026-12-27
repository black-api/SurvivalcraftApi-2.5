namespace Game;

public interface IActionPanel {
    IReplicatedEntity Entity { get; }

    bool Exists { get; }

    IInventory GetInventory(NetComponentKind kind);
}
