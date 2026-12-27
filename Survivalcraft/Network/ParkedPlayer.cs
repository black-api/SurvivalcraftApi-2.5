using System;
using TemplatesDatabase;

namespace Game;

public sealed class ParkedPlayer {
    public int PlayerIndex { get; private set; }

    public ValuesDictionary Values { get; private set; }

    public string EntityTemplate { get; private set; }

    public ValuesDictionary EntityComponents { get; private set; }

    public string Name => (Values.GetValue<object>("Name", null) as string) ?? "";

    public PlayerClass PlayerClass {
        get {
            object value = Values.GetValue<object>("PlayerClass", null);
            if (value is PlayerClass) {
                return (PlayerClass)value;
            }
            return PlayerClass.Male;
        }
    }

    public ParkedPlayer(int playerIndex, ValuesDictionary values, string entityTemplate, ValuesDictionary entityComponents) {
        if (values == null) {
            throw new ArgumentNullException("values");
        }
        if (playerIndex < 0) {
            throw new ArgumentOutOfRangeException("playerIndex");
        }
        if (entityTemplate != null && entityComponents == null) {
            throw new ArgumentNullException("entityComponents");
        }
        PlayerIndex = playerIndex;
        Values = values;
        EntityTemplate = entityTemplate;
        EntityComponents = ((entityTemplate == null) ? null : entityComponents);
    }
}
