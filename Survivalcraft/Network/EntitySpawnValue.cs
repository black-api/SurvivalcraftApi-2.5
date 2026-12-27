namespace Game;

public readonly struct EntitySpawnValue(EntitySpawnValueId id, object value) {
    public readonly EntitySpawnValueId Id = id;

    public readonly object Value = value;
}
