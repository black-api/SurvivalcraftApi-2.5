namespace Game;

internal static class CreatureInterest {
    public static float GetRadius(EntityInterestKind kind, bool leaving, float playerRadius) {
        switch (kind) {
        case EntityInterestKind.Creature:
            if (!leaving) {
                return 56f;
            }
            return 64f;
        case EntityInterestKind.OtherBody:
            if (!leaving) {
                return 96f;
            }
            return 112f;
        default:
            return playerRadius;
        }
    }

    public static bool TryGetRoot(IReplicatedEntity entity, out IReplicatedEntity root) {
        root = entity;
        int num = 0;
        for (IReplicatedEntity parent = root.Parent; parent != null; parent = root.Parent) {
            if (num == 2 || parent.IsBlockEntity) {
                return false;
            }
            root = parent;
            num++;
        }
        return true;
    }

    public static double GetSnapshotInterval(float distance) {
        if (distance < 16f) {
            return 0.05;
        }
        if (distance < 40f) {
            return 0.2;
        }
        return 0.1;
    }
}
