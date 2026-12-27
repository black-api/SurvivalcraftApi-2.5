using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Comms;

public class Alarm : IDisposable {
    private static Task Task;

    private static AutoResetEvent WaitEvent;

    private static LinkedList<Alarm> Alarms;

    private static double LastLoop;

    private const double RetryDelay = 0.01;

    private volatile bool IsDisposed;

    private LinkedListNode<Alarm> Node;

    private Action Handler;

    private double DueTime;

    internal static Action TestLoopHook = null;

    internal static Action<Alarm> TestRunHook = null;

    public static double LastLoopTime => Volatile.Read(in LastLoop);

    public static event Action<Exception> ThreadError;

    public event Action<Exception> Error;

    static Alarm() {
        WaitEvent = new AutoResetEvent(initialState: false);
        Alarms = new LinkedList<Alarm>();
        Task = new Task(TaskFunction, TaskCreationOptions.LongRunning);
        Task.Start();
    }

    public Alarm(Action handler) {
        Node = new LinkedListNode<Alarm>(this);
        Handler = handler ?? throw new ArgumentNullException("handler");
    }

    public void Dispose() {
        lock (Alarms) {
            IsDisposed = true;
        }
    }

    public void Set(double delay) {
        lock (Alarms) {
            if (IsDisposed) {
                throw new ObjectDisposedException("Alarm");
            }
            if (delay < 0.0) {
                throw new ArgumentOutOfRangeException("delay");
            }
            if (delay == 0.0) {
                if (Node.List != null) {
                    Alarms.Remove(Node);
                }
                Task.Run((Action)AlarmFunction);
                return;
            }
            DueTime = Comm.GetTime() + delay;
            if (Node.List == null) {
                if (DueTime != double.PositiveInfinity) {
                    Alarms.AddLast(Node);
                }
            }
            else if (DueTime == double.PositiveInfinity) {
                Alarms.Remove(Node);
            }
            WaitEvent.Set();
        }
    }

    private void AlarmFunction() {
        try {
            Handler();
        }
        catch (Exception obj) {
            Error?.Invoke(obj);
        }
    }

    private static bool TryQueue(Alarm alarm) {
        try {
            TestRunHook?.Invoke(alarm);
            Task.Run((Action)alarm.AlarmFunction);
            return true;
        }
        catch (Exception e) {
            ReportThreadError(e);
            return false;
        }
    }

    private static void ReportThreadError(Exception e) {
        try {
            ThreadError?.Invoke(e);
        }
        catch (Exception ex) {
            Platform.Trace(ex.ToString());
        }
    }

    private static void TaskFunction() {
        Platform.SetThreadName("Alarm");
        while (true) {
            try {
                double num = double.MaxValue;
                try {
                    Volatile.Write(ref LastLoop, Comm.GetTime());
                    TestLoopHook?.Invoke();
                    lock (Alarms) {
                        double time = Comm.GetTime();
                        LinkedListNode<Alarm> linkedListNode = Alarms.First;
                        while (linkedListNode != null) {
                            LinkedListNode<Alarm> next = linkedListNode.Next;
                            Alarm value = linkedListNode.Value;
                            if (value.IsDisposed) {
                                Alarms.Remove(linkedListNode);
                            }
                            else {
                                double num2 = value.DueTime - time;
                                if (num2 <= 0.0) {
                                    Alarms.Remove(linkedListNode);
                                    if (!TryQueue(value)) {
                                        value.DueTime = time + 0.01;
                                        Alarms.AddLast(linkedListNode);
                                        num = Math.Min(num, 0.01);
                                    }
                                }
                                else if (num2 < num) {
                                    num = num2;
                                }
                            }
                            linkedListNode = next;
                        }
                    }
                }
                catch (Exception e) {
                    ReportThreadError(e);
                    num = Math.Min(num, 0.01);
                }
                if (num < double.MaxValue) {
                    int millisecondsTimeout = ((!(num <= 0.0)) ? ((int)(Math.Min(num, 60.0) * 1000.0)) : 0);
                    WaitEvent.WaitOne(millisecondsTimeout);
                }
                else {
                    WaitEvent.WaitOne();
                }
            }
            catch (Exception e2) {
                ReportThreadError(e2);
                Platform.Sleep(10);
            }
        }
    }
}
