using System;
using System.Collections.Generic;
using System.Reflection;
using Engine;

namespace Game;

public sealed class PlacePrediction {
    private static readonly Type[] m_onUseParameters = new Type[2] {
        typeof(Ray3),
        typeof(ComponentMiner)
    };

    private static readonly Type[] m_onInteractParameters = new Type[2] {
        typeof(TerrainRaycastResult),
        typeof(ComponentMiner)
    };

    private readonly Func<int, IEnumerable<Type>> m_behaviorTypes;

    private readonly Dictionary<int, bool> m_overridesOnUse = new Dictionary<int, bool>();

    private readonly Dictionary<int, bool> m_overridesOnInteract = new Dictionary<int, bool>();

    public PlacePrediction(Func<int, IEnumerable<Type>> behaviorTypes) {
        m_behaviorTypes = behaviorTypes ?? throw new ArgumentNullException("behaviorTypes");
    }

    public bool CanPredict(int heldBlockIndex, int targetBlockIndex) {
        if (!Overrides(m_overridesOnUse, heldBlockIndex, "OnUse", m_onUseParameters)) {
            return !Overrides(m_overridesOnInteract, targetBlockIndex, "OnInteract", m_onInteractParameters);
        }
        return false;
    }

    public bool OverridesOnUse(int blockIndex) {
        return Overrides(m_overridesOnUse, blockIndex, "OnUse", m_onUseParameters);
    }

    public bool OverridesOnInteract(int blockIndex) {
        return Overrides(m_overridesOnInteract, blockIndex, "OnInteract", m_onInteractParameters);
    }

    private static bool Overrides(Type behaviorType, string methodName, Type[] parameterTypes) {
        if (behaviorType == null) {
            throw new ArgumentNullException("type");
        }
        MethodInfo method = behaviorType.GetMethod(methodName, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public, null, parameterTypes, null);
        if (method == null) {
            return false;
        }
        return method.DeclaringType != typeof(SubsystemBlockBehavior);
    }

    private bool Overrides(Dictionary<int, bool> cache, int blockIndex, string methodName, Type[] parameterTypes) {
        if (!cache.TryGetValue(blockIndex, out var value)) {
            value = false;
            IEnumerable<Type> enumerable = m_behaviorTypes(blockIndex);
            if (enumerable != null) {
                foreach (Type item in enumerable) {
                    if (Overrides(item, methodName, parameterTypes)) {
                        value = true;
                        break;
                    }
                }
            }
            cache[blockIndex] = value;
        }
        return value;
    }
}
