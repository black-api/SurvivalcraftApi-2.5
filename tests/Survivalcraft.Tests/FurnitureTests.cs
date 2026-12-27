using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

using Comms;

using Game;

using Engine;
class FurnitureTests
{
    static int passed;
    static void Check(bool ok, string name)
    {
        if (!ok)
            throw new Exception("FAIL " + name);
        Console.WriteLine("PASS " + name);
        passed++;
    }
    static void Reject<T>(Action a, string name, string expected = null) where T : Exception
    {
        try
        {
            a();
        }
        catch (T e) { Check(expected == null || e.Message.Contains(expected), name); return; }
        throw new Exception("expected " + typeof(T).Name + " for " + name);
    }
    public static void Run()
    {
        foreach (int mode in new[] { 0, 1, 2, 3, 4 })
        {
            var design = new FurnitureDesignRecord { Index = 1, LinkedIndex = -1, Name = "Wood", Resolution = 2, InteractionMode = (FurnitureInteractionMode)mode, Values = Enumerable.Range(0, 8).Select(i => 42 | (i << 10)).ToArray() };
            Writer a = new Writer();
            design.Write(a);
            design.Values = Enumerable.Repeat(42, 8).ToArray();
            Writer b = new Writer();
            design.Write(b);
            var back = FurnitureDesignRecord.Read(new Reader(a.GetBytes()));
            Check(a.GetBytes().SequenceEqual(b.GetBytes()) && (int)back.InteractionMode == mode && back.Values.SequenceEqual(design.Values), "canonical light runs and furniture mode " + mode);
        }
        var bad = new Writer();
        bad.WritePackedInt32(0);
        NetSerialization.WriteZigZag(bad, -1);
        NetSerialization.WriteString(bad, " X", 20, false);
        Reject<InvalidOperationException>(() => FurnitureDesignRecord.Read(new Reader(bad.GetBytes())), "bad name checked before resolution", "Invalid furniture design name.");
        var badMode = new Writer();
        badMode.WritePackedInt32(0);
        NetSerialization.WriteZigZag(badMode, -1);
        NetSerialization.WriteString(badMode, "X", 20, false);
        badMode.WritePackedInt32(2);
        badMode.WriteByte(5);
        Reject<InvalidOperationException>(() => FurnitureDesignRecord.Read(new Reader(badMode.GetBytes())), "reject unknown mode before run length", "FurnitureInteractionMode");
        Reject<InvalidOperationException>(() => BlockEdit.Read(new Reader(new byte[] { 0 })), "reject zero edit without reading sign", "EditKind");
        var w = new Writer();
        Reject<ArgumentException>(() => new BlockEdit { Kind = (BlockEditKind)7, Lines = new string[3], Colors = new Color[4] }.Write(w), "reject malformed sign", "4 lines and colors");
        Check(w.GetBytes().SequenceEqual(new byte[] { 7 }), "invalid sign preserved kind only");
        foreach (var op in new[]{
   new FurnitureOpData{Op=(FurnitureOp)1, Axis=-1},
   new FurnitureOpData{Op=(FurnitureOp)2, Axis=3},
   new FurnitureOpData{Op=(FurnitureOp)3, Delta=new Point3(0,2,0)},
   new FurnitureOpData{Op=(FurnitureOp)4, Value=17},
   new FurnitureOpData{Op=(FurnitureOp)5, Text=" X"},
   new FurnitureOpData{Op=(FurnitureOp)6, Text="X "},
   new FurnitureOpData{Op=(FurnitureOp)7}})
        {
            w = new Writer();
            Reject<ArgumentException>(() => op.Write(w), "invalid furniture op " + (int)op.Op);
            Check(w.GetBytes().SequenceEqual(new byte[] { (byte)op.Op }), "partial write " + (int)op.Op);
        }
        Reject<OverflowException>(() => new FurnitureOpData { Op = (FurnitureOp)3, Delta = new Point3(0, 0, int.MinValue) }.Write(new Writer()), "minimum signed shift retains Math.Abs overflow");
        var req = new Writer();
        req.WritePackedInt32(1);
        req.WriteByte(5);
        Reject<InvalidOperationException>(() => new FurnitureSetRequestMessage().Read(new Reader(req.GetBytes())), "reject undefined set kind before indices", "FurnitureSetRequestKind");
        // API uses System.Text.Json for player and content metadata.
        Check(JsonSerializer.Deserialize<List<int>>("[1,2]").SequenceEqual([1, 2]), "typed integer list");
        Check(JsonSerializer.Deserialize<Guid?>("null") == null, "nullable GUID");
        Check(JsonSerializer.Deserialize<DateTime?>("\"2024-01-02T03:04:05Z\"") is DateTime dt && dt.Year == 2024,
            "nullable date conversion");
        Console.WriteLine("PASS FurnitureTests " + passed);
    }
}
