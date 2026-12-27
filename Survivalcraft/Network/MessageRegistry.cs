using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using Comms;
using Engine;

namespace Game;

public static class MessageRegistry {
    public const int MaxId = 1023;

    private static readonly int[,] m_areaRanges = new int[12, 2] {
        { 1, 7 },
        { 8, 23 },
        { 24, 31 },
        { 32, 55 },
        { 56, 87 },
        { 88, 111 },
        { 112, 127 },
        { 128, 191 },
        { 192, 223 },
        { 224, 255 },
        { 256, 287 },
        { 288, 319 }
    };

    private static MessageInfo[] m_infosById;

    private static Dictionary<Type, MessageInfo> m_infosByType;

    public static uint Hash { get; private set; }

    public static bool IsInitialized { get; private set; }

    public static IEnumerable<MessageInfo> Infos => m_infosById.Where((MessageInfo info) => info != null);

    public static MessageInfo Get(int id) {
        if ((uint)id > 1023u) {
            return null;
        }
        return m_infosById[id];
    }

    public static MessageInfo Get(Type type) {
        if (type != null && m_infosByType != null && m_infosByType.TryGetValue(type, out var value)) {
            return value;
        }
        return null;
    }

    public static void GetAreaRange(NetArea area, out int minId, out int maxId) {
        if (area < NetArea.Framework || (int)area >= m_areaRanges.GetLength(0)) {
            throw new ArgumentOutOfRangeException("area");
        }
        minId = m_areaRanges[(int)area, 0];
        maxId = m_areaRanges[(int)area, 1];
    }

    public static IEnumerable<Type> GetGameMessageTypes() {
        return typeof(Message).Assembly.DefinedTypes.Where((Type t) => t.IsClass && !t.IsGenericTypeDefinition && (object)t != typeof(Message) && typeof(Message).IsAssignableFrom(t));
    }

    public static IEnumerable<Type> GetMessageTypes() {
        foreach (Type type in GetGameMessageTypes()) {
            yield return type;
        }
        foreach (Type type in GetModMessageTypes()) {
            yield return type;
        }
    }

    /// <summary>
    ///     已加载模组程序集里声明的 [NetMessage] 消息类型。
    ///     按程序集全名、类型全名排序，保证同一组模组在两端得到相同的注册表与 Hash。
    ///     与游戏消息或先前模组消息 id 冲突、或声明不合法的类型会被跳过并记警告，不中断游戏加载。
    /// </summary>
    public static IEnumerable<Type> GetModMessageTypes() {
        Assembly gameAssembly = typeof(Message).Assembly;
        Assembly[] assemblies = ModsManager.Dlls.Values
            .Where((Assembly asm) => asm != null && asm != gameAssembly)
            .Distinct()
            .OrderBy((Assembly asm) => asm.FullName, StringComparer.Ordinal)
            .ToArray();
        if (assemblies.Length == 0) {
            yield break;
        }
        HashSet<int> usedIds = new HashSet<int>();
        foreach (Type type in GetGameMessageTypes()) {
            NetMessageAttribute attribute = type.GetCustomAttribute<NetMessageAttribute>();
            if (attribute != null) {
                usedIds.Add(attribute.Id);
            }
        }
        foreach (Assembly assembly in assemblies) {
            Type[] types;
            try {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex) {
                types = ex.Types.Where((Type t) => t != null).ToArray();
            }
            catch (Exception ex) {
                Log.Warning($"[Net] Skipping mod assembly {assembly.FullName}: {ex.Message}");
                continue;
            }
            foreach (Type type in types.Where(IsModMessageType).OrderBy((Type t) => t.FullName, StringComparer.Ordinal)) {
                MessageInfo info;
                try {
                    info = CreateInfo(type);
                }
                catch (Exception ex) {
                    Log.Warning($"[Net] Skipping mod message {type.FullName}: {ex.Message}");
                    continue;
                }
                if (!usedIds.Add(info.Id)) {
                    Log.Warning($"[Net] Skipping mod message {type.FullName}: id {info.Id} is already in use.");
                    continue;
                }
                yield return type;
            }
        }
    }

    private static bool IsModMessageType(Type type) =>
        type.IsClass
        && !type.IsAbstract
        && !type.IsGenericTypeDefinition
        && typeof(Message).IsAssignableFrom(type)
        && type.GetCustomAttribute<NetMessageAttribute>() != null;

    public static void Initialize() {
        Initialize(GetMessageTypes());
    }

    public static void Initialize(IEnumerable<Type> types) {
        if (types == null) {
            throw new ArgumentNullException("types");
        }
        MessageInfo[] array = new MessageInfo[1024];
        Dictionary<Type, MessageInfo> dictionary = new Dictionary<Type, MessageInfo>();
        foreach (Type type in types) {
            if ((!type.IsAbstract || type.GetCustomAttribute<NetMessageAttribute>() != null) && !dictionary.ContainsKey(type)) {
                MessageInfo messageInfo = CreateInfo(type);
                if (array[messageInfo.Id] != null) {
                    throw new InvalidOperationException($"Duplicate message id {messageInfo.Id} on {type.Name} (already used by {array[messageInfo.Id].Type.Name}).");
                }
                array[messageInfo.Id] = messageInfo;
                dictionary[type] = messageInfo;
            }
        }
        m_infosById = array;
        m_infosByType = dictionary;
        Hash = CalculateHash(array);
        IsInitialized = true;
    }

    private static MessageInfo CreateInfo(Type type) {
        if (!typeof(Message).IsAssignableFrom(type)) {
            throw new InvalidOperationException($"Type {type.FullName} does not derive from Message.");
        }
        if (type.IsAbstract) {
            throw new InvalidOperationException($"Message {type.FullName} is abstract.");
        }
        if (type.IsGenericTypeDefinition) {
            throw new InvalidOperationException($"Message {type.FullName} is a generic type definition.");
        }
        ConstructorInfo[] constructors = type.GetConstructors(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        int num = 0;
        while (true) {
            if (num < constructors.Length) {
                ConstructorInfo constructorInfo = constructors[num];
                if (constructorInfo.IsPublic && !constructorInfo.IsStatic && constructorInfo.GetParameters().Length == 0) {
                    break;
                }
                num++;
                continue;
            }
            throw new InvalidOperationException($"Message {type.FullName} has no public parameterless constructor.");
        }
        NetMessageAttribute customAttribute = type.GetCustomAttribute<NetMessageAttribute>();
        if (customAttribute == null) {
            throw new InvalidOperationException($"Message {type.FullName} has no NetMessage attribute.");
        }
        if (customAttribute.Id < 1 || customAttribute.Id > 1023) {
            throw new InvalidOperationException($"Message {type.FullName} id {customAttribute.Id} is outside 1..{1023}.");
        }
        int area = (int)customAttribute.Area;
        if (area < 0 || area >= m_areaRanges.GetLength(0)) {
            throw new InvalidOperationException($"Message {type.FullName} has an unknown area {(int)customAttribute.Area}.");
        }
        GetAreaRange(customAttribute.Area, out var minId, out var maxId);
        if (customAttribute.Id < minId || customAttribute.Id > maxId) {
            throw new InvalidOperationException(
                $"Message {type.FullName} id {customAttribute.Id} is outside the {customAttribute.Area} range {minId}..{maxId}.");
        }
        if (customAttribute.Delivery != DeliveryMode.Unreliable && customAttribute.Delivery != DeliveryMode.UnreliableSequenced && customAttribute.Delivery != DeliveryMode.Reliable && customAttribute.Delivery != DeliveryMode.ReliableSequenced) {
            throw new InvalidOperationException($"Message {type.FullName} has delivery {customAttribute.Delivery}; Raw and unknown modes are not allowed.");
        }
        if (customAttribute.Direction != NetDirection.ServerToClient && customAttribute.Direction != NetDirection.ClientToServer && customAttribute.Direction != NetDirection.Both) {
            throw new InvalidOperationException($"Message {type.FullName} has no valid direction ({(int)customAttribute.Direction}).");
        }
        if (customAttribute.MaxSize < 0) {
            throw new InvalidOperationException($"Message {type.FullName} has a negative MaxSize.");
        }
        if (customAttribute.IsBulk && customAttribute.Delivery != DeliveryMode.Reliable) {
            throw new InvalidOperationException($"Bulk message {type.FullName} has delivery {customAttribute.Delivery}; bulk messages are Reliable.");
        }
        return new MessageInfo(type, customAttribute);
    }

    private static uint CalculateHash(MessageInfo[] infos) {
        StringBuilder stringBuilder = new StringBuilder();
        foreach (MessageInfo messageInfo in infos) {
            if (messageInfo != null) {
                StringBuilder stringBuilder2 = stringBuilder.Append(messageInfo.Id).Append(':').Append(messageInfo.Type.FullName)
                    .Append(':')
                    .Append(messageInfo.Area)
                    .Append(':')
                    .Append(messageInfo.Delivery)
                    .Append(':')
                    .Append(messageInfo.Direction)
                    .Append(':');
                int maxSize = messageInfo.MaxSize;
                stringBuilder2.Append(maxSize.ToString(CultureInfo.InvariantCulture)).Append(':').Append(messageInfo.IsBulk ? '1' : '0')
                    .Append('\n');
            }
        }
        return Comms.Hash.Calculate(Encoding.UTF8.GetBytes(stringBuilder.ToString()));
    }
}
