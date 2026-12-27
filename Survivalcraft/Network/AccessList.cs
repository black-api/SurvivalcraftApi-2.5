using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using Engine;

namespace Game;

public sealed class AccessList {
    private enum ReadOutcome {
        Success,
        Missing,
        Invalid,
        Unreadable
    }

    public const string FileName = "Access.xml";

    public const string TempFileName = "Access.xml.tmp";

    public const string BrokenFileName = "Access.xml.bad";

    public const int Version = 1;

    public const int MaxBans = 1024;

    private const string TimeFormat = "yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'";

    private readonly List<BanEntry> m_bans = new List<BanEntry>();

    private bool m_canSave = true;

    public bool CanSave => m_canSave;

    public int Count => m_bans.Count;

    public BanEntry FindBan(Guid guid, DateTime now) {
        RemoveExpired(now);
        return m_bans.Find((BanEntry b) => b.Guid == guid);
    }

    public BanEntry[] GetBans(DateTime now) {
        RemoveExpired(now);
        return m_bans.ToArray();
    }

    public BanEntry Ban(Guid guid, string name, int? minutes, string by, DateTime now) {
        if (guid == Guid.Empty) {
            throw new ArgumentException("Empty GUID.", "guid");
        }
        if (minutes < 1) {
            throw new ArgumentOutOfRangeException("minutes");
        }
        RemoveExpired(now);
        int num = m_bans.FindIndex((BanEntry b) => b.Guid == guid);
        if (num < 0 && Count >= 1024) {
            return null;
        }
        now = TruncateToSeconds(now);
        BanEntry banEntry = new BanEntry(guid, CutName(name), now, minutes.HasValue ? new DateTime?(now.AddMinutes(minutes.Value)) : ((DateTime?)null), CutName(by));
        if (num < 0) {
            m_bans.Add(banEntry);
        }
        else {
            m_bans[num] = banEntry;
        }
        return banEntry;
    }

    public bool Unban(Guid guid) {
        return m_bans.RemoveAll((BanEntry b) => b.Guid == guid) > 0;
    }

    public int RemoveExpired(DateTime now) {
        return m_bans.RemoveAll((BanEntry b) => b.IsExpired(now));
    }

    private static string CutName(string name) {
        return PayloadMagic.Sanitize((name ?? string.Empty).Trim(), 14);
    }

    private static DateTime TruncateToSeconds(DateTime time) {
        return new DateTime(time.Ticks - time.Ticks % 10000000, DateTimeKind.Utc);
    }

    public static string FormatTime(DateTime time) {
        return time.ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'", CultureInfo.InvariantCulture);
    }

    private static bool TryParseTime(string value, out DateTime result) {
        return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out result);
    }

    private static string GetAttribute(XElement node, string name) {
        return (string)node.Attribute(name);
    }

    public XElement ToXml() {
        return new XElement("Access", new XAttribute("Version", 1), m_bans.Select((BanEntry b) => {
            XName name = "Ban";
            object[] array = new object[5] {
                new XAttribute("Guid", b.Guid.ToString("N")),
                new XAttribute("Name", b.Name),
                new XAttribute("By", b.By),
                new XAttribute("Created", FormatTime(b.Created)),
                null
            };
            DateTime? expires = b.Expires;
            array[4] = ((!expires.HasValue) ? null : new XAttribute(value: FormatTime(expires.GetValueOrDefault()), name: "Expires"));
            return new XElement(name, array);
        }));
    }

    public static AccessList FromXml(XElement node, DateTime now) {
        ArgumentNullException.ThrowIfNull(node, "node");
        if (!(node.Name.LocalName == "Access")) {
            return null;
        }
        AccessList accessList = new AccessList();
        HashSet<Guid> hashSet = new HashSet<Guid>();
        int num = 0;
        foreach (XElement item in node.Elements("Ban")) {
            string text = GetAttribute(item, "Expires");
            DateTime result = default;
            if (accessList.Count < 1024 && Guid.TryParse(GetAttribute(item, "Guid"), out var result2) && !(result2 == Guid.Empty) && hashSet.Add(result2)) {
                if (!TryParseTime(GetAttribute(item, "Created"), out var result3)) {
                    result3 = TruncateToSeconds(now);
                }
                if (!TryParseTime(text, out result)) {
                    text = "";
                }
                accessList.m_bans.Add(new BanEntry(result2, CutName(GetAttribute(item, "Name")), result3, (text.Length == 0) ? ((DateTime?)null) : new DateTime?(result), CutName(GetAttribute(item, "By"))));
            }
            else {
                num++;
            }
        }
        if (num > 0) {
            Log.Warning("Access.xml: {0} ban entries skipped (invalid, repeated or over {1}) (Net/Security)", num, 1024);
        }
        accessList.RemoveExpired(now);
        return accessList;
    }

    public static string GetFilePath(string world) {
        return Storage.CombinePaths(world, "Server", "Access.xml");
    }

    private static byte[] ReadBounded(IAccessStorage storage, string path) {
        using Stream stream = storage.OpenRead(path);
        using MemoryStream memoryStream = new MemoryStream();
        byte[] buffer = new byte[4096];
        int num;
        while ((num = stream.Read(buffer, 0, 4096)) > 0) {
            if (memoryStream.Length + num > 1048576) {
                return null;
            }
            memoryStream.Write(buffer, 0, num);
        }
        return memoryStream.ToArray();
    }

    private static ReadOutcome TryRead(IAccessStorage storage, string path, DateTime now, out AccessList list) {
        list = null;
        if (!storage.FileExists(path)) {
            return ReadOutcome.Missing;
        }
        byte[] array;
        try {
            array = ReadBounded(storage, path);
        }
        catch (Exception ex) {
            Log.Warning($"Cannot read {path}: {ex.Message} (Net/Security)");
            return ReadOutcome.Unreadable;
        }
        if (array == null) {
            Log.Warning($"{path} is over {1048576} bytes (Net/Security)");
            return ReadOutcome.Invalid;
        }
        try {
            using MemoryStream input = new MemoryStream(array);
            using XmlReader reader = XmlReader.Create(input, new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit
            });
            list = FromXml(XElement.Load(reader), now);
            return (ReadOutcome)(((list == null) ? 1 : 0) * 2);
        }
        catch (XmlException ex2) {
            Log.Warning($"{path} is not valid XML: {ex2.Message} (Net/Security)");
            return ReadOutcome.Invalid;
        }
    }

    private static void TryDelete(IAccessStorage storage, string path) {
        try {
            if (storage.FileExists(path)) {
                storage.DeleteFile(path);
            }
        }
        catch (Exception ex) {
            Log.Warning($"Cannot delete {path}: {ex.Message} (Net/Security)");
        }
    }

    public static AccessList Load(string world) {
        return Load(world, EngineAccessStorage.Instance, DateTime.UtcNow);
    }

    public static AccessList Load(string world, IAccessStorage storage, DateTime now) {
        ArgumentNullException.ThrowIfNull(storage, "storage");
        try {
            return LoadFiles(world, storage, now);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
            Log.Warning("{0} cannot be read. Disabling access list saves. {1}", GetFilePath(world), ex.Message);
            return new AccessList {
                m_canSave = false
            };
        }
    }

    private static AccessList LoadFiles(string world, IAccessStorage storage, DateTime now) {
        string filePath = GetFilePath(world);
        string text = filePath + ".tmp";
        bool canSave = true;
        ReadOutcome readOutcome = TryRead(storage, text, now, out var list);
        if (readOutcome != ReadOutcome.Success) {
            switch (readOutcome) {
            case ReadOutcome.Invalid:
                Log.Warning($"Deleting {text}, an incomplete save (Net/Security)");
                TryDelete(storage, text);
                break;
            case ReadOutcome.Unreadable:
                canSave = false;
                break;
            }
            AccessList list2;
            switch (TryRead(storage, filePath, now, out list2)) {
            case ReadOutcome.Unreadable:
                Log.Error($"{filePath} cannot be read; the server starts with no bans and will not save them (Net/Security)");
                return new AccessList {
                    m_canSave = false
                };
            case ReadOutcome.Success: {
                AccessList accessList = list2;
                accessList.m_canSave = canSave;
                return accessList;
            }
            case ReadOutcome.Invalid:
                try {
                    Log.Error(string.Format("{0} is broken; kept as {1}, the server starts with no bans (Net/Security)", filePath, filePath + ".bad"));
                    storage.MoveFile(filePath, filePath + ".bad");
                }
                catch (Exception ex) {
                    Log.Error($"Cannot keep {filePath} aside, so the bans will not be saved: {ex.Message} (Net/Security)");
                    canSave = false;
                }
                break;
            }
            return new AccessList {
                m_canSave = canSave
            };
        }
        Log.Warning($"{text} was left by an interrupted save; using it (Net/Security)");
        try {
            Replace(storage, text, filePath);
        }
        catch (Exception ex) {
            Log.Warning($"Cannot finish the save of {filePath}: {ex.Message} (Net/Security)");
        }
        return list;
    }

    private static void Replace(IAccessStorage storage, string temp, string path) {
        storage.MoveFile(temp, path);
    }

    public void Save(string world) {
        Save(world, EngineAccessStorage.Instance);
    }

    public void Save(string world, IAccessStorage storage) {
        ArgumentNullException.ThrowIfNull(storage, "storage");
        if (!CanSave) {
            throw new InvalidOperationException("Access.xml could not be read at start, so it is not replaced.");
        }
        string filePath = GetFilePath(world);
        string directoryName = Storage.GetDirectoryName(filePath);
        if (!storage.DirectoryExists(directoryName)) {
            storage.CreateDirectory(directoryName);
        }
        using (Stream stream = storage.OpenWrite(filePath + ".tmp")) {
            ToXml().Save(stream);
        }
        Replace(storage, filePath + ".tmp", filePath);
    }
}
