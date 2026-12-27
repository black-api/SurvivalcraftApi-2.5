using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

using Game;

using Clients = System.Collections.Generic.IReadOnlyList<Game.NetworkClient>;

static class ClientTests
{
    sealed class Host : ISimulationClock, ISimulationRate, IWeatherHost
    {
        public double GameTime { get; set; }
        public double TotalElapsedGameTime { get; set; }
        public float TimeOfYear => .25f;
        public double TimeOfDayOffset => 0;
        public float StartsTimeOfYear => .25f;
        public float GameTimeDelta => .01f;
        public bool IsFastForward => false;
        public float GameTimeFactor => 1f;
        public float FrameDuration => .01f;
        public bool CorrectClocks(double delta) => false;
        public void SetTotalElapsedGameTime(double t)
        {
        }
        public void SetEnvironment(float a, double b, float c)
        {
        }
        public void ApplyServerRate(byte b, float f, float r)
        {
        }
        public WeatherState GetState() => default;
        public void SetState(WeatherState s)
        {
        }
    }
    sealed class Traced : Clients
    {
        public readonly List<NetworkClient> Items;
        public int CountReads, ItemReads;
        public Traced(List<NetworkClient> c)
        {
            Items = c;
        }
        public int Count
        {
            get
            {
                CountReads++;
                return Items.Count;
            }
        }
        public NetworkClient this[int i] { get { ItemReads++; return Items[i]; } }
        public IEnumerator<NetworkClient> GetEnumerator() => throw new Exception("custom collection enumerated");
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    public static void CheckEntityInterpolation()
    {
        // Exercise the real receive-to-pose path without a terrain worker or a live server.
        static T Empty<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
        static void Set(object instance, string field, object value) =>
            instance.GetType().GetField(field, F).SetValue(instance, value);
        var session = Empty<ClientSession>();
        var clock = new Host();
        session.Clock = () => clock.GameTime;
        Set(session, "<Ping>k__BackingField", .08f);
        var body = new ComponentBody();
        var sink = Empty<GameEntitySink>();
        Set(sink, "m_entities", new Dictionary<int, GameEntitySink.SpawnedEntity> { [1] = new() { Body = body } });
        var mirror = new EntityMirror(sink, reason => throw new Exception(reason));
        var remote = Activator.CreateInstance(typeof(EntityMirror).GetNestedType("MirroredEntity", F));
        Set(remote, "NetId", 1);
        Set(remote, "Interpolator", new EntityInterpolator());
        Get<IDictionary>(mirror, "m_entities").Add(1, remote);
        Get<IList>(mirror, "m_mirrored").Add(remote);
        var receiver = Empty<TerrainReceiver>();
        Set(receiver, "m_disposed", true);
        var link = Empty<ClientWorldLink>();
        Set(link, "m_client", session);
        Set(link, "m_clock", clock);
        Set(link, "m_players", Empty<GameClientPlayers>());
        Set(link, "<Receiver>k__BackingField", receiver);
        Set(link, "<Sync>k__BackingField", new SimulationSync(clock));
        Set(link, "<Mirror>k__BackingField", mirror);
        Set(link, "<Hud>k__BackingField", new PlayerHudLink());
        Set(link, "<Predictor>k__BackingField", new LocalPlayerPredictor(new GameLocalBody(() => null, _ => null)));
        Set(link, "<RenderClock>k__BackingField", new EntityRenderClock());

        // A reloaded world is one hour older than the session. 20 Hz snapshots, 60 Hz rendering.
        for (int frame = 0; frame <= 60; frame++)
        {
            double t = frame / 60.0;
            clock.GameTime = 10 + t + .04;
            clock.TotalElapsedGameTime = 3600 + clock.GameTime;
            if (frame % 3 == 0)
            {
                var message = new EntitySnapshotMessage { ServerGameTime = 3610 + t };
                message.Records.Add((1, new EntityPose { Position = Engine.Vector3.UnitX * (float)(4 * t),
                    Velocity = Engine.Vector3.UnitX * 4 }));
                mirror.OnSnapshot(message);
            }
            link.AfterDrain();
            double expected = 4 * Math.Max(0, t - .1);
            Need(Math.Abs(body.Position.X - expected) < .0001,
                $"Remote entity frame {frame}: expected X={expected}, actual X={body.Position.X}");
        }
        Console.WriteLine("PASS 61 remote poses after world reload");
    }
    static T Get<T>(object x, string n) => (T)x.GetType().GetField(n, F).GetValue(x);
    static NetworkClient New() => (NetworkClient)RuntimeHelpers.GetUninitializedObject(typeof(NetworkClient));
    static void Need(bool ok, string label)
    {
        if (!ok)
            throw new Exception(label);
    }
    sealed class Scenario
    {
        public readonly List<NetworkClient> Live;
        public readonly NetworkClient Stale = New();
        public readonly SimulationSync Sync;
        public readonly WeatherSync Weather;
        public readonly SimulationRateSync Rate;
        public readonly SubsystemNetworkEvents Events = new();
        public readonly HashSet<NetworkClient>[] Sent;
        public readonly Dictionary<NetworkClient, EffectsBatcher> Batches;
        public readonly Action<double, Action<NetworkClient, Message>, Clients> SimTick;
        readonly EffectsBatcher obsolete = new();
        public Scenario(int n)
        {
            Live = Enumerable.Range(0, n).Select(_ => New()).ToList();
            var host = new Host();
            Sync = new SimulationSync(host);
            Rate = new SimulationRateSync(host);
            Weather = new WeatherSync(host);
            SimTick = typeof(SimulationSync).GetMethods(F)
                .Single(x => x.Name == "ServerTick" && x.GetParameters()[1].ParameterType == typeof(Action<NetworkClient, Message>))
                .CreateDelegate<Action<double, Action<NetworkClient, Message>, Clients>>(Sync);
            Sent = new[]{Get<HashSet<NetworkClient>>(Sync,"m_environmentSent"),Get<HashSet<NetworkClient>>(Sync,"m_timeSyncSent"),
                Get<HashSet<NetworkClient>>(Rate,"m_sent"),Get<HashSet<NetworkClient>>(Weather,"m_sent")};
            Batches = Get<Dictionary<NetworkClient, EffectsBatcher>>(Events, "m_batches");
            Events.Capture(Live, _ => null);
            foreach (var c in Live)
            {
                foreach (var s in Sent)
                    s.Add(c);
                Batches.Add(c, new EffectsBatcher());
            }
        }
        public void Run()
        {
            foreach (var s in Sent)
                s.Add(Stale);
            Batches[Stale] = obsolete;
            SimTick(0, static (_, _) => throw new Exception("unexpected simulation send"), Live);
            Rate.ServerTick(0, static (_, _) => throw new Exception("unexpected rate send"), Live);
            Weather.ServerTick(0, static (_, _) => throw new Exception("unexpected weather send"), Live);
            Events.Flush(static (_, _) => throw new Exception("unexpected effect send"));
        }
        public void Check()
        {
            Need(Sent.All(s => s.SetEquals(Live)) && Batches.Count == Live.Count && Live.All(Batches.ContainsKey), "recipient mismatch");
            foreach (var o in new object[] { Sync, Rate, Weather, Events })
            {
                var field = o.GetType().GetField("cleanupClients", F);
                if (field?.GetValue(o) is HashSet<NetworkClient> index)
                    Need(index.Count == 0 && ReferenceEquals(index.Comparer, ReferenceEqualityComparer.Instance), "cache identity or stale clients");
            }
        }
    }
    static void Cases()
    {
        var x = new Scenario(32);
        x.Run();
        x.Check();
        var trace = new Traced(x.Live);
        x.Sent[2].Add(x.Stale);
        x.Rate.ServerTick(0, (_, _) => { }, trace);
        Need(trace.CountReads == 33 + 1 + 528 + 33 && trace.ItemReads == 32 + 528 + 32, "custom Count and Item read order");
        var next = x.Live.ToArray();
        next[0] = next[1];
        x.Sent[2].Add(x.Stale);
        x.Rate.ServerTick(0, (_, _) => { }, next);
        Need(x.Sent[2].SetEquals(next), "array duplicates or stale members");
        // The original count guard skips cleanup on an equal-count replacement.
        x.Sent[2].Add(x.Stale);
        x.Rate.ServerTick(0, (_, _) => { }, x.Live);
        Need(x.Sent[2].Contains(x.Stale) && !x.Sent[2].Contains(x.Live[0]), "count gate");
        var r = new Scenario(32);
        r.Sent[2].Clear();
        foreach (var c in r.Live)
            c.State = ServerJoinState.Playing;
        var order = new List<NetworkClient>();
        var before = r.Live.ToArray();
        r.Rate.ServerTick(0, (c, m) => { order.Add(c); if (order.Count == 32) r.Live.RemoveAt(0); }, r.Live);
        Need(order.SequenceEqual(before) && r.Sent[2].SetEquals(r.Live), "send order or membership before callback");
        foreach (var c in r.Live)
            c.State = ServerJoinState.Accepted;
        r.Live[0].State = ServerJoinState.Playing;
        r.Batches[r.Live[0]].Add(0, 0, default, 1);
        var removed = r.Live[1];
        var injected = new ApplicationException();
        try
        {
            r.Events.Flush((_, _) => { r.Live.Remove(removed); throw injected; });
            throw new Exception("missing effect callback");
        }
        catch (ApplicationException e) when (ReferenceEquals(e, injected)) { }
        Need(r.Batches.Count == r.Live.Count && !r.Batches.ContainsKey(removed), "exceptional cleanup");
        Console.WriteLine("PASS membership, Count gate, duplicates, indexed reads, send order, callback mutation and exceptional cleanup");
    }
    public static void Run()
    {
        MessageRegistry.Initialize();
        Cases();
        Console.WriteLine("clients iterations median_us_per_round bytes_per_round");
        foreach (int n in new[] { 8, 32, 128, 512, 2048 })
        {
            var x = new Scenario(n);
            int iterations = Math.Max(2, Math.Min(4096, 4000000 / (n * n)));
            for (int i = 0; i < Math.Min(128, iterations); i++)
                x.Run();
            x.Check();
            var us = new double[5];
            long bytes = 0;
            for (int i = 0; i < us.Length; i++)
            {
                long startBytes = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                for (int j = 0; j < iterations; j++)
                    x.Run();
                us[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds / iterations;
                bytes += GC.GetAllocatedBytesForCurrentThread() - startBytes;
            }
            x.Check();
            Array.Sort(us);
            Console.WriteLine($"{n} {iterations} {us[2]:F3} {bytes / (iterations * us.Length)}");
        }
    }
}
