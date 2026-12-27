using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

using Game;

using Engine;
class ExternalServicesTests
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static Type G(string name) => typeof(ComponentMiner).Assembly.GetType("Game." + name, true);
    static object Empty(string name) => RuntimeHelpers.GetUninitializedObject(G(name));
    static void Set(object o, string name, object value) => o.GetType().GetField(name, F).SetValue(o, value);
    static object Get(object o, string name) => o.GetType().GetField(name, F).GetValue(o);
    static void Check(bool b, string label)
    {
        if (!b)
            throw new Exception(label);
        Console.WriteLine("PASS " + label);
    }
    public static void Run()
    {
        var provider = Empty("DropboxExternalContentProvider");
        var item = Empty("DropboxExternalContentProvider+LoginProcessData");
        int failures = 0, successes = 0;
        Exception last = null;
        Set(item, "Failure", (Action<Exception>)(e =>
        {
            Check(Get(provider, "m_loginProcessData") == null, "clear before failure");
            last = e;
            failures++;
        }));
        Set(item, "Success", (Action)(() => { successes++; Check(Get(provider, "m_loginProcessData") == null, "clear before success"); }));
        Set(provider, "m_loginProcessData", item);
        item.GetType().GetMethod("Fail", F).Invoke(item, new object[] { provider, null });
        Check(failures == 1 && last == null && successes == 0, "cancellation");
        Set(provider, "m_loginProcessData", item);
        var failure = new InvalidOperationException("offline");
        item.GetType().GetMethod("Fail", F).Invoke(item, new object[] { provider, failure });
        Check(failures == 2 && last == failure && successes == 0, "preserve exception identity");
        Set(provider, "m_loginProcessData", item);
        item.GetType().GetMethod("Succeed", F).Invoke(item, new[] { provider });
        Check(successes == 1 && failures == 2, "success delegate once");
        Dispatcher.Initialize();
        var queue = (System.Collections.IList)typeof(Dispatcher).GetField("m_actionInfos", F).GetValue(null);
        var start = queue.Count;
        int callbackThread = 0;
        Task.Run(() => Dispatcher.Dispatch(() => callbackThread = Environment.CurrentManagedThreadId)).GetAwaiter().GetResult();
        Check(queue.Count == start + 1 && callbackThread == 0, "worker queues one callback");
        Dispatcher.ExecuteActionsOnCurrentThread();
        Check(queue.Count == 0 && callbackThread == Dispatcher.MainThreadId, "consume on main thread");
        Dispatcher.Dispatch(() => callbackThread = -1);
        Check(queue.Count == 0 && callbackThread == -1, "main thread callback synchronous");
    }
}
