using System;
using System.Collections.Generic;
using Engine;
using GameEntitySystem;

namespace Game;

public class GameTerrainHost : ITerrainHost {
    private readonly SubsystemTerrain m_subsystemTerrain;

    private readonly SubsystemBlockBehaviors m_subsystemBlockBehaviors;

    private readonly SubsystemFurnitureBlockBehavior m_subsystemFurniture;

    private ITerrainChangeListener m_listener;

    public Terrain Terrain => m_subsystemTerrain.Terrain;

    public IReadOnlyList<INetworkCellData> CellDataOwners => m_subsystemBlockBehaviors.NetworkCellDataOwners;

    public IEnumerable<FurnitureDesignRecord> AllDesigns {
        get {
            List<FurnitureDesignRecord> list = new List<FurnitureDesignRecord>();
            ReadOnlyList<FurnitureDesign> furnitureDesigns = m_subsystemFurniture.FurnitureDesigns;
            for (int i = 0; i < furnitureDesigns.Count; i++) {
                if (m_subsystemFurniture.TryGetDesignRecord(i, out var record)) {
                    list.Add(record);
                }
            }
            return list;
        }
    }

    public GameTerrainHost(Project project) {
        if (project == null) {
            throw new ArgumentNullException("project");
        }
        m_subsystemTerrain = project.FindSubsystem<SubsystemTerrain>(throwOnError: true);
        m_subsystemBlockBehaviors = project.FindSubsystem<SubsystemBlockBehaviors>(throwOnError: true);
        m_subsystemFurniture = project.FindSubsystem<SubsystemFurnitureBlockBehavior>(throwOnError: true);
    }

    public void SetListener(ITerrainListener listener) {
        SetListener((ITerrainChangeListener)listener);
    }

    public void SetListener(ITerrainChangeListener listener) {
        ITerrainChangeListener listener2 = m_listener;
        if (listener2 != null) {
            if (listener2 == m_subsystemTerrain.ChangeListener) {
                m_subsystemTerrain.ChangeListener = null;
            }
            m_subsystemTerrain.TerrainUpdater.ChunkFreeing -= OnChunkFreeing;
        }
        m_listener = listener;
        if (listener != null) {
            m_subsystemTerrain.ChangeListener = listener;
            m_subsystemTerrain.TerrainUpdater.ChunkFreeing += OnChunkFreeing;
        }
    }

    public void SetRemoteLocation(int locationId, Vector2 center, float radius) {
        m_subsystemTerrain.TerrainUpdater.SetUpdateLocation(locationId, center, 0f, radius);
    }

    public void RemoveRemoteLocation(int locationId) {
        m_subsystemTerrain.TerrainUpdater.RemoveUpdateLocation(locationId);
    }

    public bool IsSendable(TerrainChunk chunk) {
        if (chunk.AreBehaviorsNotified) {
            return chunk.State >= TerrainChunkState.InvalidLight;
        }
        return false;
    }

    public bool TryGetDesignRecord(int index, out FurnitureDesignRecord record) {
        return m_subsystemFurniture.TryGetDesignRecord(index, out record);
    }

    private void OnChunkFreeing(TerrainChunk chunk) {
        m_listener?.OnChunkFreeing(chunk);
    }
}
