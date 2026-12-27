using System;
using System.Collections.Generic;
using GameEntitySystem;

namespace Game;

public static class NetScopes {
    private static readonly Type[] m_attributeTypes = new Type[5] {
        typeof(AuthorityOnlyAttribute),
        typeof(PresentationOnlyAttribute),
        typeof(SimulatorOnlyAttribute),
        typeof(OwnerOrAuthorityAttribute),
        typeof(LocalPlayerOnlyAttribute)
    };

    private static readonly NetScope[] m_attributeScopes = new NetScope[5] {
        NetScope.Authority,
        NetScope.Presentation,
        NetScope.Simulator,
        NetScope.OwnerOrAuthority,
        NetScope.LocalPlayer
    };

    private static readonly Dictionary<Type, NetScope> m_cache = new Dictionary<Type, NetScope>();

    private static readonly object m_lock = new object();

    public static bool IsAuthority => NetworkManager.Role != NetworkRole.Client;

    public static bool IsRunningRemoteRequest { get; set; }

    public static int CachedTypesCount {
        get {
            lock (m_lock) {
                return m_cache.Count;
            }
        }
    }

    public static NetScope GetScope(Type type) {
        if (type == null) {
            throw new ArgumentNullException("type");
        }
        lock (m_lock) {
            if (!m_cache.TryGetValue(type, out var value)) {
                value = FindScope(type);
                m_cache.Add(type, value);
            }
            return value;
        }
    }

    public static bool ShouldUpdate(object target) {
        if (target == null) {
            throw new ArgumentNullException("updateable");
        }
        switch (GetScope(target.GetType())) {
        case NetScope.Authority:
            return IsAuthority;
        case NetScope.Simulator:
            if (IsAuthority) {
                return true;
            }
            return IsOwned(target);
        case NetScope.OwnerOrAuthority:
            if (IsAuthority) {
                return true;
            }
            return IsOwned(target);
        case NetScope.LocalPlayer:
            return IsLocalPlayer(target);
        default:
            return true;
        }
    }

    public static bool IsOwned(object target) {
        if (target is Component { Entity: var entity })
        {
            if (entity == null) {
                return false;
            }
            ComponentPlayer componentPlayer = entity.FindComponent<ComponentPlayer>();
            if (componentPlayer != null) {
                return IsLocalPlayer(componentPlayer);
            }
            ComponentBody componentBody = entity.FindComponent<ComponentBody>();
            if (componentBody == null) {
                return true;
            }
            return !componentBody.IsMirrored;
        }
        if (target is INetOwned netOwned) {
            return netOwned.IsLocalPlayerOwned;
        }
        return false;
    }

    public static bool IsLocalPlayer(object target) {
        if (target is Component component) {
            if (component.Entity == null) {
                return false;
            }
            return IsLocalPlayer(component.Entity.FindComponent<ComponentPlayer>());
        }
        if (target is INetOwned netOwned) {
            return netOwned.IsLocalPlayerOwned;
        }
        return false;
    }

    public static bool IsLocalPlayer(ComponentPlayer player) {
        if (player == null) {
            return false;
        }
        return player.PlayerData?.IsLocal == true;
    }

    private static NetScope FindScope(Type type) {
        Type type2 = type;
        while (type2 != null) {
            int num = -1;
            for (int i = 0; i < m_attributeTypes.Length; i++)
            {
                if (Attribute.IsDefined(type2, m_attributeTypes[i], inherit: false)) {
                    if (num >= 0) {
                        throw new InvalidOperationException($"{type2.Name} has more than one scope attribute ({m_attributeTypes[num].Name}, {m_attributeTypes[i].Name}).");
                    }
                    num = i;
                }
            }
            if (num >= 0) {
                return m_attributeScopes[num];
            }
            type2 = type2.BaseType;
        }
        return NetScope.Everywhere;
    }
}
