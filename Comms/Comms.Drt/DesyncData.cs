using System.Collections.Generic;

namespace Comms.Drt;

public class DesyncData {
    public int GameID;

    public int Step;

    public int ClientsCount;

    public Dictionary<int, byte[]> PriorStates = new Dictionary<int, byte[]>();

    public Dictionary<int, byte[]> States = new Dictionary<int, byte[]>();
}
