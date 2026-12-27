using Comms;

namespace Game;

public interface INetworkComponent {
    NetComponentKind NetworkKind { get; }

    NetworkChanges GetNetworkChanges();

    void WriteNetworkState(Writer writer, bool includePublic, bool includePrivileged);

    void ReadNetworkState(Reader reader, bool includePublic, bool includePrivileged);

    void CommitNetworkState();
}
