using TemplatesDatabase;

namespace Game;

public struct PlayerRecordInfo {
    public int PlayerIndex;

    public double LastSeenTime;

    public string EntityTemplate;

    public ValuesDictionary EntityComponents;
}
