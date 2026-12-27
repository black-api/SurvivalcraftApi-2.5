using System;
using System.Collections.Generic;
using System.Linq;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game;

public class GameEntitySink : IEntitySink {
    public class SpawnedEntity {
        public Entity Entity;

        public int PlayerIndex;

        public bool IsOwn;

        public bool IsBlockEntity;

        public ComponentBody Body;

        public ComponentLocomotion Locomotion;

        public ComponentMiner Miner;

        public ComponentCreatureModel Model;

        public readonly Dictionary<byte, INetworkComponent> Components = new Dictionary<byte, INetworkComponent>();
    }

    private readonly Project m_project;

    private readonly SubsystemPlayers m_subsystemPlayers;

    private readonly SubsystemBlockEntities m_subsystemBlockEntities;

    private readonly Dictionary<int, SpawnedEntity> m_entities = new Dictionary<int, SpawnedEntity>();

    private readonly Dictionary<Entity, int> m_netIds = new Dictionary<Entity, int>();

    private bool poseFailureLogged;

    public int Count => m_entities.Count;

    public GameEntitySink(Project project) {
        if (project == null) {
            throw new ArgumentNullException("project");
        }
        m_project = project;
        m_subsystemPlayers = project.FindSubsystem<SubsystemPlayers>(throwOnError: true);
        m_subsystemBlockEntities = project.FindSubsystem<SubsystemBlockEntities>(throwOnError: true);
    }

    public bool TryGetNetId(Entity entity, out int netId) {
        netId = 0;
        if (entity == null) {
            return false;
        }
        return m_netIds.TryGetValue(entity, out netId);
    }

    public Entity GetEntity(int netId) {
        if (!m_entities.TryGetValue(netId, out var value)) {
            return null;
        }
        return value.Entity;
    }

    public bool IsBlockEntity(int netId) {
        if (m_entities.TryGetValue(netId, out var value)) {
            return value.IsBlockEntity;
        }
        return false;
    }

    public bool HasEntity(int playerIndex) {
        if (playerIndex < 0) {
            return false;
        }
        foreach (SpawnedEntity value in m_entities.Values) {
            if (value.PlayerIndex == playerIndex) {
                return true;
            }
        }
        return false;
    }

    public bool CanSpawn(ref EntitySpawnEntry entry, out string reason) {
        reason = CheckSpawnTemplate(entry, out var playerClass);
        if (reason != null) {
            return false;
        }
        if (m_entities.ContainsKey(entry.NetId)) {
            reason = $"NetId {entry.NetId} already present";
            return false;
        }
        if (entry.IsBlockEntity) {
            if (m_subsystemBlockEntities.GetBlockEntity(entry.Coordinates.X, entry.Coordinates.Y, entry.Coordinates.Z) != null) {
                reason = $"A second block entity at {entry.Coordinates}";
                return false;
            }
            return true;
        }
        if (playerClass.HasValue) {
            PlayerData playerData = FindPlayerData(entry.PlayerIndex);
            if (playerData == null) {
                reason = $"Unknown PlayerIndex {entry.PlayerIndex}";
            }
            else if (playerData.PlayerClass != playerClass.Value) {
                reason = $"Template {NetNameTable.NameOf(entry.TemplateIndex)} does not match the class {playerData.PlayerClass} of player {entry.PlayerIndex}";
            }
            else if (entry.IsYours != playerData.IsLocal) {
                reason = $"IsYours {entry.IsYours} for player {entry.PlayerIndex}";
            }
            else if (playerData.ComponentPlayer != null || HasEntity(entry.PlayerIndex)) {
                reason = $"A second entity for player {entry.PlayerIndex}";
            }
        }
        return reason == null;
    }

    public static string CheckSpawnTemplate(EntitySpawnEntry entry, out PlayerClass? playerClass) {
        playerClass = null;
        string text = NetNameTable.NameOf(entry.TemplateIndex);
        if (text == null || !NetNameTable.IsAllowedOnWire(entry.TemplateIndex)) {
            return "Unknown entity template index " + entry.TemplateIndex;
        }
        string text2 = CheckTemplate(text, entry.IsBlockEntity, entry.TemplateIndex);
        if (text2 != null || entry.IsBlockEntity) {
            return text2;
        }
        PlayerClass? playerClass2 = NetNameTable.GetPlayerClass(entry.TemplateIndex);
        if (playerClass2.HasValue) {
            PlayerClass valueOrDefault = playerClass2.GetValueOrDefault();
            playerClass = valueOrDefault;
            if (entry.SpawnValues == null) {
                return null;
            }
            return "Player template with non-player spawn values";
        }
        if (entry.PlayerIndex != 0 || entry.IsYours || entry.PlayIntro) {
            return "Non-player template with a player index or flags";
        }
        ValuesDictionary bodyTemplate = NetNameTable.GetBodyTemplate(text);
        if (bodyTemplate == null) {
            return "Template " + text + " has no replicable body";
        }
        if (entry.SpawnValues == null) {
            return "Non-player spawn has no filtered values";
        }
        return EntitySpawnValues.Check(entry.SpawnValues, bodyTemplate);
    }

    public static string CheckTemplate(string templateName, bool isBlockEntity, int templateIndex) {
        bool flag = GameEntityHost.IsBlockEntityTemplate(templateName);
        if (isBlockEntity && !flag) {
            return $"Template {templateIndex} is not a block-entity template";
        }
        if (!isBlockEntity & flag) {
            return $"Block-entity template {templateIndex} without the BlockEntity flag";
        }
        return null;
    }

    public void Spawn(ref EntitySpawnEntry entry) {
        if (entry.IsBlockEntity) {
            SpawnBlockEntity(entry);
            return;
        }
        string entityTemplateName = NetNameTable.NameOf(entry.TemplateIndex);
        bool hasValue = NetNameTable.GetPlayerClass(entry.TemplateIndex).HasValue;
        ValuesDictionary valuesDictionary;
        if (hasValue) {
            valuesDictionary = new ValuesDictionary { {
                "Player",
                new ValuesDictionary { { "PlayerIndex", entry.PlayerIndex } }
            } };
            ValuesDictionary valuesDictionary2 = new ValuesDictionary();
            byte value = ((entry.IsYours && entry.PlayIntro) ? ((byte)1) : ((byte)0));
            valuesDictionary2.Add("PlayIntro", value != 0);
            valuesDictionary.Add("Intro", valuesDictionary2);
        }
        else {
            valuesDictionary = EntitySpawnValues.CreateOverrides(in entry);
        }
        ValuesDictionary valuesDictionary3 = DatabaseManager.FindEntityValuesDictionary(entityTemplateName, throwIfNotFound: true);
        Entity entity = null;
        if (valuesDictionary3 != null) {
            ValuesDictionary valuesDictionary4 = valuesDictionary3.Copy();
            valuesDictionary4.ApplyOverrides(valuesDictionary);
            entity = m_project.CreateEntity(valuesDictionary4);
        }
        try {
            SpawnedEntity spawnedEntity = new SpawnedEntity {
                Entity = entity,
                PlayerIndex = (hasValue ? entry.PlayerIndex : (-1)),
                IsOwn = entry.IsYours,
                Body = entity.FindComponent<ComponentBody>(throwOnError: true),
                Locomotion = entity.FindComponent<ComponentLocomotion>(),
                Miner = entity.FindComponent<ComponentMiner>(),
                Model = entity.FindComponent<ComponentCreatureModel>()
            };
            foreach (Component component in entity.Components) {
                if (component is INetworkComponent networkComponent && !spawnedEntity.Components.ContainsKey((byte)networkComponent.NetworkKind)) {
                    spawnedEntity.Components.Add((byte)networkComponent.NetworkKind, networkComponent);
                }
            }
            ComponentBody body = spawnedEntity.Body;
            body.IsMirrored = !entry.IsYours;
            if (hasValue) {
                body.Position = NetSerialization.ClampPosition(entry.Position);
                body.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, NetSerialization.NormalizeYaw(entry.Yaw));
            }
            if (entry.States != null) {
                for (int i = 0; i < entry.States.Count; i++) {
                    ComponentStateEntry state = entry.States[i];
                    EntityMirror.ApplyComponentState(FindComponent(spawnedEntity, state.Kind), in state);
                }
            }
            if (entry.IsYours) {
                ComponentPlayer player = entity.FindComponent<ComponentPlayer>();
                SetInteractingPlayer(entity, player);
            }
            Add(entry.NetId, spawnedEntity);
            if (entry.ParentNetId != 0) {
                SetParent(entry.NetId, entry.ParentNetId);
            }
        }
        catch (Exception) {
            if (!entity.IsAddedToProject) {
                entity.Dispose();
            }
            throw;
        }
    }

    private void SpawnBlockEntity(EntitySpawnEntry entry) {
        string entityTemplateName = NetNameTable.NameOf(entry.TemplateIndex);
        ValuesDictionary overridesValuesDictionary = new ValuesDictionary { {
            "BlockEntity",
            new ValuesDictionary { { "Coordinates", entry.Coordinates } }
        } };
        ValuesDictionary valuesDictionary = DatabaseManager.FindEntityValuesDictionary(entityTemplateName, throwIfNotFound: true);
        Entity entity = null;
        if (valuesDictionary != null) {
            ValuesDictionary valuesDictionary2 = valuesDictionary.Copy();
            valuesDictionary2.ApplyOverrides(overridesValuesDictionary);
            entity = m_project.CreateEntity(valuesDictionary2);
        }
        try {
            SpawnedEntity spawnedEntity = new SpawnedEntity {
                Entity = entity,
                PlayerIndex = -1,
                IsBlockEntity = true
            };
            foreach (Component component in entity.Components) {
                if (component is INetworkComponent networkComponent && !spawnedEntity.Components.ContainsKey((byte)networkComponent.NetworkKind)) {
                    spawnedEntity.Components.Add((byte)networkComponent.NetworkKind, networkComponent);
                }
            }
            if (entry.States != null) {
                for (int i = 0; i < entry.States.Count; i++) {
                    ComponentStateEntry state = entry.States[i];
                    EntityMirror.ApplyComponentState(FindComponent(spawnedEntity, state.Kind), in state);
                }
            }
            ComponentPlayer player = m_subsystemPlayers.PlayersData.FirstOrDefault((PlayerData p) => p.IsLocal)?.ComponentPlayer;
            SetInteractingPlayer(entity, player);
            Add(entry.NetId, spawnedEntity);
        }
        catch (Exception) {
            if (!entity.IsAddedToProject) {
                entity.Dispose();
            }
            throw;
        }
    }

    private void Add(int netId, SpawnedEntity spawned) {
        m_entities.Add(netId, spawned);
        m_netIds[spawned.Entity] = netId;
        try {
            m_project.AddEntity(spawned.Entity);
        }
        catch (Exception) {
            m_entities.Remove(netId);
            m_netIds.Remove(spawned.Entity);
            throw;
        }
    }

    private static void SetInteractingPlayer(Entity entity, ComponentPlayer player) {
        if (player == null) {
            return;
        }
        foreach (Component component in entity.Components) {
            if (component is ComponentInventoryBase componentInventoryBase) {
                componentInventoryBase.InteractingPlayer = player;
            }
        }
    }

    public void Despawn(int netId) {
        if (m_entities.TryGetValue(netId, out var value)) {
            m_entities.Remove(netId);
            m_netIds.Remove(value.Entity);
            if (value.Entity.IsAddedToProject) {
                m_project.RemoveEntity(value.Entity, disposeEntity: true);
            }
        }
    }

    public void ApplyState(int netId, ref ComponentStateEntry state) {
        if (!m_entities.TryGetValue(netId, out var value)) {
            throw new InvalidOperationException("State for unknown NetId " + netId + ".");
        }
        EntityMirror.ApplyComponentState(FindComponent(value, state.Kind), in state);
    }

    public void SetParent(int netId, int parentNetId) {
        if (!m_entities.TryGetValue(netId, out var value)) {
            throw new InvalidOperationException("Parent for unknown NetId " + netId + ".");
        }
        if (value.IsOwn || value.IsBlockEntity || value.Body == null) {
            return;
        }
        ComponentBody parentBody = null;
        if (parentNetId != 0) {
            if (!m_entities.TryGetValue(parentNetId, out var value2) || value2.Body == null) {
                throw new InvalidOperationException("Parent NetId " + parentNetId + " is no body.");
            }
            parentBody = value2.Body;
        }
        value.Body.ParentBody = parentBody;
    }

    public void SetPose(int netId, ref EntityPose pose) {
        if (!m_entities.TryGetValue(netId, out var value) || value.IsOwn || value.IsBlockEntity) {
            return;
        }
        try {
            float angle = NetSerialization.NormalizeYaw(pose.Yaw);
            Quaternion rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle);
            value.Body.SetMirroredPose(pose.Position, rotation, Finite(pose.Velocity), (pose.Flags & 1) != 0, MathUtils.Saturate(Finite(pose.CrouchFactor)));
            if (value.Locomotion != null) {
                Vector2? walkOrder = null;
                if ((pose.Flags & 8) != 0 && pose.LastWalkOrder != Vector2.Zero) {
                    walkOrder = pose.LastWalkOrder;
                }
                value.Locomotion.SetMirroredState(Finite(pose.LookAngles.X), Finite(pose.LookAngles.Y), Finite(pose.LastTurnOrderX), walkOrder, (pose.Flags & 4) != 0, (pose.Flags & 2) != 0);
            }
            if (value.Miner != null) {
                value.Miner.SetMirroredPokingPhase(pose.PokingPhase);
            }
            if (value.Model != null && (pose.Flags & 0x10) != 0) {
                value.Model.AttackOrder = true;
            }
        }
        catch (Exception arg) {
            if (!poseFailureLogged) {
                poseFailureLogged = true;
                Log.Error($"Pose of NetId {netId} not applied: {arg} (Net/Entities)");
            }
        }
    }

    private PlayerData FindPlayerData(int playerIndex) {
        ReadOnlyList<PlayerData> playersData = m_subsystemPlayers.PlayersData;
        for (int i = 0; i < playersData.Count; i++) {
            if (playersData[i].PlayerIndex == playerIndex) {
                return playersData[i];
            }
        }
        return null;
    }

    private static INetworkComponent FindComponent(SpawnedEntity spawned, NetComponentKind kind) {
        if (!spawned.Components.TryGetValue((byte)kind, out var value)) {
            throw new InvalidOperationException($"No component of kind {kind}.");
        }
        return value;
    }

    private static float Finite(float value) {
        if (!float.IsNaN(value) && !float.IsInfinity(value)) {
            return value;
        }
        return 0f;
    }

    private static Vector2 Finite(Vector2 value) {
        return new Vector2(Finite(value.X), Finite(value.Y));
    }

    private static Vector3 Finite(Vector3 value) {
        return new Vector3(Finite(value.X), Finite(value.Y), Finite(value.Z));
    }
}
