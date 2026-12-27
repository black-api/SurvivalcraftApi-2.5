using Engine;

namespace Game;

public interface ICellPredictionActions {
    int PredictedCellsCount { get; }

    void OnChunkUnloaded(Point2 coords);

    bool OnServerCell(Point3 point, int value);
}
