using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Reflection;

using Game;

using Engine;

using Cell = System.Collections.Generic.KeyValuePair<Engine.Point3, float>;
using Rank = System.Collections.Generic.KeyValuePair<System.Collections.Generic.KeyValuePair<Engine.Point3, float>, float>;

class ExplosionTests
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    readonly SubsystemExplosions instance = new SubsystemExplosions();
    readonly List<Cell> raw;
    readonly Dictionary<Point3, float> map;
    readonly List<Rank> packed;
    readonly Action<int> keep;
    readonly Action<ExplosionMessage> fallback, compute;
    readonly Game.Random rng;
    ExplosionTests()
    {
        var t = instance.GetType();
        packed = (List<Rank>)t.GetField("m_rankedCloud", F)?.GetValue(instance);
        raw = (List<Cell>)t.GetField("m_cloud", F)?.GetValue(instance);
        map = (Dictionary<Point3, float>)t.GetField("m_cloudPressure", F)?.GetValue(instance);
        keep = t.GetMethod("KeepStrongestCells", F).CreateDelegate<Action<int>>(instance);
        fallback = t.GetMethod("AddFallbackCloud", F).CreateDelegate<Action<ExplosionMessage>>(instance);
        compute = t.GetMethod("CalculateCloud", F).CreateDelegate<Action<ExplosionMessage>>(instance);
        rng = (Game.Random)t.GetField("m_random", F).GetValue(instance);
        Console.WriteLine("layout=" + (packed != null ? "inline" : map != null ? "dictionary" : "strength-only"));
    }
    static int Compare(Rank a, Rank b) => a.Value == b.Value ? b.Key.Value.CompareTo(a.Key.Value) : b.Value.CompareTo(a.Value);
    void Seed(Rank[] items)
    {
        if (packed != null)
        {
            packed.Clear();
            foreach (var row in items)
                packed.Add(row);
        }
        else
        {
            raw.Clear();
            map?.Clear();
            foreach (var row in items)
            {
                raw.Add(row.Key);
                if (map != null && row.Value != 0)
                    map.Add(row.Key.Key, row.Value);
            }
        }
    }
    int Count => packed != null ? packed.Count : raw.Count;
    Cell At(int i) => packed != null ? packed[i].Key : raw[i];
    static int Bits(float f) => BitConverter.SingleToInt32Bits(f);
    void Verify(List<Rank> expect)
    {
        if (Count != expect.Count)
            throw new Exception($"size {Count}!={expect.Count}");
        for (int i = 0; i < Count; i++)
        {
            var cell = At(i);
            if (!cell.Key.Equals(expect[i].Key.Key) || Bits(cell.Value) != Bits(expect[i].Key.Value)
              || (packed != null && Bits(packed[i].Value) != Bits(expect[i].Value)))
                throw new Exception($"ordered cloud differs at {i}");
        }
    }
    static Rank[] Generate(int n, int kind)
    {
        var random = new System.Random(4531);
        var inputs = new Rank[n];
        for (int i = 0; i < n; i++)
        {
            var p = new Point3((i & 63) - 32, ((i >> 6) & 63) - 32, (i >> 12) - 32);
            float intensity = kind == 1 ? 0.5f : random.Next(1, 31) / 31f;
            float pressure = kind == 1 ? 4 : kind == 2 && i % 37 == 0 ? float.NaN : kind == 2 && i % 11 == 0 ? float.PositiveInfinity : kind == 2 && i % 17 == 0 ? -0f : random.Next(101);
            inputs[i] = new Rank(new Cell(p, intensity), pressure);
        }
        return inputs;
    }
    static void Trim(List<Rank> rows, int cap)
    {
        if (rows.Count <= cap)
            return;
        rows.Sort(Compare);
        rows.RemoveRange(cap, rows.Count - cap);
    }
    void CheckSort()
    {
        int cases = 0;
        ulong before = rng.State;
        foreach (int size in new[] { 0, 1, 2, 3, 15, 16, 17, 63, 1023, 1999, 2000, 2001, 2500, 2501, 9241, 64000 })
            foreach (int kind in new[] { 0, 1, 2 })
            {
                var inputs = Generate(size, kind);
                var expected = new List<Rank>(inputs);
                int bound = Math.Min(2500, size * 2 / 3);
                Seed(inputs);
                Trim(expected, bound);
                keep(bound);
                Verify(expected);
                Trim(expected, 2000);
                keep(2000);
                Verify(expected);
                cases++;
            }
        if (before != rng.State)
            throw new Exception("sort consumed random state");
        Console.WriteLine($"PASS {cases} ordered comparisons, pressure, ties, NaN, signed zero, double trim, RNG");
    }
    void CheckFallback()
    {
        var msg = new ExplosionMessage { Center = new Point3(12, 50, 8), CloudMin = new Point3(-10, -10, -10), CloudMax = new Point3(10, 10, 10) };
        instance.DryRunClock = () => 10.0;
        compute(msg);
        if (Count != 0)
            throw new Exception("empty calculation");
        var seed = new Rank(new Cell(msg.Center, 0.35f), 11);
        Seed(new[] { seed });
        var expected = new List<Rank> { seed };
        var occupied = new HashSet<Point3> { msg.Center };
        foreach (int z in new[] { -4, 4 })
        foreach (int y in new[] { -4, 4 })
        foreach (int x in new[] { -4, 4 })
        {
            var offset = new Point3(x, y, z);
            msg.Sources.Add(new ExplosionSource { Offset = offset, Strength = 10000 });
            for (int dz = -6; dz <= 6; dz++)
            for (int dy = -6; dy <= 6; dy++)
            for (int dx = -6; dx <= 6; dx++)
            {
                float d = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
                var point = msg.Center + offset + new Point3(dx, dy, dz);
                if (d <= 6 && occupied.Add(point))
                    expected.Add(new Rank(new Cell(point, 1f + (d / 6f) * -0.8f), 0f));
            }
        }
        ulong before = rng.State;
        fallback(msg);
        Verify(expected);
        var total = expected.Count;
        keep(2000);
        Trim(expected, 2000);
        Verify(expected);
        if (before != rng.State)
            throw new Exception("fallback consumed random state");
        Console.WriteLine($"PASS {total} ordered fallback and dry-run cells, dedup, 2000 limit, unchanged RNG");
    }
    void Bench(int n, int repeats)
    {
        var inputs = Generate(n, 0);
        void Round()
        {
            Seed(inputs);
            keep(2500);
            keep(2000);
        }
        for (int i = 0; i < 4; i++)
            Round();
        var times = new double[5];
        long bytes = 0;
        for (int j = 0; j < times.Length; j++)
        {
            long init = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < repeats; i++)
                Round();
            times[j] = Stopwatch.GetElapsedTime(start).TotalMilliseconds / repeats;
            bytes += GC.GetAllocatedBytesForCurrentThread() - init;
        }
        Array.Sort(times);
        Console.WriteLine($"cloud insert+sort {n}→2500→2000 median_ms={times[2]:F4} bytes_per_batch={bytes / (times.Length * repeats)}");
    }
    public static void Run()
    {
        var t = new ExplosionTests();
        t.CheckSort();
        t.CheckFallback();
        t.Bench(4096, 20);
        t.Bench(16000, 8);
        t.Bench(64000, 3);
    }
}
