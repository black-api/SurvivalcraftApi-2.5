using System;

namespace Game;

public sealed class JoinRequest {
    public string PlayerName;

    public int ViewDistance;

    public byte Kind;

    public Guid PlayerGuid;

    public Guid ExpectedServerGuid;

    public ServerAddress Address { get; set; }

    public ServerInfo Info { get; set; }

    public string Password { get; set; }

    public JoinRequest(ServerAddress address, ServerInfo info, string password = "") {
        ArgumentNullException.ThrowIfNull(address, "address");
        Address = address;
        Info = info;
        Password = password ?? string.Empty;
    }

    public override string ToString() {
        return Address.ToString();
    }

    public JoinRequest WithPassword(string password) {
        return new JoinRequest(Address, Info, password) {
            PlayerGuid = PlayerGuid,
            PlayerName = PlayerName,
            ViewDistance = ViewDistance,
            Kind = Kind,
            ExpectedServerGuid = ExpectedServerGuid
        };
    }
}
