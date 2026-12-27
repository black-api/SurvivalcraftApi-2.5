using System.Collections.Generic;
using Engine;

namespace Game;

public interface ITerrainHost {
    Terrain Terrain { get; }

    IEnumerable<FurnitureDesignRecord> AllDesigns { get; }

    IReadOnlyList<INetworkCellData> CellDataOwners { get; }

    bool IsSendable(TerrainChunk chunk);

    bool TryGetDesignRecord(int index, out FurnitureDesignRecord record);

    void SetRemoteLocation(int locationId, Vector2 center, float radius);

    void RemoveRemoteLocation(int locationId);
}
