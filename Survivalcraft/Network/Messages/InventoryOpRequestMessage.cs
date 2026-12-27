using System;
using Comms;

namespace Game;

[NetMessage(Id = 137, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 96)]
public sealed class InventoryOpRequestMessage : Message {
    public const int MaxCrossbowDraw = 15;

    public int Seq;

    public byte Op;

    public InventoryRef Source;

    public int SourceSlot;

    public InventoryRef Target;

    public int TargetSlot;

    public int DragMode;

    public int Count;

    public bool ProcessingOnly;

    public int SourceValue;

    public int SourceCount;

    public int TargetValue;

    public int TargetCount;

    // Protocol 7 defines only these two values, even when the local API adds drag modes.
    internal static bool IsWireDragMode(int mode) => mode == (int)Game.DragMode.AllItems || mode == (int)Game.DragMode.SingleItem;

    public override void Write(Writer writer) {
        if (Seq < 1) {
            throw new ArgumentException($"Action Seq {Seq} below 1.");
        }
        if (Op > (byte)InventoryOp.CrossbowDraw || !IsWireDragMode(DragMode)) {
            throw new ArgumentException($"Invalid inventory operation {Op} or drag mode {DragMode}.");
        }
        if (Op == 2 && (Count < 0 || Count > 15 || DragMode != 0 || ProcessingOnly)) {
            throw new ArgumentException($"Crossbow draw {Count} (drag mode {(DragMode)DragMode}, processing {ProcessingOnly}) invalid.");
        }
        writer.WritePackedInt32(Seq);
        writer.WriteEnum((InventoryOp)Op);
        Source.Write(writer);
        ActionSerialization.WriteSlot(writer, SourceSlot);
        Target.Write(writer);
        ActionSerialization.WriteSlot(writer, TargetSlot);
        writer.WriteEnum((DragMode)DragMode);
        ActionSerialization.WriteItemCount(writer, Count, (Op != 2) ? 1 : 0);
        writer.WriteByte(ProcessingOnly ? ((byte)1) : ((byte)0));
        NetSerialization.WriteCellValue(writer, SourceValue);
        ActionSerialization.WriteItemCount(writer, SourceCount);
        NetSerialization.WriteCellValue(writer, TargetValue);
        ActionSerialization.WriteItemCount(writer, TargetCount);
    }

    public override void Read(Reader reader) {
        Seq = reader.ReadPackedInt32(1, int.MaxValue);
        Op = (byte)reader.ReadEnum<InventoryOp>();
        Source = InventoryRef.Read(reader);
        SourceSlot = ActionSerialization.ReadSlot(reader);
        Target = InventoryRef.Read(reader);
        TargetSlot = ActionSerialization.ReadSlot(reader);
        DragMode = reader.ReadByte();
        if (!IsWireDragMode(DragMode)) {
            throw new InvalidOperationException($"Undefined DragMode value {DragMode}");
        }
        Count = ((Op == 2) ? reader.ReadPackedInt32(0, 15) : reader.ReadPackedInt32(1, 9999));
        ProcessingOnly = ActionSerialization.ReadBool(reader);
        if (Op == 2 && (DragMode != 0 || ProcessingOnly)) {
            throw new InvalidOperationException($"Crossbow draw with drag mode {(DragMode)DragMode}, processing {ProcessingOnly}.");
        }
        SourceValue = ActionSerialization.ReadValue(reader);
        SourceCount = ActionSerialization.ReadItemCount(reader);
        TargetValue = ActionSerialization.ReadValue(reader);
        TargetCount = ActionSerialization.ReadItemCount(reader);
    }

    public override void Reset() {
        Seq = 0;
        Op = 0;
        Source = default;
        SourceSlot = 0;
        Target = default;
        TargetSlot = 0;
        DragMode = 0;
        Count = 0;
        ProcessingOnly = false;
        SourceValue = 0;
        SourceCount = 0;
        TargetValue = 0;
        TargetCount = 0;
    }
}
