using System;
using System.IO;
using Game;

internal static class ArchiveEntryTests {
    public static void Run(Action<bool, string> check) {
        foreach (ZipArchive.Compression method in Enum.GetValues<ZipArchive.Compression>()) {
            using MemoryStream data = new([0x50, 0x4b, 0x03, 0x04, 0x03, 0x00]);
            using ZipArchive archive = new() { ZipFileStream = data, ReadOnly = true, KeepStreamOpen = true };
            ZipArchiveEntry entry = new() { Method = method, FileSize = 3, FileOffset = 4 };
            bool rejected = false;
            try {
                archive.ExtractFile(entry, Stream.Null);
            }
            catch (EndOfStreamException) {
                rejected = true;
            }
            check(rejected && data.CanRead, $"reject truncated {method} entry without closing the archive");
        }
    }
}
