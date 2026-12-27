using System;
using Comms;
using Engine;

namespace Game;

public struct ActionContext {
    public int Seq;

    public Vector3 BodyPosition;

    public Vector3 EyePosition;

    public Quaternion EyeRotation;

    public int ActiveSlotIndex;

    public int HeldContents;

    public void Write(Writer writer) {
        if (Seq < 1) {
            throw new InvalidOperationException("ActionContext.Seq must be >= 1.");
        }
        writer.WritePackedInt32(Seq);
        NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(BodyPosition));
        NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(EyePosition));
        ActionSerialization.WriteRotation(writer, EyeRotation);
        if ((uint)ActiveSlotIndex > 9u) {
            throw new InvalidOperationException("ActionContext.ActiveSlotIndex out of range.");
        }
        writer.WriteByte((byte)ActiveSlotIndex);
        writer.WritePackedInt32(HeldContents);
    }

    public static ActionContext Read(Reader reader) {
        ActionContext result = new ActionContext {
            Seq = reader.ReadPackedInt32(1, int.MaxValue),
            BodyPosition = NetSerialization.ReadPosition(reader),
            EyePosition = NetSerialization.ReadPosition(reader),
            EyeRotation = ActionSerialization.ReadRotation(reader),
            ActiveSlotIndex = reader.ReadByte()
        };
        if (result.ActiveSlotIndex >= 10) {
            throw new InvalidOperationException("Active slot " + result.ActiveSlotIndex + " out of range.");
        }
        result.HeldContents = reader.ReadPackedInt32(0, 1023);
        return result;
    }
}
