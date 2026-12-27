using System;
using Comms;

namespace Game;

public struct InventoryRef {
    public int NetId;

    public byte Kind;

    public static bool IsInventoryKind(byte kind) {
        if (kind != 2) {
            if (kind >= 5) {
                return kind <= 11;
            }
            return false;
        }
        return true;
    }

    public static bool IsInventoryKind(NetComponentKind kind) {
        return IsInventoryKind((byte)kind);
    }

    public void Write(Writer writer) {
        ActionSerialization.WriteNetId(writer, NetId);
        if (!IsInventoryKind(Kind)) {
            throw new InvalidOperationException($"Invalid InventoryRef.Kind {Kind}.");
        }
        writer.WriteByte(Kind);
    }

    public static InventoryRef Read(Reader reader) {
        int netId = ActionSerialization.ReadNetId(reader);
        byte b = reader.ReadByte();
        if (!IsInventoryKind(b)) {
            byte b2 = b;
            throw new InvalidOperationException("Not an inventory kind: " + b2 + ".");
        }
        return new InventoryRef {
            NetId = netId,
            Kind = b
        };
    }
}
