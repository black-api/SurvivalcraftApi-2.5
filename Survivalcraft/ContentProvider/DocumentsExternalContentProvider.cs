using Engine;

namespace Game {
    /// <summary>
    /// 原版桌面端的文档交换目录，独立于 API 的磁盘提供器与游戏数据目录。
    /// </summary>
    public class DocumentsExternalContentProvider : IExternalContentProvider {
        readonly string m_rootDirectory;

        public string DisplayName => LanguageControl.Get("DocumentsExternalContentProvider", "DisplayName");

        public string Description => m_rootDirectory ?? string.Empty;

        public bool SupportsListing => true;

        public bool SupportsLinks => false;

        public bool RequiresLogin => false;

        public bool IsLoggedIn => true;

        public bool IsLocalProvider => true;

        public DocumentsExternalContentProvider() {
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrEmpty(documents)) {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (string.IsNullOrEmpty(home)) {
                    return;
                }
                documents = Path.Combine(home, "Documents");
            }
            m_rootDirectory = Path.Combine(documents, "Survivalcraft");
        }

        public void Dispose() { }

        public void Login(CancellableProgress progress, Action success, Action<Exception> failure) => failure(new NotSupportedException());

        public void Logout() => throw new NotSupportedException();

        public void List(string path, CancellableProgress progress, Action<ExternalContentEntry> success, Action<Exception> failure) {
            try {
                string directory = ToInternalPath(path);
                if (directory == m_rootDirectory) {
                    Directory.CreateDirectory(directory);
                }
                ExternalContentEntry entry = new() { Type = ExternalContentType.Directory, Path = path, Time = DateTime.UnixEpoch };
                foreach (string child in Directory.EnumerateDirectories(directory)) {
                    entry.ChildEntries.Add(new ExternalContentEntry {
                        Type = ExternalContentType.Directory, Path = ToExternalPath(child), Time = DateTime.UnixEpoch
                    });
                }
                foreach (string file in Directory.EnumerateFiles(directory)) {
                    FileInfo info = new(file);
                    entry.ChildEntries.Add(new ExternalContentEntry {
                        Type = ExternalContentManager.ExtensionToType(info.Extension),
                        Path = ToExternalPath(file),
                        Size = info.Length,
                        Time = info.LastWriteTime
                    });
                }
                success(entry);
            }
            catch (Exception ex) {
                failure(ex);
            }
        }

        public void Download(string path, CancellableProgress progress, Action<Stream> success, Action<Exception> failure) {
            try {
                success(File.OpenRead(ToInternalPath(path)));
            }
            catch (Exception ex) {
                failure(ex);
            }
        }

        public void Upload(string path, Stream stream, CancellableProgress progress, Action<string> success, Action<Exception> failure) {
            Task.Run(() => {
                try {
                    string file = ToInternalPath(path);
                    string directory = Path.GetDirectoryName(file);
                    Directory.CreateDirectory(directory);
                    string name = Path.GetFileNameWithoutExtension(file);
                    string extension = Path.GetExtension(file);
                    for (int i = 0; i < 1000; i++) {
                        string destination = i == 0 ? file : Path.Combine(directory, $"{name}{i}{extension}");
                        if (File.Exists(destination)) {
                            continue;
                        }
                        using (FileStream output = File.Open(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                            stream.CopyTo(output);
                        }
                        Dispatcher.Dispatch(() => success(destination));
                        return;
                    }
                    throw new IOException($"No available name for \"{path}\".");
                }
                catch (Exception ex) {
                    Dispatcher.Dispatch(() => failure(ex));
                }
            });
        }

        public void Link(string path, CancellableProgress progress, Action<string> success, Action<Exception> failure) =>
            failure(new NotSupportedException());

        string ToExternalPath(string path) => path[m_rootDirectory.Length..].Replace('\\', '/');

        string ToInternalPath(string path) {
            if (m_rootDirectory == null) {
                throw new DirectoryNotFoundException("Documents directory is unavailable.");
            }
            if (string.IsNullOrEmpty(path) || path == "/") {
                return m_rootDirectory;
            }
            string relative = WorldsManager.GetSafeWorldEntryName(path) ?? throw new InvalidDataException("Invalid document path.");
            return Path.Combine(m_rootDirectory, relative);
        }
    }
}