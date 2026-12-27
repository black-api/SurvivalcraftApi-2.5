using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 131, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 160)]
public sealed class DigCompleteMessage : Message {
    public ActionContext Context;

    public CellFace Face;

    public Ray3 Ray;

    public override void Write(Writer writer) {
        Context.Write(writer);
        ActionSerialization.WriteCellFace(writer, Face);
        ActionSerialization.WriteRay(writer, Ray);
    }

    public override void Read(Reader reader) {
        Context = ActionContext.Read(reader);
        Face = ActionSerialization.ReadCellFace(reader);
        Ray = ActionSerialization.ReadRay(reader);
    }

    public override void Reset() {
        Context = default;
        Face = default;
        Ray = default;
    }
}
