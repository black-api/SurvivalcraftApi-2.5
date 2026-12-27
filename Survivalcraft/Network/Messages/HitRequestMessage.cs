using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 132, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 160)]
public sealed class HitRequestMessage : Message {
    public ActionContext Context;

    public Ray3 Ray;

    public int TargetNetId;

    public Vector3 HitPoint;

    public override void Write(Writer writer) {
        Context.Write(writer);
        ActionSerialization.WriteRay(writer, Ray);
        ActionSerialization.WriteNetId(writer, TargetNetId);
        NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(HitPoint));
    }

    public override void Read(Reader reader) {
        Context = ActionContext.Read(reader);
        Ray = ActionSerialization.ReadRay(reader);
        TargetNetId = ActionSerialization.ReadNetId(reader);
        HitPoint = NetSerialization.ReadPosition(reader);
    }

    public override void Reset() {
        Context = default;
        Ray = default;
        TargetNetId = 0;
        HitPoint = Vector3.Zero;
    }
}
