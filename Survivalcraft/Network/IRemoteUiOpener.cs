using Engine;

namespace Game;

public interface IRemoteUiOpener {
    void OpenDialog(UiKind kind, Point3 coordinates);

    void OpenPanel(UiKind kind, ComponentBlockEntity blockEntity);

    void PlayUiClick();
}
