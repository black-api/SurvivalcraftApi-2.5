using System;
using System.Collections.Generic;
using Comms;

namespace Game;

[NetMessage(Id = 141, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 32768)]
public sealed class FurnitureBuildRequestMessage : Message {
    public int Seq;

    public int SessionId;

    public bool Build;

    public readonly List<FurnitureOpData> Ops = new List<FurnitureOpData>();

    public override void Write(Writer writer) {
        if (Seq < 1) {
            throw new ArgumentException("Action Seq " + Seq + " below 1.");
        }
        if (SessionId < 0) {
            throw new ArgumentException("Negative furniture session " + SessionId + ".");
        }
        if (Ops.Count > 1024) {
            throw new ArgumentException("Furniture operations " + Ops.Count + " above MaxFurnitureOps.");
        }
        writer.WritePackedInt32(Seq);
        writer.WritePackedInt32(SessionId);
        writer.WriteByte(Build ? ((byte)1) : ((byte)0));
        writer.WritePackedInt32(Ops.Count);
        List<FurnitureOpData>.Enumerator enumerator = Ops.GetEnumerator();
        while (enumerator.MoveNext()) {
            enumerator.Current.Write(writer);
        }
    }

    public override void Read(Reader reader) {
        Seq = reader.ReadPackedInt32(1, int.MaxValue);
        SessionId = reader.ReadPackedInt32(0, int.MaxValue);
        Build = ActionSerialization.ReadBool(reader);
        int num = reader.ReadPackedInt32(0, 1024);
        for (int i = 0; i < num; i++)
        {
            Ops.Add(FurnitureOpData.Read(reader));
        }
    }

    public override void Reset() {
        Seq = 0;
        SessionId = 0;
        Build = false;
        Ops.Clear();
    }
}
