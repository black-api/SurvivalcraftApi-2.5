using Engine;

namespace Game;

public interface ITerrainChangeListener {
    void OnCellWritten(TerrainChunk chunk, int x, int y, int z);

    void OnCellDataChanged(INetworkCellData owner, Point3 point);

    void OnDesignChanged(int index);

    void OnChunkFreeing(TerrainChunk chunk);
}
