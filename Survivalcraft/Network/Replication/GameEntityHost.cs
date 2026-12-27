using System;
using System.Collections.Generic;
using GameEntitySystem;

namespace Game;

public class GameEntityHost : IEntityHost {
    private readonly Project m_project;

    private readonly SubsystemGameInfo m_subsystemGameInfo;

    private ServerWorldLink m_listener;

    private readonly Dictionary<Entity, GameReplicatedEntity> m_entities = new Dictionary<Entity, GameReplicatedEntity>();

    public double ServerTime => NetSerialization.ClampTime(m_subsystemGameInfo.TotalElapsedGameTime);

    public GameEntityHost(Project project) {
        if (project == null) {
            throw new ArgumentNullException("project");
        }
        m_project = project;
        m_subsystemGameInfo = project.FindSubsystem<SubsystemGameInfo>(throwOnError: true);
    }

    public GameReplicatedEntity Find(Entity entity) {
        if (entity == null || !m_entities.TryGetValue(entity, out var value)) {
            return null;
        }
        return value;
    }

    public void SetListener(ServerWorldLink listener) {
        m_listener = listener;
        if (listener == null) {
            m_entities.Clear();
            return;
        }
        foreach (Entity entity in m_project.Entities) {
            OnEntityAdded(entity);
        }
    }

    public static bool IsReplicated(Entity entity) {
        if (entity == null || entity.FindComponent<ComponentBody>() == null) {
            return false;
        }
        return entity.FindComponent<ComponentBlockEntity>() == null;
    }

    public void OnEntityAdded(Entity entity) {
        if (m_listener != null && IsReplicated(entity) && !m_entities.ContainsKey(entity)) {
            // Exclude local-only entities before allocating a NetId or exposing parent references.
            GameReplicatedEntity gameReplicatedEntity = new GameReplicatedEntity(entity, this);
            if (!NetNameTable.IsAllowedOnWire(gameReplicatedEntity.TemplateIndex)) {
                return;
            }
            m_entities.Add(entity, gameReplicatedEntity);
            m_listener.OnEntityAdded(gameReplicatedEntity);
        }
    }

    public GameReplicatedEntity EnsureRegistered(Entity entity, Func<NetworkClient, IReplicatedEntity, bool> isOpenFor) {
        if (isOpenFor == null) {
            throw new ArgumentNullException("isOpenFor");
        }
        if (entity == null || m_listener == null || !entity.IsAddedToProject) {
            return null;
        }
        if (m_entities.TryGetValue(entity, out var value)) {
            if (value.ComponentBlockEntity == null) {
                return null;
            }
            return value;
        }
        ComponentBlockEntity componentBlockEntity = entity.FindComponent<ComponentBlockEntity>();
        if (componentBlockEntity == null) {
            return null;
        }
        if (!GetBlockEntityKind(entity).HasValue) {
            return null;
        }
        if (!IsBlockEntityTemplate(entity.ValuesDictionary.DatabaseObject.Name)) {
            return null;
        }
        GameReplicatedEntity gameReplicatedEntity = new GameReplicatedEntity(entity, componentBlockEntity, isOpenFor);
        m_entities.Add(entity, gameReplicatedEntity);
        m_listener.OnEntityAdded(gameReplicatedEntity);
        return gameReplicatedEntity;
    }

    public static bool IsBlockEntityTemplate(string templateName) {
        if (CustomBlockEntityPanelRegistry.TryGetTemplate(templateName, out _)) {
            return true;
        }
        switch (templateName) {
        default:
            return templateName == "CraftingTable";
        case "Chest":
        case "Furnace":
        case "Dispenser":
            return true;
        }
    }

    public static byte? GetBlockEntityKind(Entity entity) {
        if (entity.FindComponent<ComponentChest>() != null) {
            return (byte)8;
        }
        if (entity.FindComponent<ComponentFurnace>() != null) {
            return (byte)9;
        }
        if (entity.FindComponent<ComponentDispenser>() != null) {
            return (byte)10;
        }
        if (entity.FindComponent<ComponentCraftingTable>() != null) {
            return (byte)7;
        }
        if (CustomBlockEntityPanelRegistry.TryGetTemplate(entity.ValuesDictionary.DatabaseObject.Name, out byte componentKind)) {
            foreach (Component component in entity.Components) {
                if (component is INetworkComponent networkComponent && (byte)networkComponent.NetworkKind == componentKind && component is IInventory) {
                    return componentKind;
                }
            }
        }
        return null;
    }

    public void OnEntityRemoved(Entity entity) {
        if (m_listener != null && entity != null && m_entities.TryGetValue(entity, out var value)) {
            m_entities.Remove(entity);
            m_listener.OnEntityRemoved(value);
        }
    }
}
