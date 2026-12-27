using System;
using System.Collections.Generic;
using Engine;

namespace Game;

/// <summary>
/// 面向模组的联机消息通道。
/// 模组在自身程序集里声明 <c>[NetMessage(Area = NetArea.Content, ...)]</c> 的 <see cref="Message"/> 子类，
/// 加载完成后会自动登记到 <see cref="MessageRegistry"/>（见 <see cref="MessageRegistry.GetModMessageTypes"/>）。
/// 两端模组消息声明一致才能握手成功（注册表 Hash 进入 <see cref="LocalIdentity.RegistryHash"/>）。
/// 收发统一走本类；收发与注册处理器都应在主线程调用。
/// </summary>
public static class ModNetwork {
    private static readonly object m_lock = new object();

    private static readonly Dictionary<Type, Action<MessageDispatcher>> m_handlers = new Dictionary<Type, Action<MessageDispatcher>>();

    private static MessageDispatcher CurrentDispatcher => NetworkManager.Session?.Transport?.Dispatcher;

    /// <summary>当前是否有已建立的联机会话（房主或已连接的客户端；单机为 false）。</summary>
    public static bool IsConnected => NetworkManager.Session?.Transport != null;

    /// <summary>当前是否为加入别人世界的客户端。</summary>
    public static bool IsClient => NetworkManager.Role == NetworkRole.Client;

    /// <summary>当前是否为房主（单人时为 false，权威端请用 <see cref="NetScopes.IsAuthority"/>）。</summary>
    public static bool IsServer => NetworkManager.Role == NetworkRole.Server;

    /// <summary>房主端的已连接客户端列表（非房主为空）。</summary>
    public static IReadOnlyList<NetworkClient> Clients => NetworkManager.Server?.Clients ?? Array.Empty<NetworkClient>();

    /// <summary>
    ///     注册某类模组消息的处理器。同一类型重复注册会替换旧处理器。
    ///     处理器在当前会话立即生效，之后每个新建会话的传输层也会自动挂上。
    /// </summary>
    public static void RegisterHandler<T>(Action<T, NetworkClient> handler) where T : Message {
        if (handler == null) {
            throw new ArgumentNullException(nameof(handler));
        }
        Action<MessageDispatcher> applier = dispatcher => {
            dispatcher.ClearHandler<T>();
            dispatcher.SetHandler<T>(handler);
        };
        lock (m_lock) {
            m_handlers[typeof(T)] = applier;
        }
        MessageDispatcher current = CurrentDispatcher;
        if (current != null) {
            try {
                applier(current);
            }
            catch (Exception ex) {
                Log.Error($"[Net/Mod] Failed to register handler for {typeof(T).Name}: {ex.Message}");
            }
        }
    }

    /// <summary>移除某类模组消息的处理器。</summary>
    public static void UnregisterHandler<T>() where T : Message {
        lock (m_lock) {
            m_handlers.Remove(typeof(T));
        }
        MessageDispatcher current = CurrentDispatcher;
        if (current != null) {
            try {
                current.ClearHandler<T>();
            }
            catch (Exception) {
                // 消息类型未注册或当前会话没有该处理器，忽略
            }
        }
    }

    /// <summary>客户端向服务端发送消息（仅客户端有效）。</summary>
    public static bool SendToServer(Message message) {
        if (message == null) {
            throw new ArgumentNullException(nameof(message));
        }
        if (NetworkManager.Role != NetworkRole.Client) {
            return false;
        }
        NetTransport transport = NetworkManager.Client?.Transport;
        if (transport == null) {
            return false;
        }
        try {
            transport.Send(null, message);
            return true;
        }
        catch (Exception ex) {
            Log.Error($"[Net/Mod] SendToServer {message.GetType().Name} failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>服务端向指定客户端发送消息（仅房主有效）。</summary>
    public static bool SendToClient(NetworkClient client, Message message) {
        if (client == null) {
            throw new ArgumentNullException(nameof(client));
        }
        if (message == null) {
            throw new ArgumentNullException(nameof(message));
        }
        if (NetworkManager.Role != NetworkRole.Server) {
            return false;
        }
        NetTransport transport = NetworkManager.Server?.Transport;
        if (transport == null) {
            return false;
        }
        try {
            transport.Send(client, message);
            return true;
        }
        catch (Exception ex) {
            Log.Error($"[Net/Mod] SendToClient {message.GetType().Name} failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>服务端向所有已连接客户端广播消息（仅房主有效）。</summary>
    public static bool SendToAllClients(Message message) {
        if (message == null) {
            throw new ArgumentNullException(nameof(message));
        }
        if (NetworkManager.Role != NetworkRole.Server) {
            return false;
        }
        NetTransport transport = NetworkManager.Server?.Transport;
        if (transport == null) {
            return false;
        }
        try {
            transport.SendToAll(message);
            return true;
        }
        catch (Exception ex) {
            Log.Error($"[Net/Mod] SendToAllClients {message.GetType().Name} failed: {ex.Message}");
            return false;
        }
    }

    internal static void ApplyHandlers(MessageDispatcher dispatcher) {
        if (dispatcher == null) {
            return;
        }
        KeyValuePair<Type, Action<MessageDispatcher>>[] snapshot;
        lock (m_lock) {
            if (m_handlers.Count == 0) {
                return;
            }
            snapshot = new KeyValuePair<Type, Action<MessageDispatcher>>[m_handlers.Count];
            int index = 0;
            foreach (KeyValuePair<Type, Action<MessageDispatcher>> pair in m_handlers) {
                snapshot[index] = pair;
                index++;
            }
        }
        foreach (KeyValuePair<Type, Action<MessageDispatcher>> pair in snapshot) {
            try {
                pair.Value(dispatcher);
            }
            catch (Exception ex) {
                Log.Error($"[Net/Mod] Failed to register handler for {pair.Key.Name}: {ex.Message}");
            }
        }
    }
}
