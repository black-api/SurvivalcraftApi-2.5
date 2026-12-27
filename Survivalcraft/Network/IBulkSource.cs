namespace Game;

public interface IBulkSource {
    bool TryTakeBulk(NetBundler bundler, int budgetBytes, out MessageInfo info, out byte[] payload, out int length);
}
