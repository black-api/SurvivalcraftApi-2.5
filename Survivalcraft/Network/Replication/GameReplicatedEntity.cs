using System;
using System.Collections.Generic;
using Engine;
using GameEntitySystem;

namespace Game;

public class GameReplicatedEntity : IReplicatedEntity {
    private readonly GameEntityHost m_host;

    private readonly ComponentPlayer m_componentPlayer;

    private readonly ComponentBody m_componentBody;

    private readonly ComponentLocomotion m_componentLocomotion;

    private readonly ComponentMiner m_componentMiner;

    private readonly ComponentBlockEntity m_componentBlockEntity;

    private readonly Func<NetworkClient, IReplicatedEntity, bool> m_isOpenFor;

    private readonly List<INetworkComponent> m_components = new List<INetworkComponent>();

    public Entity Entity { get; set; }

    public int TemplateIndex { get; set; }

    public EntityInterestKind InterestKind { get; set; }

    public int PlayerIndex {
        get {
            if (m_componentPlayer != null) {
                if (m_componentPlayer.PlayerData == null) {
                    return -1;
                }
                return m_componentPlayer.PlayerData.PlayerIndex;
            }
            if (m_componentBlockEntity == null) {
                return 0;
            }
            return -1;
        }
    }

    public IReplicatedEntity Parent {
        get {
            ComponentBody componentBody = m_componentBody?.ParentBody;
            if (componentBody == null || m_host == null) {
                return null;
            }
            return m_host.Find(componentBody.Entity);
        }
    }

    public NetworkClient Owner {
        get {
            if (m_componentPlayer == null || m_componentPlayer.PlayerData == null) {
                return null;
            }
            return m_componentPlayer.PlayerData.Owner;
        }
    }

    public bool IsVisibleToOthers {
        get {
            NetworkClient owner = Owner;
            if (owner != null) {
                return owner.State == ServerJoinState.Playing;
            }
            return true;
        }
    }

    public bool PlaysIntro {
        get {
            ComponentPlayer componentPlayer;
            if ((componentPlayer = m_componentPlayer) != null) {
                PlayerData playerData = componentPlayer.PlayerData;
                if (playerData != null) {
                    return playerData.SpawnedWithIntro;
                }
            }
            return false;
        }
    }

    public Vector3 Position {
        get {
            if (m_componentBody == null) {
                return new Vector3(Coordinates) + new Vector3(0.5f);
            }
            return m_componentBody.Position;
        }
    }

    public IList<INetworkComponent> Components => m_components;

    public bool IsBlockEntity => m_componentBlockEntity != null;

    public Point3 Coordinates {
        get {
            if (m_componentBlockEntity == null) {
                return Point3.Zero;
            }
            return m_componentBlockEntity.Coordinates;
        }
    }

    public ComponentBlockEntity ComponentBlockEntity => m_componentBlockEntity;

    public GameReplicatedEntity(Entity entity, GameEntityHost host) {
        if (entity == null) {
            throw new ArgumentNullException("entity");
        }
        Entity = entity;
        m_host = host;
        m_componentPlayer = entity.FindComponent<ComponentPlayer>();
        m_componentBody = entity.FindComponent<ComponentBody>(throwOnError: true);
        m_componentLocomotion = entity.FindComponent<ComponentLocomotion>();
        m_componentMiner = entity.FindComponent<ComponentMiner>();
        InterestKind = GetInterestKind(entity);
        TemplateIndex = NetNameTable.IndexOf(entity.ValuesDictionary.DatabaseObject.Name);
        foreach (Component component in entity.Components) {
            if (!(component is INetworkComponent networkComponent)) {
                continue;
            }
            if (m_componentPlayer != null) {
                if (IsListed(component, m_componentMiner?.Inventory)) {
                    m_components.Add(networkComponent);
                }
            }
            else if (networkComponent.NetworkKind - 5 > NetComponentKind.Inventory) {
                m_components.Add(networkComponent);
            }
        }
    }

    public GameReplicatedEntity(Entity entity, ComponentBlockEntity blockEntity, Func<NetworkClient, IReplicatedEntity, bool> isOpenFor) {
        if (entity == null) {
            throw new ArgumentNullException("entity");
        }
        if (blockEntity == null) {
            throw new ArgumentNullException("blockEntity");
        }
        if (isOpenFor == null) {
            throw new ArgumentNullException("isOpenFor");
        }
        Entity = entity;
        m_componentBlockEntity = blockEntity;
        m_isOpenFor = isOpenFor;
        InterestKind = EntityInterestKind.OtherBody;
        TemplateIndex = NetNameTable.IndexOf(entity.ValuesDictionary.DatabaseObject.Name);
        foreach (Component component in entity.Components) {
            if (component is INetworkComponent item) {
                m_components.Add(item);
            }
        }
    }

    private static EntityInterestKind GetInterestKind(Entity entity) {
        if (entity.FindComponent<ComponentPlayer>() != null) {
            return EntityInterestKind.Player;
        }
        ComponentSpawn componentSpawn = entity.FindComponent<ComponentSpawn>();
        if (entity.FindComponent<ComponentBehaviorSelector>() != null || (componentSpawn != null && componentSpawn.AutoDespawn)) {
            return EntityInterestKind.Creature;
        }
        return EntityInterestKind.OtherBody;
    }

    private static bool IsListed(Component component, IInventory minerInventory) {
        if (component == null) {
            return true;
        }
        if (component is ComponentInventory || component is ComponentCreativeInventory) {
            return component == minerInventory;
        }
        if (component is ComponentLocomotion || component is ComponentSpawn) {
            return false;
        }
        return true;
    }

    public bool IsOpenFor(NetworkClient client) {
        Func<NetworkClient, IReplicatedEntity, bool> isOpenFor = m_isOpenFor;
        if (isOpenFor == null || client == null) {
            return false;
        }
        return isOpenFor(client, this);
    }

    public void CaptureSpawnValues(List<EntitySpawnValue> values) {
        EntitySpawnValues.Capture(Entity.Project.SaveEntities(new Entity[1] { Entity }).EntitiesData[0].ValuesDictionary, values);
    }

    public void GetPose(out EntityPose pose) {
        pose = default;
        if (m_componentBody == null) {
            return;
        }
        pose.Position = m_componentBody.Position;
        pose.Yaw = m_componentBody.Rotation.ToYawPitchRoll().X;
        pose.Velocity = m_componentBody.Velocity;
        pose.CrouchFactor = m_componentBody.CrouchFactor;
        byte b = 0;
        if (m_componentBody.StandingOnValue.HasValue || m_componentBody.StandingOnBody != null) {
            b |= 1;
        }
        if (m_componentLocomotion != null) {
            pose.LookAngles = m_componentLocomotion.LookAngles;
            pose.LastTurnOrderX = m_componentLocomotion.ModelTurnOrder.X;
            Vector2? modelWalkOrder = m_componentLocomotion.ModelWalkOrder;
            if (modelWalkOrder.HasValue) {
                pose.LastWalkOrder = modelWalkOrder.Value;
                b |= 8;
            }
            if (m_componentLocomotion.LadderValue.HasValue) {
                b |= 2;
            }
            if (m_componentLocomotion.IsCreativeFlyEnabled) {
                b |= 4;
            }
        }
        if (m_componentMiner != null) {
            pose.PokingPhase = m_componentMiner.PokingPhase;
        }
        pose.Flags = b;
    }
}
