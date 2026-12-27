using System;
using System.Reflection;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Linq;
using System.Net;

using Engine;

using Game;

class NetworkContractsTests
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static Type G(string n) => typeof(Game.ComponentMiner).Assembly.GetType("Game." + n, true);
    static object Empty(string n) => RuntimeHelpers.GetUninitializedObject(G(n));
    static FieldInfo Field(object o, string n) => o.GetType().GetField(n, F) ?? throw new MissingFieldException(n);
    static void Set(object o, string n, object x) => Field(o, n).SetValue(o, x);
    static object Invoke(object o, string n, params object[] args) => (o as Type ?? o.GetType()).GetMethod(n, F).Invoke(o is Type ? null : o, args);
    static int failed;
    static void Case(string name, Func<bool> test)
    {
        try
        {
            if (!test())
                throw new Exception("unexpected result");
            Console.WriteLine("PASS " + name);
        }
        catch (Exception e) { failed++; Console.WriteLine("FAIL " + name + " " + e.GetBaseException().GetType().Name + " " + e.GetBaseException().Message); }
    }
    public static void Run()
    {
        Case("EffectType.zero", () => !Enum.IsDefined(G("EffectType"), Enum.ToObject(G("EffectType"), 0)));
        Case("ClientJoinState.names", () => string.Join(",", Enum.GetNames(G("ClientJoinState"))) == "Querying,Connecting,Accepted,Queued,ReceivingContent,ReceivingSnapshot,BuildingProject,ReceivingWorld,Playing,Disconnected");
        Case("bad", () => (string)Invoke(G("RosterNotices"), "Format", "{", "Kai") == "Kai");
        Case("null", () => (string)Invoke(G("RosterNotices"), "Format", "{3}", null) == "");
        Case("good", () => (string)Invoke(G("RosterNotices"), "Format", "<{0}>", "Kai") == "<Kai>");
        Case("null", () => BitConverter.SingleToInt32Bits((float)Invoke(Empty("RemotePlayerController"), "GetPing")) == 0);
        Case("callback", () =>
        {
            var x = Empty("LanPendingJoin");
            var f = Field(x, "SubnetsSource");
            var method = typeof(NetworkContractsTests).GetMethod("BadSource", F).MakeGenericMethod(f.FieldType.GetGenericArguments()[0]);
            f.SetValue(x, method.CreateDelegate(f.FieldType));
            return !(bool)Invoke(x, "IsLocal", new IPEndPoint(IPAddress.Parse("192.0.2.1"), 123)) && called == 1;
        });
        foreach (bool detached in new[] { true, false })
            Case(detached ? "detach" : "repeat", () =>
            {
                var x = Empty("ClientPlayerActions");
                Set(x, "detached", detached);
                Set(x, "digFace", new CellFace(1, 2, 3, 4));
                if (!detached)
                    Set(x, "ComponentPlayer", Empty("ComponentPlayer"));
                try
                {
                    Invoke(x, "OnDigCompleted", default(TerrainRaycastResult), 1, 0);
                }
                catch (TargetInvocationException e) when (!detached && e.InnerException is NullReferenceException)
                {
                    // The test double has no sender. Inspect only the state at the send boundary.
                    return Field(x, "digFace").GetValue(x) == null && (bool)Field(x, "completingDig").GetValue(x);
                }
                return (Field(x, "digFace").GetValue(x) != null) == detached && !(bool)Field(x, "completingDig").GetValue(x);
            });
        foreach (bool host in new[] { true, false })
            Case(host ? "server" : "empty", () =>
            {
                var x = Empty("SubsystemParticles");
                var network = Empty("SubsystemNetwork");
                if (host)
                    Set(network, "m_currentSession", Empty("ServerSession"));
                Set(x, "m_subsystemNetwork", network);
                return (bool)Invoke(x, "get_IsHeadless") == host;
            });
        foreach (bool tie in new[] { true, false })
            Case(tie ? "tie" : "pressure", () =>
            {
                var left = new KeyValuePair<KeyValuePair<Point3, float>, float>(new(new Point3(1, 0, 0), 1), 5);
                var right = new KeyValuePair<KeyValuePair<Point3, float>, float>(new(new Point3(2, 0, 0), 3), tie ? 5 : 1);
                int order = SubsystemExplosions.CompareCloudCells(left, right);
                return tie ? order > 0 : order < 0;
            });
        Case("zero", () =>
        {
            try
            {
                Invoke(G("BlockEdit"), "Read", new Comms.Reader(new byte[128]));
                return false;
            }
            catch (TargetInvocationException e) { return e.InnerException.Message.Contains("EditKind") && e.InnerException.Message.Contains("0"); }
        });
        Case("ask", () =>
        {
            var x = Empty("JoinGameScreen");
            var pending = Activator.CreateInstance(G("LanPendingJoin"));
            var permission = Activator.CreateInstance(G("LanPermissionAsker"));
            Set(x, "m_pendingJoin", pending);
            Set(x, "m_lanPermission", permission);
            Set(x, "m_isEntered", true);
            var f = G("LanServices").GetField("m_access", F);
            var was = f.GetValue(null);
            try
            {
                f.SetValue(null, Enum.Parse(f.FieldType, "Askable"));
                var addr = new ServerAddress(IPAddress.Parse("192.168.1.3"), 123);
                x.GetType().GetMethods(F).Single(m => m.Name == "Join" && m.GetParameters().Length == 2).Invoke(x, new object[] { addr, null });
                return (bool)Invoke(pending, "get_HasPending") && (bool)Invoke(Invoke(permission, "get_Request"), "get_IsAsked");
            }
            finally { f.SetValue(null, was); }
        });
        foreach (bool wrong in new[] { false, true })
            Case(wrong ? "outside" : "inside", () =>
            {
                var x = Empty("TerrainReceiver+DecodeJob");
                var point = new Point3(wrong ? 16 : 15, 2, 1);
                var payload = ChunkPayload.Build(new int[65536], new int[256], new[] { CellDataEntry.CreateRemoval(1, point) }, new byte[ChunkCodec.RawBufferSize], new byte[ChunkCodec.MaxEncodedSize]);
                var data = new List<CellDataEntry>();
                var scratch = new System.Collections.Concurrent.ConcurrentBag<byte[]>();
                Set(x, "CellData", data);
                Set(x, "Payload", payload);
                Set(x, "KnownContents", new bool[] { true });
                Set(x, "RawBuffers", scratch);
                Set(x, "Coords", new Point2(0, 0));
                try
                {
                    Invoke(x, "Run");
                    return Field(x, "Payload").GetValue(x) == null && scratch.Count == 1 &&
                     (wrong ? Field(x, "Error").GetValue(x) != null && data.Count == 0 :
                       Field(x, "Error").GetValue(x) == null && data.Count == 1 && data[0].Point == point);
                }
                finally { Invoke(x, "ReturnArrays"); }
            });
        Case("forward", () =>
        {
            var contract = G("IRemotePlayerController");
            var wrapper = G("GameRemotePlayer");
            if (!contract.IsAssignableFrom(wrapper))
                return false;
            var x = Empty("GameRemotePlayer");
            Set(x, "m_lastStunTime", 1.25f);
            contract.GetMethod("OnEntityAdded").Invoke(x, new object[] { null });
            return (float)Field(x, "m_lastStunTime").GetValue(x) == 0f;
        });
        Case("exclude", () =>
        {
            var entry = new RosterEntry { PlayerIndex = 7, Owner = (NetworkClient)Empty("NetworkClient") };
            return !ServerWorldLink.IsOtherPlayer(entry, 7) && ServerWorldLink.IsOtherPlayer(entry, 1);
        });
        Environment.ExitCode = failed;
    }
    static int called;
    static T BadSource<T>()
    {
        called++;
        throw new InvalidOperationException("subnet unavailable");
    }
}
