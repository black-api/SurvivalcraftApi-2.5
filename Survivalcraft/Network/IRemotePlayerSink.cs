using Engine;

namespace Game;

public interface IRemotePlayerSink {
    void OnText(string text, Color color, bool blinking, bool playSound, bool fromSign);

    void OnImpulse(Vector3 impulse, float shaking, float stun);
}
