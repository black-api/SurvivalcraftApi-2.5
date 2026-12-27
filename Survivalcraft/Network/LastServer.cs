using System;

namespace Game;

public sealed class LastServer {
    public ServerAddress Address { get; set; }

    public string Password { get; set; }

    public Guid ServerGuid { get; set; }

    public LastServer(ServerAddress address, string password = "") {
        Address = address ?? throw new ArgumentNullException("address");
        Password = password ?? string.Empty;
    }

    public override string ToString() {
        string text = ((ServerGuid == Guid.Empty) ? string.Empty : (" (server " + ServerGuid.ToString("N") + ")"));
        return Address?.ToString() + text;
    }
}
