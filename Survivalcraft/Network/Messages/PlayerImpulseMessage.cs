using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 91, Area = NetArea.Players, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 32)]
public sealed class PlayerImpulseMessage : Message {
    public Vector3 Impulse;

    public float Shaking;

    public float StunTime;

    public override void Write(Writer writer) {
        NetSerialization.WriteVector3(writer, PlayerBodyState.ClampComponents(Impulse, 100f));
        writer.WriteSingle(ClampRange(Shaking, 100f));
        writer.WriteSingle(ClampRange(StunTime, 10f));
    }

    public override void Read(Reader reader) {
        Impulse = NetSerialization.ReadVector3(reader, 100f);
        Shaking = NetSerialization.ReadFinite(reader, 0f, 100f);
        StunTime = NetSerialization.ReadFinite(reader, 0f, 10f);
    }

    public override void Reset() {
        Impulse = Vector3.Zero;
        Shaking = 0f;
        StunTime = 0f;
    }

    private static float ClampRange(float value, float max) {
        if (!float.IsNaN(value)) {
            return MathUtils.Clamp(value, 0f, max);
        }
        return 0f;
    }
}
