namespace Game;

public interface IPickableSink {
    void Add(int netId, ref PickableAddEntry entry);

    void Update(int netId, ref PickableUpdateEntry entry);

    void Remove(int netId, PickableRemoveReason reason, int collectorNetId);
}
