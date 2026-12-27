using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public sealed class PlayerHudLink {
    private static readonly HashSet<string> m_unknownTexts = new HashSet<string>(StringComparer.Ordinal);

    private bool m_hasState;

    private bool m_isStale;

    private PlayerHudState m_state;

    public bool HasState => m_hasState;

    public PlayerHudState State => m_state;

    public bool IsNew { get; set; }

    public bool IsStale => m_isStale;

    public static PlayerHudState Capture(ComponentPlayer player) {
        if (player == null) {
            throw new ArgumentNullException("componentPlayer");
        }
        PlayerHudState state = default;
        if (player.ComponentVitalStats != null) {
            player.ComponentVitalStats.CaptureNetworkHud(ref state);
        }
        float level = ((player.PlayerData != null) ? player.PlayerData.Level : 1f);
        state.Level = ClampLevel(level);
        byte b = 0;
        ComponentSleep componentSleep = player.ComponentSleep;
        if (componentSleep != null) {
            state.SleepFactor = componentSleep.SleepFactor;
            if (componentSleep.IsSleeping) {
                b |= 1;
            }
            if (componentSleep.MayWakeUpEarly) {
                b |= 2;
            }
        }
        ComponentFlu componentFlu = player.ComponentFlu;
        if (componentFlu != null) {
            if (componentFlu.HasFlu) {
                b |= 8;
            }
            if (componentFlu.IsCoughing) {
                b |= 0x40;
            }
        }
        ComponentSickness componentSickness = player.ComponentSickness;
        if (componentSickness != null) {
            if (componentSickness.IsSick) {
                b |= 4;
            }
            if (componentSickness.IsPuking) {
                b |= 0x10;
            }
        }
        if (player.ComponentHealth.IsInvulnerable) {
            b |= 0x20;
        }
        state.Flags = b;
        ComponentScreenOverlays componentScreenOverlays = player.ComponentScreenOverlays;
        if (componentScreenOverlays != null) {
            state.Blackout = componentScreenOverlays.BlackoutFactor;
            state.Redout = componentScreenOverlays.RedoutFactor;
            state.Greenout = componentScreenOverlays.GreenoutFactor;
            state.Ice = componentScreenOverlays.IceFactor;
            state.FloatingMessageIndex = IndexOf(PlayerHudState.FloatingMessages, componentScreenOverlays.FloatingMessage);
            state.FloatingMessageFactor = ((state.FloatingMessageIndex != 0) ? componentScreenOverlays.FloatingMessageFactor : 0f);
            state.MessageIndex = IndexOf(PlayerHudState.Messages, componentScreenOverlays.Message);
            state.MessageFactor = ((state.MessageIndex != 0) ? componentScreenOverlays.MessageFactor : 0f);
        }
        return state;
    }

    public void OnState(PlayerHudState state) {
        m_state = state;
        m_hasState = true;
        m_isStale = false;
        IsNew = true;
    }

    public void ApplyFrame(ComponentPlayer player) {
        if (player == null || !m_hasState || m_isStale) {
            return;
        }
        PlayerHudState hud = m_state;
        if (IsNew) {
            IsNew = false;
            if (player.ComponentVitalStats != null) {
                player.ComponentVitalStats.ApplyNetworkHud(ref hud);
            }
            if (player.ComponentSleep != null) {
                player.ComponentSleep.SetNetworkState((hud.Flags & 1) != 0, hud.SleepFactor, (hud.Flags & 2) != 0);
            }
            if (player.ComponentFlu != null) {
                player.ComponentFlu.SetNetworkState((hud.Flags & 8) != 0, (hud.Flags & 0x40) != 0);
            }
            if (player.ComponentSickness != null) {
                player.ComponentSickness.SetNetworkState((hud.Flags & 4) != 0, (hud.Flags & 0x10) != 0);
            }
            player.ComponentHealth.IsInvulnerable = (hud.Flags & 0x20) != 0;
            float level = ClampLevel(hud.Level);
            if (player.PlayerData != null) {
                player.PlayerData.Level = level;
            }
        }
        ComponentScreenOverlays componentScreenOverlays = player.ComponentScreenOverlays;
        if (componentScreenOverlays != null) {
            componentScreenOverlays.BlackoutFactor = MathUtils.Max(componentScreenOverlays.BlackoutFactor, Finite(hud.Blackout));
            componentScreenOverlays.RedoutFactor = MathUtils.Max(componentScreenOverlays.RedoutFactor, Finite(hud.Redout));
            componentScreenOverlays.GreenoutFactor = MathUtils.Max(componentScreenOverlays.GreenoutFactor, Finite(hud.Greenout));
            componentScreenOverlays.IceFactor = MathUtils.Max(componentScreenOverlays.IceFactor, Finite(hud.Ice));
            string text = LocalizedMessage(PlayerHudState.FloatingMessages, hud.FloatingMessageIndex);
            if (text != null) {
                float num = Finite(hud.FloatingMessageFactor);
                if (componentScreenOverlays.FloatingMessageFactor <= num) {
                    componentScreenOverlays.FloatingMessage = text;
                    componentScreenOverlays.FloatingMessageFactor = num;
                }
            }
            string text2 = LocalizedMessage(PlayerHudState.Messages, hud.MessageIndex);
            if (text2 != null) {
                float num2 = Finite(hud.MessageFactor);
                if (componentScreenOverlays.MessageFactor <= num2) {
                    componentScreenOverlays.Message = text2;
                    componentScreenOverlays.MessageFactor = num2;
                }
            }
        }
        if (player.ComponentVitalStats != null) {
            player.ComponentVitalStats.UpdateNetworkPanting();
        }
    }

    public void OnNewEntity() {
        m_isStale = m_hasState;
        IsNew = false;
    }

    internal static float ClampLevel(float level) {
        if (float.IsNaN(level)) {
            return 1f;
        }
        return Math.Clamp(level, 1f, 1000f);
    }

    private static float Finite(float value) {
        if (float.IsNaN(value) || float.IsInfinity(value)) {
            return 0f;
        }
        return MathUtils.Saturate(value);
    }

    // The wire format carries the vanilla table index, independent of the language loaded by each peer.
    private static string LocalizedMessage(string[] table, int index) {
        if (index <= 0 || index >= table.Length) {
            return null;
        }
        if (LanguageControl.jsonNode == null) {
            return table[index];
        }
        if (table == PlayerHudState.Messages) {
            return LanguageControl.Get(ComponentSleep.fName, 7 + index);
        }
        return index switch {
            1 => LanguageControl.Get(ComponentSleep.fName, 10),
            2 => LanguageControl.Get(ComponentVitalStats.fName, 24),
            3 => LanguageControl.Get(ComponentVitalStats.fName, 37),
            _ => table[index]
        };
    }

    internal static bool IsWakePrompt(string text) =>
        !string.IsNullOrEmpty(text) && (text == PlayerHudState.Messages[1] || text == LocalizedMessage(PlayerHudState.Messages, 1));

    private static byte IndexOf(string[] table, string text) {
        byte b = PlayerHudState.IndexOf(table, text);
        if (b == 0 && !string.IsNullOrEmpty(text)) {
            for (int i = 1; i < table.Length; i++) {
                if (LocalizedMessage(table, i) == text) {
                    return (byte)i;
                }
            }
            lock (m_unknownTexts) {
                if (m_unknownTexts.Add(text)) {
                    Log.Warning($"HUD text \"{text}\" is not in the HUD tables: not sent (Net/Players)");
                }
            }
        }
        return b;
    }
}
