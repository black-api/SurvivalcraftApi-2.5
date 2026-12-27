using Comms;

namespace Game;

[NetMessage(Id = 97, Area = NetArea.Players, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 8)]
public sealed class ChokeRequestMessage : PlayerSignalMessage { }
