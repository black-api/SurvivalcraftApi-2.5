using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;

using Engine;

using Game;

class PlayerMotionTests
{
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static Type GameType(string name) => typeof(ComponentInput).Assembly.GetType("Game." + name, true);
    static object Fresh(Type type) => RuntimeHelpers.GetUninitializedObject(type);
    static void Check(bool result, string text)
    {
        if (!result)
            throw new Exception(text);
        Console.WriteLine("PASS " + text);
    }
    public static void Run()
    {
        Type inputType = GameType("ComponentInput");
        var input = Fresh(inputType);
        var update = inputType.GetMethod("SetNetworkInput", Instance, null, new[] { typeof(Vector3), typeof(Vector2), typeof(bool) }, null);
        update.Invoke(input, new object[] { new Vector3(-float.MaxValue, 0, 1), default(Vector2), true });
        var move = (Vector3)inputType.GetField("m_networkMove", Instance).GetValue(input);
        Check(BitConverter.SingleToInt32Bits(move.X) == 0 && move.Y == 0 && move.Z == 0, "nonfinite length resets all axes to positive zero");
        update.Invoke(input, new object[] { new Vector3(3, 4, 0), default(Vector2), false });
        move = (Vector3)inputType.GetField("m_networkMove", Instance).GetValue(input);
        Check(move.X == 0.6f && move.Y == 0.8f && (bool)inputType.GetField("m_networkJump", Instance).GetValue(input), "normalized move retains pending jump");
        var ctl = GameType("RemotePlayerController");
        var fallback = (float)ctl.GetMethod("GetPing", Instance).Invoke(Fresh(ctl), null);
        Check(BitConverter.SingleToInt32Bits(fallback) == 0, "missing peer returns positive zero");
        var explosions = GameType("SubsystemExplosions");
        var world = Activator.CreateInstance(explosions, true);
        var cloud = new List<KeyValuePair<Point3, float>>();
        var pressures = new Dictionary<Point3, float>();
        var a = new Point3(1, 0, 0);
        var b = new Point3(2, 0, 0);
        var c = new Point3(3, 0, 0);
        cloud.Add(new KeyValuePair<Point3, float>(c, 1f));
        cloud.Add(new KeyValuePair<Point3, float>(b, 0.6f));
        cloud.Add(new KeyValuePair<Point3, float>(a, 0.4f));
        pressures[a] = 4;
        pressures[b] = 4;
        var packed = explosions.GetField("m_rankedCloud", Instance)?.GetValue(world) as List<KeyValuePair<KeyValuePair<Point3, float>, float>>;
        if (packed != null)
        {
            foreach (var row in cloud)
                packed.Add(new KeyValuePair<KeyValuePair<Point3, float>, float>(row, pressures.TryGetValue(row.Key, out var pressure) ? pressure : 0));
        }
        else
        {
            explosions.GetField("m_cloud", Instance).SetValue(world, cloud);
            explosions.GetField("m_cloudPressure", Instance)?.SetValue(world, pressures);
        }
        explosions.GetMethod("KeepStrongestCells", Instance).Invoke(world, new object[] { 2 });
        if (packed != null)
        {
            cloud.Clear();
            foreach (var row in packed)
                cloud.Add(row.Key);
        }
        Check(cloud.Count == 2 && cloud[0].Key.Equals(b) && cloud[1].Key.Equals(a), "pressure before visual intensity, descending tie break, fallback pressure zero");
        var vr = GameType("VrManager");
        Check(!(bool)vr.GetProperty("IsVrStarted", Static).GetValue(null)
          && default(Matrix).Equals(vr.GetProperty("HmdMatrix", Static).GetValue(null))
          && default(Vector3).Equals(vr.GetProperty("HmdMatrixYpr", Static).GetValue(null)),
          "1065/3000 inactive VR and default HMD inputs");
    }
}
