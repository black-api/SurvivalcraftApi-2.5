namespace Game;

public interface IPlayerActionDriver {
    void Update(ComponentPlayer componentPlayer, PlayerInput playerInput, float dt);
}
