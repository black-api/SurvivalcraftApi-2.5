using System;
using Comms;

namespace Game;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class NetMessageAttribute : Attribute {
    public int Id;

    public NetArea Area;

    public DeliveryMode Delivery;

    public NetDirection Direction = NetDirection.ServerToClient;

    public int MaxSize;

    public bool IsBulk;
}
