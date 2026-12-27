using System.IO;
using Engine;

namespace Game;

public sealed class EngineAccessStorage : IAccessStorage {
    public static readonly EngineAccessStorage Instance = new EngineAccessStorage();

    private EngineAccessStorage() {
    }

    public bool FileExists(string path) {
        return Storage.FileExists(path);
    }

    public bool DirectoryExists(string path) {
        return Storage.DirectoryExists(path);
    }

    public void CreateDirectory(string path) {
        Storage.CreateDirectory(path);
    }

    public Stream OpenRead(string path) {
        return Storage.OpenFile(path, OpenFileMode.Read);
    }

    public Stream OpenWrite(string path) {
        return Storage.OpenFile(path, OpenFileMode.Create);
    }

    public void DeleteFile(string path) {
        Storage.DeleteFile(path);
    }

    public void MoveFile(string source, string target) {
        Storage.MoveFile(source, target);
    }
}
