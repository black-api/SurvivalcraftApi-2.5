using Comms;
using Engine;

namespace Game;

public struct PlayerCorrection {
    public byte Epoch;

    public byte Kind;

    public Vector3 Position;

    public Vector3 Velocity;

    public float Yaw;

    public int MountNetId;

    public void Write(Writer writer) {
        writer.WriteByte(Epoch);
        writer.WriteByte(Kind);
        NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(Position));
        NetSerialization.WriteVector3(writer, PlayerBodyState.ClampComponents(Velocity, 256f));
        writer.WriteSingle(float.IsFinite(Yaw) ? Yaw : 0f);
        if (Kind == 2) {
            ActionSerialization.WriteNetId(writer, MountNetId);
        }
    }

    public void Read(Reader reader) {
        this = default;
        Epoch = reader.ReadByte();
        Kind = reader.ReadByte();
        Position = NetSerialization.ReadPosition(reader);
        Velocity = NetSerialization.ReadVector3(reader, 256f);
        Yaw = NetSerialization.ReadFinite(reader, -1000000f, 1000000f);
        MountNetId = ((Kind == 2) ? ActionSerialization.ReadNetId(reader) : 0);
    }
}
