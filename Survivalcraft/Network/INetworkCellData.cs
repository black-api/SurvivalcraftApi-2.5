using System.Collections.Generic;
using Engine;

namespace Game;

public interface INetworkCellData {
    int NetworkCellDataType { get; }

    void GetPointsInChunk(Point2 coords, List<Point3> points);

    void RemoveEntriesInChunk(Point2 coords);

    CellDataEntry GetEntry(Point3 point);

    void ApplyEntry(CellDataEntry entry);
}
