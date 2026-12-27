using System;
using System.Collections.Generic;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 115, Area = NetArea.Events, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 2818)]
public sealed class DisplayStatesMessage : Message {
    public const int HeaderSize = 2;

    public const int GroupSize = 8;

    public const int EntrySize = 3;

    public const int MaxBodySize = 2818;

    public const int MaxDisplayChunkCoordinate = 62501;

    public readonly List<DisplayState> States = new List<DisplayState>();

    public static int GetSize(IList<DisplayState> states) {
        int num = 0;
        int num2 = 0;
        int num3 = 0;
        while (num3 < states.Count) {
            Point2 chunk = ElectricDisplayLevels.GetChunk(states[num3].Face);
            int i;
            for (i = num3 + 1; i < states.Count && ElectricDisplayLevels.GetChunk(states[i].Face) == chunk; i++)
            {
            }
            num++;
            num2 += PackedSize(ZigZag(chunk.X)) + PackedSize(ZigZag(chunk.Y));
            num2 += PackedSize((uint)(i - num3));
            num2 += (i - num3) * 3;
            num3 = i;
        }
        return PackedSize((uint)num) + num2;
    }

    private static uint ZigZag(int value) {
        return (uint)((value << 1) ^ (value >> 31));
    }

    private static int PackedSize(uint value) {
        int num = 1;
        while (value >= 128) {
            value >>= 7;
            num++;
        }
        return num;
    }

    public static bool IsSendable(CellFace point) {
        if ((uint)point.Face <= 5u && point.Y >= 0 && point.Y <= 255 && Math.Abs((long)point.X) <= 1000000) {
            return Math.Abs((long)point.Z) <= 1000000;
        }
        return false;
    }

    public override void Write(Writer writer) {
        if (States.Count < 1 || States.Count > 256) {
            throw new ArgumentException("Display states count " + States.Count + " outside 1..256.");
        }
        int num = 0;
        for (int i = 0; i < States.Count; i++)
        {
            DisplayState displayState = States[i];
            if ((uint)displayState.Level > 15u || !IsSendable(displayState.Face)) {
                throw new ArgumentException($"Display state {displayState.Face} level {displayState.Level} out of range.");
            }
            if (i == 0 || ElectricDisplayLevels.GetChunk(displayState.Face) != ElectricDisplayLevels.GetChunk(States[i - 1].Face)) {
                num++;
            }
        }
        writer.WritePackedInt32(num);
        int num2 = 0;
        while (num2 < States.Count) {
            Point2 chunk = ElectricDisplayLevels.GetChunk(States[num2].Face);
            int j;
            for (j = num2 + 1; j < States.Count && ElectricDisplayLevels.GetChunk(States[j].Face) == chunk; j++)
            {
            }
            NetSerialization.WritePoint2(writer, chunk);
            writer.WritePackedInt32(j - num2);
            for (int k = num2; k < j; k++)
            {
                DisplayState displayState2 = States[k];
                writer.WriteByte((byte)((displayState2.Face.Z & 0xF) | ((displayState2.Face.X & 0xF) << 4)));
                writer.WriteByte((byte)displayState2.Face.Y);
                writer.WriteByte((byte)((displayState2.Level & 0xF) | ((displayState2.Face.Face & 0xF) << 4)));
            }
            num2 = j;
        }
    }

    public override void Read(Reader reader) {
        States.Clear();
        int num = reader.ReadPackedInt32(0, 256);
        if (num < 1) {
            throw new InvalidOperationException("No display states.");
        }
        for (int i = 0; i < num; i++)
        {
            Point2 point = NetSerialization.ReadPoint2(reader, 62501);
            int num2 = reader.ReadPackedInt32(1, 256 - States.Count);
            for (int j = 0; j < num2; j++)
            {
                byte b = reader.ReadByte();
                byte y = reader.ReadByte();
                byte b2 = reader.ReadByte();
                int num3 = b2 >> 4;
                if (num3 > 5) {
                    throw new InvalidOperationException($"Display face {num3} or level {b2 & 0xF} out of range.");
                }
                int num4 = point.X * 16 + (b >> 4);
                int num5 = point.Y * 16 + (b & 0xF);
                if (Math.Abs((long)num4) > 1000000 || Math.Abs((long)num5) > 1000000) {
                    throw new InvalidOperationException($"Display cell {num4}, {num5} out of range.");
                }
                States.Add(new DisplayState {
                    Face = new CellFace(num4, y, num5, num3),
                    Level = (byte)(b2 & 0xF)
                });
            }
        }
    }

    public override void Reset() {
        States.Clear();
    }
}
