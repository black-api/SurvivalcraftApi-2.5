using System;
using System.Reflection;
using System.Collections;
using System.Linq;
using System.Runtime.CompilerServices;

static class AuthorityTests
{
    const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static Type G(string name) => typeof(Game.ComponentMiner).Assembly.GetType("Game." + name, true);
    static object Empty(string name) => RuntimeHelpers.GetUninitializedObject(G(name));
    static FieldInfo Field(object obj, string name)
    {
        for (var t = obj.GetType(); t != null; t = t.BaseType)
            if (t.GetField(name, Flags) is FieldInfo f)
                return f;
        throw new MissingFieldException(obj.GetType().Name, name);
    }
    static object Get(object obj, string name) => Field(obj, name).GetValue(obj);
    static void Put(object obj, string name, object value) => Field(obj, name).SetValue(obj, value);
    static object Fill(object obj, string name)
    {
        var value = Activator.CreateInstance(Field(obj, name).FieldType, true);
        Put(obj, name, value);
        return value;
    }
    static object Call(object o, string n, params object[] a) => o.GetType().GetMethod(n, Flags).Invoke(o, a);
    static int failures;
    static void Check(string name, Func<bool> check)
    {
        try
        {
            if (!check())
                throw new Exception("unexpected result");
            Console.WriteLine("PASS " + name);
        }
        catch (Exception e)
        {
            Console.WriteLine("FAIL " + name + " " + e.GetBaseException());
            failures++;
        }
    }
    public static int Run()
    {
        Check("null and both authority values", () =>
        {
            var t = G("SubsystemNetwork");
            var ok = G("GameManager").GetMethod("IsSaveAllowed", Flags, null, new[] { t }, null);
            var network = Empty("SubsystemNetwork");
            if (!(bool)ok.Invoke(null, new object[] { null }) || (bool)ok.Invoke(null, new[] { network }))
                return false;
            Put(network, "<IsAuthority>k__BackingField", true);
            return (bool)ok.Invoke(null, new[] { network });
        });
        Check("no player directory", () => float.IsPositiveInfinity((float)Call(
            Empty("SubsystemNetworkEvents"), "DistanceSquared", Empty("NetworkClient"), new Engine.Vector3(0f, 0f, 0f))));
        foreach (float radius in new float[] { 0f, 12f, float.NaN })
        {
            Check("release, requeue and 64-bit count " + radius, () =>
            {
                var terrain = Empty("TerrainReplicator");
                var client = Empty("NetworkClient");
                var state = Activator.CreateInstance(G("ClientTerrainState"), true);
                Put(client, "TerrainState", state);
                var cache = Empty("ChunkSnapshotCache");
                Fill(cache, "m_entries");
                Put(terrain, "m_cache", cache);
                Fill(terrain, "m_hashes");
                Fill(terrain, "m_captureRetryTimes");
                ((IList)Fill(terrain, "m_clients")).Add(client);
                var origin = new Engine.Point2(0, 0);
                Call(Get(state, "Held"), "Add", origin);
                Put(state, "KeepRadius", radius);
                Put(state, "ChunksUnloaded", int.MaxValue);
                Put(state, "statsChunksUnloaded", (long)int.MaxValue);
                var chunk = Empty("TerrainChunk");
                Put(chunk, "Coords", origin);
                Call(terrain, "OnChunkFreeing", chunk);
                return !(bool)Call(Get(state, "Held"), "Contains", origin)
                    && ((IList)Get(state, "Queue")).Contains(origin) == (radius == 12f)
                    && (long)Get(state, "statsChunksUnloaded") == 2147483648L
                    && (int)Get(state, "ChunksUnloaded") == int.MinValue
                    && (int)Get(state, "ResendDrops") == 0
                    && (int)Get(state, "FreedWhileHeldUnlogged") == 1;
            });
        }
        Check("one-second gate, byte total and ordered sample", () =>
        {
            var link = Empty("ServerWorldLink");
            var server = Empty("ServerSession");
            var transport = Empty("NetTransport");
            var terrain = Empty("TerrainReplicator");
            var client = Empty("NetworkClient");
            var stats = Fill(transport, "<Stats>k__BackingField");
            var bundles = (Array)Get(stats, "BundlesSent");
            Put(bundles.GetValue(0), "Bytes", 11L);
            Put(bundles.GetValue(1), "Bytes", 18L);
            Put(server, "<Transport>k__BackingField", transport);
            Put(link, "server", server);
            Put(link, "<Terrain>k__BackingField", terrain);
            Put(link, "m_nextStatsTime", double.NaN);
            var samples = (IDictionary)Fill(link, "m_lastTerrainStats");
            var clients = (IList)Fill(terrain, "m_clients");
            clients.Add(null);
            clients.Add(Empty("NetworkClient"));
            clients.Add(client);
            var state = Activator.CreateInstance(G("ClientTerrainState"), true);
            Put(client, "TerrainState", state);
            long v = 1L << 33;
            foreach (var name in new[] { "ChunksSent", "PartsSent", "CellsSent", "CellDataSent", "ChunksUnloaded", "ReadyDropped" })
                Put(state, "stats" + name, v++);
            Call(Get(state, "Held"), "Add", new Engine.Point2(1, 2));
            var queue = (IList)Get(state, "Queue");
            queue.Add(new Engine.Point2(0, 1));
            queue.Add(new Engine.Point2(1, 1));
            Call(link, "LogStats", 10.0);
            Call(link, "LogStats", 10.999);
            if (samples.Count != 0)
                return false;
            Call(link, "LogStats", 11.0);
            return samples.Count == 1 && (long)Get(link, "m_lastSentBytes") == 29L
                && ((long[])samples[client]).SequenceEqual(Enumerable.Range(0, 6).Select(i => (1L << 33) + i).Concat(new long[] { 1, 2 }));
        });
        return failures == 0 ? 0 : 1;
    }
}
