using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Linq;
using System.Xml.Linq;

// No sockets or background peers. Exercise the public effect of individual callback paths.
class HostingTests
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static Type G(string n) => typeof(Game.ComponentMiner).Assembly.GetType("Game." + n, true);
    static object Empty(string n) => RuntimeHelpers.GetUninitializedObject(G(n));
    static Type T(object o) => o as Type ?? o.GetType();
    static object Target(object o) => o is Type ? null : o;
    static object Call(object o, string n, params object[] args) => T(o).GetMethod(n, F).Invoke(Target(o), args);
    static object Read(object o, string n) => T(o).GetField(n, F).GetValue(Target(o));
    static void Set(object o, string n, object value) => T(o).GetField(n, F).SetValue(Target(o), value);
    static bool Throws(Action a, Exception expected)
    {
        try
        {
            a();
            return false;
        }
        catch (TargetInvocationException ex) { return ReferenceEquals(ex.InnerException, expected); }
    }
    static int failures;
    static void Check(string label, Func<bool> test)
    {
        try
        {
            if (!test())
                throw new Exception("mismatch");
            Console.WriteLine("PASS " + label);
        }
        catch (Exception e) { failures++; Console.WriteLine("FAIL " + label + " " + e); }
    }
    sealed class BrokenLog : Exception
    {
        public override string ToString() => throw new FormatException("broken");
    }
    static readonly Exception BadCount = new InvalidOperationException("count");
    static int ThrowCount(object ignored) => throw BadCount;
    public static int Run()
    {
        Type h = G("HostingPanelState"), manager = G("NetworkManager");
        Check("host.reset_and_trim", () =>
        {
            Set(h, "Notices", null);
            Call(h, "ResetForTests");
            var list = (List<string>)Read(h, "Notices");
            Call(h, "CaptureNotice", (object)null);
            Call(h, "CaptureNotice", "");
            if (list.Count != 0 || (int)Read(h, "noticeNumber") != 0)
                return false;
            for (int i = 0; i < 1002; i++)
                Call(h, "CaptureNotice", i.ToString());
            if (list.Count != 1000 || !list[0].EndsWith(": 2") || !list[999].EndsWith(": 1001") || (int)Read(h, "noticeNumber") != 1002)
                return false;
            int revision = (int)Read(h, "noticeRevision");
            Set(h, "noticeSource", Empty("ServerSession"));
            Call(h, "CaptureNotice", (object)null);
            if (list.Count != 0 || (int)Read(h, "noticeRevision") != revision + 1 || (int)Read(h, "noticeNumber") != 0 || !ReferenceEquals(list, Read(h, "Notices")))
                return false;
            Call(h, "CaptureNotice", "after switch");
            Call(h, "ResetForTests");
            return ReferenceEquals(list, Read(h, "Notices")) && list.Count == 0 && (int)Read(h, "noticeRevision") == revision + 2;
        });
        Check("host.override_order_and_exceptions", () =>
        {
            var trace = "";
            var sentinel = new Exception("in callback");
            try
            {
                Set(manager, "NoticeSink", (Action<string>)(s => trace += s));
                Call(manager, "ShowHostNotice", "h");
                Call(manager, "ShowClientNotice", "c");
                Set(manager, "NoticeSink", (Action<string>)(_ => throw sentinel));
                return trace == "hc" && Throws(() => Call(manager, "ShowHostNotice", "h"), sentinel)
                     && Throws(() => Call(manager, "ShowClientNotice", "c"), sentinel);
            }
            finally { Set(manager, "NoticeSink", null); }
        });
        Check("host.project_during_transition", () =>
        {
            var world = Empty("NetworkManager+GameServerWorld");
            var session = Empty("ServerSession");
            var project = RuntimeHelpers.GetUninitializedObject(world.GetType().GetField("<project>P", F).FieldType);
            Set(world, "<project>P", project);
            Set(session, "m_world", world);
            var prior = Call(manager, "get_Server");
            try
            {
                Call(manager, "set_Server", session);
                return ReferenceEquals(project, Call(manager, "HostNoticeProject"));
            }
            finally { Call(manager, "set_Server", prior); }
        });
        Check("host.awake_recheck", () =>
        {
            var stack = (IList)Read(G("DialogsManager"), "m_dialogs");
            var awake = G("ScreenKeepAwake");
            var regular = Empty("PlayersDialog");
            var host = Empty("PlayersDialog");
            Set(host, "hostOnlyPage", true);
            try
            {
                Call(h, "ResetForTests");
                Call(awake, "ResetForTests");
                stack.Add(regular);
                Call(h, "UpdateScreenKeepAwake");
                if ((int)Call(awake, "get_Count") != 0)
                    return false;
                stack.Add(host);
                Call(h, "UpdateScreenKeepAwake");
                Call(h, "UpdateScreenKeepAwake");
                if ((int)Call(awake, "get_Count") != 1)
                    return false;
                stack.Remove(host);
                Call(h, "UpdateScreenKeepAwake");
                return (int)Call(awake, "get_Count") == 0;
            }
            finally { stack.Remove(host); stack.Remove(regular); Call(h, "ResetForTests"); Call(awake, "ResetForTests"); }
        });
        Check("host.layout_bindings", () =>
        {
            XElement dialog = Game.PlayersDialog.FindDialogLayout("Dialogs/HostingDialog");
            IEnumerable<XElement> nodes = dialog.DescendantsAndSelf();
            if (nodes.Any(node => (string)node.Attribute("Style") == "{Widgets/TopBarContents}")) {
                nodes = nodes.Concat(Game.ContentManager.Get<XElement>("Widgets/TopBarContents").DescendantsAndSelf());
            }
            HashSet<string> names = nodes.Select(node => (string)node.Attribute("Name")).ToHashSet();
            foreach (var name in new[] { "TopBar.Back", "TopBar.Label", "Waiting", "PlayersView", "List", "LogView", "LogScroll", "Log", "LogEmpty", "ViewButton", "SettingsButton", "StatisticsButton" })
                if (!names.Contains((name.StartsWith("TopBar") ? "" : "HostingDialog.") + name))
                    return false;
            return true;
        });
        Check("transport.snapshot_reuses_buffer", () =>
        {
            var t = Empty("NetTransport");
            var field = T(t).GetField("m_bulkClients", F);
            var list = (IList)Activator.CreateInstance(field.FieldType);
            list.Add(Empty("NetworkClient"));
            field.SetValue(t, list);
            return ReferenceEquals(list, Call(t, "GetAcceptedClients")) && list.Count == 0;
        });
        Check("transport.count_fallback_and_callback", () =>
        {
            var t = Empty("NetTransport");
            var client = Empty("NetworkClient");
            if ((int)Call(t, "GetUnackedPacketsCount", client) != int.MaxValue)
                return false;
            var count = T(t).GetProperty("UnackedPacketsCounter", F);
            count.SetValue(t, Delegate.CreateDelegate(count.PropertyType, typeof(HostingTests).GetMethod("ThrowCount", F)));
            return Throws(() => Call(t, "GetUnackedPacketsCount", client), BadCount);
        });
        Check("transport.callback_log_failure", () =>
        {
            int n = 0;
            Call(G("NetTransport"), "Guard", (Action)(() => { n++; throw new BrokenLog(); }));
            return n == 1;
        });
        Check("alarm.error_propagates", () =>
        {
            var alarm = RuntimeHelpers.GetUninitializedObject(Assembly.Load("Comms").GetType("Comms.Alarm", true));
            var first = new Exception("handler");
            var second = new Exception("error");
            Exception observed = null;
            Set(alarm, "Handler", (Action)(() => throw first));
            Set(alarm, "Error", (Action<Exception>)(e => { observed = e; throw second; }));
            return Throws(() => Call(alarm, "AlarmFunction"), second) && observed == first;
        });
        Check("serialization.finite_and_unordered_bounds", () =>
        {
            var reader = Assembly.Load("Comms").GetType("Comms.Reader", true);
            var read = G("NetSerialization").GetMethod("ReadFiniteDouble", F, null, new[] { reader, typeof(double), typeof(double) }, null);
            double Value(double x, double lo, double hi) => (double)read.Invoke(null, new object[] { Activator.CreateInstance(reader, new object[] { BitConverter.GetBytes(x) }), lo, hi });
            if (Value(-1, -1, 1) != -1 || Value(1, -1, 1) != 1 || Value(2, 0, double.NaN) != 2 || BitConverter.DoubleToInt64Bits(Value(-0.0, 0, 0)) != long.MinValue)
                return false;
            foreach (double x in new[] { double.NaN, double.NegativeInfinity, double.PositiveInfinity, -2.0, 2.0 })
            {
                try
                {
                    Value(x, -1, 1);
                    return false;
                }
                catch (TargetInvocationException e) when (e.InnerException is InvalidOperationException) { }
            }
            return true;
        });
        return failures;
    }
}
