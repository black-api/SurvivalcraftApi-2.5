using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

using Game;

using Engine;

static class TerrainTransferTests
{
    const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static Type T(string name) => typeof(SubsystemTerrain).Assembly.GetType("Game." + name, true);
    static object Raw(string name) => RuntimeHelpers.GetUninitializedObject(T(name));
    static FieldInfo Field(object obj, string key) => obj.GetType().GetField(key, Flags) ?? throw new MissingFieldException(key);
    static void Put(object obj, string key, object value) => Field(obj, key).SetValue(obj, value);
    static object Get(object obj, string key) => Field(obj, key).GetValue(obj);
    static object Call(object obj, string name, params object[] args) => (obj as Type ?? obj.GetType()).GetMethod(name, Flags).Invoke(obj is Type ? null : obj, args);
    static int failed;
    static void Check(string id, Func<bool> f)
    {
        try
        {
            if (!f())
                throw new Exception("unexpected result");
            Console.WriteLine("PASS " + id);
        }
        catch (Exception ex) { failed++; Console.WriteLine("FAIL " + id + " " + ex.GetBaseException()); }
    }
    static object Decode(byte[] bytes, Point2 point) =>
      T("ChunkPayload").GetMethods(Flags).Single(m => m.Name == "Decode" && m.GetParameters()[1].ParameterType == typeof(Point2))
        .Invoke(null, new object[] { bytes, point, new byte[ChunkCodec.RawBufferSize + 1], new int[65536], new int[256], new bool[] { true }, 0 });
    public static void Run()
    {
        foreach (int y in new[] { -1, 0, 255, 256 })
            Check("face." + y, () =>
            {
                var x = new SubsystemElectricDisplays();
                Point2? asked = null;
                Call(x, "set_ForceActive", true);
                Call(x, "set_FindChunk", (Func<Point2, TerrainChunk>)(p => { asked = p; return null; }));
                var ev = new EffectEvent { Type = (EffectType)15, CellFace = new CellFace(-17, y, 33, 2), Cell = new Point3(5, 0, 2) };
                Call(x, "HandleEffect", ev, 0f);
                return y < 0 || y > 255 ? asked == null : asked.HasValue && asked.Value == new Point2(-2, 2);
            });
        Check("null-name", () =>
        {
            var x = new SubsystemFurnitureBlockBehavior();
            var s = new List<FurnitureSetRecord> { new FurnitureSetRecord { Name = null, ImportedFrom = null } };
            Call(x, "SetFurnitureSetsFromNetwork", s);
            var list = (IList)Get(x, "m_furnitureSets");
            return list.Count == 1 && (string)Get(list[0], "Name") == "" && Get(list[0], "ImportedFrom") == null && s[0].Name == null;
        });
        Check("unsupported", () => Call(T("SubsystemMovingBlocks"), "CaptureTag", new object()) == null);
        Check("overlength", () => Call(T("SubsystemMovingBlocks"), "CaptureTag", new string('x', 65)) == null);
        Check("detached-peer", () =>
        {
            var x = Raw("TerrainReplicator");
            var acc = new List<NetworkClient> { null };
            Put(x, "m_peerClients", acc);
            return ReferenceEquals(Call(x, "GetServerClients"), acc) && acc.Count == 0;
        });
        Check("non-codec-error", () =>
        {
            try
            {
                Decode(new byte[] { 0x80 }, default);
                return false;
            }
            catch (TargetInvocationException ex) { return ex.InnerException is InvalidOperationException e && (e.InnerException == null || e.Message == e.InnerException.GetType().Name + ": " + e.InnerException.Message); }
        });
        var payload = ChunkPayload.Build(new int[65536], new int[256], new[] { CellDataEntry.CreateRemoval(1, new Point3(-17, 1, -1)) }, new byte[ChunkCodec.RawBufferSize], new byte[ChunkCodec.MaxEncodedSize]);
        Check("negative-chunk", () => ((Array)Decode(payload, new Point2(-2, -1))).Length == 1);
        Check("adjacent", () =>
        {
            try
            {
                Decode(payload, new Point2(-1, -1));
                return false;
            }
            catch (TargetInvocationException ex) { return ex.InnerException is InvalidOperationException e && e.InnerException == null && e.Message.StartsWith("Cell data at "); }
        });
        Check("trailing", () =>
        {
            try
            {
                Decode(payload.Concat(new byte[] { 1 }).ToArray(), new Point2(-2, -1));
                return false;
            }
            catch (TargetInvocationException ex) { return ex.InnerException is InvalidOperationException e && e.InnerException == null && e.Message == "1 bytes after the cell data."; }
        });
        Check("discard-stale-work", () =>
        {
            var x = Raw("TerrainUpdater");
            var op = T("TerrainUpdater+NetworkOperation");
            var current = Activator.CreateInstance(op, true);
            Put(current, "Unload", true);
            var pending = (IDictionary)Activator.CreateInstance(Field(x, "m_pendingNetworkOperations").FieldType);
            pending.Add(default(Point2), current);
            Put(x, "m_pendingNetworkOperations", pending);
            var work = (IList)Activator.CreateInstance(Field(x, "m_networkOperations").FieldType);
            work.Add(null);
            Put(x, "m_networkOperations", work);
            using var terrain = new Terrain();
            Put(x, "m_terrain", terrain);
            return !(bool)Call(x, "ApplyNetworkOperations") && work.Count == 0 && pending.Count == 0;
        });
        Check("same-chunk-split", () =>
        {
            MessageRegistry.Initialize();
            var bundler = Raw("NetBundler");
            Call(bundler, "set_IsForgotten", true);
            var transport = Raw("NetTransport");
            Call(transport, "set_ServerBundler", bundler);
            Call(transport, "set_Role", NetworkRole.Server);
            Put(transport, "m_scratch", new Comms.Writer());
            var builder = Activator.CreateInstance(T("TerrainReplicator+ChangesBuilder"), Flags, null, new object[] { transport }, null);
            var add = builder.GetType().GetMethod("AddCell", Flags);
            var point = new Point2(0, 0);
            var entry = Activator.CreateInstance(add.GetParameters()[1].ParameterType);
            Call(builder, "AddCell", point, entry);
            int start = (int)Get(builder, "m_bodyBytes");
            Put(builder, "m_bodyBytes", 49152);
            Call(builder, "AddCell", point, entry);
            return start == 15 && (int)Get(builder, "m_bodyBytes") == start && (int)Call(builder, "get_MessagesSent") == 1;
        });
        foreach (string path in new[] { null, "sERver", "SeRver/private", "ServerExtra", "other/Server" })
        {
            Check("server-path." + (path ?? "<null>"), () => (bool)Call(T("WorldsManager"), "IsServerDataDirectoryEntry", new object[] { path }) == (path == "sERver" || path == "SeRver/private"));
        }
        Environment.ExitCode = failed;
    }
}
