using System.Collections.Generic;
using Engine;

namespace Game;

public struct EntitySpawnEntry {
    public int NetId;

    public int TemplateIndex;

    public int PlayerIndex;

    public Vector3 Position;

    public Point3 Coordinates;

    public float Yaw;

    public bool IsYours;

    public bool PlayIntro;

    public bool IsBlockEntity;

    public int ParentNetId;

    public List<EntitySpawnValue> SpawnValues;

    public List<ComponentStateEntry> States;
}
