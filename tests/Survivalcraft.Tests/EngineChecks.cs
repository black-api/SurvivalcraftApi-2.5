using System;
using System.Reflection;
using System.Linq;
using System.IO;

using Engine;
using Engine.Media;
using Engine.Serialization;

static class EngineChecks
{
    static int passed;
    static void Check(bool ok, string label)
    {
        if (!ok)
            throw new InvalidOperationException(label);
        passed++;
        Console.WriteLine("PASS " + label);
    }
    static void Roundtrip<T>(T value)
    {
        using var s = new MemoryStream();
        using var writer = new BinaryOutputArchive(s);
        writer.Serialize<T>("value", value);
        s.Position = 0;
        using var reader = new BinaryInputArchive(s);
        var result = reader.Serialize<T>("value");
        Check(object.Equals(value, result), typeof(T).Name + " " + Convert.ToHexString(s.ToArray()));
    }
    public static int Run()
    {
        Roundtrip((1, "abc"));
        Roundtrip((-1, 1L, 2f));
        Roundtrip((1, 2, 3, 4));
        Roundtrip((1, 2, 3, 4, 5));
        Roundtrip((1, 2, 3, 4, 5, (6, 7)));
        Check(Utilities.ParseCodeRanges(" 65-67 ; 65534-65535;68") == "ABC\ufffe\uffffD", "CodeRanges");
        foreach (string bad in new[] { "999999", "1-5-7", "x" })
        {
            try
            {
                Utilities.ParseCodeRanges(bad);
                throw new Exception();
            }
            catch (FormatException) { passed++; Console.WriteLine("PASS bad range " + bad); }
        }
        var glyph = new BitmapFont.Glyph('A', Vector2.Zero, Vector2.One, Vector2.Zero, 7);
        using var original = new BitmapFont(null, new[] { glyph }, 'A', 16, Vector2.One, 1);
        original.SetKerning('A', 'A', -2);
        using BitmapFont clone = original.Clone(2f, Vector2.Zero);
        Check(clone.Scale == 2 && clone.LineHeight == 16 && clone.GetGlyph('A').Width == 7 && clone.GetKerning('A', 'A') == -2, "Clone read and kerning");
        Check(clone.GetGlyph('B') == glyph && clone.GetGlyph('\u200a').Width == 1, "Fallback and hairspace");
        glyph.Width = 11;
        Check(clone.GetGlyph('A').Width == 11, "Mutable shared glyph metrics");
        var m = typeof(BitmapFont).GetMethod("CalculateCode", BindingFlags.Static | BindingFlags.NonPublic);
        Check((char)m.Invoke(null, new object[] { "AB", 3 }) == 'D', "Implicit code");
        using var streamIds = new MemoryStream();
        using var idOut = new BinaryOutputArchive(streamIds) { Use7BitInts = false };
        foreach (var badId in new[] { 0x8000000, -0x8000001 })
        {
            int pos = (int)streamIds.Position;
            idOut.WriteObjectInfo(badId, true, null);
            Check(streamIds.Position == pos + 4 && BitConverter.ToInt32(streamIds.ToArray(), pos) == unchecked((badId << 4) | 2), "reference flag and truncated ID " + badId);
        }
        var mouse = typeof(Engine.Input.Mouse);
        mouse.GetMethod("ProcessMouseWheel", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { 120 });
#if WINDOWS
        var wheelFrameFlags = BindingFlags.Static | BindingFlags.NonPublic;
        var wheelBegin = mouse.GetMethod("BeforeFrame", wheelFrameFlags);
        var wheelEnd = mouse.GetMethod("AfterFrame", wheelFrameFlags);
        int queued = Engine.Input.Mouse.MouseWheelMovement;
        wheelBegin.Invoke(null, null);
        int published = Engine.Input.Mouse.MouseWheelMovement;
        mouse.GetMethod("ProcessMouseWheel", wheelFrameFlags).Invoke(null, new object[] { -60 });
        int whilePending = Engine.Input.Mouse.MouseWheelMovement;
        wheelEnd.Invoke(null, null);
        int afterFrame = Engine.Input.Mouse.MouseWheelMovement;
        wheelBegin.Invoke(null, null);
        int nextFrame = Engine.Input.Mouse.MouseWheelMovement;
        Check(queued == 0 && published == 120 && whilePending == 120 && afterFrame == 120 && nextFrame == -60, "Wheel");
        Engine.Input.Mouse.Clear();
#else
  Check(Engine.Input.Mouse.MouseWheelMovement==120,"Wheel"); Engine.Input.Mouse.Clear();
#endif
        Check(Engine.Input.Mouse.MouseWheelMovement == 0 && !Engine.Input.Mouse.MousePosition.HasValue, "Clear");
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        var state = typeof(Window).GetField("m_state", flags);
        state.SetValue(null, Enum.Parse(state.FieldType, "Active"));
        var q = mouse.GetField("m_queuedMovement", flags);
        var raw = mouse.GetMethod("ProcessRawMouseMove", flags);
        void Motion(int x, int y) => raw.Invoke(null, new object[] { x, y });
        Motion(11, 8);
        Check((Point2)q.GetValue(null) == Point2.Zero, "Ignore raw when visible");
        Engine.Input.Mouse.IsMouseVisible = false;
        Motion(3, 4);
        Motion(10, -3);
        Motion(10000, 0);
        try
        {
            Motion(int.MinValue, 4);
            throw new Exception("expected overflow");
        }
        catch (TargetInvocationException ex) when (ex.InnerException is OverflowException) { Check(true, "Int32 minimum checked negate"); }
        Check((Point2)q.GetValue(null) == new Point2(13, 1), "Accumulate raw and reject warps");
        state.SetValue(null, Enum.Parse(state.FieldType, "Inactive"));
        Motion(4, 5);
        Check((Point2)q.GetValue(null) == new Point2(13, 1), "Ignore inactive motion");
        Engine.Input.Mouse.Clear();
        Check((Point2)q.GetValue(null) == new Point2(13, 1), "keep pending movement");
        wheelBegin.Invoke(null, null);
        Check(Engine.Input.Mouse.MouseMovement == new Point2(13, 1) && (Point2)q.GetValue(null) == Point2.Zero, "deliver pending once");
        wheelBegin.Invoke(null, null);
        Check(Engine.Input.Mouse.MouseMovement == Point2.Zero, "no repeated motion");
        return passed;
    }
}
