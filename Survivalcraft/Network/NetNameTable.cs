using System;
using System.Collections.Generic;
using System.Linq;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game;

public static class NetNameTable {
    public const string MalePlayerTemplate = "MalePlayer";

    public const string FemalePlayerTemplate = "FemalePlayer";

    // Protocol 7 transmits indices, not names. Freeze the 2.5.45.0 database order even if a mod adds or removes templates.
    private static readonly string[] s_protocol7Templates = [
        "AICreature", "Barracuda", "Bass_Freshwater", "Bass_Sea", "Bear",
        "Bear_Black", "Bear_Brown", "Bear_Polar", "Beluga", "Bird",
        "Bison", "Boat", "Bull", "Bull_Black", "Bull_Brown",
        "Bull_White", "Camel", "Camel_Saddled", "Cassowary", "Cetacean",
        "Chest", "Cow", "Cow_Black", "Cow_Brown", "CraftingTable",
        "Creature", "Dispenser", "Donkey", "Donkey_Saddled", "Duck",
        "FemalePlayer", "Fish", "FlightlessBird", "Furnace", "Giraffe",
        "Gnu", "Horse", "Horse_Bay", "Horse_Bay_Saddled", "Horse_Black",
        "Horse_Black_Saddled", "Horse_Chestnut", "Horse_Chestnut_Saddled", "Horse_Palomino", "Horse_Palomino_Saddled",
        "Horse_White", "Horse_White_Saddled", "Hyena", "IntroShip", "Jaguar",
        "LandAnimal", "Leopard", "Lion", "MalePlayer", "Moose",
        "Orca", "Ostrich", "Pigeon", "Piranha", "Player",
        "Raven", "Ray", "Ray_Brown", "Ray_Yellow", "Reindeer",
        "Rhino", "Seagull", "Shark", "Shark_Bull", "Shark_GreatWhite",
        "Shark_Tiger", "Sparrow", "Tiger", "Tiger_White", "Werewolf",
        "Wildboar", "Wolf", "Wolf_Coyote", "Wolf_Gray", "Zebra",
    ];

    private static List<string> m_entityTemplates;

    private static Dictionary<string, int> m_indices;

    private static GameDatabase m_sourceDatabase;

    public static ReadOnlyList<string> EntityTemplates {
        get {
            EnsureBuilt();
            return new ReadOnlyList<string>(m_entityTemplates);
        }
    }

    public static int IndexOf(string name) {
        EnsureBuilt();
        if (name != null && m_indices.TryGetValue(name, out var value)) {
            return value;
        }
        return -1;
    }

    public static string NameOf(int index) {
        EnsureBuilt();
        if (index >= 0 && index < m_entityTemplates.Count) {
            return m_entityTemplates[index];
        }
        return null;
    }

    public static PlayerClass? GetPlayerClass(int index) {
        string text = NameOf(index);
        if (text == "MalePlayer") {
            return PlayerClass.Male;
        }
        if (text == "FemalePlayer") {
            return PlayerClass.Female;
        }
        return null;
    }

    public static ValuesDictionary GetBodyTemplate(string name) {
        ValuesDictionary valuesDictionary = ((name != null) ? DatabaseManager.FindEntityValuesDictionary(name, throwIfNotFound: false) : null);
        if (valuesDictionary == null || valuesDictionary.GetValue<ValuesDictionary>("Body", null) == null) {
            return null;
        }
        return valuesDictionary;
    }

    public static ReadOnlyList<string> Build(IEnumerable<string> objects) {
        if (objects == null) {
            throw new ArgumentNullException("names");
        }
        return new ReadOnlyList<string>(objects.Where((string n) => n != null).Distinct(StringComparer.Ordinal).OrderBy((string n) => n, StringComparer.Ordinal)
            .ToList());
    }

    internal static bool IsAllowedOnWire(int index) =>
        index >= 0 && (index < s_protocol7Templates.Length || (NetworkModProfile.SupportsExtendedTemplates && NameOf(index) != null));

    internal static List<string> BuildWireTable(IEnumerable<string> templates) {
        HashSet<string> remaining = new(templates, StringComparer.Ordinal);
        remaining.Remove(null);
        List<string> names = new(s_protocol7Templates.Length);
        foreach (string name in s_protocol7Templates) {
            // A missing template leaves an unusable slot. Never substitute the next entity.
            names.Add(remaining.Remove(name) ? name : null);
        }
        names.AddRange(remaining.OrderBy(name => name, StringComparer.Ordinal));
        return names;
    }

    private static void EnsureBuilt() {
        // Loading a different set of mods replaces the template database.
        GameDatabase database = DatabaseManager.GameDatabase;
        if (m_sourceDatabase == database) {
            return;
        }
        IEnumerable<DatabaseObject> templates = database.Database.Root.GetExplicitNestingChildren(database.EntityTemplateType, directChildrenOnly: false);
        List<string> names = BuildWireTable(templates.Select(template => template.Name));
        Dictionary<string, int> indices = new(StringComparer.Ordinal);
        for (int i = 0; i < names.Count; i++) {
            if (names[i] != null) indices.Add(names[i], i);
        }
        m_indices = indices;
        m_entityTemplates = names;
        m_sourceDatabase = database;
    }
}
