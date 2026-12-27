using System.IO;

namespace Game;

public interface IAccessStorage {
    bool FileExists(string path);

    bool DirectoryExists(string path);

    void CreateDirectory(string path);

    Stream OpenRead(string path);

    Stream OpenWrite(string path);

    void MoveFile(string source, string target);

    void DeleteFile(string path);
}
