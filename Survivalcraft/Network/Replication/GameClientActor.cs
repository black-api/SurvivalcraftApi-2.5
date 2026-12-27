using System;
using System.Globalization;
using Engine;
using GameEntitySystem;

namespace Game;

public class GameClientActor : IClientActor {
    private readonly SubsystemTerrain m_subsystemTerrain;

    private readonly SubsystemAudio m_subsystemAudio;

    private readonly SubsystemParticles m_subsystemParticles;

    private readonly GameEntitySink m_sink;

    private readonly Func<ComponentPlayer> m_ownPlayer;

    public GameClientActor(Project project, GameEntitySink sink, Func<ComponentPlayer> ownPlayer) {
        if (project == null) {
            throw new ArgumentNullException("project");
        }
        if (sink == null) {
            throw new ArgumentNullException("sink");
        }
        if (ownPlayer == null) {
            throw new ArgumentNullException("ownPlayer");
        }
        m_subsystemTerrain = project.FindSubsystem<SubsystemTerrain>(throwOnError: true);
        m_subsystemAudio = project.FindSubsystem<SubsystemAudio>(throwOnError: true);
        m_subsystemParticles = project.FindSubsystem<SubsystemParticles>(throwOnError: true);
        m_sink = sink;
        m_ownPlayer = ownPlayer;
    }

    public int GetCell(Point3 point) {
        return m_subsystemTerrain.Terrain.GetCellValue(point.X, point.Y, point.Z);
    }

    public void WritePredictedCell(Point3 point, int value) {
        m_subsystemTerrain.ApplyPredictedCell(point.X, point.Y, point.Z, value);
    }

    public bool TryResolve(IInventory inventory, out InventoryRef inventoryRef) {
        inventoryRef = default;
        if (!(inventory is Component component) || !(inventory is INetworkComponent networkComponent)) {
            return false;
        }
        if (component.Entity == null || !m_sink.TryGetNetId(component.Entity, out var netId)) {
            return false;
        }
        if (inventory is ComponentInventory || inventory is ComponentCreativeInventory) {
            ComponentMiner componentMiner = component.Entity.FindComponent<ComponentMiner>();
            if (componentMiner == null || componentMiner.Inventory != inventory) {
                return false;
            }
        }
        byte networkKind = (byte)networkComponent.NetworkKind;
        if (!InventoryRef.IsInventoryKind(networkKind)) {
            return false;
        }
        inventoryRef = new InventoryRef {
            NetId = netId,
            Kind = (byte)networkComponent.NetworkKind
        };
        return true;
    }

    public void SetSlot(InventoryRef inventoryRef, int slotIndex, int value, int count) {
        Entity entity = m_sink.GetEntity(inventoryRef.NetId);
        if (entity == null) {
            return;
        }
        foreach (Component component in entity.Components) {
            if (component is INetworkInventory networkInventory && component is INetworkComponent networkComponent && (uint)networkComponent.NetworkKind == inventoryRef.Kind) {
                networkInventory.SetNetworkSlot(slotIndex, value, count);
                break;
            }
        }
    }

    public bool TryGetNetId(ComponentBody body, out int netId) {
        netId = 0;
        if (body == null) {
            return false;
        }
        ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
        ComponentDamage damage = body.Entity.FindComponent<ComponentDamage>();
        if (!IsAliveTarget(health, damage)) {
            return false;
        }
        ComponentPlayer componentPlayer = m_ownPlayer();
        if (componentPlayer != null && (componentPlayer.Entity == body.Entity || body.IsChildOfBody(componentPlayer.ComponentBody) || componentPlayer.ComponentBody.IsChildOfBody(body))) {
            return false;
        }
        return m_sink.TryGetNetId(body.Entity, out netId);
    }

    private static bool IsAliveTarget(ComponentHealth health, ComponentDamage damage) {
        return ActionChecks.IsHitTarget(new HitTargetState {
            HasHealth = (health != null),
            Health = (health?.Health ?? 0f),
            HasDamage = (damage != null),
            Hitpoints = (damage?.Hitpoints ?? 0f)
        });
    }

    public void PlaySound(ActionSound sound) {
        SubsystemAudio subsystemAudio = m_subsystemAudio;
        if (!sound.IsRandom) {
            subsystemAudio.PlaySound(sound.Name, sound.Volume, sound.Pitch, sound.Position, sound.MinDistance, autoDelay: true);
        }
        else {
            subsystemAudio.PlayRandomSound(sound.Name, sound.Volume, sound.Pitch, sound.Position, sound.MinDistance, autoDelay: true);
        }
    }

    public void PlayPlaceSound(Vector3 position) {
        m_subsystemAudio.PlaySound("Audio/BlockPlaced", 1f, 0f, position, 5f, autoDelay: false);
    }

    public void PlayUiClick() {
        AudioManager.PlaySound("Audio/UI/ButtonClick", 1f, 0f, 0f);
    }

    public void ShowHit(Vector3 position, Vector3 velocity, int damage) {
        ComponentPlayer componentPlayer = m_ownPlayer();
        if (componentPlayer != null && damage > 0) {
            m_subsystemParticles.AddParticleSystem(new HitValueParticleSystem(position + velocity * 0.75f, velocity + componentPlayer.ComponentBody.Velocity, Color.White, (-damage).ToString(CultureInfo.InvariantCulture)));
        }
    }

    public void ShowMiss(Vector3 position, Vector3 velocity) {
        ComponentPlayer componentPlayer = m_ownPlayer();
        if (componentPlayer != null) {
            m_subsystemParticles.AddParticleSystem(new HitValueParticleSystem(position + velocity * 0.75f, velocity + componentPlayer.ComponentBody.Velocity, Color.White, "Miss"));
        }
    }

    public void Poke() {
        m_ownPlayer()?.ComponentMiner.Poke(forceRestart: false);
    }

    public void StartDismounting() {
        m_ownPlayer()?.ComponentRider.StartDismounting();
    }
}
