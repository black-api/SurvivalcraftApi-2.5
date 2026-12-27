#define TRACE
using System.Diagnostics;
using System.Threading;

namespace Comms;

internal static class Platform {
    public static void SetThreadName(string name) {
        Thread.CurrentThread.Name = name;
    }

    public static void Sleep(int milliseconds) {
        Thread.Sleep(milliseconds);
    }

    public static void Trace(string message) {
        System.Diagnostics.Trace.WriteLine(message);
    }
}
