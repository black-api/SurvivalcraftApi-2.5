using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;

using Game;

class NetworkUiTests
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static Type T(string n) => typeof(Game.ComponentMiner).Assembly.GetType("Game." + n, true);
    static object Raw(string n) => RuntimeHelpers.GetUninitializedObject(T(n));
    static object Call(object o, string n, params object[] args) =>
        (o as Type ?? o.GetType()).GetMethod(n, All).Invoke(o is Type ? null : o, args);
    static object Read(object o, string n) =>
        (o as Type ?? o.GetType()).GetField(n, All).GetValue(o is Type ? null : o);
    static int failures;
    static void Check(string label, Func<bool> body)
    {
        try
        {
            if (!body())
                throw new Exception("mismatch");
            Console.WriteLine("PASS " + label);
        }
        catch (Exception ex)
        {
            failures++;
            Console.WriteLine("FAIL " + label + " " + ex.GetBaseException());
        }
    }

    class CountSubnets : IReadOnlyList<LocalSubnet>
    {
        public int Reads;
        readonly LocalSubnet subnet = new LocalSubnet(IPAddress.Parse("192.0.2.1"), 24);
        public LocalSubnet this[int i] => i == 0 ? subnet : throw new IndexOutOfRangeException();
        public int Count => 1;
        public IEnumerator<LocalSubnet> GetEnumerator()
        {
            Reads++;
            yield return subnet;
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public static void Run()
    {
        Check("empty-parentheses", () =>
            (string)Call(T("NetworkUi"), "FormatText", "  {0} ({1})  ", "Kai", null) == "Kai");
        Check("malformed-literal", () =>
            (string)Call(T("NetworkUi"), "FormatText", " {0} { () ", "ignored", null) == "{0} {");
        Check("escaped", () =>
            (string)Call(T("NetworkUi"), "FormatText", "{{0}} ({1})", "X", "Y") == "{0} (Y)");
        Check("rank-once", () =>
        {
            var source = new CountSubnets();
            var adverts = Activator.CreateInstance(T("LanAdverts"), All, null, new object[] { source }, null);
            var old = new IPEndPoint(IPAddress.Parse("203.0.113.5"), 1234);
            var local = new IPEndPoint(IPAddress.Parse("192.0.2.5"), 1234);
            var entries = new List<IPEndPoint> { old, local };
            var choice = Call(adverts, "Choose", old, entries, AddressFamily.InterNetwork);
            return ReferenceEquals(choice, local) && source.Reads == 3;
        });
        Check("keep-old-identity", () =>
        {
            var source = new CountSubnets();
            var adverts = Activator.CreateInstance(T("LanAdverts"), All, null, new object[] { source }, null);
            var old = new IPEndPoint(IPAddress.Parse("203.0.113.5"), 1234);
            var entries = new List<IPEndPoint> { new IPEndPoint(IPAddress.Parse("203.0.113.6"), 1234), new IPEndPoint(old.Address, old.Port) };
            return ReferenceEquals(Call(adverts, "Choose", old, entries, AddressFamily.InterNetwork), old) && source.Reads == 3;
        });
        Check("clock-and-request", () =>
        {
            double t = 2;
            var state = new ReconnectMachine(() => t, () => double.NaN);
            var address = new ServerAddress(IPAddress.Loopback, 40200);
            var req = new JoinRequest(address, null) { PlayerName = "Kai", ViewDistance = 135, Kind = 1 };
            var server = new LastServer(address) { ServerGuid = new Guid("10000000-0000-0000-0000-000000000001") };
            var end = SessionEnd.FromDisconnect((DisconnectReason)6, "");
            if (state.OnSessionEnded(end, req, server, "Test", true, out var original) != null || !ReferenceEquals(req, original))
                return false;
            if (state.NextAttemptTime != 6 || state.WindowEndTime != 182 || state.TakeAttempt() != null)
                return false;
            t = 6;
            var copy = state.TakeAttempt();
            return copy != null && !ReferenceEquals(req, copy) && copy.ExpectedServerGuid == server.ServerGuid &&
                copy.Kind == 1 && copy.ViewDistance == 135 && copy.PlayerName == "Kai" && state.AttemptsCount == 1;
        });
        Check("buffer-boundary", () =>
        {
            object client = Raw("ClientSession");
            Call(client, "set_State", Enum.ToObject(T("ClientJoinState"), 2));
            var header = new WorldSnapshotBeginMessage { TotalBytes = 5, InflatedBytes = 10, TextureBytes = 2, PartsCount = 2 };
            Call(client, "HandleSnapshotBegin", header, null);
            Call(client, "HandleSnapshotPart", new WorldSnapshotPartMessage { Index = 0, Bytes = new byte[] { 4, 5, 6 } }, null);
            return (int)Read(client, "m_snapshotNextPart") == 1 && (int)Read(client, "m_snapshotReceivedBytes") == 3 &&
                ((byte[])Read(client, "m_snapshotBuffer"))[2] == 6 && ((byte[])Read(client, "m_snapshotTexture")).Length == 2;
        });
        Check("reset-replaces-permission", () =>
        {
            var manager = T("NetworkManager");
            var before = Read(manager, "m_hostLanPermission");
            var previous = Call(manager, "get_Reconnects");
            var initialized = Read(manager, "m_isInitialized");
            Call(manager, "ResetForTests");
            var after = Read(manager, "m_hostLanPermission");
            var request = Call(after, "get_Request");
            return !ReferenceEquals(before, after) && !(bool)Read(request, "m_isStarted") &&
                double.IsNaN((double)Read(request, "m_deniedSince")) &&
                !ReferenceEquals(previous, Call(manager, "get_Reconnects")) &&
                Equals(initialized, Read(manager, "m_isInitialized")) && Call(manager, "get_Session") == null;
        });
        Check("inject-and-reset", () =>
        {
            var m = T("NetworkManager");
            m.GetField("BackgroundClock", All).SetValue(null, (Func<double>)(() => 41.5));
            m.GetField("IsCurrentScreen", All).SetValue(null, (Func<string, bool>)(s => s == "Game"));
            m.GetField("NoticeSink", All).SetValue(null, (Action<string>)(_ => { }));
            var match = (double)Call(m, "GetBackgroundClockTime") == 41.5 &&
                (bool)Call(m, "IsScreenCurrent", "Game") && !(bool)Call(m, "IsScreenCurrent", "Other");
            Call(m, "ResetForTests");
            return match && Read(m, "BackgroundClock") == null && Read(m, "m_backgroundClock") != null &&
                Read(m, "IsCurrentScreen") == null && Read(m, "NoticeSink") == null &&
                !(bool)Read(m, "ChecksClientOnForeground");
        });
        Check("resume-without-restart", () =>
        {
            var m = T("NetworkManager");
            Call(m, "ResetForTests");
            int passes = 0;
            foreach (var method in m.GetMethods(All))
            {
                if (method.Name != "ResumeHostingAfterRestart")
                    continue;
                var args = new object[method.GetParameters().Length];
                int error = args.Length == 5 ? 3 : 0;
                args[error] = "previous";
                if ((bool)method.Invoke(null, args) && args[error] == null &&
                    !(bool)Read(m, "m_isResumingRestart"))
                    passes++;
            }
            return passes == 3;
        });
        Environment.ExitCode = failures;
    }
}
