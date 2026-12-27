using System;
using System.Collections.Generic;
using System.Globalization;
using Engine;

namespace Game;

public sealed class ReconnectMachine {
    private readonly Func<double> m_clock;

    private readonly Func<double> m_random;

    private readonly List<double> m_sequenceTimes = new List<double>();

    public ReconnectState State { get; private set; }

    public bool IsActive => State != ReconnectState.Idle;

    public SessionEnd OriginalEnd { get; private set; }

    public JoinRequest Request { get; private set; }

    public LastServer Server { get; private set; }

    public string WorldName { get; private set; }

    public double WindowEndTime { get; private set; }

    public double NextAttemptTime { get; private set; }

    public int AttemptsCount { get; private set; }

    public int SecondsLeft {
        get {
            if (!IsActive) {
                return 0;
            }
            return (int)Math.Ceiling(Math.Max(WindowEndTime - m_clock(), 0.0));
        }
    }

    public ReconnectMachine(Func<double> clock, Func<double> random) {
        ArgumentNullException.ThrowIfNull(clock, "clock");
        ArgumentNullException.ThrowIfNull(random, "random");
        m_clock = clock;
        m_random = random;
    }

    public static bool StartsSequence(SessionEnd end) {
        if (end == null) {
            return false;
        }
        DisconnectReason? disconnect = end.Disconnect;
        bool flag;
        if (disconnect.HasValue) {
            DisconnectReason valueOrDefault = disconnect.GetValueOrDefault();
            if (valueOrDefault - 6 <= DisconnectReason.Cancelled) {
                flag = true;
                goto IL_0029;
            }
        }
        flag = false;
        goto IL_0029;
        IL_0029:
        if (flag) {
            return true;
        }
        if (end.Disconnect == DisconnectReason.ConnectionLost) {
            return end.DetectedByClient;
        }
        return false;
    }

    public static bool ContinuesSequence(SessionEnd end) {
        if (end == null) {
            return false;
        }
        if (end.Refusal.HasValue) {
            switch (end.Refusal) {
            case RefuseReason.ServerRestarted:
            case RefuseReason.ServerBusy:
            case RefuseReason.ServerStopping:
            case RefuseReason.HostAway:
                return true;
            default:
                return false;
            }
        }
        return end.Failure == ClientFailure.NotResponding;
    }

    public static double GetWindow(SessionEnd end) {
        bool flag = end != null;
        bool flag2;
        if (flag) {
            DisconnectReason? disconnect = end.Disconnect;
            if (disconnect.HasValue) {
                DisconnectReason valueOrDefault = disconnect.GetValueOrDefault();
                if (valueOrDefault - 6 <= DisconnectReason.Cancelled) {
                    flag2 = true;
                    goto IL_002c;
                }
            }
            flag2 = false;
            goto IL_002c;
        }
        goto IL_002e;
        IL_002e:
        if (flag) {
            return 180.0;
        }
        return 60.0;
        IL_002c:
        flag = flag2;
        goto IL_002e;
    }

    public SessionEnd OnSessionEnded(SessionEnd end, JoinRequest request, LastServer server, string worldName, bool wasAccepted, out JoinRequest originalRequest) {
        ArgumentNullException.ThrowIfNull(end, "end");
        ArgumentNullException.ThrowIfNull(request, "request");
        ArgumentNullException.ThrowIfNull(server, "server");
        double time = m_clock();
        originalRequest = request;
        if (State == ReconnectState.Attempting && !wasAccepted) {
            originalRequest = Request;
            if (!ContinuesSequence(end)) {
                return Stop(end, "attempt " + AttemptsCount + " ended: " + end);
            }
        }
        else {
            State = ReconnectState.Idle;
            if (!wasAccepted || !StartsSequence(end) || server.ServerGuid == Guid.Empty) {
                return end;
            }
            m_sequenceTimes.RemoveAll((double t) => time - t >= 600.0);
            if (m_sequenceTimes.Count >= 3) {
                Log.Information("No automatic reconnect after {0}: {1} already in {2} s (Net/Session)", end, m_sequenceTimes.Count, 600.0);
                return end;
            }
            m_sequenceTimes.Add(time);
            OriginalEnd = end;
            Request = request;
            Server = server;
            WorldName = worldName ?? server.Address.ToString();
            WindowEndTime = time + GetWindow(end);
            AttemptsCount = 0;
            Log.Information("Reconnecting to {0} after {1}, for up to {2} s (Net/Session)", WorldName, end, GetWindow(end));
        }
        return ScheduleAttempt(time);
    }

    public JoinRequest TakeAttempt() {
        if (State != ReconnectState.Waiting || m_clock() < NextAttemptTime || TakeExpiredEnd() != null) {
            return null;
        }
        State = ReconnectState.Attempting;
        AttemptsCount++;
        Log.Information("Reconnect attempt {0} to {1} (Net/Session)", AttemptsCount, WorldName);
        return new JoinRequest(Server.Address, null, Server.Password) {
            PlayerGuid = Request.PlayerGuid,
            PlayerName = Request.PlayerName,
            ViewDistance = Request.ViewDistance,
            Kind = Request.Kind,
            ExpectedServerGuid = Server.ServerGuid
        };
    }

    public SessionEnd TakeExpiredEnd() {
        if (State != ReconnectState.Waiting || m_clock() < WindowEndTime) {
            return null;
        }
        return Stop(OriginalEnd, "the window passed while waiting, after " + AttemptsCount + " attempts");
    }

    public void OnAccepted() {
        if (State == ReconnectState.Attempting) {
            State = ReconnectState.Idle;
            Log.Information("Reconnected to {0} at attempt {1} (Net/Session)", WorldName, AttemptsCount);
        }
    }

    public void Cancel() {
        if (IsActive) {
            State = ReconnectState.Idle;
            Log.Information("Reconnecting to {0} cancelled (Net/Session)", WorldName);
        }
    }

    public static string GetStatusText(string worldName, int secondsLeft) {
        string text = StringsManager.GetString("NetworkUi.Reconnecting");
        if (text == null || text == "<Plchldr>") {
            text = "Reconnecting to {0} ({1} sec)";
        }
        return NetworkUi.FormatText(text, worldName, Math.Max(secondsLeft, 0).ToString(CultureInfo.InvariantCulture));
    }

    private SessionEnd ScheduleAttempt(double time) {
        double num = m_random();
        double num2 = time + 4.0 + 2.0 * (double.IsNaN(num) ? 0.0 : Math.Clamp(num, 0.0, 1.0));
        if (num2 >= WindowEndTime) {
            return Stop(OriginalEnd, "the window has passed after " + AttemptsCount + " attempts");
        }
        NextAttemptTime = num2;
        State = ReconnectState.Waiting;
        return null;
    }

    private SessionEnd Stop(SessionEnd end, string reason) {
        State = ReconnectState.Idle;
        Log.Information("Reconnecting to {0} ended: {1} (Net/Session)", WorldName, reason);
        return end;
    }
}
