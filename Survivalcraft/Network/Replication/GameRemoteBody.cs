using System;
using Engine;

namespace Game;

public class GameRemoteBody : IRemoteBody {
    private readonly Func<ComponentPlayer> m_player;

    private readonly SubsystemGameInfo m_subsystemGameInfo;

    private Vector2 m_modelWalkOrder;

    private float m_modelTurnOrderX;

    private ComponentPlayer Player {
        get {
            ComponentPlayer componentPlayer = m_player();
            if (componentPlayer == null || !componentPlayer.Entity.IsAddedToProject) {
                return null;
            }
            return componentPlayer;
        }
    }

    public bool Exists => Player != null;

    public Vector3 Position => Player?.ComponentBody.Position ?? Vector3.Zero;

    public bool IsAlive {
        get {
            ComponentPlayer player = Player;
            if (player != null) {
                return player.ComponentHealth.Health > 0f;
            }
            return false;
        }
    }

    public bool IsCreative => m_subsystemGameInfo.WorldSettings.GameMode == GameMode.Creative;

    public bool IsAirborne {
        get {
            ComponentPlayer player = Player;
            if (player == null) {
                return false;
            }
            ComponentBody componentBody = player.ComponentBody;
            if (!componentBody.StandingOnValue.HasValue && componentBody.StandingOnBody == null && componentBody.ImmersionDepth <= 0f && !player.ComponentLocomotion.LadderValue.HasValue) {
                return componentBody.ParentBody == null;
            }
            return false;
        }
    }

    public bool IsImmersed {
        get {
            ComponentPlayer player = Player;
            if (player != null) {
                return player.ComponentBody.ImmersionDepth > 0f;
            }
            return false;
        }
    }

    public float BaseWalkCap {
        get {
            ComponentPlayer player = Player;
            if (player == null) {
                return 0f;
            }
            return MathUtils.Max(player.ComponentLocomotion.WalkSpeed, player.ComponentLocomotion.SwimSpeed);
        }
    }

    public float SpeedFactor {
        get {
            ComponentPlayer player = Player;
            if (player == null || player.ComponentLevel == null) {
                return 1f;
            }
            return player.ComponentLevel.SpeedFactor;
        }
    }

    public bool IsOnLadder => Player?.ComponentLocomotion.LadderValue.HasValue ?? false;

    public float CreativeFlySpeed => Player?.ComponentLocomotion.CreativeFlySpeed ?? 0f;

    public float JumpSpeed => Player?.ComponentLocomotion.JumpSpeed ?? 0f;

    public float VerticalVelocity => Player?.ComponentBody.Velocity.Y ?? 0f;

    public Vector3 Velocity => Player?.ComponentBody.Velocity ?? Vector3.Zero;

    public float Yaw => Player?.ComponentBody.Rotation.ToYawPitchRoll().X ?? 0f;

    public int MountNetId => 0;

    public bool IsInvulnerable {
        set {
            ComponentPlayer player = Player;
            if (player != null) {
                player.ComponentHealth.IsInvulnerable = value || m_subsystemGameInfo.WorldSettings.GameMode == GameMode.Creative;
            }
        }
    }

    public GameRemoteBody(Func<ComponentPlayer> player, SubsystemGameInfo subsystemGameInfo) {
        if (player == null) {
            throw new ArgumentNullException("player");
        }
        if (subsystemGameInfo == null) {
            throw new ArgumentNullException("subsystemGameInfo");
        }
        m_player = player;
        m_subsystemGameInfo = subsystemGameInfo;
    }

    public float? FloorHeightWithin(float maxDistance) {
        return Player?.ComponentBody.FloorHeightWithin(maxDistance);
    }

    public void Chase(Vector3 target, float interval, float horizontalCap, float upCap, float downCap) {
        Player?.ComponentBody.Chase(target, interval, horizontalCap, upCap, downCap);
    }

    public void SetReportedVelocity(Vector3 velocity) {
        ComponentPlayer player = Player;
        if (player != null) {
            player.ComponentBody.ReportedVelocity = velocity;
        }
    }

    public void SetLandingSpeedHint(float speed) {
        ComponentPlayer player = Player;
        if (player != null) {
            player.ComponentBody.LandingSpeedHint = speed;
        }
    }

    public void SetContactDirection(Vector2 direction) {
        ComponentPlayer player = Player;
        if (player != null) {
            player.ComponentBody.ContactDirection = direction;
        }
    }

    public void StopChase() {
        ComponentPlayer player = Player;
        if (player != null) {
            player.ComponentBody.StopChase(player.ComponentHealth.Health > 0f);
            if (player.ComponentInput != null) {
                player.ComponentInput.ClearNetworkInput();
            }
        }
        ClearModelOrders(player);
    }

    public void Hold() {
        ComponentPlayer player = Player;
        if (player != null) {
            ComponentBody componentBody = player.ComponentBody;
            if (componentBody.ParentBody != null) {
                StopChase();
                player.ComponentBody.ParentBody.Entity.FindComponent<ComponentSteedBehavior>()?.StopRiding();
                return;
            }
            componentBody.PutAt(componentBody.Position, Vector3.Zero);
        }
        ClearModelOrders(player);
    }

    public void SetLook(float yaw, float angularSpeed, Vector2 lookAngles) {
        ComponentPlayer player = Player;
        if (player != null) {
            if (!float.IsNaN(yaw) && !float.IsInfinity(yaw)) {
                player.ComponentBody.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
            }
            if (!float.IsNaN(lookAngles.X) && !float.IsInfinity(lookAngles.X) && !float.IsNaN(lookAngles.Y) && !float.IsInfinity(lookAngles.Y)) {
                player.ComponentLocomotion.SetNetworkLook(lookAngles);
            }
            float turnSpeed = player.ComponentLocomotion.TurnSpeed;
            float modelTurnOrderX = ((!(turnSpeed <= 0f) && !float.IsNaN(angularSpeed) && !float.IsInfinity(angularSpeed)) ? Math.Clamp((0f - angularSpeed) / turnSpeed, -1f, 1f) : 0f);
            m_modelTurnOrderX = modelTurnOrderX;
            ApplyModelOrders(player);
        }
    }

    public void SetModelMove(Vector3 direction) {
        float num = direction.X * direction.X + direction.Z * direction.Z;
        float num2 = direction.X;
        float num3 = direction.Z;
        if (float.IsNaN(num) || float.IsInfinity(num)) {
            num2 = 0f;
            num3 = 0f;
        }
        else if (num > 1f) {
            float num4 = 1f / MathF.Sqrt(num);
            num2 *= num4;
            num3 *= num4;
        }
        m_modelWalkOrder = new Vector2(num2, num3);
        ApplyModelOrders(Player);
    }

    private void ApplyModelOrders(ComponentPlayer player) {
        if (player != null) {
            ComponentLocomotion componentLocomotion = player.ComponentLocomotion;
            float num = ((player.ComponentBody.CrouchFactor > 0f) ? 0.66f : 1f);
            componentLocomotion.SetNetworkModelOrders(new Vector2(m_modelWalkOrder.X * num, m_modelWalkOrder.Y * num), m_modelTurnOrderX);
        }
    }

    private void ClearModelOrders(ComponentPlayer player) {
        m_modelWalkOrder = Vector2.Zero;
        m_modelTurnOrderX = 0f;
        ApplyModelOrders(player);
    }

    public void SetInput(Vector3 move, bool jump, PlayerBodyFlags flags) {
        ComponentPlayer player = Player;
        if (player != null) {
            player.ComponentInput.SetNetworkInput(move, jump);
            player.ComponentBody.TargetCrouchFactor = (int)(flags & PlayerBodyFlags.Crouch);
            player.ComponentLocomotion.IsCreativeFlyEnabled = (flags & PlayerBodyFlags.CreativeFly) != 0 && m_subsystemGameInfo.WorldSettings.GameMode == GameMode.Creative;
            player.ComponentLocomotion.SetNetworkLadder((flags & PlayerBodyFlags.OnLadder) != 0);
        }
    }

    public bool PlayJump(float floorHeight, bool silent) {
        return Player?.ComponentLocomotion.PlayNetworkJump(floorHeight, silent) ?? false;
    }

    public void PutAt(Vector3 position, Vector3 velocity) {
        Player?.ComponentBody.PutAt(position, velocity);
    }

    public bool TakeServerMove() {
        return Player?.ComponentBody.TakeServerMove() ?? false;
    }

    public Vector3 TakeMovingBlockMotion(out float duration) {
        duration = 0f;
        return Player?.ComponentBody.TakeMovingBlockMotion(out duration) ?? Vector3.Zero;
    }

    public void ShiftChaseTarget(Vector3 delta) {
        Player?.ComponentBody.ShiftChaseTarget(delta);
    }

    public void Detach() {
        Player?.ComponentRider.Detach();
    }

    public void SetMountedInput(Vector3 move, bool jump, float yaw, float pitch) {
        ComponentPlayer player = Player;
        if (player != null) {
            player.ComponentInput.SetNetworkInput(move, jump, yaw);
            if (!float.IsNaN(pitch) && !float.IsInfinity(pitch)) {
                player.ComponentLocomotion.SetNetworkLook(new Vector2(player.ComponentLocomotion.LookAngles.X, pitch));
            }
            ClearModelOrders(player);
        }
    }
}
