using Comms;

using Game;

using System;
using System.Collections;
using System.Reflection;
class BoundariesTests
{
    public static void Run()
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var step = typeof(FurnitureOpData).GetMethod("ReadUnitStep", flags).CreateDelegate<Func<Reader, int>>();
        for (int i = 0; i < 256; i++)
        {
            int expected = unchecked((sbyte)i);
            try
            {
                int n = step(new Reader(new byte[] { (byte)i }));
                if (expected != n || Math.Abs(n) > 1)
                    throw new Exception("bad step " + i);
            }
            catch (InvalidOperationException e) when (Math.Abs(expected) > 1 && e.Message.Contains("Furniture shift step")) { }
        }
        Console.WriteLine("PASS 256 signed unit byte cases");
        var add = typeof(RemotePlayerDriver).GetMethod("AddSample", flags);
        var list = (IList)Activator.CreateInstance(add.GetParameters()[0].ParameterType);
        void Sample(double t, float x, bool replace) => add.Invoke(null, new object[] { list, t, x, 2, replace });
        void Check(int count, double time, float value)
        {
            var last = list[list.Count - 1];
            var ty = last.GetType();
            if (list.Count != count || (double)ty.GetField("Time").GetValue(last) != time || (float)ty.GetField("Value").GetValue(last) != value)
                throw new Exception("sample");
        }
        Sample(2, 4, true);
        Check(1, 2, 4);
        Sample(1, 7, true);
        Check(1, 2, 7);
        Sample(2, 8, true);
        Check(1, 2, 8);
        Sample(3, 9, true);
        Check(2, 3, 9);
        Sample(1, 10, false);
        Check(2, 1, 10);
        Console.WriteLine("PASS 5 timestamp and replacement cases");
    }
}
