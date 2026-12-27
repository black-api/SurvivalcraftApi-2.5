using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using Game;

internal static class VanillaEntityTests {
    // The fixture was written by the independent 2.5.45.0 build. Do not derive expected IDs from the API database.
    public static XElement CheckVanilla(Action<bool, string> check) {
        using var zip = ZipFile.OpenRead(Path.Combine(AppContext.BaseDirectory, "Content.zip"));
        using var stream = zip.GetEntry("Assets/Database.xml")!.Open();
        XElement database = XElement.Load(stream);
        DatabaseManager.Initialize();
        DatabaseManager.LoadDataBaseFromXml(database);

        string[] lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "VanillaEntities.tsv"));
        check(lines.Length == 80, "protocol 7 template count");
        int verified = 0;
        for (int i = 0; i < lines.Length; ++i) {
            string[] row = lines[i].Split('\t');
            string name = row[1];
            int id = NetNameTable.IndexOf(name);
            if (int.Parse(row[0]) != i || id != i || NetNameTable.NameOf(i) != name || !NetNameTable.IsAllowedOnWire(id))
                throw new InvalidDataException($"Template {name} expected at {i}, found at {id}.");
            if (row[2] == "-") {
                check(name == "IntroShip" && NetNameTable.GetBodyTemplate(name) == null, "non-replicated ship still has a reserved index");
                continue;
            }

            byte[] bytes = Convert.FromHexString(row[2]);
            EntitySpawnMessage received = new();
            var reader = new Comms.Reader(bytes);
            received.Read(reader);
            EntitySpawnEntry entry = received.Entries.Single();
            string error = GameEntitySink.CheckSpawnTemplate(entry, out PlayerClass? player);
            if (reader.Position != reader.Length || entry.TemplateIndex != id || error != null)
                throw new InvalidDataException($"Rejected reference spawn for {name}: {error}");
            if (entry.IsYours)
                check(entry.PlayerIndex == 2 && entry.PlayIntro && player == (name == "MalePlayer" ? PlayerClass.Male : PlayerClass.Female), $"reference own player {name}");
            if (entry.SpawnValues != null) {
                entry.SpawnValues.Clear();
                EntitySpawnValues.Capture(NetNameTable.GetBodyTemplate(name), entry.SpawnValues);
            }
            entry.TemplateIndex = id;
            EntitySpawnMessage outbound = new();
            outbound.Entries.Add(entry);
            var writer = new Comms.Writer();
            outbound.Write(writer);
            if (!bytes.SequenceEqual(writer.GetBytes()))
                throw new InvalidDataException($"Different spawn bytes for {name}.");
            verified++;
        }
        check(verified == 79, "all 79 reference body and block-entity spawns validated in both directions");
        var extra = new EntitySpawnEntry { TemplateIndex = NetNameTable.IndexOf("Alpaca_White"), SpawnValues = [] };
        check(extra.TemplateIndex >= 80 && !NetNameTable.IsAllowedOnWire(extra.TemplateIndex)
            && GameEntitySink.CheckSpawnTemplate(extra, out _) != null, "plain protocol 7 excludes unnegotiated entities");
        var outgoing = new EntitySpawnMessage();
        extra.NetId = 1;
        outgoing.Entries.Add(extra);
        bool rejected = false;
        try {
            outgoing.Write(new Comms.Writer());
        }
        catch (ArgumentException) {
            rejected = true;
        }
        check(rejected, "serializer blocks unnegotiated extension templates");
        var invalid = new EntitySpawnEntry { TemplateIndex = 27, PlayerIndex = 1, IsYours = true };
        check(GameEntitySink.CheckSpawnTemplate(invalid, out _) == "Non-player template with a player index or flags",
            "player flags on a donkey still rejected");
        var missing = NetNameTable.BuildWireTable(["ZZZ", "MalePlayer", "AAA", "AAA", "FemalePlayer"]);
        check(missing.Count == 82 && missing[0] == null && missing[30] == "FemalePlayer" && missing[53] == "MalePlayer"
            && missing[80] == "AAA" && missing[81] == "ZZZ", "reserved slots and stable extension order");
        return database;
    }

    public static void CheckModded(Action<bool, string> check, XElement database, Func<LocalIdentity, RefuseReason?> join) {
        var extra = new EntitySpawnEntry { TemplateIndex = NetNameTable.IndexOf("Alpaca_White"), SpawnValues = [] };
        check(NetNameTable.IsAllowedOnWire(extra.TemplateIndex) && GameEntitySink.CheckSpawnTemplate(extra, out _) == null,
            "matching mod profile allows extended template");
        XElement changed = new(database);
        changed.Descendants("EntityTemplate").Single(e => (string)e.Attribute("Name") == "Alpaca_White")
            .SetAttributeValue("Name", "AAA_NewTemplate");
        DatabaseManager.LoadDataBaseFromXml(changed);
        check(NetNameTable.IndexOf("AAA_NewTemplate") == 80 && NetNameTable.IndexOf("MalePlayer") == 53
            && NetNameTable.IndexOf("Alpaca_White") == -1, "template cache refresh after database switch");
        check(join(LocalIdentity.Create()) == RefuseReason.ContentMismatch, "unmatched template catalog refused before snapshot");
        DatabaseManager.LoadDataBaseFromXml(database);
        check(join(LocalIdentity.Create()) == null, "restoring matching templates restores handshake");
    }
}
