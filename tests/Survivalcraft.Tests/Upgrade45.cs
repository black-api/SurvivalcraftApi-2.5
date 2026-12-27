using System;
using System.Linq;
using System.Net;
using System.Xml.Linq;
using Game;
using Comms;

internal static class Upgrade45
{
    public static void Assets(Action<bool, string> check)
    {
        ApiMigrationTests.LoadContent();
        foreach (string resource in new[] { "Dialogs/WordInputDialog", "Dialogs/HostGameDialog", "Screens/JoinGameScreen", "Widgets/ServerItem", "Widgets/PlayerWidget" })
        {
            var xml = ContentManager.Get<System.Xml.Linq.XElement>(resource);
            var names = xml.DescendantsAndSelf().Select(x => (string)x.Attribute("Name")).Where(n => n != null).ToArray();
            string[] required = resource switch
            {
                "Dialogs/WordInputDialog" => ["WordInputDialog.TextBox", "WordInputDialog.Suggestion0",
                    "WordInputDialog.Suggestion5", "WordInputDialog.OkButton", "WordInputDialog.CancelButton"],
                "Dialogs/HostGameDialog" => ["HostGameDialog.FriendlyFireButton", "HostGameDialog.LavaButton",
                    "HostGameDialog.ExplosivesButton", "HostGameDialog.SignMessagesSlider", "HostGameDialog.InternetStatus"],
                "Screens/JoinGameScreen" => ["Lan", "Internet", "ServersList", "Join", "Refresh"],
                "Widgets/ServerItem" => ["ServerItem.Name", "ServerItem.Details", "ServerItem.Ping"],
                _ => ["EditButton", "PlayerModel", "Name", "Details"]
            };
            check(required.All(names.Contains), resource);
        }
        StringsManager.LoadStrings();
        CheckNetworkFonts(check);
        string mismatch = NetworkUi.GetText(SessionEnd.FromRefusal(RefuseReason.ProtocolMismatch, "6"), null);
        check(mismatch.Contains("7") && mismatch.Contains("6"), "peer mismatch shows both protocol versions");
        WordList.SetLists(["ab", "cd"], ["abcd"]);
        check(WordList.CheckCombinations("ab 123 cd") != null
            && WordList.CheckCombinations("a b c d") == null
            && WordList.CheckCombinations("a b cd") != null, "combination window skips numeric units and joins two or three words");
        WordList.LoadBuiltIn();
        WordList.ApplyChanges(null);
        check(WordList.GetShownHostName("Zqxyv") == "Zqxyv", "host names use name rules instead of the chat dictionary");
        check(!WordList.IsAllowed("123  456") && WordList.IsAllowed("123\n456"), "empty words and line breaks are distinct");
        check(WordList.Words.Count > 0 && WordList.BuiltInBadWords.Count > 0, "bundled word lists");
    }

    private static void CheckNetworkFonts(Action<bool, string> check) {
        StackPanelWidget panel = new();
        NetworkStatsRows network = new(panel);
        network.Refresh();
        FontTextWidget[] role = panel.AllChildren.OfType<FontTextWidget>().ToArray();
        FontTextWidget gameValue = new() { Text = "Survival" };
        GameMenuDialog.AddStatRow(panel, "Game mode", gameValue);
        check(role.Length >= 2 && role.All(label => label.FontScale == gameValue.FontScale
            && label.VectorFont == gameValue.VectorFont && label.WordWrap && label.Margin4 == gameValue.Margin4),
            "network stats match game stats and wrap long values");

        LabelWidget live = NetworkStatsRows.AddStat(panel, "Ping", "-", "", Engine.Color.White);
        live.Text = "123 ms";
        check(panel.AllChildren.Contains(live) && live.Text == "123 ms" && live.FontScale == gameValue.FontScale,
            "public AddStat returns the displayed label for live updates");
        StackPanelWidget player = new();
        LabelWidget details = new() { FontScale = 0.85f };
        player.Children.Add(details);
        LabelWidget reports = NetworkPlayerWidget.AddReportsLabel(details);
        check(reports.FontScale == details.FontScale && reports.VectorFont == details.VectorFont,
            "report label follows player details font");

        foreach (string resource in new[] {
            "Dialogs/HostGameDialog", "Dialogs/HostingDialog", "Screens/JoinGameScreen", "Screens/GameLoadingScreen", "Widgets/ServerItem"
        }) {
            XElement[] labels = ContentManager.Get<XElement>(resource).Descendants()
                .Where(element => element.Name.LocalName == "LabelWidget").ToArray();
            check(labels.Length > 0 && labels.All(label => ((float?)label.Attribute("FontScale") ?? 1f) == gameValue.FontScale),
                $"{resource} uses the default body text size");
        }
    }

    private sealed class TestWorld : IServerWorld, IServerWorldSnapshot
    {
        public string WorldName => "Test";
        public string HostName => "Player";
        public GameMode GameMode => GameMode.Survival;
        public System.Collections.Generic.IEnumerable<Guid> LocalPlayerGuids => [];
        public System.Collections.Generic.IEnumerable<string> LocalPlayerNames => [];
        public int LocalPlayersCount => 0;
        public int FindReturningPlayerIndex(Guid playerGuid) => -1;
        public WorldSnapshot BuildSnapshot() {
            WorldSnapshot snapshot = new() {
                WorldSettings = new WorldSettings { Name = WorldName, GameMode = GameMode },
                WorldSeed = 9239,
                ServerGameTime = 789.5,
                Magnets = [new Engine.Vector3(2, 33, -4)]
            };
            // Force more than one compressed snapshot part, including a full 16³ furniture design.
            System.Random random = new(342);
            for (int index = 0; index < 2; index++) {
                int[] cells = new int[16 * 16 * 16];
                for (int i = 0; i < cells.Length; i++)
                    cells[i] = Terrain.MakeBlockValue(random.Next(1, 200), 0, random.Next(262144));
                snapshot.Designs.Add(new FurnitureDesignRecord {
                    Index = index,
                    Name = "Desk",
                    LinkedIndex = -1,
                    Resolution = 16,
                    Values = cells
                });
            }
            return snapshot;
        }
    }

    public static void InProcessSession(Action<bool, string> check) {
        ApiMigrationTests.LoadContent();
        MessageRegistry.Initialize();
        for (int i = 0; i < 20; i++) {
            RunSession(check);
        }
        check(NetworkManager.DyingPeersCount == 0, "20 consecutive sessions reuse the same endpoints and leave no peers");
    }

    static void RunSession(Action<bool, string> check) {
        // InProcessTransmitter maps endpoints to local array slots, separate from the advertised UDP port.
        const int serverSlot = 71;
        ServerSettings settings = new() { IsLanVisible = false, IsInternetVisible = false };
        TestWorld world = new();
        ServerSession server = new(settings, world, LocalIdentity.Create(hosting: true),
            _ => new Peer(new InProcessTransmitter(serverSlot)));
        if (!server.TryStart(out string error))
            throw new InvalidOperationException(error);
        try {
            JoinRequest request = new(new ServerAddress(InProcessTransmitter.GetAddress(serverSlot)), null) {
                PlayerName = "Alice",
                PlayerGuid = Guid.NewGuid(),
                ViewDistance = 96
            };
            using ClientSession client = new(request, LocalIdentity.Create(), _ => new Peer(new InProcessTransmitter(72))) {
                KnownContentsProvider = () => Enumerable.Repeat(true, 1024).ToArray()
            };
            client.Start();
            System.Diagnostics.Stopwatch timer = System.Diagnostics.Stopwatch.StartNew();
            while (client.Snapshot == null && client.End == null && server.End == null && timer.Elapsed.TotalSeconds < 10) {
                server.Drain();
                server.Update();
                server.Tick();
                client.Drain();
                client.Update();
                client.Tick();
                System.Threading.Thread.Sleep(2);
            }
            check(server.DiscoveryAnswersSent > 0 && client.Info?.InstanceId == server.InstanceId, "in-process server discovery");
            check(client.IsAccepted && server.Clients.Single().PlayerGuid == request.PlayerGuid, "in-process session handshake");
            check(client.State == ClientJoinState.BuildingProject && client.Snapshot?.WorldSeed == 9239 &&
                client.Snapshot.ServerGameTime == 789.5 && client.Snapshot.Magnets.Single() == new Engine.Vector3(2, 33, -4),
                "world snapshot transfer");
            check(client.SnapshotTotalBytes > 16384 && client.SnapshotReceivedBytes == client.SnapshotTotalBytes &&
                client.Snapshot.Designs.SelectMany(d => d.Values).SequenceEqual(world.BuildSnapshot().Designs.SelectMany(d => d.Values)),
                "multipart furniture snapshot matches host");
            client.Leave();
            check(client.End?.Disconnect == DisconnectReason.Left, "accepted client leaves cleanly");
        }
        finally {
            server.BeginStop();
            NetworkManager.UpdateDyingPeers(force: true);
        }
        check(server.State == ServerState.Stopped && server.Clients.Count == 0, "stopped server releases all clients");
    }

    public static void Run(Action<bool, string> check)
    {
        check(LocalIdentity.Create().ProtocolVersion == 7, "current protocol is 7");
        check(EntityMirror.GetBodyLimit() == 512 && EntityReplicator.NetIdWarningThreshold == 241591909,
            "desktop entity limits");
        string notice = PlayerReports.GetNotice("A", "B", ReportCategory.Spam, 2);
        check(notice.Contains('\n') && PlayerReports.ToOneLine(notice) == "A reported B: Spam (B: 2 reports for Spam)",
            "preserve multiline notice and flatten log projection");
        using (var displays = new DisplayStateReplicator(new ElectricDisplayLevels()))
        {
            using var owner = new Peer(new InProcessTransmitter());
            var peerData = (PeerData)Activator.CreateInstance(typeof(PeerData),
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance,
                null, new object[] { owner, InProcessTransmitter.GetAddress(200) }, null);
            var client = new NetworkClient(peerData);
            displays.AddClient(client, _ => false, _ => { });
            bool duplicate = false;
            try { displays.AddClient(client, _ => true, _ => { }); }
            catch (ArgumentException) { duplicate = true; }
            check(duplicate && displays.ClientsCount == 1, "duplicate registration does not replace a client queue");
        }
        var comm = new Comm(new InProcessTransmitter());
        try
        {
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic;
            var stateType = typeof(Comm).GetNestedType("Connection", hidden);
            var headerType = typeof(Comm).GetNestedType("MessagePartHeader", hidden);
            var state = Activator.CreateInstance(stateType, true);
            var header = Activator.CreateInstance(headerType);
            stateType.GetField("NextReliableReceiveSequenceIndex").SetValue(state, 1u);
            headerType.GetField("SequenceIndex").SetValue(header, 2u);
            var receive = typeof(Comm).GetMethod("ProcessReceivedMessage", hidden | System.Reflection.BindingFlags.Instance);
            var endpoint = InProcessTransmitter.GetAddress(201);
            foreach (byte payload in new byte[] { 3, 4 })
                receive.Invoke(comm, new object[] { endpoint, state, header, new byte[] { payload }, true });
            var pending = (System.Collections.Generic.Dictionary<uint, byte[]>)stateType.GetField("SequencedBytes").GetValue(state);
            check(pending.Count == 1 && pending[2u][0] == 4, "duplicate out-of-order sequence replaces buffered data");
        }
        finally
        {
            comm.Dispose();
        }
        foreach (int start in new[] { 40200, 40300 })
        {
            var ports = new System.Collections.Generic.List<int>();
            Guid initial = start == 40200 ? Guid.Empty : Guid.NewGuid();
            var settings = new ServerSettings { Port = start, ServerGuid = initial };
            var session = new ServerSession(settings, new TestWorld(), LocalIdentity.Create(), port =>
            {
                ports.Add(port);
                throw new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.AddressAlreadyInUse);
            });
            check(!session.TryStart(out string error, out var failure) && failure == ClientFailure.PortInUse
                && error == $"Port {start} is already in use." && ports.SequenceEqual(Enumerable.Range(start, start == 40200 ? 10 : 1)),
                $"occupied port policy for {start}");
            check(settings.ServerGuid == initial && session.Settings.ServerGuid != Guid.Empty
                && (initial == Guid.Empty || session.Settings.ServerGuid == initial),
                $"initialize missing host identity on the session copy for {start}");
        }
        check(NameFilter.IsSubstituteName("Player 1 2") && !NameFilter.IsSubstituteName("Player  1") && !NameFilter.IsSubstituteName("Player 1b"),
            "substitute name requires nonempty decimal runs");
        check(WordChangesFile.Read([], "", [], out string empty) == null && empty == "the file is empty" &&
            WordChangesFile.Read(new byte[131073], "", [], out string large) == null &&
            large == "the file has 131073 bytes, more than 131072", "word update size boundaries");
        check(PlayerReports.ToOneLine(null) == null, "empty report projection");
        check(NetworkUi.GetHostErrorTitleKey(null) == "NetworkError.HostFailed.Title", "host error lookup");
        check(HostGameDialog.GetAddressText(null, 40200) == "Not found", "unknown host address");
        var directory = new InternetServiceAddress(() => throw new InvalidOperationException(), 40220);
        directory.HandleResolved([IPAddress.IPv6Loopback, IPAddress.Loopback], null, 5);
        var cached = directory.GetEndpoints(304);
        check(cached.Count == 2 && cached[0].Address.Equals(IPAddress.Loopback)
            && cached[1].Address.Equals(IPAddress.IPv6Loopback), "DNS publishes one endpoint per family");
        directory.HandleResolved(null, "offline", 10);
        check(ReferenceEquals(cached, directory.GetEndpoints(304)), "failed DNS retains last known endpoints");
        var advert = new InternetAdvert { ProtocolVersion = 7, InstanceId = Guid.NewGuid(), ListenPort = 40220 };
        var packet = advert.Write();
        check(packet.Length == 24 && packet.AsSpan(0, 6).SequenceEqual("SCIA\x01\x07"u8) &&
            InternetAdvert.TryRead(packet, out var decoded) && decoded.InstanceId == advert.InstanceId &&
            decoded.ListenPort == 40220, "internet advert framing and identity");
        check(Enumerable.Range(0, packet.Length).All(i => !InternetAdvert.TryRead(packet[..i], out _))
            && !InternetAdvert.TryRead([..packet, 0], out _), "reject incomplete or overlong advert");
        var entries = new[] { IPAddress.Loopback, IPAddress.IPv6Loopback }
            .Select(ip => new InternetListEntry(new IPEndPoint(ip, 60001), packet)).ToArray();
        var pages = InternetList.WritePages(entries, 56);
        check(pages.Count == 2 && pages.Select((bytes, i) =>
            InternetList.TryRead(bytes, out var page) && page.PageIndex == i && page.PagesCount == 2 &&
            page.Entries.Single().Address.Equals(entries[i].Address) &&
            page.Entries.Single().Info.SequenceEqual(packet) &&
            Enumerable.Range(0, bytes.Length).All(n => !InternetList.TryRead(bytes[..n], out _))).All(x => x),
            "IPv4 and IPv6 list pages and truncated frames");
        using (var peer = new Peer(new InProcessTransmitter()))
        {
            peer.Start();
            var listing = InProcessTransmitter.GetAddress(201);
            var address = InProcessTransmitter.GetAddress(202);
            var servers = new InternetServers(new LocalIdentity { ProtocolVersion = 7 }, peer,
                new InternetServiceAddress([listing]), null);
            servers.SetActive(true, 0);
            servers.Update(0);
            check(!servers.HandleAnswer(listing, [0, 1], 0), "reject malformed list response");
            var advertiser = new InternetAdvertiser(peer, new InternetServiceAddress([listing]), advert.InstanceId, 7, 40200, 0);
            advertiser.Update(0);
            advertiser.HandleAnswer(listing, new InternetStatus { Status = InternetListingStatus.Listed, Address = address }.Write(), 0.25);
            check(advertiser.State == InternetHostState.Listed && advertiser.PublicAddress.Equals(address), "advertiser listed");
            advertiser.Update(3.24);
            check(advertiser.State == InternetHostState.Listed, "advertiser status still fresh");
            advertiser.Update(3.25);
            check(advertiser.State == InternetHostState.ServiceUnreachable && advertiser.PublicAddress == null, "status expires between adverts");
            var info = new ServerInfo { InstanceId = advert.InstanceId, WorldName = "Test", ProtocolVersion = 7 };
            byte[] page = InternetList.WritePages([new InternetListEntry(address, info.Write())], 512).Single();
            check(servers.HandleAnswer(listing, page, 1) && servers.Servers.Single().Address.Equals(address),
                "newly listed server");
            servers.Update(2);
            info.EchoTime = 2;
            check(servers.HandleAnswer(address, info.Write(), 2.25) &&
                servers.Servers.Single().DirectQuery == DirectQueryState.Answered &&
                servers.Servers.Single().Ping == .25f, "correlate answer with outstanding query");
            check(servers.HandleAnswer(address, info.Write(), 2.5) && servers.Servers.Single().Ping == .5f,
                "correlated duplicate updates round-trip time");
            servers.HandleAnswer(listing, InternetList.WritePages([], 512).Single(), 12);
            check(servers.Servers.Count == 0, "complete listing removes departed hosts");
            servers.HandleAnswer(listing, page, 13);
            check(servers.Servers.Single().DirectQuery == DirectQueryState.Answered, "relisted host retains known replies");
            servers.Update(38);
            check(servers.IsUnavailable && servers.Servers.Count == 0, "list timeout at 25 seconds");
            servers.SetActive(false, 38);
            servers.SetActive(true, 38);
            check(!servers.HasList && !servers.IsUnavailable, "stale list on reopen");
            servers.Update(46);
            check(servers.IsUnavailable, "initial timeout at 8 seconds");
        }
        var reports = new PlayerReports();
        var id = Guid.NewGuid();
        check(reports.Add(id, ReportCategory.Cheating) && !reports.Add(id, ReportCategory.Other)
            && !reports.Add(Guid.Empty, ReportCategory.Spam), "reporter identity across categories");
        for (int i = 1; i < 64; i++)
            reports.Add(Guid.NewGuid(), ReportCategory.Spam);
        var saved = PlayerReports.Read(reports.Write());
        check(saved.Count == 64 && saved.HasReporter(id) && saved.GetCount(ReportCategory.Spam) == 63 &&
            !saved.Add(Guid.NewGuid(), ReportCategory.Other), "report persistence and limit");
        var writer = new Writer();
        new PlayerTextMessage { Text = "Sign", FromSign = true, Blinking = true }.Write(writer);
        var bytes = writer.GetBytes();
        var message = new PlayerTextMessage();
        message.Read(new Reader(bytes));
        check(bytes[^1] == 5 && message.FromSign && message.Blinking && !message.PlayNotificationSound, "sign source flag");
        bytes[^1] = 8;
        bool rejected = false;
        try { message.Read(new Reader(bytes)); }
        catch (InvalidOperationException) { rejected = true; }
        check(rejected, "reserved text flag rejected");
        check(WordInputModel.MatchCapitals("A-B", "green") == "GREEN"
            && WordInputModel.MatchCapitals("A-b", "green") == "Green"
            && WordInputModel.MatchCapitals("ab", "green") == "green", "suggestion casing ignores uncased characters");
        var model = new WordInputModel(new[] { "green", "grass" }, 12, null);
        model.SetText("Green  gr", 9);
        check(!model.IsValid && model.GetSuggestions(9, 6).Contains("grass"), "predict incomplete token");
        model.SetText("Green  grass", 12);
        check(model.IsValid && model.Result == "Green grass", "normalize approved words");
        check(PlayerData.LevelAfterDeath(12, GameMode.Survival) == 9 &&
            PlayerData.LevelAfterDeath(12, GameMode.Challenging) == 8 &&
            PlayerData.LevelAfterDeath(12, GameMode.Cruel) == 6 &&
            PlayerData.LevelAfterDeath(1, GameMode.Cruel) == 1, "death penalties and minimum");
        check(NetworkSkins.GetBuiltInSkins(PlayerClass.Male).Length == 12 &&
            NetworkSkins.IsBuiltInFor(PlayerClass.Female, "$Female8") &&
            !NetworkSkins.IsBuiltInFor(PlayerClass.Male, "$Female8"), "skin catalog and class separation");
    }
}
