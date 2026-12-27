using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;

namespace Comms.Drt;

public class ServerGame {
    private class JoinRequest {
        public PeerData PeerData;

        public int ClientID;

        public string ClientName;

        public byte[] JoinRequestBytes;

        public double RequestTime;

        public bool Forwarded;

        public ServerClient AcceptedBy;

        public ServerClient RefusedBy;

        public int NextStateRequestIndex;

        public double NextStateRequestTime;

        public bool Processed;

        public JoinRequest(PeerData peerData, int clientID, string clientName, byte[] joinRequestBytes) {
            PeerData = peerData;
            ClientID = clientID;
            ClientName = clientName;
            JoinRequestBytes = joinRequestBytes;
            RequestTime = Comm.GetTime();
            NextStateRequestIndex = clientID;
        }
    }

    private List<ServerClient> ServerClients = new List<ServerClient>();

    private List<JoinRequest> JoinRequests = new List<JoinRequest>();

    private List<int> Leaves = new List<int>();

    private List<ServerTickMessage> SentTickMessages = new List<ServerTickMessage>();

    private DesyncDetector DesyncDetector;

    private int NextClientID;

    private int GameDescriptionStep;

    private byte[] GameDescriptionBytes;

    private double NextTickTime;

    private double NextDescriptionRequestTime;

    private int NextDescriptionRequestIndex;

    public readonly double CreationTime;

    internal DesyncDetectionMode DesyncDetectionMode { get; private set; }

    internal int DesyncDetectionPeriod { get; private set; }

    public Server Server { get; }

    public int GameID { get; }

    public int Tick { get; private set; }

    public IReadOnlyList<ServerClient> Clients => ServerClients;

    internal ServerGame(Server server, PeerData creatorPeerData, int gameID, ClientCreateGameRequestMessage message) {
        Server = server;
        GameID = gameID;
        CreationTime = Comm.GetTime();
        GameDescriptionBytes = message.GameDescriptionBytes;
        ServerClients.Add(new ServerClient(this, creatorPeerData, NextClientID++, message.ClientName));
        DesyncDetectionMode = server.Settings.DesyncDetectionMode;
        DesyncDetectionPeriod = server.Settings.DesyncDetectionPeriod;
        DesyncDetector = new DesyncDetector(this);
    }

    internal void Handle(ClientJoinGameRequestMessage message, PeerData peerData) {
        JoinRequest item = new JoinRequest(peerData, NextClientID++, message.ClientName, message.JoinRequestBytes);
        JoinRequests.Add(item);
    }

    internal void Handle(ClientJoinGameAcceptedMessage message, ServerClient serverClient) {
        JoinRequest joinRequest = JoinRequests.FirstOrDefault((JoinRequest r) => object.Equals(r.ClientID, message.ClientID));
        if (joinRequest != null) {
            if (joinRequest.RefusedBy != null) {
                throw new ProtocolViolationException(string.Format("Join game accept from {0} for client {1} \"{2}\" at {3}, which was already refused by {4}.", new object[5]
                {
                    serverClient.PeerData.Address,
                    message.ClientID,
                    joinRequest.ClientName,
                    joinRequest.PeerData.Address,
                    joinRequest.RefusedBy.PeerData.Address
                }));
            }
            if (joinRequest.AcceptedBy == null) {
                joinRequest.AcceptedBy = serverClient;
                Server.Peer.SendDataMessage(serverClient.PeerData, DeliveryMode.Reliable, Server.MessageSerializer.Write(new ServerStateRequestMessage()));
                joinRequest.NextStateRequestTime = Comm.GetTime() + 1.0;
            }
            return;
        }
        throw new ProtocolViolationException($"Join game accept from {serverClient.PeerData.Address} for non-existent join request with client ID {message.ClientID}.");
    }

    internal void Handle(ClientJoinGameRefusedMessage message, ServerClient serverClient) {
        JoinRequest joinRequest = JoinRequests.FirstOrDefault((JoinRequest r) => object.Equals(r.ClientID, message.ClientID));
        if (joinRequest != null) {
            if (joinRequest.AcceptedBy != null) {
                throw new ProtocolViolationException($"Join game refuse from {serverClient.PeerData.Address} for client ID {message.ClientID}, which was already accepted by {joinRequest.AcceptedBy.PeerData.Address}.");
            }
            if (joinRequest.RefusedBy == null) {
                joinRequest.RefusedBy = serverClient;
                Server.Peer.RefuseConnect(joinRequest.PeerData, Server.MessageSerializer.Write(new ServerConnectRefusedMessage {
                    Reason = message.Reason
                }));
            }
            return;
        }
        throw new ProtocolViolationException($"Join game refuse from {serverClient.PeerData.Address} for non-existent client ID {message.ClientID}.");
    }

    internal void Handle(ClientInputMessage message, ServerClient serverClient) {
        serverClient.InputsBytes.Add(message.InputBytes);
    }

    internal void Handle(ClientStateMessage message, ServerClient serverClient) {
        foreach (JoinRequest joinRequest in JoinRequests) {
            if (!joinRequest.Processed && joinRequest.AcceptedBy != null) {
                int num = Server.StepsPerTick ?? 1;
                int minimumTick = (message.Step + num - 1) / num;
                ServerTickMessage[] array = SentTickMessages.Where((ServerTickMessage m) => m.Tick >= minimumTick).ToArray();
                if (array.Length != 0 && array[0].Tick != minimumTick) {
                    Server.InvokeWarning($"Not enough stored TickMessages for received state at step {message.Step}, earliest stored tick is {array[0].Tick}, tick required for this step is {minimumTick}.");
                    continue;
                }
                ServerClient serverClient2 = new ServerClient(this, joinRequest.PeerData, joinRequest.ClientID, joinRequest.ClientName);
                ServerClients.Add(serverClient2);
                Server.Peer.AcceptConnect(serverClient2.PeerData, Server.MessageSerializer.Write(new ServerJoinGameAcceptedMessage {
                    GameID = GameID,
                    ClientID = serverClient2.ClientID,
                    TickDuration = Server.TickDuration,
                    StepsPerTick = Server.StepsPerTick,
                    DesyncDetectionMode = DesyncDetectionMode,
                    DesyncDetectionPeriod = DesyncDetectionPeriod,
                    Step = message.Step,
                    StateBytes = message.StateBytes,
                    TickMessages = array
                }));
                Server.InvokeInformation(string.Format("Client \"{0}\" at {1} joined game {2} at step {3} (state size {4} bytes).", new object[5]
                {
                    joinRequest.ClientName,
                    joinRequest.PeerData.Address,
                    GameID,
                    message.Step,
                    message.StateBytes.Length
                }));
                joinRequest.Processed = true;
            }
        }
    }

    internal void Handle(ClientDesyncStateMessage message, ServerClient serverClient) {
        DesyncDetector.HandleDesyncState(message.Step, message.StateBytes, message.IsDeflated, serverClient);
    }

    internal void Handle(ClientStateHashesMessage message, ServerClient serverClient) {
        DesyncDetector.HandleHashes(message.FirstHashStep, message.Hashes, serverClient);
    }

    internal void Handle(ClientGameDescriptionMessage message, ServerClient serverClient) {
        if (message.Step > GameDescriptionStep) {
            GameDescriptionStep = message.Step;
            GameDescriptionBytes = message.GameDescriptionBytes;
        }
    }

    internal void HandleDisconnect(ServerClient serverClient) {
        Server.InvokeInformation($"Client \"{serverClient.ClientName}\" at {serverClient.PeerData.Address} disconnected from game {GameID}.");
        ServerClients.Remove(serverClient);
        serverClient.PeerData.Tag = null;
        Leaves.Add(serverClient.ClientID);
    }

    internal void Terminate() {
        foreach (JoinRequest joinRequest in JoinRequests) {
            if (!joinRequest.Processed && joinRequest.RefusedBy == null) {
                try {
                    Server.Peer.RefuseConnect(joinRequest.PeerData, Server.MessageSerializer.Write(new ServerConnectRefusedMessage {
                        Reason = "Game terminated."
                    }));
                }
                catch (Exception error) {
                    Server.InvokeError(error);
                }
            }
        }
        JoinRequests.Clear();
        ServerClient[] array = ServerClients.ToArray();
        foreach (ServerClient serverClient in array) {
            try {
                Server.Peer.DisconnectPeer(serverClient.PeerData);
            }
            catch (Exception error) {
                Server.InvokeError(error);
            }
        }
        foreach (ServerClient serverClient2 in ServerClients) {
            serverClient2.PeerData.Tag = null;
        }
        ServerClients.Clear();
    }

    internal double Run(double time) {
        if (NextTickTime == 0.0) {
            NextTickTime = CalculateNextTickTime(time);
        }
        if (time >= NextTickTime) {
            int num = 1 + (int)Math.Min(Math.Floor((time - NextTickTime) / (double)Server.TickDuration), 10.0);
            for (int i = 0; i < num; i++)
            {
                ServerTickMessage serverTickMessage = CreateTickMessage();
                SendDataMessageToAllClients(serverTickMessage);
                SentTickMessages.Add(serverTickMessage);
                int tick = Tick + 1;
                Tick = tick;
            }
            NextTickTime = CalculateNextTickTime(time);
        }
        double num2 = NextTickTime;
        float? maxInputDelay = Server.MaxInputDelay;
        if (maxInputDelay.HasValue) {
            ServerTickMessage serverTickMessage2 = CreateTickMessage();
            if (!serverTickMessage2.IsEmpty) {
                SendDataMessageToAllClients(serverTickMessage2);
                SentTickMessages.Add(serverTickMessage2);
                int tick2 = Tick + 1;
                Tick = tick2;
            }
            num2 = Math.Min(time + (double)maxInputDelay.Value, num2);
        }
        JoinRequests.RemoveAll((JoinRequest r) => time - r.RequestTime >= (double)Server.Settings.JoinRequestTimeout);
        if (ServerClients.Count > 0) {
            foreach (JoinRequest joinRequest in JoinRequests) {
                if (!joinRequest.Processed && joinRequest.AcceptedBy != null && time >= joinRequest.NextStateRequestTime) {
                    ServerClient serverClient = ServerClients[joinRequest.NextStateRequestIndex % ServerClients.Count];
                    Server.Peer.SendDataMessage(serverClient.PeerData, DeliveryMode.Reliable, Server.MessageSerializer.Write(new ServerStateRequestMessage()));
                    joinRequest.NextStateRequestIndex++;
                    joinRequest.NextStateRequestTime = time + (double)Server.Settings.StateRequestPeriod;
                    num2 = Math.Min(num2, joinRequest.NextStateRequestTime);
                }
            }
            if (NextDescriptionRequestTime == 0.0) {
                NextDescriptionRequestTime = Server.Settings.GameDescriptionRequestPeriod;
            }
            if (time >= NextDescriptionRequestTime) {
                ServerClient serverClient2 = ServerClients[NextDescriptionRequestIndex % ServerClients.Count];
                Server.Peer.SendDataMessage(serverClient2.PeerData, DeliveryMode.Reliable, Server.MessageSerializer.Write(new ServerGameDescriptionRequestMessage()));
                NextDescriptionRequestTime = time + (double)Server.Settings.GameDescriptionRequestPeriod;
                NextDescriptionRequestIndex++;
            }
            num2 = Math.Min(num2, NextDescriptionRequestTime);
        }
        double earliestTimeToKeep = time - (double)Server.Settings.JoinRequestTimeout;
        int num3 = SentTickMessages.FindIndex((ServerTickMessage m) => m.SentTime >= earliestTimeToKeep);
        if (num3 > 0) {
            SentTickMessages.RemoveRange(0, num3);
        }
        DesyncDetector.Run();
        return num2;
    }

    internal GameDescription CreateGameDescription() {
        return new GameDescription {
            GameID = GameID,
            Step = GameDescriptionStep,
            ClientsCount = ServerClients.Count,
            GameDescriptionBytes = GameDescriptionBytes
        };
    }

    private ServerTickMessage CreateTickMessage() {
        ServerTickMessage serverTickMessage = new ServerTickMessage {
            Tick = Tick,
            TickTime = Comm.GetTime() - CreationTime,
            DesyncDetectedStep = DesyncDetector.DesyncDetectedStep,
            ClientsTickData = new List<ServerTickMessage.ClientTickData>()
        };
        foreach (ServerClient serverClient in ServerClients) {
            if (serverClient.InputsBytes.Count > 0) {
                serverTickMessage.ClientsTickData.Add(new ServerTickMessage.ClientTickData {
                    ClientID = serverClient.ClientID,
                    InputsBytes = serverClient.InputsBytes.ToList()
                });
                serverClient.InputsBytes.Clear();
            }
        }
        foreach (JoinRequest joinRequest in JoinRequests) {
            if (!joinRequest.Forwarded) {
                serverTickMessage.ClientsTickData.Add(new ServerTickMessage.ClientTickData {
                    ClientID = joinRequest.ClientID,
                    JoinAddress = joinRequest.PeerData.Address,
                    JoinBytes = joinRequest.JoinRequestBytes
                });
                joinRequest.Forwarded = true;
            }
        }
        foreach (int leaf in Leaves) {
            serverTickMessage.ClientsTickData.Add(new ServerTickMessage.ClientTickData {
                ClientID = leaf,
                Leave = true
            });
        }
        Leaves.Clear();
        return serverTickMessage;
    }

    internal void SendDataMessageToAllClients(Message message) {
        byte[] bytes = Server.MessageSerializer.Write(message);
        foreach (ServerClient serverClient in ServerClients) {
            Server.Peer.SendDataMessage(serverClient.PeerData, DeliveryMode.ReliableSequenced, bytes);
        }
    }

    private double CalculateNextTickTime(double time) {
        return Math.Floor(time / (double)Server.TickDuration + 1.0) * (double)Server.TickDuration;
    }
}
