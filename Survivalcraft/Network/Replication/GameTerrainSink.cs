using System;
using System.Collections.Generic;
using Engine;
using GameEntitySystem;

namespace Game;

public class GameTerrainSink : ITerrainSink {
    private readonly SubsystemTerrain m_subsystemTerrain;

    private readonly SubsystemBlockBehaviors m_subsystemBlockBehaviors;

    private readonly SubsystemFurnitureBlockBehavior m_subsystemFurniture;

    public TerrainUpdater Updater => m_subsystemTerrain.TerrainUpdater;

    public int UnexpectedApplies { get; set; }

    public GameTerrainSink(Project project) {
        if (project == null) {
            throw new ArgumentNullException("project");
        }
        m_subsystemTerrain = project.FindSubsystem<SubsystemTerrain>(throwOnError: true);
        m_subsystemBlockBehaviors = project.FindSubsystem<SubsystemBlockBehaviors>(throwOnError: true);
        m_subsystemFurniture = project.FindSubsystem<SubsystemFurnitureBlockBehavior>(throwOnError: true);
        if (!m_subsystemTerrain.IsNetworkClient) {
            throw new InvalidOperationException("GameTerrainSink needs a network client's terrain.");
        }
    }

    public void QueueChunk(Point2 coords, int[] cells, int[] shafts, IReadOnlyList<CellDataEntry> cellData) {
        TerrainUpdater terrainUpdater = m_subsystemTerrain.TerrainUpdater;
        List<CellDataEntry> data = ((cellData != null) ? new List<CellDataEntry>(cellData) : new List<CellDataEntry>());
        terrainUpdater.QueueNetworkChunk(coords, cells, shafts, data);
    }

    public void QueueUnload(Point2 coords) {
        m_subsystemTerrain.TerrainUpdater.QueueNetworkUnload(coords);
    }

    public bool HasChunk(Point2 coords) {
        return m_subsystemTerrain.TerrainUpdater.HasNetworkChunk(coords);
    }

    public bool IsChunkAllocated(Point2 coords) {
        return Updater.IsChunkAllocated(coords);
    }

    public void ApplyCell(Point2 chunkCoords, int x, int y, int z, int value) {
        CheckCell(chunkCoords, x, y, z);
        if (m_subsystemTerrain.TerrainUpdater.TryGetPendingChunk(chunkCoords, out var cells, out var _)) {
            WritePendingCell(cells, x, y, z, value);
            return;
        }
        TerrainChunk chunkAtCoords = m_subsystemTerrain.Terrain.GetChunkAtCoords(chunkCoords.X, chunkCoords.Y);
        if (chunkAtCoords != null) {
            m_subsystemTerrain.ApplyNetworkCell(chunkAtCoords, x, y, z, value);
        }
        else {
            UnexpectedApplies++;
        }
    }

    public void EndCellBatch() {
        m_subsystemTerrain.EndNetworkCellBatch();
    }

    public void ApplyCellData(CellDataEntry entry) {
        int num = entry.Point.X >> 4;
        int num2 = entry.Point.Z >> 4;
        if (m_subsystemTerrain.TerrainUpdater.TryGetPendingChunk(new Point2(num, num2), out var _, out var data)) {
            AmendPendingCellData(data, entry);
        }
        else if (m_subsystemTerrain.Terrain.GetChunkAtCoords(num, num2) != null) {
            INetworkCellData networkCellDataOwner = m_subsystemBlockBehaviors.GetNetworkCellDataOwner(entry.Type);
            if (networkCellDataOwner == null) {
                Log.Warning($"No owner for cell data type {entry.Type}.");
            }
            else {
                networkCellDataOwner.ApplyEntry(entry);
            }
        }
        else {
            UnexpectedApplies++;
        }
    }

    public void SetDesign(FurnitureDesignRecord record) {
        m_subsystemFurniture.SetDesignFromNetwork(record);
    }

    public void RemoveDesign(int index) {
        m_subsystemFurniture.RemoveDesignFromNetwork(index);
    }

    public void ResolveDesignLinks() {
        m_subsystemFurniture.ResolveDesignLinksFromNetwork();
    }

    public ulong GetChunkHash(Point2 coords) {
        if (m_subsystemTerrain.TerrainUpdater.TryGetPendingChunk(coords, out var cells, out var _)) {
            return TerrainCheckMessage.CalculateChunkHash(cells);
        }
        if (m_subsystemTerrain.TerrainUpdater.HasNetworkChunk(coords)) {
            TerrainChunk chunkAtCoords = m_subsystemTerrain.Terrain.GetChunkAtCoords(coords.X, coords.Y);
            if (chunkAtCoords != null) {
                return TerrainCheckMessage.CalculateChunkHash(chunkAtCoords.CellsArray);
            }
        }
        return 0uL;
    }

    private static void WritePendingCell(int[] cells, int x, int y, int z, int value) {
        int num = y + (x & 0xF) * 256 + (z & 0xF) * 4096;
        cells[num] = value & -15361;
    }

    private static void AmendPendingCellData(List<CellDataEntry> pendingData, CellDataEntry entry) {
        for (int num = pendingData.Count - 1; num >= 0; num--) {
            CellDataEntry cellDataEntry = pendingData[num];
            if (cellDataEntry.Point == entry.Point && cellDataEntry.Type == entry.Type) {
                pendingData.RemoveAt(num);
            }
        }
        pendingData.Add(entry);
    }

    private static void CheckCell(Point2 chunkCoords, int x, int y, int z) {
        if (x >> 4 != chunkCoords.X || z >> 4 != chunkCoords.Y || y < 0 || y > 255) {
            throw new ArgumentException($"Cell ({x}, {y}, {z}) is not in chunk {chunkCoords}.");
        }
    }
}
