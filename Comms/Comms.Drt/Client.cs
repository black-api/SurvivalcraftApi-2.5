using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;

namespace Comms.Drt;

public class Client : IDisposable {
    private volatile bool IsDisposed;

    private Alarm Alarm;

    private Queue<ServerTickMessage> TickMessages = new Queue<ServerTickMessage>();

    private int MaxAllowedStep;

    private double NextTickExpectedTime;

    private double LastStepTime;

    internal MessageSerializer MessageSerializer;

    private float TickDurationField;

    private int? StepsPerTickField;

    private int GameIDField;

    private int ClientIDField;

    private int StepField;

    public int GameTypeID => MessageSerializer.GameTypeID;

    public float TickDuration {
        get {
            CheckNotDisposed();
            return TickDurationField;
        }
        private set {
            TickDurationField = value;
        }
    }

    public int? StepsPerTick {
        get {
            CheckNotDisposed();
            return StepsPerTickField;
        }
        private set {
            StepsPerTickField = value;
        }
    }

    public float StepDuration => TickDuration / (float)(StepsPerTick ?? 1);

    public DesyncDetectionMode DesyncDetectionMode { get; private set; }

    public int DesyncDetectionPeriod { get; private set; }

    public int? DesyncDetectedStep { get; private set; }

    public int GameID {
        get {
            CheckNotDisposed();
            return GameIDField;
        }
        private set {
            GameIDField = value;
        }
    }

    public int ClientID {
        get {
            CheckNotDisposed();
            return ClientIDField;
        }
        private set {
            ClientIDField = value;
        }
    }

    public int Step {
        get {
            CheckNotDisposed();
            return StepField;
        }
        private set {
            StepField = value;
        }
    }

    public Peer Peer { get; private set; }

    public object Lock => Peer.Lock;

    public IPEndPoint Address => Peer.Address;

    public bool IsConnecting => Peer.ConnectingTo != null;

    public bool IsConnected => Peer.ConnectedTo != null;

    public ClientSettings Settings { get; } = new ClientSettings();

    public float StalledTime {
        get {
            lock (Peer.Lock) {
                if (IsConnected && StepDuration > 0f) {
                    return (float)Math.Max(Comm.GetTime() - (LastStepTime + (double)StepDuration), 0.0);
                }
                return 0f;
            }
        }
    }

    public event Action<GameCreatedData> GameCreated;

    public event Action<GameJoinedData> GameJoined;

    public event Action<ConnectRefusedData> ConnectRefused;

    public event Action<ConnectTimedOutData> ConnectTimedOut;

    public event Action<GameStateRequestData> GameStateRequest;

    public event Action<GameDesyncStateRequestData> GameDesyncStateRequest;

    public event Action<GameDescriptionRequestData> GameDescriptionRequest;

    public event Action<GameStepData> GameStep;

    public event Action<DisconnectedData> Disconnected;

    public event Action<Exception> Error;

    public event Action<string> Debug;

    public Client(int gameTypeID, int localPort = 0)
        : this(gameTypeID, new UdpTransmitter(localPort)) {
    }

    public Client(int gameTypeID, ITransmitter transmitter) {
        if (transmitter == null) {
            throw new ArgumentNullException("transmitter");
        }
        MessageSerializer = new MessageSerializer(gameTypeID);
        Peer = new Peer(transmitter);
        Peer.Error += (Exception e) => {
            if (!(e is MalformedMessageException)) {
                InvokeError(e);
            }
        };
        Peer.PeerDiscoveryRequest += delegate {
        };
        Peer.ConnectAccepted += (PeerPacket p) => {
            if (!IsDisposed) {
                Message message = MessageSerializer.Read(p.Bytes, p.PeerData.Address);
                if (!(message is ServerCreateGameAcceptedMessage message2)) {
                    if (!(message is ServerJoinGameAcceptedMessage message3)) {
                        throw new ProtocolViolationException($"Unexpected message type {message.GetType()}.");
                    }
                    Handle(message3);
                }
                else {
                    Handle(message2);
                }
            }
        };
        Peer.ConnectRefused += (Packet p) => {
            if (!IsDisposed) {
                Message message = MessageSerializer.Read(p.Bytes, p.Address);
                if (!(message is ServerConnectRefusedMessage message2)) {
                    throw new ProtocolViolationException($"Unexpected message type {message.GetType()}.");
                }
                Handle(message2, p.Address);
            }
        };
        Peer.ConnectTimedOut += (IPEndPoint p) => {
            if (!IsDisposed) {
                ConnectTimedOut?.Invoke(new ConnectTimedOutData {
                    Address = p
                });
            }
        };
        Peer.DataMessageReceived += (PeerPacket p) => {
            if (!IsDisposed) {
                Message message = MessageSerializer.Read(p.Bytes, p.PeerData.Address);
                if (!(message is ServerStateRequestMessage message2)) {
                    if (!(message is ServerDesyncStateRequestMessage message3)) {
                        if (!(message is ServerGameDescriptionRequestMessage message4)) {
                            if (!(message is ServerTickMessage message5)) {
                                throw new ProtocolViolationException($"Unexpected message type {message.GetType()}.");
                            }
                            Handle(message5);
                        }
                        else {
                            Handle(message4);
                        }
                    }
                    else {
                        Handle(message3);
                    }
                }
                else {
                    Handle(message2);
                }
            }
        };
        Peer.Disconnected += () => {
            if (!IsDisposed) {
                HandleDisconnected();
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
        Alarm.Dispose();
        Peer.Dispose();
    }

    public void Start() {
        lock (Peer.Lock) {
            CheckNotDisposed();
            if (Alarm != null) {
                throw new InvalidOperationException("Client is already started.");
            }
            Peer.Start();
            Alarm = new Alarm(AlarmFunction);
            Alarm.Error += (Exception e) => {
                InvokeError(e);
            };
            Alarm.Set(0.0);
        }
    }

    public void CreateGame(IPEndPoint serverAddress, byte[] gameDescriptionBytes, string clientName = null) {
        Peer.Connect(serverAddress, MessageSerializer.Write(new ClientCreateGameRequestMessage {
            ClientName = clientName,
            GameDescriptionBytes = gameDescriptionBytes
        }));
    }

    public void JoinGame(IPEndPoint serverAddress, int gameID, byte[] joinRequestBytes = null, string clientName = null) {
        Peer.Connect(serverAddress, MessageSerializer.Write(new ClientJoinGameRequestMessage {
            GameID = gameID,
            JoinRequestBytes = joinRequestBytes,
            ClientName = clientName
        }));
    }

    public void LeaveGame() {
        Peer.Disconnect();
    }

    public void AcceptJoinGame(int clientID) {
        lock (Peer.Lock) {
            CheckNotDisposedAndConnected();
            Peer.SendDataMessage(Peer.ConnectedTo, DeliveryMode.Reliable, MessageSerializer.Write(new ClientJoinGameAcceptedMessage {
                ClientID = clientID
            }));
        }
    }

    public void RefuseJoinGame(int clientID, string reason) {
        lock (Peer.Lock) {
            CheckNotDisposedAndConnected();
            Peer.SendDataMessage(Peer.ConnectedTo, DeliveryMode.Reliable, MessageSerializer.Write(new ClientJoinGameRefusedMessage {
                ClientID = clientID,
                Reason = reason
            }));
        }
    }

    public void SendInput(byte[] inputBytes) {
        lock (Peer.Lock) {
            CheckNotDisposedAndConnected();
            Peer.SendDataMessage(Peer.ConnectedTo, DeliveryMode.Reliable, MessageSerializer.Write(new ClientInputMessage {
                InputBytes = inputBytes
            }));
        }
    }

    public void SendState(int step, byte[] stateBytes) {
        lock (Peer.Lock) {
            CheckNotDisposedAndConnected();
            Peer.SendDataMessage(Peer.ConnectedTo, DeliveryMode.Reliable, MessageSerializer.Write(new ClientStateMessage {
                Step = step,
                StateBytes = stateBytes
            }));
        }
    }

    public void SendDesyncState(int step, byte[] stateBytes, bool isDeflated) {
        lock (Peer.Lock) {
            CheckNotDisposedAndConnected();
            Peer.SendDataMessage(Peer.ConnectedTo, DeliveryMode.Reliable, MessageSerializer.Write(new ClientDesyncStateMessage {
                Step = step,
                StateBytes = stateBytes,
                IsDeflated = isDeflated
            }));
        }
    }

    public void SendStateHashes(int firstHashStep, ushort[] stateHashes) {
        lock (Peer.Lock) {
            CheckNotDisposedAndConnected();
            Peer.SendDataMessage(Peer.ConnectedTo, DeliveryMode.Reliable, MessageSerializer.Write(new ClientStateHashesMessage {
                FirstHashStep = firstHashStep,
                Hashes = stateHashes
            }));
        }
    }

    public void SendGameDescription(byte[] gameDescriptionBytes) {
        lock (Peer.Lock) {
            CheckNotDisposedAndConnected();
            Peer.SendDataMessage(Peer.ConnectedTo, DeliveryMode.Unreliable, MessageSerializer.Write(new ClientGameDescriptionMessage {
                Step = Step,
                GameDescriptionBytes = gameDescriptionBytes
            }));
        }
    }

    private void CheckNotDisposed() {
        if (IsDisposed) {
            throw new ObjectDisposedException("Client");
        }
    }

    private void CheckNotDisposedAndConnected() {
        CheckNotDisposed();
        if (!IsConnected) {
            throw new InvalidOperationException("Not connected.");
        }
    }

    [Conditional("DEBUG")]
    internal void InvokeDebug(string format, params object[] args) {
        if (Debug != null) {
            Debug?.Invoke(string.Format(format, args));
        }
    }

    internal void InvokeError(Exception error) {
        try {
            Error?.Invoke(error);
        }
        catch (Exception ex) {
            Platform.Trace($"Client {Address} Error handler threw {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void InitializeConnection(IEnumerable<ServerTickMessage> tickMessages) {
        MaxAllowedStep = 0;
        LastStepTime = Comm.GetTime() - (double)StepDuration;
        TickMessages.Clear();
        if (tickMessages != null) {
            foreach (ServerTickMessage tickMessage in tickMessages) {
                TickMessages.Enqueue(tickMessage);
            }
        }
        Alarm.Set(0.0);
    }

    private double GetStepWaitTime(double time) {
        int? stepsPerTick = StepsPerTick;
        if (stepsPerTick.HasValue) {
            int value = stepsPerTick.Value;
            if (TickMessages.Count > 0) {
                ServerTickMessage serverTickMessage = TickMessages.Last();
                MaxAllowedStep = (TickMessages.Last().Tick + 1) * value;
                NextTickExpectedTime = serverTickMessage.ReceivedTime + (double)TickDuration;
            }
            if (Step >= MaxAllowedStep) {
                return double.PositiveInfinity;
            }
            int num = MaxAllowedStep - Step;
            double num2 = NextTickExpectedTime - time;
            double num3 = (double)(StepDuration * (float)num) - num2;
            return (double)Settings.SafetyLag - num3;
        }
        if (TickMessages.Count > 0) {
            return 0.0;
        }
        return double.PositiveInfinity;
    }

    private void AlarmFunction() {
        try {
            lock (Peer.Lock) {
                if (IsDisposed) {
                    return;
                }
                double num = double.PositiveInfinity;
                bool flag = default;
                try {
                    if (IsConnected) {
                        while (true) {
                            double time = Comm.GetTime();
                            num = GetStepWaitTime(time);
                            if (!(num <= 0.0)) {
                                break;
                            }
                            int? stepsPerTick = StepsPerTick;
                            ServerTickMessage serverTickMessage;
                            if (!stepsPerTick.HasValue) {
                                serverTickMessage = TickMessages.Dequeue();
                            }
                            else {
                                int value = stepsPerTick.Value;
                                if (Step % value == 0) {
                                    serverTickMessage = TickMessages.Dequeue();
                                    if (serverTickMessage.Tick != Step / value) {
                                        InvokeError(new ProtocolViolationException($"Wrong tick message, expected {Step / value} got {serverTickMessage.Tick}, leaving game."));
                                        TickMessages.Clear();
                                        num = double.PositiveInfinity;
                                        if (!IsDisposed && IsConnected) {
                                            Peer.Disconnect();
                                        }
                                        break;
                                    }
                                }
                                else {
                                    serverTickMessage = null;
                                }
                            }
                            int step = Step + 1;
                            Step = step;
                            LastStepTime = time;
                            InvokeGameStep(serverTickMessage);
                        }
                    }
                    flag = true;
                }
                finally {
                    if (!IsDisposed) {
                        Alarm.Set(flag ? Math.Max(num, 0.0) : Math.Max(StepDuration, 0.01));
                    }
                }
            }
        }
        catch (Exception error) {
            InvokeError(error);
        }
    }

    private void InvokeGameStep(ServerTickMessage tickMessage) {
        GameStepData obj = CreateGameStepData(tickMessage);
        try {
            GameStep?.Invoke(obj);
        }
        catch (Exception obj2) {
            Error?.Invoke(obj2);
        }
    }

    private GameStepData CreateGameStepData(ServerTickMessage tickMessage) {
        if (tickMessage != null) {
            List<GameStepData.JoinData> list = new List<GameStepData.JoinData>();
            List<GameStepData.LeaveData> list2 = new List<GameStepData.LeaveData>();
            List<GameStepData.InputData> list3 = new List<GameStepData.InputData>();
            foreach (ServerTickMessage.ClientTickData clientsTickDatum in tickMessage.ClientsTickData) {
                if (clientsTickDatum.JoinBytes != null) {
                    list.Add(new GameStepData.JoinData {
                        ClientID = clientsTickDatum.ClientID,
                        Address = clientsTickDatum.JoinAddress,
                        JoinRequestBytes = clientsTickDatum.JoinBytes
                    });
                }
                else if (clientsTickDatum.Leave) {
                    list2.Add(new GameStepData.LeaveData {
                        ClientID = clientsTickDatum.ClientID
                    });
                }
                else {
                    if (clientsTickDatum.InputsBytes == null) {
                        continue;
                    }
                    foreach (byte[] inputsByte in clientsTickDatum.InputsBytes) {
                        list3.Add(new GameStepData.InputData {
                            ClientID = clientsTickDatum.ClientID,
                            InputBytes = inputsByte
                        });
                    }
                }
            }
            return new GameStepData {
                Step = Step,
                Joins = list.ToArray(),
                Leaves = list2.ToArray(),
                Inputs = list3.ToArray(),
                IsTick = true,
                TickTime = tickMessage.TickTime
            };
        }
        return new GameStepData {
            Step = Step,
            Joins = Array.Empty<GameStepData.JoinData>(),
            Leaves = Array.Empty<GameStepData.LeaveData>(),
            Inputs = Array.Empty<GameStepData.InputData>(),
            IsTick = false,
            TickTime = 0.0
        };
    }

    private void Handle(ServerCreateGameAcceptedMessage message) {
        GameID = message.GameID;
        ClientID = 0;
        TickDuration = message.TickDuration;
        StepsPerTick = message.StepsPerTick;
        DesyncDetectionMode = message.DesyncDetectionMode;
        DesyncDetectionPeriod = message.DesyncDetectionPeriod;
        Step = 0;
        InitializeConnection(null);
        GameCreated?.Invoke(new GameCreatedData {
            CreatorAddress = message.CreatorAddress
        });
    }

    private void Handle(ServerJoinGameAcceptedMessage message) {
        GameID = message.GameID;
        ClientID = message.ClientID;
        TickDuration = message.TickDuration;
        StepsPerTick = message.StepsPerTick;
        DesyncDetectionMode = message.DesyncDetectionMode;
        DesyncDetectionPeriod = message.DesyncDetectionPeriod;
        Step = message.Step;
        InitializeConnection(message.TickMessages);
        GameJoined?.Invoke(new GameJoinedData {
            Step = message.Step,
            StateBytes = message.StateBytes
        });
    }

    private void Handle(ServerConnectRefusedMessage message, IPEndPoint address) {
        ConnectRefused?.Invoke(new ConnectRefusedData {
            Address = address,
            Reason = message.Reason
        });
    }

    private void Handle(ServerStateRequestMessage message) {
        GameStateRequest?.Invoke(default);
    }

    private void Handle(ServerDesyncStateRequestMessage message) {
        GameDesyncStateRequest?.Invoke(new GameDesyncStateRequestData {
            Step = message.Step
        });
    }

    private void Handle(ServerGameDescriptionRequestMessage message) {
        GameDescriptionRequest?.Invoke(default);
    }

    private void Handle(ServerTickMessage message) {
        if (!DesyncDetectedStep.HasValue && message.DesyncDetectedStep.HasValue) {
            DesyncDetectedStep = message.DesyncDetectedStep;
        }
        TickMessages.Enqueue(message);
        Alarm.Set(0.0);
    }

    private void HandleDisconnected() {
        Disconnected?.Invoke(default);
    }
}
