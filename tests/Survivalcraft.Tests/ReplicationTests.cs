using System;
using System.Net;
using Game;
using Engine;
using System.Reflection;
class ReplicationTests
{
    static int pass;
    static void Check(bool v, string tag)
    {
        if (!v)
            throw new Exception(tag);
        Console.WriteLine("PASS " + tag);
        pass++;
    }
    static void CheckSpawnComponents()
    {
        GameEntitySystem.Component[] components =
        {
            new ComponentHealth(), new ComponentClothing(), new ComponentMiner(), new ComponentSleep(),
            new ComponentInventory(), new ComponentCreativeInventory(), new ComponentCraftingTable(),
            new ComponentChest(), new ComponentFurnace(), new ComponentDispenser(), new ComponentOnFire(),
            new ComponentLocomotion(), new ComponentSpawn()
        };
        var registered = new System.Collections.Generic.Dictionary<NetComponentKind, INetworkComponent>();
        foreach (var component in components)
            if (component is INetworkComponent network)
                registered.Add(network.NetworkKind, network);

        // Body is a parent change in an update, never a spawn component.
        for (int i = 0; i <= byte.MaxValue; i++)
        {
            var kind = (NetComponentKind)i;
            if (kind != NetComponentKind.Body && EntityStateMessage.IsDefinedKind((byte)i))
                Check(registered.ContainsKey(kind), $"spawn component {kind} registered");
        }

        var writer = new Comms.Writer();
        LocomotionNetState.Write(writer, LocomotionNetState.FromValues(4, 7, 2, Vector3.UnitY, null));
        var message = new EntitySpawnMessage();
        for (int i = 0; i < 16; i++)
            message.Entries.Add(new EntitySpawnEntry
            {
                NetId = 1825 + i, TemplateIndex = i, SpawnValues = [],
                States = [new ComponentStateEntry(NetComponentKind.Locomotion, writer.GetBytes())]
            });
        var packet = new Comms.Writer();
        message.Write(packet);
        var received = new EntitySpawnMessage();
        received.Read(new Comms.Reader(packet.GetBytes()));
        Check(received.Entries.Count == 16, "full batch of non-player spawns decoded");
        foreach (var entry in received.Entries)
        {
            var spawn = entry.States[0];
            var instance = new ComponentLocomotion();
            EntityMirror.ApplyComponentState(instance, in spawn);
            Check(spawn.Kind == instance.NetworkKind && instance.WalkSpeed == 4 && instance.FlySpeed == 7
                && instance.SwimSpeed == 2 && instance.FlyOrder == Vector3.UnitY, $"locomotion spawn {entry.NetId}");
        }
        var movement = registered[NetComponentKind.Locomotion];
        var target = (ComponentLocomotion)movement;
        EntityMirror.ApplyComponentState(movement, received.Entries[0].States[0]);
        movement.CommitNetworkState();
        Check(movement.GetNetworkChanges() == NetworkChanges.None, "locomotion baseline committed");
        writer = new Comms.Writer();
        LocomotionNetState.Write(writer, LocomotionNetState.FromValues(3, 0, 5, null, Vector3.UnitX));
        var update = new ComponentStateEntry(NetComponentKind.Locomotion, writer.GetBytes());
        EntityMirror.ApplyComponentState(movement, in update);
        Check(target.FlyOrder == null && target.SwimOrder == Vector3.UnitX
            && movement.GetNetworkChanges() == NetworkChanges.Public, "locomotion update replaces orders");
    }

    public static void Run()
    {
        CheckSpawnComponents();
        ClientTests.CheckEntityInterpolation();
        Check(!LocalAddresses.IsLocalNetwork(IPAddress.Loopback), "discovery excludes loopback");
        Check(LocalAddresses.IsLocalNetwork(IPAddress.Parse("10.22.35.42")), "private IPv4");
        Check(!LocalAddresses.IsLocalNetwork(IPAddress.Parse("fe80::1")), "unscoped IPv6");
        Check(LocalAddresses.IsLocalNetwork(IPAddress.Parse("fe80::1%3")), "scoped IPv6");
        Check(LocalAddresses.IsLocalNetwork(IPAddress.Parse("fd00::1")), "unique local IPv6");
        Check(!LocalAddresses.IsOnSubnet(IPAddress.Loopback, new LocalSubnet(IPAddress.Loopback, 0)), "no default subnet");
        Check(LocalAddresses.IsOnSubnet(IPAddress.Parse("10.0.0.33"), new LocalSubnet(IPAddress.Parse("10.0.0.32"), 27)), "partial byte same subnet");
        Check(!LocalAddresses.IsOnSubnet(IPAddress.Parse("10.0.0.65"), new LocalSubnet(IPAddress.Parse("10.0.0.32"), 27)), "partial byte different subnet");
        var ep = typeof(LocalAddresses).GetMethod("IsLocalEndpoint", BindingFlags.Static | BindingFlags.NonPublic).CreateDelegate<Func<IPEndPoint, bool>>();
        Check(!ep(null) && !ep(new IPEndPoint(IPAddress.Parse("10.0.0.1"), 0)) && ep(new IPEndPoint(IPAddress.Parse("10.0.0.1"), 80)), "discovery requires positive port");
        MessageRegistry.Initialize();
        var pool = MessageRegistry.Get(typeof(TimeSyncMessage));
        var b = new NetBundler(null);
        b.Held.Enqueue(new NetBundler.HeldEntry { Message = pool.Rent(), Info = pool });
        b.Held.Enqueue(new NetBundler.HeldEntry { IsEndOfOrderedBundle = true });
        b.PendingReliable.Add(new NetBundler.HeldEntry { Message = pool.Rent(), Info = pool });
        var start = pool.PoolCount;
        b.ClearHeld();
        b.Discard();
        Check(pool.PoolCount == start + 2 && pool.DoubleReturns == 0 && b.HeldTotalCount == 0, "both queues return once and ignore boundaries");
        var body = DispatchProxy.Create<IRemoteBody, Fake>();
        var driver = new RemotePlayerDriver(body);
        driver.OnSpawned(1);
        driver.IsFrozen = false;
        var state = new PlayerBodyState { Interval = .05f, Epoch = driver.Epoch };
        driver.OnState(state, true);
        driver.OnState(state, false);
        Check(driver.QueuedStates == 1, "one coalesced pose");
        for (int j = 0; j < 140; j++)
        {
            double now = 1 + j * .05;
            state.Epoch = driver.Epoch;
            driver.OnState(state, true);
            driver.Update(now, .05f, out var correction);
        }
        Check(driver.StatesConsumed > 100 && driver.Corrections == 0, "stationary trajectory");
        driver.OnImpulse(8, Vector3.UnitY, 1);
        Check(driver.IsInGrace(8.01), "impulse grace");
        driver.IsFrozen = true;
        driver.Update(9, .05f, out _);
        driver.OnState(state, true);
        Check(driver.QueuedStates == 0, "freeze discards new states");
        driver.IsFrozen = false;
        driver.OnSpawned(10);
        Check(driver.QueuedStates == 0 && driver.LastGroundedPosition == Vector3.Zero, "spawn resets history");
        Console.WriteLine(pass + " scenario checks");
    }
}
public class Fake : DispatchProxy
{
    protected override object Invoke(MethodInfo m, object[] a)
    {
        if (m.Name == "TakeMovingBlockMotion")
            a[0] = 0f;
        return m.Name switch
        {
            "get_Exists" or "get_IsAlive" => true,
            "get_BaseWalkCap" => 4f,
            "get_SpeedFactor" => 1f,
            "get_JumpSpeed" => 5f,
            _ => m.ReturnType == typeof(void) ? null : Activator.CreateInstance(m.ReturnType)
        };
    }
}
