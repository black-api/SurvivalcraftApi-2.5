using System.Collections.Generic;
using Engine;

namespace Game;

public interface ITerrainSink {
    void QueueChunk(Point2 coords, int[] cells, int[] shafts, IReadOnlyList<CellDataEntry> cellData);

    void QueueUnload(Point2 coords);

    bool HasChunk(Point2 coords);

    bool IsChunkAllocated(Point2 coords);

    void ApplyCell(Point2 coords, int x, int y, int z, int value);

    void EndCellBatch();

    void ApplyCellData(CellDataEntry entry);

    void SetDesign(FurnitureDesignRecord design);

    void RemoveDesign(int index);

    void ResolveDesignLinks();

    ulong GetChunkHash(Point2 coords);
}
