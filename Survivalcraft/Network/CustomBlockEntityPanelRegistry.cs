using System;
using System.Collections.Generic;
using Engine;
using GameEntitySystem;

namespace Game;

/// <summary>Registers block-entity templates and client panels supplied by mods.</summary>
public static class CustomBlockEntityPanelRegistry {
    private sealed class Registration {
        public byte UiKind;
        public byte ComponentKind;
        public Func<IInventory, Entity, Widget> CreateWidget;
    }

    private static readonly Dictionary<string, Registration> s_templates = new Dictionary<string, Registration>(StringComparer.Ordinal);
    private static readonly Dictionary<byte, Registration> s_panels = new Dictionary<byte, Registration>();

    /// <summary>Registers a custom panel kind, its block-entity template, and the component network kind used by the inventory.</summary>
    public static void Register(byte uiKind, string templateName, byte componentKind, Func<IInventory, Entity, Widget> createWidget) {
        if (uiKind < 10) {
            throw new ArgumentOutOfRangeException(nameof(uiKind), "Custom panel kinds must be 10 or greater.");
        }
        if (string.IsNullOrWhiteSpace(templateName)) {
            throw new ArgumentException("A template name is required.", nameof(templateName));
        }
        if (componentKind == 0) {
            throw new ArgumentOutOfRangeException(nameof(componentKind));
        }
        ArgumentNullException.ThrowIfNull(createWidget, nameof(createWidget));
        if (s_templates.ContainsKey(templateName) || s_panels.ContainsKey(uiKind)) {
            throw new InvalidOperationException("The block-entity template or panel kind is already registered.");
        }
        Registration registration = new Registration {
            UiKind = uiKind,
            ComponentKind = componentKind,
            CreateWidget = createWidget
        };
        s_templates.Add(templateName, registration);
        s_panels.Add(uiKind, registration);
    }

    internal static bool TryGetTemplate(string templateName, out byte componentKind) {
        if (templateName != null && s_templates.TryGetValue(templateName, out Registration registration)) {
            componentKind = registration.ComponentKind;
            return true;
        }
        componentKind = 0;
        return false;
    }

    internal static bool TryCreatePanel(byte uiKind, IInventory playerInventory, Entity entity, out Widget widget) {
        widget = null;
        if (!s_panels.TryGetValue(uiKind, out Registration registration)) {
            return false;
        }
        try {
            widget = registration.CreateWidget(playerInventory, entity);
        }
        catch (Exception ex) {
            Log.Error("Custom panel {0} failed to create: {1}", uiKind, ex);
        }
        return widget != null;
    }

    internal static bool IsRegisteredPanel(byte uiKind) {
        return s_panels.ContainsKey(uiKind);
    }
}
