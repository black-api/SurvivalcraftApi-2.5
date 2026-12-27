using System;
using System.Collections.Generic;
using Comms;

namespace Game;

public sealed class MessageInfo {
    public const int PoolCapacity = 64;

    public readonly int Id;

    public readonly Type Type;

    public readonly NetArea Area;

    public readonly DeliveryMode Delivery;

    public readonly NetDirection Direction;

    public readonly int MaxSize;

    public readonly bool IsBulk;

    public readonly NetStats.Counter Sent = new NetStats.Counter();

    public readonly NetStats.Counter Received = new NetStats.Counter();

    private readonly Stack<Message> m_pool = new Stack<Message>();

    public long DoubleReturns { get; set; }

    public int PoolCount => m_pool.Count;

    public MessageInfo(Type type, NetMessageAttribute attr) {
        Type = type;
        Id = attr.Id;
        Area = attr.Area;
        Delivery = attr.Delivery;
        Direction = attr.Direction;
        int num = attr.MaxSize;
        if (num < 1) {
            num = ((Direction == NetDirection.ServerToClient) ? 16384 : 4096);
        }
        MaxSize = num;
        IsBulk = attr.IsBulk;
    }

    public Message Rent() {
        Message message = ((m_pool.Count > 0) ? m_pool.Pop() : ((Message)Activator.CreateInstance(Type)));
        message.IsInPool = false;
        return message;
    }

    public void Return(Message message) {
        if (message == null || message.GetType() != Type) {
            throw new ArgumentException("Message is not a " + Type.Name + ".");
        }
        if (message.IsInPool) {
            DoubleReturns++;
            return;
        }
        message.ReturnCount++;
        message.Reset();
        if (m_pool.Count < 64) {
            message.IsInPool = true;
            m_pool.Push(message);
        }
    }
}
