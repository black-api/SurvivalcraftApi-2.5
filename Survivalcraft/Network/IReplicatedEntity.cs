using System.Collections.Generic;
using Engine;
using GameEntitySystem;

namespace Game;

public interface IReplicatedEntity {
    Entity Entity { get; }

    int TemplateIndex { get; }

    int PlayerIndex { get; }

    bool PlaysIntro { get; }

    Point3 Coordinates { get; }

    ComponentBlockEntity ComponentBlockEntity { get; }

    IList<INetworkComponent> Components { get; }

    IReplicatedEntity Parent { get; }

    bool IsBlockEntity { get; }

    NetworkClient Owner { get; }

    bool IsVisibleToOthers { get; }

    EntityInterestKind InterestKind { get; }

    Vector3 Position { get; }

    void GetPose(out EntityPose pose);

    void CaptureSpawnValues(List<EntitySpawnValue> values);

    bool IsOpenFor(NetworkClient client);
}
