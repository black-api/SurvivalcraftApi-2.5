using System;
using System.Collections.Generic;
using System.Globalization;
using Engine;

namespace Game;

public sealed class HostingPanelState {
    public const int MaxLogLines = 1000;

    internal static List<string> Notices;

    internal static ServerSession noticeSource;

    internal static int noticeNumber;

    internal static int noticeRevision;

    internal static bool hostScreenAwake;

    public string WaitingText { get; private set; }

    public static HostingPanelState Create(int playersOnline) {
        return new HostingPanelState {
            WaitingText = ((playersOnline == 0) ? NetworkUi.Text("NetworkUi.WaitingForPlayers", "Waiting for players. The world is paused until someone joins.") : null)
        };
    }

    public static HostingPanelAction GetPanelAction(bool hostOnly, bool shown, bool hasScreen) {
        if (hostOnly) {
            if (!(!shown & hasScreen)) {
                return HostingPanelAction.None;
            }
            return HostingPanelAction.Show;
        }
        if (!shown) {
            return HostingPanelAction.None;
        }
        return HostingPanelAction.CloseStack;
    }

    public static bool ShouldActOnBack(bool backPressed, bool shown, bool hasDialog) {
        if (backPressed & shown) {
            return !hasDialog;
        }
        return false;
    }

    public static void AddNotice(List<string> notices, string text) {
        ArgumentNullException.ThrowIfNull(notices, "notices");
        if (!string.IsNullOrEmpty(text)) {
            notices.Add(text);
            while (notices.Count > 1000) {
                notices.RemoveAt(0);
            }
        }
    }

    public static string FormatLogLine(DateTime time, string text) {
        return time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + ": " + text;
    }

    public static string GetViewButtonText(bool showingPlayers) {
        if (!showingPlayers) {
            return NetworkUi.Text("NetworkUi.ShowPlayers", "Players");
        }
        return NetworkUi.Text("NetworkUi.ShowLog", "Log");
    }

    internal static void UpdateScreenKeepAwake() {
        bool flag = PlayersDialog.FindHostPage() != null;
        if (flag != hostScreenAwake) {
            hostScreenAwake = flag;
            if (flag) {
                ScreenKeepAwake.Acquire();
            }
            else {
                ScreenKeepAwake.Release();
            }
        }
    }

    internal static void CaptureNotice(string noticeText) {
        ServerSession server = NetworkManager.Server;
        if (Notices == null || noticeSource != server) {
            ClearNoticeLines();
            noticeSource = server;
            noticeNumber = 0;
            noticeRevision++;
        }
        if (!string.IsNullOrEmpty(noticeText)) {
            AddNotice(Notices, FormatLogLine(DateTime.Now, noticeText));
            noticeNumber++;
        }
    }

    internal static void ResetForTests() {
        hostScreenAwake = false;
        noticeSource = null;
        ClearNoticeLines();
        noticeNumber = 0;
        noticeRevision++;
    }

    [System.Diagnostics.Conditional("DEBUG")]
    internal static void AddDebugRows(List<RosterEntry> targetRows) {
        if (Storage.FileExists("data:/Debug.HostingPanelRows.txt") && int.TryParse(Storage.ReadAllText("data:/Debug.HostingPanelRows.txt").Trim(), out var result)) {
            for (int i = 0; i < Math.Min(result, 128); i++) {
                targetRows.Add(new RosterEntry {
                    PlayerIndex = i + 1000,
                    Name = "Player " + (i + 1),
                    Class = (PlayerClass)(i & 1),
                    SkinName = NetworkSkins.DefaultFor((PlayerClass)(i & 1)),
                    Level = i + 1,
                    PingMs = i * 7 + 20,
                    IsPlaying = true
                });
            }
        }
    }

    internal static void ClearNoticeLines() {
        List<string> notices = Notices;
        if (notices == null) {
            Notices = new List<string>();
        }
        else {
            notices.Clear();
        }
    }
}
