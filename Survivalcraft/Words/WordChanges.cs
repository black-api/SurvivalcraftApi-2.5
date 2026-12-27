using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Engine;

namespace Game;

internal sealed class WordChanges {
    public int Version;
    public readonly List<string> Added = [];
    public readonly List<string> Removed = [];
    public readonly List<string> BadWords = [];
}

internal static class WordChangesFile {
    private const int MaxBytes = 131072;

    public static WordChanges Read(byte[] data, string key, IEnumerable<string> builtIn, out string error) {
        error = null;
        try {
            if (data == null || data.Length == 0)
                throw new InvalidDataException("the file is empty");
            if (data.Length > MaxBytes)
                throw new InvalidDataException($"the file has {data.Length} bytes, more than {MaxBytes}");
            string text = new UTF8Encoding(false, true).GetString(data);
            string[] lines = (text.StartsWith('\uFEFF') ? text[1..] : text).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int last = Array.FindLastIndex(lines, line => !string.IsNullOrWhiteSpace(line));
            if (last < 0 || !lines[last].Trim().StartsWith("signature:", StringComparison.Ordinal))
                throw new InvalidDataException("no signature line at the end");
            byte[] signature = Convert.FromBase64String(lines[last].Trim()[10..].Trim());
            int end = last;
            while (end > 0 && lines[end - 1].TrimEnd(' ', '\t').Length == 0)
                end--;
            StringBuilder signed = new();
            for (int i = 0; i < end; i++)
                signed.Append(lines[i].TrimEnd(' ', '\t')).Append('\n');
            using ECDsa verifier = ECDsa.Create();
            byte[] publicKey = Convert.FromBase64String(key);
            verifier.ImportSubjectPublicKeyInfo(publicKey, out int consumed);
            if (consumed != publicKey.Length || verifier.KeySize != 256 ||
                verifier.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value)
                throw new InvalidDataException("the game has no P-256 public key");
            if (signature.Length != 64 || !verifier.VerifyData(Encoding.UTF8.GetBytes(signed.ToString()),
                signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
                throw new InvalidDataException("the signature does not match");
            return Parse(lines.Take(last), builtIn);
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or ArgumentException or CryptographicException or PlatformNotSupportedException) {
            error = ex.Message;
            return null;
        }
    }

    private static string Shorten(string value) => value.Length <= 40 ? value : value[..40] + "...";

    private static WordChanges Parse(IEnumerable<string> lines, IEnumerable<string> builtIn) {
        WordChanges changes = new();
        int number = 0;
        foreach (string raw in lines) {
            number++;
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            if (line.StartsWith("version:", StringComparison.Ordinal)) {
                if (changes.Version != 0)
                    throw new InvalidDataException($"line {number}: a second version line");
                if (!int.TryParse(line[8..].Trim(), out changes.Version) || changes.Version < 1)
                    throw new InvalidDataException($"line {number}: the version is not a whole number from 1");
                continue;
            }
            List<string> words = line[0] switch {
                '+' => changes.Added,
                '-' => changes.Removed,
                '!' => changes.BadWords,
                _ => throw new InvalidDataException($"line {number}: not a comment, version, +word, -word or !word: \"{Shorten(line)}\"")
            };
            string word = line[1..].Trim();
            int minimum = line[0] == '!' ? 3 : 1;
            if (word.Length < minimum || word.Length > 16 || !word.All(char.IsAsciiLetterLower))
                throw new InvalidDataException($"line {number}: \"{Shorten(word)}\" is not {minimum}-16 lowercase letters a-z");
            words.Add(word);
        }
        if (changes.Version == 0)
            throw new InvalidDataException("no version line");
        if (changes.Added.Count > 1000 || changes.Removed.Count > 1000 || changes.BadWords.Count > 200)
            throw new InvalidDataException($"{changes.Added.Count} added, {changes.Removed.Count} removed, {changes.BadWords.Count} bad words: at most 1000, 1000 and 200");
        foreach (string word in changes.Added.Intersect(changes.Removed))
            throw new InvalidDataException($"\"{word}\" is both added and removed");
        string[] denied = builtIn.Concat(changes.BadWords).Where(s => s.Length > 0).ToArray();
        foreach (string word in changes.Added)
            if (denied.Any(bad => word.Contains(bad, StringComparison.Ordinal)))
                throw new InvalidDataException($"the added word \"{word}\" contains a bad word");
        return changes;
    }
}

internal static class RemoteWordChanges {
    private const string Cache = "data:/WordChanges.txt";
    private const string Url = "http://files.kaalus.com:30096/words/WordChanges.txt";
    private const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAETI1VXvbQmXXgFcvFRnZa26YpudGV7+qiLw5n2rV8qdCXDX+vd8lqJ8VHKdi49jqnqV7glNy4HApp3chUlovmog==";
    private static WordChanges m_waiting;
    private static byte[] m_data;
    private static bool m_downloading;
    private static bool m_initialized;
    public static int Version { get; private set; }

    public static bool IsWaiting => m_waiting != null;

    public static void Initialize() {
        if (OperatingSystem.IsBrowser())
            return;
        m_initialized = true;
        try {
            if (!Storage.FileExists(Cache))
                return;
            byte[] bytes = Storage.ReadAllBytes(Cache);
            WordList.LoadBuiltIn();
            WordChanges cached = WordChangesFile.Read(bytes, PublicKey, WordList.BuiltInBadWords, out string error);
            if (cached == null) {
                Log.Warning("Cached word list changes ignored: {0}", error);
                return;
            }
            Version = cached.Version;
            m_data = bytes;
            Apply(cached);
        }
        catch (Exception ex) {
            Log.Warning("Cached word list changes not read. Reason: {0}", ex.Message);
        }
    }

    public static void Update() {
        ApplyWaiting();
        if (!m_initialized || m_downloading || !Time.PeriodicEvent(2, 0) || DateTime.Now < SettingsManager.WordChangesNextUpdateTime)
            return;
        SettingsManager.WordChangesNextUpdateTime = DateTime.Now.AddHours(1);
        m_downloading = true;
        Log.Information("Downloading word list changes");
        WebManager.Get(Url, null, null, null, bytes => {
            m_downloading = false;
            SettingsManager.WordChangesNextUpdateTime = DateTime.Now.AddDays(1);
            HandleDownloaded(bytes);
        }, ex => {
            m_downloading = false;
            Log.Warning("Failed downloading word list changes. Reason: {0}", ex.Message);
        });
    }

    private static bool HandleDownloaded(byte[] bytes) {
        WordList.LoadBuiltIn();
        WordChanges changes = WordChangesFile.Read(bytes, PublicKey, WordList.BuiltInBadWords, out string error);
        if (changes == null) {
            Log.Warning("Downloaded word list changes ignored, the last good ones stay: {0}", error);
            return false;
        }
        if (changes.Version < Version) {
            Log.Warning("Downloaded word list changes ignored: version {0} is older than version {1} in use", changes.Version, Version);
            return false;
        }
        if (m_data != null && bytes.SequenceEqual(m_data))
            return false;
        Version = changes.Version;
        m_data = bytes;
        try {
            Storage.WriteAllBytes(Cache, bytes);
        }
        catch (Exception ex) {
            Log.Warning("Word list changes not cached. Reason: {0}", ex.Message);
        }
        m_waiting = changes;
        ApplyWaiting();
        return true;
    }

    private static void ApplyWaiting() {
        if (IsWaiting && !WordList.IsInUse) {
            WordChanges changes = m_waiting;
            m_waiting = null;
            Apply(changes);
        }
    }

    internal static void Reset() {
        Version = 0;
        m_waiting = null;
        m_data = null;
        m_downloading = false;
    }

    private static void Apply(WordChanges changes) {
        WordList.ApplyChanges(changes);
        Log.Information($"Word list changes version {changes.Version} applied: {changes.Added.Count} words added, {changes.Removed.Count} removed, {changes.BadWords.Count} bad words");
    }
}
