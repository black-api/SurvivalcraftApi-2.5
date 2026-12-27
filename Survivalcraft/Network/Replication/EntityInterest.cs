using System;
using Engine;

namespace Game;

public sealed class EntityInterest {
    private double m_nextPassTime = double.NaN;

    private bool m_forcePass;

    public NetworkClient Client { get; set; }

    public int Order { get; set; }

    public bool HasViewer { get; set; }

    public Vector3 Centre { get; set; }

    public float SendRadius { get; set; }

    public double NextPassTime => m_nextPassTime;

    public float EnterRadius => GetEnterRadius(SendRadius);

    public float LeaveRadius => GetLeaveRadius(SendRadius);

    public int StaggerSlots => 5;

    public EntityInterest(NetworkClient client, int order) {
        Client = client;
        Order = order;
    }

    public static float GetEnterRadius(float sendRadius) {
        if (float.IsNaN(sendRadius) || sendRadius < 0f) {
            sendRadius = 0f;
        }
        if (!(sendRadius > 160f)) {
            return sendRadius;
        }
        return 160f;
    }

    public static float GetLeaveRadius(float sendRadius) {
        return GetEnterRadius(sendRadius) + 16f;
    }

    public static float GetDistanceXZ(Vector3 a, Vector3 b) {
        float num = a.X - b.X;
        float num2 = a.Z - b.Z;
        return MathF.Sqrt(num * num + num2 * num2);
    }

    public void SetViewer(Vector3 centre, float sendRadius) {
        if (!HasViewer) {
            m_forcePass = true;
        }
        HasViewer = true;
        Centre = centre;
        SendRadius = sendRadius;
    }

    public bool TakePass(double time) {
        if (double.IsNaN(m_nextPassTime)) {
            int staggerSlots = StaggerSlots;
            int num = Order % staggerSlots;
            m_nextPassTime = ((double)num / (double)staggerSlots + 1.0) * 0.25 + time;
        }
        else if (m_nextPassTime - 1E-06 <= time) {
            m_nextPassTime += 0.25;
            if (m_nextPassTime <= time) {
                m_nextPassTime = time + 0.25;
            }
        }
        else if (!m_forcePass) {
            return false;
        }
        m_forcePass = false;
        return true;
    }

    public bool IsRelevant(IReplicatedEntity entity, bool leaving) {
        if (entity.IsBlockEntity) {
            if (Client != null) {
                return entity.IsOpenFor(Client);
            }
            return false;
        }
        if (!CreatureInterest.TryGetRoot(entity, out var root)) {
            return false;
        }
        return IsRelevant(entity, root, leaving);
    }

    internal bool IsRelevant(IReplicatedEntity entity, IReplicatedEntity root, bool leaving) {
        if (entity.Owner == Client && Client != null) {
            return true;
        }
        if (!entity.IsVisibleToOthers) {
            return false;
        }
        if (root.Owner == Client && Client != null) {
            return true;
        }
        if (!HasViewer || !root.IsVisibleToOthers) {
            return false;
        }
        EntityInterestKind kind = ((!HasPlayer(entity, root)) ? root.InterestKind : EntityInterestKind.Player);
        float playerRadius = (leaving ? GetLeaveRadius(SendRadius) : GetEnterRadius(SendRadius));
        float radius = CreatureInterest.GetRadius(kind, leaving, playerRadius);
        Vector3 position = root.Position;
        float num = position.X - Centre.X;
        float num2 = position.Z - Centre.Z;
        return num * num + num2 * num2 <= radius * radius;
    }

    private static bool HasPlayer(IReplicatedEntity entity, IReplicatedEntity root) {
        if (entity != null) {
            int num = 4;
            do {
                if (--num == 0) {
                    return false;
                }
                if (entity.InterestKind == EntityInterestKind.Player) {
                    return true;
                }
                if (entity == root) {
                    return false;
                }
                entity = entity.Parent;
            }
            while (entity != null);
            return false;
        }
        return false;
    }
}
