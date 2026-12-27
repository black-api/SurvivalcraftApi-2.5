using System;
using System.Collections.Generic;
using Comms;
using Engine;

namespace Game;

public sealed class MessageDispatcher {
    private interface IHandlerSlot {
        void Invoke(Message message, NetworkClient sender);
    }

    private sealed class HandlerSlot<T> : IHandlerSlot where T : Message {
        private readonly Action<T, NetworkClient> m_handler;

        public HandlerSlot(Action<T, NetworkClient> handler) {
            m_handler = handler;
        }

        public void Invoke(Message message, NetworkClient sender) {
            m_handler((T)message, sender);
        }
    }

    public const double MaxHeldTime = 30.0;

    private readonly IHandlerSlot[] m_handlers = new IHandlerSlot[1024];

    private readonly List<NetBundler.HeldEntry> m_entries = new List<NetBundler.HeldEntry>();

    public NetworkRole Role { get; set; }

    public int MaxHeldBytes {
        get {
            if (Role != NetworkRole.Client) {
                return 8388608;
            }
            return 20971520;
        }
    }

    public int CurrentSeq { get; set; }

    public MessageDispatcher(NetworkRole role) {
        if (role != NetworkRole.Server && role != NetworkRole.Client) {
            throw new ArgumentException("Role must be Server or Client.");
        }
        Role = role;
    }

    public bool HasHandler(int id) {
        if (id >= 0 && id < m_handlers.Length) {
            return m_handlers[id] != null;
        }
        return false;
    }

    public static bool TryGetSessionKey(byte[] bytes, out uint sessionKey) {
        if (bytes != null && bytes.Length >= 5) {
            sessionKey = (uint)(bytes[1] | (bytes[2] << 8) | (bytes[3] << 16) | (bytes[4] << 24));
            return true;
        }
        sessionKey = 0u;
        return false;
    }

    public void ReceiveBundle(byte[] bytes, NetBundler bundler, NetworkClient remote, double now, INetEventSink session, NetStats stats) {
        if (bundler.HasProtocolError || bundler.IsForgotten) {
            stats.FailedSenderDrops++;
            return;
        }
        if (Role == NetworkRole.Server && (!TryGetSessionKey(bytes, out var sessionKey) || sessionKey != bundler.SessionKey)) {
            stats.SessionKeyDrops++;
            return;
        }
        m_entries.Clear();
        int num = default;
        string text;
        try {
            num = -1;
            Reader reader = new Reader(bytes);
            num = reader.ReadByte();
            if (Role == NetworkRole.Server) {
                reader.Position = 5;
            }
            if (num < 4) {
                int seq = reader.ReadPackedInt32(0, int.MaxValue);
                text = ReadMessages(reader, num, seq, now);
                if (text == null) {
                    text = bundler.ReceiveSeq(num, seq);
                }
                if (text == null && num == 0) {
                    m_entries.Add(new NetBundler.HeldEntry {
                        Time = now,
                        Channel = 0,
                        Seq = seq,
                        IsEndOfOrderedBundle = true
                    });
                }
            }
            else {
                text = "Unknown channel " + num;
            }
        }
        catch (Exception ex) {
            text = "Malformed bundle (" + ex.Message + ")";
        }
        if (text != null) {
            ReturnEntries();
            ReportProtocolError(bundler, remote, session, stats, text);
            return;
        }
        stats.BundlesReceived[num].Add(bytes.Length);
        bundler.MarkReceived();
        foreach (NetBundler.HeldEntry entry in m_entries) {
            if (bundler.HasProtocolError || bundler.IsForgotten) {
                if (entry.Message != null) {
                    entry.Info.Return(entry.Message);
                }
            }
            else if (entry.Channel == 1 && entry.Seq > bundler.AppliedSeq) {
                if (CheckHeldCapacity(bundler, entry, remote, session, stats)) {
                    bundler.PendingReliable.Add(entry);
                    bundler.HeldBytes += entry.Bytes;
                }
            }
            else {
                Deliver(entry, bundler, remote, session, stats);
            }
        }
        m_entries.Clear();
    }

    public bool ProcessHeld(NetBundler bundler, NetworkClient remote, double now, INetEventSink session, NetStats stats) {
        if (bundler.HasProtocolError || bundler.IsForgotten) {
            bundler.ClearHeld();
            return false;
        }
        while (bundler.Held.Count > 0 && !bundler.HasProtocolError && !bundler.IsForgotten) {
            NetBundler.HeldEntry entry = bundler.Held.Peek();
            if (entry.Message != null && m_handlers[entry.Info.Id] == null) {
                break;
            }
            bundler.Held.Dequeue();
            bundler.HeldBytes -= entry.Bytes;
            Dispatch(entry, bundler, remote, session, stats);
        }
        if (!bundler.HasProtocolError) {
            if (bundler.Held.Count > 0) {
                NetBundler.HeldEntry heldEntry = bundler.Held.Peek();
                if (now - heldEntry.Time > 30.0) {
                    ReportProtocolError(bundler, remote, session, stats, $"{heldEntry.Info.Type.Name} held for more than {30.0} s without a handler");
                    goto IL_0179;
                }
            }
            if (bundler.PendingReliable.Count > 0) {
                NetBundler.HeldEntry heldEntry2 = bundler.PendingReliable[0];
                if (now - heldEntry2.Time > 30.0) {
                    ReportProtocolError(bundler, remote, session, stats, $"Reliable bundle BaseSeq {heldEntry2.Seq} not reached in {30.0} s");
                }
            }
        }
        goto IL_0179;
        IL_0179:
        if (bundler.Held.Count <= 0) {
            return bundler.PendingReliable.Count > 0;
        }
        return true;
    }

    private string ReadMessages(Reader reader, int channel, int seq, double now) {
        while (reader.Position < reader.Length) {
            int id = reader.ReadPackedInt32();
            MessageInfo messageInfo = MessageRegistry.Get(id);
            if (messageInfo == null) {
                return "Unknown message id " + id;
            }
            if (Role == NetworkRole.Server) {
                if (messageInfo.Direction == NetDirection.ServerToClient) {
                    goto IL_0054;
                }
            }
            else if (messageInfo.Direction == NetDirection.ClientToServer) {
                goto IL_0054;
            }
            if (NetBundler.GetChannel(messageInfo.Delivery) != channel) {
                return $"{messageInfo.Type.Name} received on channel {channel}";
            }
            int num = reader.ReadPackedInt32();
            if (num < 0 || num > messageInfo.MaxSize) {
                return $"{messageInfo.Type.Name} length {num} outside 0..{messageInfo.MaxSize}";
            }
            if (reader.Length - reader.Position < num) {
                return $"{messageInfo.Type.Name} length {num} past the bundle end";
            }
            Reader reader2 = new Reader(reader.ReadFixedBytes(num));
            Message message = messageInfo.Rent();
            try {
                message.Read(reader2);
            }
            catch (Exception ex) {
                return $"{messageInfo.Type.Name} Read failed ({((object)ex).GetType().Name}: {ex.Message})";
            }
            if (reader2.Position != num) {
                messageInfo.Return(message);
                return $"{messageInfo.Type.Name} Read consumed {reader2.Position} bytes of {num}";
            }
            messageInfo.Received.Add(num);
            m_entries.Add(new NetBundler.HeldEntry {
                Message = message,
                Info = messageInfo,
                Time = now,
                Channel = channel,
                Seq = seq,
                Bytes = num,
                IsEndOfOrderedBundle = false
            });
            continue;
            IL_0054:
            return $"{messageInfo.Type.Name} received in the wrong direction";
        }
        return null;
    }

    private bool CheckHeldCapacity(NetBundler bundler, NetBundler.HeldEntry entry, NetworkClient remote, INetEventSink session, NetStats stats) {
        int maxHeldBytes = MaxHeldBytes;
        if (bundler.HeldTotalCount < 4096 && bundler.HeldBytes + entry.Bytes <= maxHeldBytes) {
            return true;
        }
        if (entry.Message != null) {
            entry.Info.Return(entry.Message);
        }
        ReportProtocolError(bundler, remote, session, stats, $"More than {4096} messages or {maxHeldBytes} bytes held");
        return false;
    }

    private void Deliver(NetBundler.HeldEntry entry, NetBundler bundler, NetworkClient remote, INetEventSink session, NetStats stats) {
        if (bundler.Held.Count == 0 && (entry.Message == null || m_handlers[entry.Info.Id] != null)) {
            Dispatch(entry, bundler, remote, session, stats);
        }
        else if (CheckHeldCapacity(bundler, entry, remote, session, stats)) {
            if (entry.Message != null) {
                stats.MessagesHeld++;
            }
            bundler.Held.Enqueue(entry);
            bundler.HeldBytes += entry.Bytes;
        }
    }

    private void Dispatch(NetBundler.HeldEntry entry, NetBundler bundler, NetworkClient remote, INetEventSink session, NetStats stats) {
        if (entry.Message != null) {
            IHandlerSlot handlerSlot = m_handlers[entry.Info.Id];
            int returnCount = entry.Message.ReturnCount;
            CurrentSeq = entry.Seq;
            try {
                handlerSlot.Invoke(entry.Message, remote);
                stats.MessagesDispatched++;
            }
            catch (Exception ex) {
                stats.HandlerExceptions++;
                string name = entry.Info.Type.Name;
                Log.Error("[Net] Handler of " + name + " threw: " + ex.ToString());
                ReportProtocolError(bundler, remote, session, stats, $"Handler of {entry.Info.Type.Name} threw {((object)ex).GetType().Name}: {ex.Message}");
            }
            finally {
                CurrentSeq = 0;
                if (entry.Message.ReturnCount == returnCount) {
                    entry.Info.Return(entry.Message);
                }
            }
        }
        if (entry.IsEndOfOrderedBundle && !bundler.HasProtocolError && !bundler.IsForgotten) {
            bundler.AppliedSeq = entry.Seq;
            if (bundler.PendingReliable.Count > 0) {
                ReleasePendingReliable(bundler, remote, session, stats);
            }
        }
    }

    private void ReleasePendingReliable(NetBundler bundler, NetworkClient remote, INetEventSink session, NetStats stats) {
        List<NetBundler.HeldEntry> list = null;
        List<NetBundler.HeldEntry> list2 = null;
        foreach (NetBundler.HeldEntry item in bundler.PendingReliable) {
            if (item.Seq <= bundler.AppliedSeq) {
                (list ?? (list = new List<NetBundler.HeldEntry>())).Add(item);
            }
            else {
                (list2 ?? (list2 = new List<NetBundler.HeldEntry>())).Add(item);
            }
        }
        if (list == null) {
            return;
        }
        bundler.PendingReliable = list2 ?? new List<NetBundler.HeldEntry>();
        foreach (NetBundler.HeldEntry item2 in list) {
            bundler.HeldBytes -= item2.Bytes;
            if (!bundler.HasProtocolError && !bundler.IsForgotten) {
                Deliver(item2, bundler, remote, session, stats);
            }
            else {
                item2.Info.Return(item2.Message);
            }
        }
    }

    internal void ReportProtocolError(NetBundler bundler, NetworkClient remote, INetEventSink session, NetStats stats, string reason) {
        if (!bundler.HasProtocolError && !bundler.IsForgotten) {
            bundler.HasProtocolError = true;
            bundler.ClearHeld();
            stats.ProtocolErrors++;
            Log.Warning("Protocol error from {0}: {1} (Net/Security)", (remote == null) ? ((object)"server") : ((object)remote.PeerData.Address), reason);
            session.OnProtocolError(remote, reason);
        }
    }

    private void ReturnEntries() {
        foreach (NetBundler.HeldEntry entry in m_entries) {
            if (entry.Message != null) {
                entry.Info.Return(entry.Message);
            }
        }
        m_entries.Clear();
    }

    public static MessageInfo GetInfo(Type type) {
        return MessageRegistry.Get(type) ?? throw new InvalidOperationException($"Unregistered message type {type.Name}.");
    }

    public void SetHandler<T>(Action<T, NetworkClient> handler) where T : Message {
        if (handler == null) {
            throw new ArgumentNullException("handler");
        }
        MessageInfo info = GetInfo(typeof(T));
        if (m_handlers[info.Id] != null) {
            throw new InvalidOperationException("A handler for " + typeof(T).Name + " is already set.");
        }
        m_handlers[info.Id] = new HandlerSlot<T>(handler);
    }

    public void ClearHandler<T>() where T : Message {
        MessageInfo info = GetInfo(typeof(T));
        m_handlers[info.Id] = null;
    }
}
