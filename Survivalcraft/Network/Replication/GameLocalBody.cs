using System;
using Engine;
using GameEntitySystem;

namespace Game;

public class GameLocalBody : ILocalBody {
    private readonly Func<ComponentPlayer> m_player;

    private readonly Func<int, Entity> m_findEntity;

    internal ComponentPlayer Player {
        get {
            ComponentPlayer componentPlayer = m_player();
            if (componentPlayer == null || !componentPlayer.Entity.IsAddedToProject) {
                return null;
            }
            return componentPlayer;
        }
    }

    public bool Exists => Player != null;

    public bool IsAlive {
        get {
            ComponentPlayer player = Player;
            if (player != null) {
                return player.ComponentHealth.Health > 0f;
            }
            return false;
        }
    }

    public GameLocalBody(Func<ComponentPlayer> player, Func<int, Entity> findEntity) {
        if (player == null) {
            throw new ArgumentNullException("player");
        }
        if (findEntity == null) {
            throw new ArgumentNullException("findEntity");
        }
        m_player = player;
        m_findEntity = findEntity;
    }

    public void GetState(out PlayerBodyState state) {
        state = default;
        ComponentPlayer player = Player;
        if (player != null) {
            ComponentBody componentBody = player.ComponentBody;
            ComponentLocomotion componentLocomotion = player.ComponentLocomotion;
            state.Position = componentBody.Position;
            state.Velocity = componentBody.Velocity;
            state.Yaw = componentBody.Rotation.ToYawPitchRoll().X;
            state.LookAngles = componentLocomotion.LookAngles;
            byte b = 0;
            if (componentBody.TargetCrouchFactor > 0f) {
                b |= 1;
            }
            if (componentLocomotion.IsCreativeFlyEnabled) {
                b |= 2;
            }
            if (componentLocomotion.LadderValue.HasValue) {
                b |= 8;
            }
            if (componentLocomotion.JumpOrder > 0f || (componentBody.ParentBody != null && player.ComponentRider != null && player.ComponentRider.IsDismounting)) {
                b |= 4;
            }
            state.Flags = b;
            PlayerInput playerInput = player.ComponentInput?.PlayerInput ?? default(PlayerInput);
            state.Move = playerInput.Move;
            state.MountTurn = ((componentBody.ParentBody != null) ? playerInput.Look.X : 0f);
        }
    }

    public bool Mount(int mountNetId) {
        ComponentPlayer player = Player;
        ComponentMount componentMount = m_findEntity(mountNetId)?.FindComponent<ComponentMount>();
        if (player == null || componentMount == null) {
            return false;
        }
        ComponentRider componentRider = player.ComponentRider;
        if (componentRider.Mount != componentMount) {
            if (componentRider.Mount != null || componentRider.IsDismounting) {
                componentRider.Detach();
            }
            componentRider.StartMounting(componentMount);
            if (componentRider.Mount != componentMount) {
                return false;
            }
        }
        return true;
    }

    public bool IsRiding(int mountNetId) {
        ComponentPlayer player = Player;
        ComponentMount componentMount = m_findEntity(mountNetId)?.FindComponent<ComponentMount>();
        if (player == null || componentMount == null) {
            return false;
        }
        return player.ComponentRider.Mount == componentMount;
    }

    public void Dismount() {
        Player?.ComponentRider.Detach();
    }

    public void Snap(Vector3 position, Vector3 velocity, float yaw) {
        ComponentPlayer player = Player;
        if (player != null) {
            player.ComponentBody.Position = position;
            player.ComponentBody.Velocity = velocity;
            if (!float.IsNaN(yaw) && !float.IsInfinity(yaw)) {
                player.ComponentBody.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
            }
        }
    }

    public void SetVelocity(Vector3 velocity) {
        ComponentPlayer player = Player;
        if (player != null) {
            player.ComponentBody.Velocity = velocity;
        }
    }

    public void DirectMove(Vector3 delta) {
        Player?.ComponentBody.ApplyNetworkDirectMove(delta);
    }

    public void ApplyImpulse(Vector3 impulse, float shaking, float stun) {
        ComponentPlayer player = Player;
        if (player != null) {
            if (impulse != Vector3.Zero) {
                player.ComponentBody.ApplyImpulse(impulse);
            }
            if (shaking > 0f) {
                player.ComponentBody.ApplyShaking(shaking);
            }
            if (player.ComponentLocomotion.StunTime < stun) {
                player.ComponentLocomotion.StunTime = stun;
            }
        }
    }
}
