using System;
using System.Collections.Generic;
using Engine;

namespace Game;

internal sealed class PredictingTerrainSink : ITerrainSink {
    private readonly ITerrainSink m_sink;

    private readonly ICellPredictionActions m_actions;

    public PredictingTerrainSink(ITerrainSink sink, ICellPredictionActions actions) {
        if (sink == null) {
            throw new ArgumentNullException("sink");
        }
        if (actions == null) {
            throw new ArgumentNullException("actions");
        }
        m_sink = sink;
        m_actions = actions;
    }

    public void QueueChunk(Point2 coords, int[] cells, int[] shafts, IReadOnlyList<CellDataEntry> cellData) {
        int predictedCellsCount = m_actions.PredictedCellsCount;
        m_actions.OnChunkUnloaded(coords);
        int predictedCellsCount2 = m_actions.PredictedCellsCount;
        if (predictedCellsCount2 != predictedCellsCount) {
            Log.Warning($"Chunk {coords} arrived over {predictedCellsCount - predictedCellsCount2} predicted cells without an unload (Net/Desync)");
        }
        m_sink.QueueChunk(coords, cells, shafts, cellData);
    }

    public void QueueUnload(Point2 coords) {
        m_actions.OnChunkUnloaded(coords);
        m_sink.QueueUnload(coords);
    }

    public bool HasChunk(Point2 coords) {
        return m_sink.HasChunk(coords);
    }

    public bool IsChunkAllocated(Point2 coords) {
        return m_sink.IsChunkAllocated(coords);
    }

    public void ApplyCell(Point2 coords, int x, int y, int z, int value) {
        if (!m_actions.OnServerCell(new Point3(x, y, z), value)) {
            m_sink.ApplyCell(coords, x, y, z, value);
        }
    }

    public void EndCellBatch() {
        m_sink.EndCellBatch();
    }

    public void ApplyCellData(CellDataEntry entry) {
        m_sink.ApplyCellData(entry);
    }

    public void SetDesign(FurnitureDesignRecord design) {
        m_sink.SetDesign(design);
    }

    public void RemoveDesign(int index) {
        m_sink.RemoveDesign(index);
    }

    public void ResolveDesignLinks() {
        m_sink.ResolveDesignLinks();
    }

    public ulong GetChunkHash(Point2 coords) {
        return m_sink.GetChunkHash(coords);
    }
}
