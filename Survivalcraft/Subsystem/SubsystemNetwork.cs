using GameEntitySystem;
using TemplatesDatabase;

namespace Game;

public sealed class SubsystemNetwork : Subsystem {
    private SubsystemUpdate m_subsystemUpdate;
    private ReceiveUpdateable m_receive;
    private SendUpdateable m_send;
    private NetworkSession m_currentSession;
    private GameClientPlayers m_clientPlayers;
    private SubsystemNetworkEvents m_events;
    private MessageDispatcher m_effectsDispatcher;

    public Action<IUpdateable, bool> UpdateableRegistrar { get; set; }
    public Func<ServerSession, ServerWorldLink> ServerLinkFactory { get; set; }
    public Func<ClientSession, ClientWorldLink> ClientLinkFactory { get; set; }
    public NetworkSession Session => m_currentSession;
    public ClientWorldLink ClientLink { get; private set; }
    public ServerWorldLink ServerLink { get; private set; }
    public bool IsAuthority { get; private set; }
    public bool IsNetworked => Session != null;
    public bool IsClient => !IsAuthority;
    public ServerSettings HostSettings => (Session as ServerSession)?.Settings;
    public bool IsServer => Session is ServerSession;
    public bool HasRemoteClients => ServerLink?.HasRemoteClients ?? (Session is ServerSession server && ServerWorldLink.HasClientsNotLeaving(server));
    public bool IsHostPaused => (Session as ClientSession)?.IsPaused ?? false;

    public override void Load(ValuesDictionary valuesDictionary) {
        IsAuthority = NetworkManager.Role != NetworkRole.Client;
        m_events = Project?.FindSubsystem<SubsystemNetworkEvents>();
    }

    private void CreateLinks(NetworkSession session) {
        if (session is ServerSession server) {
            if (ServerLinkFactory != null) {
                ServerLink = ServerLinkFactory(server);
            }
            else if (Project != null) {
                ServerLink = new ServerWorldLink(Project, server, server.MaxJoinedViewDistance);
                server.Records = Project.FindSubsystem<SubsystemPlayers>(true);
                server.Roster = ServerLink.Roster;
            }
            return;
        }
        if (session is not ClientSession client) {
            return;
        }
        if (ClientLinkFactory != null) {
            ClientLink = ClientLinkFactory(client);
        }
        else if (Project != null) {
            m_clientPlayers = new GameClientPlayers(Project) { Session = client };
            ClientLink = new ClientWorldLink(
                client,
                new GameTerrainSink(Project),
                ChunkCodec.GetKnownContents(),
                new GameSimulationClock(Project),
                new GameObserver(client, Project),
                m_clientPlayers,
                m_clientPlayers,
                m_clientPlayers
            ) {
                ViewRangeProvider = static () => SettingsManager.VisibilityRange
            };
        }
        if (m_events != null && ClientLink != null) {
            ClientLink.effectsOwner = this;
            ClientLink.effectsClient = client;
            m_effectsDispatcher = client.Transport.Dispatcher;
            m_effectsDispatcher.SetHandler<EffectsMessage>(ClientLink.HandleEffects);
        }
    }

    internal void Attach(NetworkSession session) {
        ArgumentNullException.ThrowIfNull(session);
        if (IsNetworked) {
            throw new InvalidOperationException("SubsystemNetwork is already attached.");
        }
        if (UpdateableRegistrar == null) {
            m_subsystemUpdate ??= Project.FindSubsystem<SubsystemUpdate>(true);
        }
        ReceiveUpdateable receive = new(session, AfterDrain);
        SendUpdateable send = new(session, BeforeTick);
        try {
            Register(receive, true);
            m_receive = receive;
            Register(send, true);
            m_send = send;
            CreateLinks(session);
        }
        catch {
            ReleaseSession(session);
            throw;
        }
        m_currentSession = session;
        session.SubsystemNetwork = this;
    }

    public override void OnEntityAdded(Entity entity) => ServerLink?.EntityHost.OnEntityAdded(entity);

    public override void OnEntityRemoved(Entity entity) => ServerLink?.EntityHost.OnEntityRemoved(entity);

    private void Register(IUpdateable updateable, bool add) {
        if (UpdateableRegistrar != null) {
            UpdateableRegistrar(updateable, add);
        }
        else if (add) {
            m_subsystemUpdate.AddUpdateable(updateable);
        }
        else {
            m_subsystemUpdate.RemoveUpdateable(updateable);
        }
    }

    private void TryUnregister(IUpdateable updateable) {
        if (updateable == null) {
            return;
        }
        try {
            Register(updateable, false);
        }
        catch (Exception exception) {
            ExceptionManager.LogSwallowed("Unregister", updateable, exception);
        }
    }

    private void AfterDrain() {
        ServerLink?.AfterDrain();
        ClientLink?.AfterDrain();
    }

    internal void OnNetworkTick() {
        ServerLink?.Tick();
        if (Session is ServerSession { Transport: not null } server) {
            m_events?.Flush(server);
            if (ServerLink != null) {
                server.SendViewDistanceCaps();
            }
        }
    }

    private void BeforeTick() => ClientLink?.FrameEnd();

    public static int GetVisibilityRange(bool authority, SubsystemNetwork network, int requested) =>
        authority ? requested : ClientWorldLink.GetVisibilityRange(requested, network?.ClientLink?.HostMaxTerrainRadius ?? 0);

    public bool RequestTerrainCheck() {
        if (ClientLink == null) {
            return false;
        }
        ClientLink.RequestTerrainCheck();
        return true;
    }

    public int GetEntityNetId(Entity entity) => entity != null && ServerLink?.Entities != null ? ServerLink.GetNetId(entity) : 0;

    public Entity GetNetworkEntity(int id) => m_clientPlayers?.EntitySink?.GetEntity(id);

    public void Detach() {
        if (Session != null) {
            ReleaseSession(Session);
        }
    }

    private void ReleaseSession(NetworkSession session) {
        ServerWorldLink serverLink = ServerLink;
        ClientWorldLink clientLink = ClientLink;
        ServerLink = null;
        ClientLink = null;
        m_clientPlayers = null;
        try {
            m_events?.ClearTransient(null);
            m_effectsDispatcher?.ClearHandler<EffectsMessage>();
            serverLink?.Dispose();
            clientLink?.Dispose();
        }
        finally {
            m_effectsDispatcher = null;
            TryUnregister(m_send);
            TryUnregister(m_receive);
            m_send = null;
            m_receive = null;
            if (session.SubsystemNetwork == this) {
                session.SubsystemNetwork = null;
            }
            if (session is ServerSession server && Project != null) {
                server.Records = null;
                server.Roster = null;
            }
            m_currentSession = null;
        }
    }

    public override void Dispose() => Detach();

    internal SubsystemNetworkEvents LinkedEffects() => m_events;
}
