using System;
using GameEntitySystem;

namespace Game;

public sealed class GameActionPanel : IActionPanel {
    private readonly GameReplicatedEntity m_entity;

    public ComponentBlockEntity ComponentBlockEntity { get; set; }

    public IReplicatedEntity Entity => m_entity;

    public bool Exists => ComponentBlockEntity.Entity.IsAddedToProject;

    public GameActionPanel(GameReplicatedEntity entity, ComponentBlockEntity componentBlockEntity) {
        if (entity == null) {
            throw new ArgumentNullException("entity");
        }
        if (componentBlockEntity == null) {
            throw new ArgumentNullException("componentBlockEntity");
        }
        m_entity = entity;
        ComponentBlockEntity = componentBlockEntity;
    }

    public IInventory GetInventory(NetComponentKind kind) {
        Entity entity = ComponentBlockEntity.Entity;
        IInventory inventory = ((byte)kind) switch {
            7 => (IInventory)entity.FindComponent<ComponentCraftingTable>(),
            8 => entity.FindComponent<ComponentChest>(),
            9 => entity.FindComponent<ComponentFurnace>(),
            10 => entity.FindComponent<ComponentDispenser>(),
            _ => null,
        };
        if (inventory != null) {
            return inventory;
        }
        foreach (Component component in entity.Components) {
            if (component is INetworkComponent networkComponent && (byte)networkComponent.NetworkKind == (byte)kind && component is IInventory result) {
                return result;
            }
        }
        return null;
    }
}
