using System.Net;

namespace Game;

public class ServerEntry {
    public IPEndPoint Address;

    public ServerAddress Favorite;

    public ServerInfo Info;

    public float Ping;

    public DirectQueryState DirectQuery;

    public bool IsInternet;

    public double LastAnswerTime;

    public EntryStatus Status = EntryStatus.Waiting;

    public ServerAddress ServerAddress => new ServerAddress(Address);

    public bool IsCompatible => Status != EntryStatus.Incompatible;

    public override string ToString() {
        ServerInfo info = Info;
        return ((info != null) ? info.WorldName : "?") + " at " + Address;
    }
}
