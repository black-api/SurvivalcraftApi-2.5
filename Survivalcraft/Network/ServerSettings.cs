using System;
using System.IO;
using System.Xml.Linq;
using Engine;
using XmlUtilities;

namespace Game;

public sealed class ServerSettings {
    public const int MinPort = 1024;

    public const int MaxPort = 65535;

    public const int MinMaxPlayers = 2;

    public const int MaxMaxPlayers = 32;

    public const int MaxPasswordLength = 32;

    public int Port = 40200;

    public int MaxPlayers = 8;

    public string Password = string.Empty;

    public bool IsLanVisible = true;

    public bool IsInternetVisible;

    public bool HostOnStart;

    public bool HostOnly;

    public bool CheatChecks = true;

    public int MaxJoinedViewDistance = 128;

    public bool AreExplosivesAllowed = true;

    public bool IsLavaHostOnly;

    public static readonly int[] SignMessageRangeChoices = [0, 8, 16, 32, -1];

    public int SignMessageRange = 16;

    public static string GetSignMessageRangeText(int range) => range switch
        {
            -1 => "Everyone",
            0 => "Off",
            int distance => $"{distance} blocks"
        };

    public bool IsSignMessageInRange(float distance) =>
        SignMessageRange == -1 || (SignMessageRange != 0 && distance <= SignMessageRange);

    public Guid ServerGuid;

    public ServerSettings Clone() {
        return (ServerSettings)MemberwiseClone();
    }

    public override string ToString() {
        return string.Format("port {0}, max {1} players, {2}, {3}, {4}", new object[5]
        {
            Port,
            MaxPlayers,
            string.IsNullOrEmpty(Password) ? "no password" : "password",
            IsLanVisible ? "LAN visible" : "hidden from LAN",
            IsInternetVisible ? "internet visible" : "not listed on the internet"
        });
    }

    public static int[] GetJoinedViewDistanceChoices(int limit) {
        return Array.FindAll(NetworkTuning.MaxJoinedViewDistanceChoices, (int v) => v <= limit);
    }

    public string Validate() {
        if (Port < 1024 || Port > 65535) {
            return "Port must be between 1024 and 65535.";
        }
        if (MaxPlayers < 2 || MaxPlayers > 32) {
            return "Max players must be between 2 and 32.";
        }
        if ((Password ?? "").Length > 32) {
            return "Password must be at most 32 characters.";
        }
        if (!IsJoinedViewDistanceAllowed(MaxJoinedViewDistance, NetworkTuning.MaxTerrainRadius)) {
            return "View distance must be one of " + string.Join(", ", GetJoinedViewDistanceChoices(NetworkTuning.MaxTerrainRadius)) + ".";
        }
        if (Array.IndexOf(SignMessageRangeChoices, SignMessageRange) < 0) {
            return "Unknown range of sign messages.";
        }
        return null;
    }

    public static bool IsJoinedViewDistanceAllowed(int distance, int limit) {
        if (Array.IndexOf(NetworkTuning.MaxJoinedViewDistanceChoices, distance) >= 0) {
            return distance <= limit;
        }
        return false;
    }

    public void Load(XElement node) {
        if (node == null) {
            throw new ArgumentNullException("node");
        }
        int num = XmlUtils.GetAttributeValue(node, "Port", Port);
        if (num < 1024) {
            num = 1024;
        }
        else if (num > 65535) {
            num = 65535;
        }
        Port = num;
        int num2 = XmlUtils.GetAttributeValue(node, "MaxPlayers", MaxPlayers);
        if (num2 < 2) {
            num2 = 2;
        }
        else if (num2 > 32) {
            num2 = 32;
        }
        MaxPlayers = num2;
        string text = XmlUtils.GetAttributeValue(node, "Password", Password) ?? string.Empty;
        Password = ((text.Length > 32) ? text.Substring(0, 32) : text);
        IsLanVisible = XmlUtils.GetAttributeValue(node, "IsLanVisible", IsLanVisible);
        IsInternetVisible = XmlUtils.GetAttributeValue(node, "IsInternetVisible", IsInternetVisible);
        HostOnStart = XmlUtils.GetAttributeValue(node, "HostOnStart", HostOnStart);
        HostOnly = HostOnStart && XmlUtils.GetAttributeValue(node, "HostOnly", HostOnly);
        CheatChecks = XmlUtils.GetAttributeValue(node, "CheatChecks", CheatChecks);
        AreExplosivesAllowed = XmlUtils.GetAttributeValue(node, "AreExplosivesAllowed", AreExplosivesAllowed);
        IsLavaHostOnly = XmlUtils.GetAttributeValue(node, "IsLavaHostOnly", IsLavaHostOnly);
        int range = Math.Min(XmlUtils.GetAttributeValue(node, "SignMessageRange", SignMessageRange), 32);
        if (Array.IndexOf(SignMessageRangeChoices, range) >= 0) {
            SignMessageRange = range;
        }
        int attributeValue = XmlUtils.GetAttributeValue(node, "MaxJoinedViewDistance", MaxJoinedViewDistance);
        if (IsJoinedViewDistanceAllowed(attributeValue, NetworkTuning.MaxTerrainRadius)) {
            MaxJoinedViewDistance = attributeValue;
        }
        if (Guid.TryParseExact(XmlUtils.GetAttributeValue(node, "ServerGuid", string.Empty), "N", out var result)) {
            ServerGuid = result;
        }
    }

    public void Save(XElement node) {
        if (node == null) {
            throw new ArgumentNullException("node");
        }
        XmlUtils.SetAttributeValue(node, "Port", Port);
        XmlUtils.SetAttributeValue(node, "MaxPlayers", MaxPlayers);
        XmlUtils.SetAttributeValue(node, "Password", Password ?? string.Empty);
        XmlUtils.SetAttributeValue(node, "IsLanVisible", IsLanVisible);
        XmlUtils.SetAttributeValue(node, "IsInternetVisible", IsInternetVisible);
        XmlUtils.SetAttributeValue(node, "HostOnStart", HostOnStart);
        XmlUtils.SetAttributeValue(node, "HostOnly", HostOnStart && HostOnly);
        XmlUtils.SetAttributeValue(node, "CheatChecks", CheatChecks);
        XmlUtils.SetAttributeValue(node, "AreExplosivesAllowed", AreExplosivesAllowed);
        XmlUtils.SetAttributeValue(node, "IsLavaHostOnly", IsLavaHostOnly);
        XmlUtils.SetAttributeValue(node, "SignMessageRange", SignMessageRange);
        XmlUtils.SetAttributeValue(node, "MaxJoinedViewDistance", MaxJoinedViewDistance);
        if (ServerGuid != Guid.Empty) {
            XmlUtils.SetAttributeValue(node, "ServerGuid", ServerGuid.ToString("N"));
        }
    }

    public static string GetFilePath(string world) {
        return Storage.CombinePaths(world, "Server", "Server.xml");
    }

    public static ServerSettings LoadFromWorld(string world) {
        string filePath = GetFilePath(world);
        try {
            if (!Storage.FileExists(filePath)) {
                return null;
            }
            using Stream stream = Storage.OpenFile(filePath, OpenFileMode.Read);
            XElement node = XmlUtils.LoadXmlFromStream(stream, null, throwOnError: true);
            ServerSettings serverSettings = new ServerSettings();
            serverSettings.Load(node);
            return serverSettings;
        }
        catch (Exception ex) {
            Log.Warning($"Cannot read {filePath}: {ex.Message} (Net/Session)");
            return null;
        }
    }

    public void SaveToWorld(string world) {
        Storage.CreateDirectory(Storage.CombinePaths(world, "Server"));
        XElement node = new XElement("Server");
        Save(node);
        using Stream stream = Storage.OpenFile(GetFilePath(world), OpenFileMode.Create);
        XmlUtils.SaveXmlToStream(node, stream, null, throwOnError: true);
    }
}
