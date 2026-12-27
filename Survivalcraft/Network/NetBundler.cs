using System;
using System.Collections.Generic;
using Comms;

namespace Game;

public sealed class NetBundler {
    public struct HeldEntry {
        public Message Message;

        public MessageInfo Info;

        public double Time;

        public int Channel;

        public int Seq;

        public int Bytes;

        public bool IsEndOfOrderedBundle;
    }

    public struct SendGroup {
        public int Seq;

        public double Time;
    }

    public const int ChannelOrdered = 0;

    public const int ChannelReliable = 1;

    public const int ChannelUnreliable = 2;

    public const int ChannelSequenced = 3;

    public const int ChannelsCount = 4;

    public const int OrderedBundleLimit = 8192;

    public const int ReliableBundleLimit = 65536;

    public const int UnreliableBundleLimit = 976;

    public const int MaxReceivedBundleSize = 65536;

    public const int MaxHeldEntries = 4096;

    public const int MaxHeldBytes = 8388608;

    public const int MaxBundleHeaderSize = 10;

    private const int MaxFramingSize = 17;

    private const int MaxOrderedSendGroups = 8192;

    private readonly Writer[] m_writers;

    private readonly int[] m_messageCounts;

    private readonly List<byte[]>[] m_closedBundles;

    private readonly List<int> m_closedOrderedSeqs = new List<int>();

    private readonly List<SendGroup> m_sendGroups = new List<SendGroup>();

    private int m_sendGroupsHead;

    internal readonly Queue<HeldEntry> Held = new Queue<HeldEntry>();

    internal List<HeldEntry> PendingReliable = new List<HeldEntry>();

    internal int HeldBytes;

    internal bool IsInHeldList;

    public PeerData Remote { get; set; }

    public uint SessionKey { get; set; }

    public int OrderedSeqSent { get; set; }

    public int OrderedSeqReceived { get; set; }

    public int AppliedSeq { get; set; }

    public int LastReceivedTick { get; set; }

    public bool HasReceived { get; set; }

    public bool HasProtocolError { get; set; }

    public bool IsForgotten { get; set; }

    public int RemoteAppliedSeq { get; set; }

    public int HeldCount => Held.Count;

    public int PendingReliableCount => PendingReliable.Count;

    public int HeldTotalCount => Held.Count + PendingReliable.Count;

    public bool HasPendingData {
        get {
            for (int i = 0; i < 4; i++)
            {
                if (m_messageCounts[i] > 0 || m_closedBundles[i].Count > 0) {
                    return true;
                }
            }
            return false;
        }
    }

    public NetBundler(PeerData remote) {
        Remote = remote;
        m_writers = new Writer[4];
        m_messageCounts = new int[4];
        m_closedBundles = new List<byte[]>[4];
        for (int i = 0; i < 4; i++)
        {
            m_writers[i] = new Writer();
            m_closedBundles[i] = new List<byte[]>();
        }
    }

    public static int GetChannel(DeliveryMode delivery) {
        return delivery switch {
            DeliveryMode.Unreliable => 2,
            DeliveryMode.UnreliableSequenced => 3,
            DeliveryMode.Reliable => 1,
            DeliveryMode.ReliableSequenced => 0,
            _ => throw new ArgumentException("No channel for delivery mode " + delivery.ToString() + "."),
        };
    }

    public static DeliveryMode GetDeliveryMode(int channel) {
        return channel switch {
            0 => DeliveryMode.ReliableSequenced,
            1 => DeliveryMode.Reliable,
            2 => DeliveryMode.Unreliable,
            3 => DeliveryMode.UnreliableSequenced,
            _ => throw new ArgumentOutOfRangeException("channel"),
        };
    }

    public static int GetBundleLimit(int channel) {
        return channel switch {
            1 => 65536,
            0 => 8192,
            _ => 976,
        };
    }

    public static int GetMaxBodySize(int channel) {
        return GetBundleLimit(channel) - 17;
    }

    public static int GetPackedSize(int value) {
        uint num = (uint)value;
        int num2 = 1;
        while (num >= 128) {
            num >>= 7;
            num2++;
        }
        return num2;
    }

    public void Append(MessageInfo info, byte[] bytes, int length, bool includeSessionKey, int seq) {
        if (info == null) {
            throw new ArgumentNullException("info");
        }
        int channel = GetChannel(info.Delivery);
        if (length > info.MaxSize) {
            throw new InvalidOperationException($"{info.Type.Name} body of {length} bytes exceeds its MaxSize {info.MaxSize}.");
        }
        int num = ((channel == 0) ? 65519 : GetMaxBodySize(channel));
        if (length > num) {
            throw new InvalidOperationException($"{info.Type.Name} body of {length} bytes does not fit a {GetDeliveryMode(channel)} bundle.");
        }
        int packedSize = GetPackedSize(info.Id);
        int packedSize2 = GetPackedSize(length);
        Writer writer = m_writers[channel];
        if (m_messageCounts[channel] > 0 && Math.Max(writer.Length, writer.Position) + packedSize + packedSize2 + length > GetBundleLimit(channel)) {
            CloseBundle(channel);
        }
        if (m_messageCounts[channel] == 0) {
            OpenBundle(channel, includeSessionKey, seq);
        }
        writer.WritePackedInt32(info.Id);
        writer.WritePackedInt32(length);
        writer.WriteFixedBytes(bytes, 0, length);
        m_messageCounts[channel]++;
        info.Sent.Add(length);
    }

    public void AppendBulk(MessageInfo info, byte[] bytes, int length, int seq) {
        if (info == null) {
            throw new ArgumentNullException("info");
        }
        if (!info.IsBulk || GetChannel(info.Delivery) != 1) {
            throw new InvalidOperationException(info.Type.Name + " is not a bulk message on the Reliable channel.");
        }
        Append(info, bytes, length, includeSessionKey: false, seq);
    }

    public int CloseOrderedBundle() {
        if (m_messageCounts[0] > 0) {
            CloseBundle(0);
        }
        if (m_messageCounts[1] > 0) {
            CloseBundle(1);
        }
        return OrderedSeqSent;
    }

    public int GetPendingBytes(int channel) {
        int num = ((m_messageCounts[channel] > 0) ? m_writers[channel].Length : 0);
        foreach (byte[] item in m_closedBundles[channel]) {
            num += item.Length;
        }
        return num;
    }

    public List<byte[]> TakeBundles(int channel) {
        if (m_messageCounts[channel] > 0) {
            CloseBundle(channel);
        }
        List<byte[]> list = m_closedBundles[channel];
        if (list.Count == 0) {
            return null;
        }
        m_closedBundles[channel] = new List<byte[]>();
        return list;
    }

    public void RecordOrderedSent(double time) {
        if (m_closedOrderedSeqs.Count != 0) {
            List<int> closedOrderedSeqs = m_closedOrderedSeqs;
            int seq = closedOrderedSeqs[closedOrderedSeqs.Count - 1];
            m_closedOrderedSeqs.Clear();
            if (m_sendGroups.Count - m_sendGroupsHead >= 8192) {
                List<SendGroup> sendGroups = m_sendGroups;
                int index = sendGroups.Count - 1;
                SendGroup value = sendGroups[index];
                value.Seq = seq;
                sendGroups[index] = value;
            }
            else {
                m_sendGroups.Add(new SendGroup {
                    Seq = seq,
                    Time = time
                });
            }
        }
    }

    public void AcknowledgeOrdered(int ackSeq) {
        if (ackSeq <= RemoteAppliedSeq) {
            return;
        }
        RemoteAppliedSeq = Math.Min(ackSeq, OrderedSeqSent);
        while (m_sendGroupsHead < m_sendGroups.Count && m_sendGroups[m_sendGroupsHead].Seq <= RemoteAppliedSeq) {
            m_sendGroupsHead++;
        }
        if (m_sendGroupsHead == m_sendGroups.Count) {
            m_sendGroups.Clear();
        }
        else {
            if (m_sendGroupsHead <= 1024 || m_sendGroupsHead * 2 <= m_sendGroups.Count) {
                return;
            }
            m_sendGroups.RemoveRange(0, m_sendGroupsHead);
        }
        m_sendGroupsHead = 0;
    }

    public bool TryGetOldestUnappliedSendTime(out double time) {
        if (m_sendGroupsHead < m_sendGroups.Count) {
            time = m_sendGroups[m_sendGroupsHead].Time;
            return true;
        }
        time = 0.0;
        return false;
    }

    public void ClearHeld() {
        IEnumerator<HeldEntry> enumerator = ((IEnumerable<HeldEntry>)Held).GetEnumerator();
        try {
            while (enumerator.MoveNext()) {
                HeldEntry current = enumerator.Current;
                if (current.Message != null) {
                    current.Info.Return(current.Message);
                }
            }
        }
        finally {
            enumerator.Dispose();
        }
        Held.Clear();
        enumerator = ((IEnumerable<HeldEntry>)PendingReliable).GetEnumerator();
        try {
            while (enumerator.MoveNext()) {
                HeldEntry current = enumerator.Current;
                if (current.Message != null) {
                    current.Info.Return(current.Message);
                }
            }
        }
        finally {
            enumerator.Dispose();
        }
        PendingReliable.Clear();
        HeldBytes = 0;
    }

    public void Discard() {
        for (int i = 0; i < 4; i++)
        {
            m_writers[i].Length = 0;
            m_messageCounts[i] = 0;
            m_closedBundles[i].Clear();
        }
        m_closedOrderedSeqs.Clear();
        ClearHeld();
    }

    public string ReceiveSeq(int channel, int seq) {
        switch (channel) {
        case 0:
            if (seq != OrderedSeqReceived + 1) {
                return $"Ordered bundle Seq {seq}, expected {OrderedSeqReceived + 1}";
            }
            OrderedSeqReceived = seq;
            break;
        default:
            if (seq > LastReceivedTick) {
                LastReceivedTick = seq;
            }
            break;
        case 1:
            break;
        }
        return null;
    }

    public void MarkReceived() {
        HasReceived = true;
    }

    private void OpenBundle(int channel, bool includeSessionKey, int seq) {
        Writer writer = m_writers[channel];
        writer.Length = 0;
        writer.WriteByte((byte)channel);
        if (includeSessionKey) {
            writer.WriteUInt32(SessionKey);
        }
        switch (channel) {
        case 0:
            seq = ++OrderedSeqSent;
            m_closedOrderedSeqs.Add(seq);
            break;
        case 1:
            seq = OrderedSeqSent;
            break;
        }
        writer.WritePackedInt32(seq);
    }

    private void CloseBundle(int channel) {
        m_closedBundles[channel].Add(m_writers[channel].GetBytes());
        m_writers[channel].Length = 0;
        m_messageCounts[channel] = 0;
    }
}
