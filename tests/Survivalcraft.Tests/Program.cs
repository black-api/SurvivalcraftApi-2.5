using System;
using System.IO;
using System.Linq;

using Comms;

using Engine;

using Game;

static class Program
{
    static int passed;

    static void Check(bool ok, string name)
    {
        if (!ok)
            throw new InvalidOperationException("FAIL " + name);
        Console.WriteLine("PASS " + name);
        passed++;
    }

    static bool Rejected(Action test)
    {
        try
        {
            test();
        }
        catch (Exception e) when (e is ArgumentException or InvalidDataException or InvalidOperationException)
        {
            return true;
        }
        return false;
    }

    static void Main(string[] args)
    {
        // Each fixture gets its own game singletons and dispatcher queue.
        if (args.Length != 0)
        {
            switch (args[0])
            {
                case "Assets45":
                    Upgrade45.Assets(Check);
                    return;
                case "ApiMigration":
                    ApiMigrationTests.Run(Check);
                    ArchiveEntryTests.Run(Check);
                    return;
                case "Core":
                    Core();
                    return;
                case "Session":
                    Upgrade45.InProcessSession(Check);
                    return;
                case "Boundaries":
                    BoundariesTests.Run();
                    return;
                case "Replication":
                    ReplicationTests.Run();
                    return;
                case "NetworkContracts":
                    NetworkContractsTests.Run();
                    return;
                case "ShaderAndMining":
                    ShaderAndMiningTests.Run();
                    return;
                case "Hosting":
                    ApiMigrationTests.LoadContent();
                    Environment.ExitCode = HostingTests.Run();
                    return;
                case "NetworkUi":
                    NetworkUiTests.Run();
                    return;
                case "TerrainTransfer":
                    TerrainTransferTests.Run();
                    return;
                case "Furniture":
                    FurnitureTests.Run();
                    return;
                case "PlayerMotion":
                    PlayerMotionTests.Run();
                    return;
                case "Authority":
                    Environment.ExitCode = AuthorityTests.Run();
                    return;
                case "StorageAndAudio":
                    StorageAndAudioTests.Run();
                    return;
                case "ExternalServices":
                    ExternalServicesTests.Run();
                    return;
                default:
                    throw new ArgumentException(args[0]);
            }
        }
        string[] suites = [
            "Assets45", "ApiMigration", "Boundaries", "Replication", "NetworkContracts", "ShaderAndMining", "Hosting",
            "NetworkUi", "TerrainTransfer", "Furniture", "PlayerMotion", "Authority", "StorageAndAudio", "ExternalServices", "Core", "Session"
        ];
        System.Collections.Generic.List<string> failed = [];
        foreach (string suite in suites) {
            Console.WriteLine($"=== {suite} ===");
            System.Diagnostics.ProcessStartInfo start = new("dotnet") { UseShellExecute = false };
            start.ArgumentList.Add(typeof(Program).Assembly.Location);
            start.ArgumentList.Add(suite);
            using System.Diagnostics.Process child = System.Diagnostics.Process.Start(start);
            if (!child.WaitForExit(120000)) {
                child.Kill(entireProcessTree: true);
                child.WaitForExit();
                Console.Error.WriteLine($"TIMEOUT {suite}");
                failed.Add(suite);
            }
            else if (child.ExitCode != 0) {
                failed.Add(suite);
            }
        }
        Console.WriteLine($"{suites.Length - failed.Count}/{suites.Length} suites passed");
        if (failed.Count > 0) {
            Console.Error.WriteLine("Failed suites: " + string.Join(", ", failed));
            Environment.ExitCode = 1;
        }
    }

    static void Core() {
        MessageRegistry.Initialize();
        InventoryWireTests.Run(Check);
        Upgrade45.Run(Check);
        var registry = MessageRegistry.Infos.OrderBy(info => info.Id).Select(info =>
        {
            var item = info.Rent();
            info.Return(item);
            var again = info.Rent();
            info.Return(again);
            return $"{info.Id}\t{info.Type.Name}\t{info.Area}\t{info.Delivery}\t{info.Direction}\t{info.MaxSize}\t{ReferenceEquals(item, again)}";
        }).ToArray();
        Check(registry.Length == 74 && registry.SequenceEqual(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Registry.tsv"))), "74 registry entries and pool reuse");

        var body = new PlayerBodyStateMessage
        {
            State = new PlayerBodyState
            {
                Epoch = 253,
                Interval = .05f,
                Position = new Vector3(73, 24, -14),
                Velocity = new Vector3(-150, 20, 99),
                Yaw = .75f,
                LookAngles = new Vector2(.5f, -.5f),
                Flags = 0xff,
                Move = new Vector3(-1, 0, 1),
                MountTurn = -.25f
            }
        };
        var writer = new Writer();
        body.Write(writer);
        var bytes = writer.GetBytes();
        Check(bytes.Length == 43 && bytes[0] == 253 && bytes[1] == 50 && bytes[38] == 15 && bytes[39] == 129, "body wire layout");
        var reader = new Reader(bytes);
        body.Reset();
        body.Read(reader);
        var state = body.State;
        Check(reader.Position == 43 && state.Position.Z == -14 && state.Velocity.X == -150 && state.Move.X == -1 && Math.Abs(state.MountTurn + .25f) < .005f, "player signed axes and velocity");
        bytes[1] = 0;
        Check(Rejected(() => body.Read(new Reader(bytes))), "zero interval rejected");
        bytes[1] = 50;
        bytes[38] = 16;
        Check(Rejected(() => body.Read(new Reader(bytes))), "unknown body flags rejected");
        var nanMovementWriter = new Writer();
        new PlayerBodyState { Move = new Vector3(float.NaN, 0f, 0f) }.Write(nanMovementWriter);
        Check(nanMovementWriter.GetBytes()[39] == 0 && PlayerBodyState.IntervalToMs(float.NaN) == 50, "nonfinite input defaults");

        var correction = new PlayerCorrectionMessage { Correction = new PlayerCorrection { Kind = 2, Epoch = 1, MountNetId = 4321 } };
        writer = new Writer();
        correction.Write(writer);
        correction.Reset();
        reader = new Reader(writer.GetBytes());
        correction.Read(reader);
        Check(reader.Length == reader.Position && correction.Correction.MountNetId == 4321, "mounted correction");
        var sync = new TimeSyncMessage { GameTime = 12.25, TotalElapsedGameTime = 1e9 };
        writer = new Writer();
        sync.Write(writer);
        sync.Reset();
        sync.Read(new Reader(writer.GetBytes()));
        Check(sync.GameTime == 12.25 && sync.TotalElapsedGameTime == 1e9, "clock round trip");
        sync.GameTime = double.NaN;
        Check(Rejected(() => sync.Write(new Writer())), "nonfinite time rejected");
        Check(Rejected(() => new SetActiveSlotRequestMessage().Read(new Reader(new byte[] { 10 }))), "slot limit");

        var weather = new WeatherState { PrecipitationStartTime = 3, PrecipitationEndTime = 4, PrecipitationRampTime = 0.1f, LightningIntensity = 0.8f, FogStartTime = 12, FogEndTime = 13, FogRampTime = 0.3f, PrecipitationIntensity = 0.2f, FogIntensity = 0.5f, FogProgress = 1f };
        writer = new Writer();
        weather.Write(writer);
        Check(WeatherState.Read(new Reader(writer.GetBytes())).Equals(weather), "weather round trip");
        writer = new Writer();
        NetSerialization.WriteString(writer, "地形\nA", 4, true);
        Check(NetSerialization.ReadString(new Reader(writer.GetBytes()), 4, true) == "地形\nA", "UTF-8 round trip");
        Check(Rejected(() => NetSerialization.ReadString(new Reader(new byte[] { 1, 255 }), 4)), "malformed UTF-8 rejected");
        Check(Rejected(() => NetSerialization.ReadBytes(new Reader(new byte[] { 5, 1 }), 5)), "truncated bytes rejected");

        writer = new Writer();
        int value = Terrain.MakeBlockValue(550, 13, 0x3ffff);
        NetSerialization.WriteCellValue(writer, value);
        Check(NetSerialization.ReadCellValue(new Reader(writer.GetBytes())) == (value & ~0x3c00), "cell high bits retained and light removed");
        int invalid = 0;
        Check(NetSerialization.ReadCellValue(new Reader(writer.GetBytes()), new bool[16], ref invalid) == 0 && invalid == 1, "unknown cell fallback");
        writer = new Writer();
        var numbers = new[] { -8388608, -1, 0, 1, 8388607 };
        foreach (int x in numbers)
            NetSerialization.WriteInt24(writer, x);
        reader = new Reader(writer.GetBytes());
        Check(numbers.All(x => NetSerialization.ReadInt24(reader) == x) && reader.Position == 15, "signed 24-bit boundaries");
        var part = new WorldSnapshotPartMessage { Index = 1311, Bytes = new byte[16384] };
        part.Bytes[16383] = 177;
        writer = new Writer();
        part.Write(writer);
        part.Reset();
        part.Read(new Reader(writer.GetBytes()));
        Check(part.Index == 1311 && part.Bytes.Length == 16384 && part.Bytes[16383] == 177, "snapshot part boundary");
        var aim = new AimStoppedMessage { Seq = 7, Reason = 9 };
        writer = new Writer();
        aim.Write(writer);
        Check(writer.GetBytes().SequenceEqual(new byte[] { 7, 9 }), "aim reason stays one byte");

        var inventory = InventoryNetState.Create(3);
        inventory.Values[0] = value;
        inventory.Counts[0] = 8;
        inventory.Values[1] = 100;
        inventory.Counts[1] = 2;
        writer = new Writer();
        InventoryNetState.Write(writer, inventory);
        int rejected = 0;
        var items = InventoryNetState.Read(new Reader(writer.GetBytes()), x => x != 100, ref rejected);
        Check(items.ActiveSlotIndex == -1 && items.Counts[0] == 8 && items.Values[0] == (value & ~0x3c00) && items.Counts[1] == 0 && rejected == 1, "inventory sentinel and filtering");
        Check(Rejected(() => InventoryNetState.ReadActiveSlot(new Reader(new byte[] { 3 }), 3)), "out-of-range inventory slot rejected");
        var miner = MinerNetState.FromValues(123, new CellFace(-1, 255, 10, 5), .5f);
        writer = new Writer();
        MinerNetState.Write(writer, miner);
        var known = new bool[1024];
        known[123] = true;
        int unknown = 0;
        var mine = MinerNetState.Read(new Reader(writer.GetBytes()), known, ref unknown);
        Check(unknown == 0 && mine.DigStage == 5 && mine.DigCellFace?.X == -1 && mine.ActiveBlockValue == 123, "mining face and stage");
        Check(MinerNetState.QuantizeDigProgress(float.NaN) == 0 && MinerNetState.QuantizeDigProgress(1) == 8, "mining limits");
        Check(FurnaceNetState.QuantizeProgress(0.5f / 64) == 1 && FurnaceNetState.QuantizeProgress(float.NaN) == 0, "furnace midpoint and NaN");
        writer = new Writer();
        HealthNetState.Write(writer, new HealthNetState { DeathTime = 0.25, DeathCauseX = -127, DeathCauseZ = 127 });
        var health = HealthNetState.Read(new Reader(writer.GetBytes()));
        Check(health.DeathTime == 0.25 && health.DeathCauseX == -127 && health.DeathCauseZ == 127, "health signed offsets");
        writer = new Writer();
        OnFireNetState.Write(writer, OnFireNetState.FromDuration(1.2f));
        var fire = OnFireNetState.Read(new Reader(writer.GetBytes()));
        Check(fire.IsOnFire && fire.DurationByte == 2, "fire duration");
        Check(Rejected(() => OnFireNetState.Read(new Reader(new byte[] { 1, 0 }))), "inconsistent fire state rejected");
        var budget = new ReceiveBudget(2, 1);
        Check(budget.TryTake(3) && !budget.TryTake(3) && !budget.TryTake(3.4) && budget.TryTake(3.5), "receive budget refill");

        Check(!OnFireNetState.FromDuration(float.NaN).IsOnFire, "invalid duration does not ignite");
        // Use a detached subsystem to exercise the real sync path with no world or socket.
        var simulation = new SubsystemWeather();
        var host = new GameWeatherHost(simulation);
        var weatherSync = new WeatherSync(host);
        var before = host.GetState();
        var initial = weather with
        {
            FogIntensity = 0.02f
        };
        weatherSync.OnWeather(new WeatherMessage { State = initial });
        Check(host.GetState().Equals(before), "authoritative weather ignores network updates");
        typeof(SubsystemWeather).GetField("m_isAuthority", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance).SetValue(simulation, false);
        weatherSync.OnWeather(new WeatherMessage { State = initial });
        Check(host.GetState().Equals(initial with
        {
            FogIntensity = before.FogIntensity
        }), "first weather schedule follows the shared 0.05 threshold");
        weatherSync.OnWeather(new WeatherMessage { State = initial with { FogIntensity = 0.03f, FogStartTime = 7.5 } });
        Check(host.GetState().FogIntensity == before.FogIntensity && host.GetState().FogStartTime == 7.5, "later weather updates filter jitter and update schedule");
        weatherSync.OnWeather(new WeatherMessage { State = weather });
        Check(host.GetState().Equals(weather), "large weather change takes effect");

        writer = new Writer();
        CreativeInventoryNetState.Write(writer, new[] { value, 0 }, -1);
        int filtered = 0;
        var creative = CreativeInventoryNetState.Read(new Reader(writer.GetBytes()), x => true, ref filtered);
        Check(creative.ActiveSlotIndex == -1 && creative.Values[0] == (value & ~0x3c00), "creative inventory wire sentinel 255");
#if WINDOWS
        var shift = new FurnitureOpData { Op = FurnitureOp.Shift, Delta = new Point3(-1, 0, 1) };
#else
        var shift = new FurnitureOpData { Op = FurnitureOp.Shift, Value = new Point3(-1, 0, 1) };
#endif
        writer = new Writer();
        shift.Write(writer);
        Check(writer.GetBytes().SequenceEqual(new byte[] { 3, 255, 0, 1 }), "furniture signed unit bytes (original ReadUnitStep 233f70)");
        var shifted = FurnitureOpData.Read(new Reader(writer.GetBytes()));
#if WINDOWS
        Check(shifted.Delta == shift.Delta, "furniture shift round trip");
#else
        Check(shifted.Value == shift.Value, "furniture shift round trip");
#endif
        var resized = FurnitureOpData.Read(new Reader(new byte[] { 4, 16 }));
#if WINDOWS
        Check(resized.Value == 16, "furniture resolution field");
#else
        Check(resized.Delta == 16, "furniture resolution field");
#endif
        Check(Rejected(() => FurnitureOpData.Read(new Reader(new byte[] { 3, 3, 0, 0 }))), "oversize shift rejected");
        Check(Rejected(() => NetSerialization.ReadEnum<CreativeWorldKind>(new Reader(new byte[] { 0 }))), "undefined creative command rejected");
        var request = new CreativeWorldRequestMessage { Kind = 4, Context = new ActionContext { Seq = 77, EyeRotation = Quaternion.Identity, ActiveSlotIndex = 9, HeldContents = 1023 } };
        writer = new Writer();
        request.Write(writer);
        request.Reset();
        request.Read(new Reader(writer.GetBytes()));
        Check(request.Kind == 4 && request.Context.HeldContents == 1023 && request.Context.Seq == 77, "creative request round trip");
        var parkedValues = new TemplatesDatabase.ValuesDictionary();
        parkedValues.SetValue("Name", "Fox");
        var parked = new ParkedPlayer(2, parkedValues, null, null);
        parkedValues.SetValue("Name", "Owl");
#if WINDOWS
        var windowsParkedRows = new TemplatesDatabase.ValuesDictionary();
        ParkedPlayers.WritePlayers(new[] { parked }, windowsParkedRows);
        var windowsSavedValues = windowsParkedRows.GetValue<TemplatesDatabase.ValuesDictionary>("2");
        parkedValues.SetValue("Name", "Robin");
        Check(ReferenceEquals(parked.Values, parkedValues) && parked.Name == "Robin" &&
            !ReferenceEquals(windowsSavedValues, parkedValues) && windowsSavedValues.GetValue<string>("Name") == "Owl" &&
            parked.PlayerClass == PlayerClass.Male, "parked values are shared on capture and isolated on save");
#else
        Check(parked.Name == "Fox" && parked.PlayerClass == PlayerClass.Male, "parked player copy isolated from live data");
#endif
        Check(Rejected(() => new ParkedPlayer(2, parkedValues, "MalePlayer", null)), "incomplete entity template rejected");
        var skins = NetworkSkins.GetBuiltInSkins(PlayerClass.Female);
        skins[0] = "_deleted";
        Check(skins.Length == 8 && NetworkSkins.DefaultFor(PlayerClass.Female) == "$Female1", "available skin set and clone");
        Check(ComponentLocomotion.CalculateWalkFriction(.5f, 3, 1) == 1 && ComponentLocomotion.CalculateWalkFriction(.5f, 1, -1) == 0, "friction bounds");
        Check(ComponentVitalStats.CalculatePantingIntensity(0f) == 1 && ComponentVitalStats.CalculatePantingIntensity(.25f) == .5f && ComponentVitalStats.CalculatePantingIntensity(1) == 0, "panting curve");
        Check(ComponentGui.IsTimeOfDayButtonVisible(GameMode.Creative, TimeOfDayMode.Changing) &&
            !ComponentGui.IsTimeOfDayButtonVisible(GameMode.Creative, TimeOfDayMode.Night) &&
            !ComponentGui.IsWeatherButtonVisible(GameMode.Survival, true) && !ComponentGui.IsWeatherButtonVisible(GameMode.Creative, false), "creative controls follow world settings");
        Check(SubsystemPickables.GetSimulation(true) == SubsystemPickables.PickableSimulation.Motion &&
            SubsystemPickables.GetSimulation(false) == SubsystemPickables.PickableSimulation.All, "pickable authority split");
        Check(Enumerable.Range(0, 256).All(x => SubsystemSwitchBlockBehavior.EditData(0x1255, x) == (0x1205 | (x & 0xf0))), "switch data mask across 256 inputs");
        var electricity = new SubsystemElectricity();
        int changes = 0;
        var face = new CellFace(16, 1, -12, 2);
        electricity.DisplayLevels.Changed += _ => changes++;
        electricity.OnDisplayLevelChanged(face, 20);
        electricity.OnDisplayLevelChanged(face, 15);
        Check(electricity.DisplayLevels.TryGetLevel(face, out int level) && level == 15 && changes == 1, "electric display clamp and duplicate suppression");
        electricity.OnDisplayRemoved(face);
        Check(changes == 2 && electricity.DisplayLevels.Count == 0, "electric display removal");
        var gaps = new ReceiveGaps();
        gaps.Add(0);
        gaps.Add(0.5);
        gaps.Add(.4);
        Check(gaps.LastTime == .5 && gaps.MaxGap == .5, "receive gap monotonicity");
        var clock = new EntityRenderClock();
        Check(Math.Abs(clock.Update(10, .2, .1) - 9.8) < .000001 && Math.Abs(clock.Update(10, 1, .1) - 9.79) < .000001, "render latency smoothing");
        var watch = new UpdateGapWatch();
        Check(!watch.Observe(0, true, true, 1) && watch.Observe(1.1, true, true, 1) && !watch.Observe(2, true, true, 1), "update gap warning only once");

        Check(SubsystemProjectiles.GetNetworkBodyHitPause(float.NaN) == .15f &&
            SubsystemProjectiles.GetNetworkBodyHitPause(2f) == 1f &&
            Math.Abs(SubsystemProjectiles.GetNetworkBodyHitPause(.4f) - .5f) < .0001f, "projectile ping pause bounds");
        Check(WeatherState.SameSchedule(weather, weather with
        {
            FogIntensity = 0f
        }) &&
            !WeatherState.SameSchedule(weather, weather with
            {
                FogStartTime = 0
            }), "weather schedule comparison");
        var invalidWeather = new WeatherMessage { State = weather with { LightningIntensity = 2, FogStartTime = double.NaN } };
        writer = new Writer();
        bool rejectedWeather = false;
        try
        {
            invalidWeather.Write(writer);
        }
        catch (ArgumentException ex) when (ex.Message == "Invalid weather state.") { rejectedWeather = true; }
        Check(rejectedWeather && writer.GetBytes().Length == 0, "invalid weather rejected before writing");
        var collect = typeof(SubsystemPickables).GetMethod("CanCollect", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            .CreateDelegate<Func<float, PlayerData, bool>>();
        var collector = (PlayerData)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(PlayerData));
        collector.IsLocal = true;
        Check(collect(1f, collector) && !collect(0f, collector) && !collect(float.NaN, collector), "local pickup requires positive health");
        collector.IsLocal = false;
        Check(!collect(1f, collector), "remote pickup requires owner");
        collector.Owner = (NetworkClient)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(NetworkClient));
        Check(collect(1f, collector), "remote pickup with active owner");
        collector.Owner.IsSuspended = true;
        Check(collect(1f, collector), "suspension precedes controller update");
        collector.Owner.IsFrozen = true;
        Check(!collect(1f, collector), "frozen owner");
        collector.Owner.IsSuspended = false;
        Check(!collect(1f, collector), "awaiting thaw");
        var boundaryAim = new AimEngine();
        Check(!boundaryAim.IsOverLimit(double.NaN), "inactive aim ignores NaN");
        Check(Rejected(() => boundaryAim.Start(1, default, 0, 1)), "empty direction rejected");
        boundaryAim.Start(1, Vector3.UnitX, 0, 1);
        Check(boundaryAim.IsOverLimit(double.NaN) && !boundaryAim.IsOverLimit(.99) && boundaryAim.IsOverLimit(1), "aim unordered and deadline");
        boundaryAim.Start(2, Vector3.UnitX, 0, double.NaN);
        Check(boundaryAim.IsOverLimit(0), "unordered aim limit");
        invalidWeather.State = invalidWeather.State.ToWire();
        invalidWeather.Write(writer);
        invalidWeather.Read(new Reader(writer.GetBytes()));
        Check(invalidWeather.State.IsValid() && invalidWeather.State.LightningIntensity == 1 && invalidWeather.State.FogStartTime == 0, "weather wire normalization");
        var rate = new SimulationRateMessage { Mode = (byte)SimulationMode.FastForward, GameTimeFactor = 2, FastForwardRate = 20 };
        writer = new Writer();
        rate.Write(writer);
        rate.Reset();
        rate.Read(new Reader(writer.GetBytes()));
        Check(rate.Mode == 1 && rate.GameTimeFactor == 2 && rate.FastForwardRate == 20, "simulation rate fields");
        var disconnect = new DisconnectReasonMessage { Reason = (byte)DisconnectReason.Left, Text = "再见" };
        writer = new Writer();
        disconnect.Write(writer);
        disconnect.Reset();
        disconnect.Read(new Reader(writer.GetBytes()));
        Check(disconnect.Reason == 0 && disconnect.Text == "再见", "disconnect reason and Unicode");
        var client = new ClientStateMessage();
        client.Read(new Reader(new byte[] { 0 }));
        Check(client.State == 0 && (byte)ClientStateKind.SnapshotLoaded == 1 && (byte)ClientStateKind.Resumed == 4, "client state numbers preserved");
        Check(Rejected(() => client.Read(new Reader(new byte[] { 255 }))), "unrecognized client state rejected");
        double ticks = 4, wall = 100;
        var background = SleepCountingClock.CreateBackgroundClock(true, () => ticks, () => wall);
        double start = background();
        ticks += .25;
        wall += 3;
        Check(background() == start + 3, "background clock accounts for sleep");
        wall -= 10;
        ticks += 1;
        Check(background() == start + 4, "wall clock reversal preserves monotonic progress");
        Check(new AdminResult(true, null).Text == string.Empty && new BanEntry(Guid.Empty, null, DateTime.UtcNow, null, null).Name == string.Empty, "empty administration fields");
        Check(!OnFireNetState.IsChange(true, 8d, 4f, 5d) && OnFireNetState.IsChange(true, 8d, 4f, 6d), "fire update threshold");
        Check(new LanServiceAdvert("Local", null).Endpoints.Count == 0, "empty advert endpoints");

        var cells = new int[65536];
        var shafts = new int[256];
        var decoded = new int[cells.Length];
        var columns = new int[shafts.Length];
        for (int i = 0; i < cells.Length; i++)
            cells[i] = Terrain.MakeBlockValue((i / 257) % 5, i % 16, ((i / 4096) * 673) % 262144);
        for (int i = 0; i < shafts.Length; i++)
            shafts[i] = i << 8;
        byte[] oldChunk = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Chunk-e33c77f.bin"));
        ChunkCodec.Decode(oldChunk, decoded, columns);
        Check(decoded.SequenceEqual(cells.Select(v => Terrain.ReplaceLight(v, 0))) && columns.SequenceEqual(shafts), "downloaded build's chunk decoded");
        var raw = new byte[ChunkCodec.RawBufferSize];
        var packed = new byte[ChunkCodec.MaxEncodedSize];
        int length = ChunkCodec.Encode(cells, shafts, raw, packed);
        var counted = new bool[] { true, true, true, true, false };
        ChunkCodec.Decode(packed, 0, length, raw, decoded, columns, counted, out int missing);
        Check(missing == cells.Count(v => Terrain.ExtractContents(v) == 4) &&
            decoded.SequenceEqual(cells.Select(v => Terrain.ExtractContents(v) == 4 ? 0 : Terrain.ReplaceLight(v, 0))), "unknown contents cleared and counted by cell");
        Array.Fill(cells, 1);
        for (int i = 0; i < 271; i++)
            cells[TerrainChunk.CalculateCellIndex(i & 15, i >> 8, (i >> 4) & 15)] = 2;
        var bodyBytes = ChunkPayload.Build(cells, shafts, null, raw, packed);
        ChunkPayload.Decode(bodyBytes, raw, decoded, columns, new bool[] { true, true, true }, null, out int invalidCells);
        Check(invalidCells == 0 && decoded.SequenceEqual(cells) && columns.SequenceEqual(shafts), "shared payload scratch and 271-cell runs");
        Check(Rejected(() => ChunkPayload.Decode(bodyBytes[..^3], raw, decoded, columns, null, null, out _)), "truncated payload rejected");
        Check(Rejected(() => ChunkPayload.Decode(bodyBytes.Concat(new byte[] { 1 }).ToArray(), raw, decoded, columns, null, null, out _)), "trailing payload rejected");
        Check(Rejected(() => ChunkCodec.Decode(packed, 0, 1, raw, decoded, columns, null, out _)), "truncated raw chunk rejected");
        int calls = 0;
        ChunkCodec.Decode(ChunkCodec.Encode(cells, shafts), decoded, columns, v => { calls++; return v == 1 || v == 2; });
        Check(calls == (65536 + 270) / 271 && decoded.SequenceEqual(cells), "span callback visits each run once");
        var random = new System.Random(42);
        for (int i = 0; i < cells.Length; i++)
            cells[i] = Terrain.ReplaceLight((int)random.NextInt64(int.MinValue, 1L + int.MaxValue), 0);
        length = ChunkCodec.Encode(cells, shafts, raw, packed);
        ChunkCodec.Decode(packed, 0, length, raw, decoded, columns, null, out int diskUnknown);
        Check(diskUnknown == 0 && decoded.SequenceEqual(cells) && columns.SequenceEqual(shafts), "dense full-size chunk round trip");

        var slotA = InventoryNetState.Create(2);
        var slotB = InventoryNetState.Create(2);
        slotA.SetSlot(0, 0x3c05, 20000);
        slotB.SetSlot(0, 5, 9999);
        Check(slotA.Equals(slotB) && slotA.GetHashCode() == slotB.GetHashCode(), "inventory normalizes values and clamps stack count");
        slotA.SetSlot(0, 15, -7);
        Check(slotA.Counts[0] == 0 && slotA.Values[0] == 0 && !slotA.Equals(slotB), "negative count clears slot");
        var creativeA = CreativeInventoryNetState.Create(1);
        creativeA.SetSlot(0, 0x3c05);
        writer = new Writer();
        CreativeInventoryNetState.Write(writer, creativeA);
        Check(creativeA.Values[0] == 5 && writer.GetBytes().Length > 0, "creative typed writer");
        Check(OnFireNetState.FromDuration(2).Equals(OnFireNetState.FromDuration(2)) && !OnFireNetState.FromDuration(2).Equals(OnFireNetState.FromDuration(4)), "fire duration equality");
        Check(HealthNetState.FromValues(.5f, null).Equals(HealthNetState.FromValues(.5f, null, Vector3.Zero)), "optional death vector");
        Check(typeof(ILocalBody).IsAssignableFrom(typeof(GameLocalBody)) && typeof(IEntitySink).IsAssignableFrom(typeof(GameEntitySink)), "actor and entity contracts");
        Check(typeof(INetworkInventory).IsAssignableFrom(typeof(ComponentInventoryBase)) && typeof(INetworkInventory).IsAssignableFrom(typeof(ComponentCreativeInventory)), "inventory implementations");
        Check(typeof(ITerrainChangeListener).IsAssignableFrom(typeof(ITerrainListener)) && typeof(IProjectileSink).IsAssignableFrom(typeof(GameProjectileSink)) && typeof(IPickableSink).IsAssignableFrom(typeof(GamePickableSink)), "terrain and object listeners");
        var edits = new (Func<int, int, int> Apply, int Mask, string Name)[] {
            (SubsystemAdjustableDelayGateBlockBehavior.EditData, 0x1fe0, "delay"),
            (SubsystemBatteryBlockBehavior.EditData, 0xf, "battery"),
            (SubsystemButtonBlockBehavior.EditData, 0x78, "button"),
            (SubsystemDispenserBlockBehavior.EditData, 0x18, "dispenser"),
            (SubsystemPistonBlockBehavior.EditData, 0x3fc0, "piston")
        };
        foreach (var editCase in edits)
            Check(Enumerable.Range(0, 16384).All(x => editCase.Apply(x, ~x) == (x ^ editCase.Mask)), editCase.Name + " preserves non-editable bits over 16384 inputs");
        var blasts = new SubsystemExplosions();
        typeof(SubsystemExplosions).GetField("m_isAuthority", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).SetValue(blasts, false);
        Check(!blasts.TryExplodeBlock(0, 0, 0, 1), "client cannot initiate explosion");
        var hp = new ComponentHealth();
        float prior = hp.Health;
        hp.Heal(.5f);
        Check(hp.Health == prior, "non-authoritative heal rejected");
        var flame = new ComponentOnFire();
        flame.SetOnFire(null, 3);
        Check(!flame.IsOnFire, "non-authoritative ignition rejected");
        var flu = new ComponentFlu();
        flu.StartFlu();
        flu.Update(.1f);
        Check(!flu.HasFlu, "non-authoritative illness cannot start locally");
        var pushQueue = new ChasePushAccumulator();
        pushQueue.Add(new Vector3(3, 1, 4));
        Check(pushQueue.Take(1, out var pushTaken) && pushTaken == new Vector3(3, 0, 4), "push delivery ignores vertical impulse");
        pushQueue.Add(Vector3.UnitX);
        Check(!pushQueue.Take(1.01, out _) && pushQueue.Take(1.2, out var pushed) && pushed == Vector3.UnitX, "push throttle retains pending impulse");
        Check(!SubsystemPickables.PlaysCollectedSound(248, PickableRemoveReason.Collected) && SubsystemPickables.PlaysCollectedSound(1, PickableRemoveReason.Collected) && !SubsystemPickables.PlaysCollectedSound(1, PickableRemoveReason.Removed), "pickup audio reason");
        var furnitureItem = new FurnitureDesignRecord { Index = 10, LinkedIndex = -1, Name = "Desk", Resolution = 2, Values = new int[8] };
        writer = new Writer();
        furnitureItem.Write(writer);
        var readItem = FurnitureDesignRecord.Read(new Reader(writer.GetBytes()), null);
        Check(readItem.Index == 10 && readItem.Values.SequenceEqual(furnitureItem.Values), "furniture run and index round trip");
        furnitureItem.Values = new int[7];
        Check(Rejected(() => furnitureItem.Write(new Writer())), "inconsistent furniture volume rejected");
        Check(Rejected(() => GameManager.LoadProject(null, (GameEntitySystem.ProjectData)null, null)), "null world rejected before disposal");
        MockWindow.Verify();
        Check(true, "Silk simulated fullscreen re-entry and rectangle restoration");
        using var terrain = new Terrain();
        var first = terrain.AllocateChunk(-1, 0);
        var middle = terrain.AllocateChunk(255, -1);
        var last = terrain.AllocateChunk(511, -2);
        terrain.FreeChunk(middle);
        Check(terrain.GetChunkAtCoords(255, -1) == null && ReferenceEquals(terrain.GetChunkAtCoords(511, -2), last), "remove middle of wrapped collision chain");
        terrain.FreeChunk(first);
        Check(ReferenceEquals(terrain.GetChunkAtCoords(511, -2), last), "remove head of wrapped collision chain");
        terrain.FreeChunk(last);
        passed += EngineChecks.Run();
        ExplosionTests.Run();
        ClientTests.Run();
        Console.WriteLine($"OK {passed} checks");
    }
}
