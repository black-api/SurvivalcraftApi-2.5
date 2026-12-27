using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;

namespace Comms.Drt;

public class Server : IDisposable {
    private volatile bool IsDisposed;

    private Alarm Alarm;

    private int NextGameId;

    private byte[] DiscoveryResponseMessage;

    private double DiscoveryResponseMessageTime;

    private List<ServerGame> ServerGames = new List<ServerGame>();

    internal MessageSerializer MessageSerializer;

    public int GameTypeID => MessageSerializer.GameTypeID;

    public float TickDuration { get; }

    public int? StepsPerTick { get; }

    public float? MaxInputDelay { get; }

    public Peer Peer { get; private set; }

    public IPEndPoint Address => Peer.Address;

    public IReadOnlyList<ServerGame> Games => ServerGames;

    public ServerSettings Settings { get; } = new ServerSettings();

    public event Action<ResourceRequestData> ResourceRequest;

    public event Action<DesyncData> Desync;

    public event Action<Exception> Error;

    public event Action<string> Warning;

    public event Action<string> Information;

    public event Action<string> Debug;

    public Server(int gameTypeID, float tickDuration, int stepsPerTick, int localPort)
        : this(gameTypeID, tickDuration, stepsPerTick, null, new UdpTransmitter(localPort)) {
    }

    public Server(int gameTypeID, float tickDuration, int stepsPerTick, ITransmitter transmitter)
        : this(gameTypeID, tickDuration, stepsPerTick, null, transmitter) {
    }

    public Server(int gameTypeID, float tickDuration, float maxInputDelay, int localPort)
        : this(gameTypeID, tickDuration, null, maxInputDelay, new UdpTransmitter(localPort)) {
    }

    public Server(int gameTypeID, float tickDuration, float maxInputDelay, ITransmitter transmitter)
        : this(gameTypeID, tickDuration, null, maxInputDelay, transmitter) {
    }

    private Server(int gameTypeID, float tickDuration, int? stepsPerTick, float? maxInputDelay, ITransmitter transmitter) {
        if (tickDuration < 0.01f || tickDuration > 10f) {
            throw new ArgumentOutOfRangeException("tickDuration");
        }
        if (stepsPerTick.HasValue && stepsPerTick.Value < 1) {
            throw new ArgumentOutOfRangeException("stepsPerTick");
        }
        if (maxInputDelay.HasValue && (maxInputDelay.Value < 0.001f || maxInputDelay.Value > 1f)) {
            throw new ArgumentOutOfRangeException("maxInputDelay");
        }
        TickDuration = tickDuration;
        StepsPerTick = stepsPerTick;
        MaxInputDelay = maxInputDelay;
        MessageSerializer = new MessageSerializer(gameTypeID);
        Peer = new Peer(transmitter);
        Peer.Settings.SendPeerConnectDisconnectNotifications = false;
        Peer.Error += (Exception e) => {
            if (e is MalformedMessageException ex) {
                InvokeWarning($"Malformed message from {ex.SenderAddress} ignored. {ex.Message}");
            }
            else {
                InvokeError(e);
            }
        };
        Peer.PeerDiscoveryRequest += (Packet p) => {
            if (!IsDisposed) {
                Message message = MessageSerializer.Read(p.Bytes, p.Address);
                if (!(message is ClientDiscoveryRequestMessage message2)) {
                    if (!(message is ClientResourceRequestMessage message3)) {
                        throw new ProtocolViolationException($"Unexpected message type {message.GetType()}.");
                    }
                    Handle(message3, p.Address);
                }
                else {
                    Handle(message2, p.Address);
                }
            }
        };
        Peer.ConnectRequest += (PeerPacket p) => {
            if (!IsDisposed) {
                Message message = MessageSerializer.Read(p.Bytes, p.PeerData.Address);
                if (!(message is ClientCreateGameRequestMessage message2)) {
                    if (!(message is ClientJoinGameRequestMessage message3)) {
                        throw new ProtocolViolationException($"Unexpected message type {message.GetType()}.");
                    }
                    Handle(message3, p.PeerData);
                }
                else {
                    Handle(message2, p.PeerData);
                }
            }
        };
        Peer.DataMessageReceived += (PeerPacket p) => {
            if (!IsDisposed) {
                Message message = MessageSerializer.Read(p.Bytes, p.PeerData.Address);
                if (!(message is ClientJoinGameAcceptedMessage message2)) {
                    if (!(message is ClientJoinGameRefusedMessage message3)) {
                        if (!(message is ClientInputMessage message4)) {
                            if (!(message is ClientStateMessage message5)) {
                                if (!(message is ClientDesyncStateMessage message6)) {
                                    if (!(message is ClientStateHashesMessage message7)) {
                                        if (!(message is ClientGameDescriptionMessage message8)) {
                                            throw new ProtocolViolationException($"Unexpected message type {message.GetType()}.");
                                        }
                                        Handle(message8, p.PeerData);
                                    }
                                    else {
                                        Handle(message7, p.PeerData);
                                    }
                                }
                                else {
                                    Handle(message6, p.PeerData);
                                }
                            }
                            else {
                                Handle(message5, p.PeerData);
                            }
                        }
                        else {
                            Handle(message4, p.PeerData);
                        }
                    }
                    else {
                        Handle(message3, p.PeerData);
                    }
                }
                else {
                    Handle(message2, p.PeerData);
                }
            }
        };
        Peer.PeerDisconnected += (PeerData p) => {
            if (!IsDisposed) {
                HandleDisconnect(p);
            }
        };
    }

    public void Dispose() {
        lock (Peer.Lock) {
            if (IsDisposed) {
                return;
            }
            IsDisposed = true;
        }
        Alarm?.Dispose();
        Peer?.Dispose();
    }

    public void Start() {
        lock (Peer.Lock) {
            CheckNotDisposed();
            if (Alarm != null) {
                throw new InvalidOperationException("Server is already started.");
            }
            InvokeInformation($"Server {Address} started at {DateTime.UtcNow}");
            Peer.Start();
            Alarm = new Alarm(AlarmFunction);
            Alarm.Error += (Exception e) => {
                InvokeError(e);
            };
            Alarm.Set(0.0);
        }
    }

    public void DisconnectAllClients() {
        CheckNotDisposedAndStarted();
        Peer.DisconnectAllPeers();
    }

    public void SendResource(IPEndPoint address, string name, int version, byte[] bytes) {
        lock (Peer.Lock) {
            CheckNotDisposed();
            Peer.RespondToDiscovery(address, DeliveryMode.Reliable, MessageSerializer.Write(new ServerResourceMessage {
                Name = name,
                Version = version,
                Bytes = bytes
            }));
        }
    }

    private void AlarmFunction() {
        lock (Peer.Lock) {
            if (IsDisposed) {
                return;
            }
            double time = Comm.GetTime();
            double num = double.PositiveInfinity;
            try {
                List<KeyValuePair<ServerGame, Exception>> list = default;
                foreach (ServerGame serverGame2 in ServerGames) {
                    try {
                        num = Math.Min(num, serverGame2.Run(time));
                    }
                    catch (Exception value) {
                        if (list == null) {
                            list = new List<KeyValuePair<ServerGame, Exception>>();
                        }
                        list.Add(new KeyValuePair<ServerGame, Exception>(serverGame2, value));
                    }
                }
                if (list != null) {
                    int num2 = 0;
                    do {
                        KeyValuePair<ServerGame, Exception> keyValuePair = list[num2];
                        ServerGame current = keyValuePair.Key;
                        Exception value2 = keyValuePair.Value;
                        ServerGames.Remove(current);
                        InvokeError(value2);
                        InvokeWarning($"Game {current.GameID} terminated because of an error: {value2.Message}");
                        current.Terminate();
                    }
                    while (++num2 < list.Count);
                }
                ServerGame[] array = ServerGames.Where((ServerGame g) => g.Clients.Count == 0).ToArray();
                if (array.Length != 0) {
                    ServerGames.RemoveAll((ServerGame g) => g.Clients.Count == 0);
                    ServerGame[] array2 = array;
                    foreach (ServerGame serverGame in array2) {
                        InvokeInformation($"Game {serverGame.GameID} finished.");
                    }
                }
            }
            finally {
                if (!IsDisposed) {
                    Alarm.Set(Math.Max(num - Comm.GetTime(), 0.0));
                }
            }
        }
    }

    private void CheckNotDisposed() {
        if (IsDisposed) {
            throw new ObjectDisposedException("Server");
        }
    }

    private void CheckNotDisposedAndStarted() {
        CheckNotDisposed();
        if (Alarm == null) {
            throw new InvalidOperationException("Server is not started.");
        }
    }

    private void Handle(ClientDiscoveryRequestMessage message, IPEndPoint address) {
        double time = Comm.GetTime();
        if (DiscoveryResponseMessage == null || time > DiscoveryResponseMessageTime + (double)Settings.GameListCacheTime) {
            DiscoveryResponseMessageTime = time;
            DiscoveryResponseMessage = MessageSerializer.Write(new ServerDiscoveryResponseMessage {
                Name = Settings.Name,
                Priority = Settings.Priority,
                GamesDescriptions = (from g in ServerGames.OrderBy((ServerGame g) => g.Tick).Take(Settings.MaxGamesToList)
                    select g.CreateGameDescription()).ToArray()
            });
        }
        Peer.RespondToDiscovery(address, DeliveryMode.Unreliable, DiscoveryResponseMessage);
    }

    private void Handle(ClientResourceRequestMessage message, IPEndPoint address) {
        ResourceRequest?.Invoke(new ResourceRequestData {
            Address = address,
            Name = message.Name,
            MinimumVersion = message.MinimumVersion
        });
    }

    private void Handle(ClientCreateGameRequestMessage message, PeerData peerData) {
        if (Settings.Priority <= 0) {
            Peer.RefuseConnect(peerData, MessageSerializer.Write(new ServerConnectRefusedMessage {
                Reason = "Server is currently not accepting new games."
            }));
            InvokeWarning($"Create game request from client \"{message.ClientName}\" at {peerData.Address} refused because priority is <= 0.");
            return;
        }
        if (ServerGames.Count >= Settings.MaxGames) {
            Peer.RefuseConnect(peerData, MessageSerializer.Write(new ServerConnectRefusedMessage {
                Reason = "Too many games."
            }));
            InvokeWarning($"Create game request from client \"{message.ClientName}\" at {peerData.Address} refused because of too many games ({ServerGames.Count}).");
            return;
        }
        ServerGame serverGame = new ServerGame(this, peerData, NextGameId++, message);
        ServerGames.Add(serverGame);
        InvokeInformation($"Client \"{message.ClientName}\" at {peerData.Address} created game {serverGame.GameID}.");
        Peer.AcceptConnect(peerData, MessageSerializer.Write(new ServerCreateGameAcceptedMessage {
            GameID = serverGame.GameID,
            CreatorAddress = peerData.Address,
            TickDuration = TickDuration,
            StepsPerTick = StepsPerTick,
            DesyncDetectionMode = serverGame.DesyncDetectionMode,
            DesyncDetectionPeriod = serverGame.DesyncDetectionPeriod
        }));
        Alarm.Set(0.0);
    }

    private void Handle(ClientJoinGameRequestMessage message, PeerData peerData) {
        ServerGame serverGame = ServerGames.FirstOrDefault((ServerGame g) => g.GameID == message.GameID);
        if (serverGame != null) {
            serverGame.Handle(message, peerData);
            return;
        }
        InvokeWarning($"Join game request from {peerData.Address} for nonexistent game {message.GameID}.");
        Peer.RefuseConnect(peerData, MessageSerializer.Write(new ServerConnectRefusedMessage {
            Reason = "Game does not exist."
        }));
    }

    private void Handle(ClientJoinGameAcceptedMessage message, PeerData peerData) {
        ServerClient serverClient = ServerClient.FromPeerData(peerData);
        if (serverClient != null) {
            serverClient.ServerGame.Handle(message, serverClient);
        }
        else {
            InvokeWarning($"Game join accepted from {peerData.Address}, which is not a connected client.");
        }
    }

    private void Handle(ClientJoinGameRefusedMessage message, PeerData peerData) {
        ServerClient serverClient = ServerClient.FromPeerData(peerData);
        if (serverClient != null) {
            serverClient.ServerGame.Handle(message, serverClient);
        }
        else {
            InvokeWarning($"Game join refused from {peerData.Address}, which is not a connected client.");
        }
    }

    private void Handle(ClientInputMessage message, PeerData peerData) {
        ServerClient serverClient = ServerClient.FromPeerData(peerData);
        if (serverClient != null) {
            serverClient.ServerGame.Handle(message, serverClient);
        }
        else {
            InvokeWarning($"Input from {peerData.Address}, which is not a connected client.");
        }
    }

    private void Handle(ClientStateMessage message, PeerData peerData) {
        ServerClient serverClient = ServerClient.FromPeerData(peerData);
        if (serverClient != null) {
            serverClient.ServerGame.Handle(message, serverClient);
        }
        else {
            InvokeWarning($"State from {peerData.Address}, which is not a connected client.");
        }
    }

    private void Handle(ClientDesyncStateMessage message, PeerData peerData) {
        ServerClient serverClient = ServerClient.FromPeerData(peerData);
        if (serverClient != null) {
            serverClient.ServerGame.Handle(message, serverClient);
        }
        else {
            InvokeWarning($"Desync state from {peerData.Address}, which is not a connected client.");
        }
    }

    private void Handle(ClientStateHashesMessage message, PeerData peerData) {
        ServerClient serverClient = ServerClient.FromPeerData(peerData);
        if (serverClient != null) {
            serverClient.ServerGame.Handle(message, serverClient);
        }
        else {
            InvokeWarning($"State hashes from {peerData.Address}, which is not a connected client.");
        }
    }

    private void Handle(ClientGameDescriptionMessage message, PeerData peerData) {
        ServerClient serverClient = ServerClient.FromPeerData(peerData);
        if (serverClient != null) {
            serverClient.ServerGame.Handle(message, serverClient);
        }
        else {
            InvokeWarning($"Game description from {peerData.Address}, which is not a connected client.");
        }
    }

    private void HandleDisconnect(PeerData peerData) {
        ServerClient serverClient = ServerClient.FromPeerData(peerData);
        if (serverClient != null) {
            serverClient.ServerGame.HandleDisconnect(serverClient);
        }
        else {
            InvokeWarning($"Disconnect received from {peerData.Address}, which is not a connected client.");
        }
    }

    internal void InvokeDesync(DesyncData desyncData) {
        try {
            Action<DesyncData> action;
            if ((action = Desync) != null) {
                action(desyncData);
            }
        }
        catch (Exception error) {
            InvokeError(error);
        }
    }

    internal void InvokeError(Exception error) {
        try {
            Error?.Invoke(error);
        }
        catch (Exception ex) {
            Platform.Trace($"Server {Address} Error handler threw {ex.GetType().Name}: {ex.Message}");
        }
    }

    internal void InvokeWarning(string warning) {
        try {
            Action<string> action;
            if ((action = Warning) != null) {
                action(warning);
            }
        }
        catch (Exception error) {
            InvokeError(error);
        }
    }

    internal void InvokeInformation(string information) {
        try {
            Action<string> action;
            if ((action = Information) != null) {
                action(information);
            }
        }
        catch (Exception error) {
            InvokeError(error);
        }
    }

    [Conditional("DEBUG")]
    internal void InvokeDebug(string format, params object[] args) {
        if (Debug != null) {
            Debug?.Invoke(string.Format(format, args));
        }
    }
}
