using System.Runtime.InteropServices;
using System.Text;

namespace Engine {
    public static class Utilities {
        public static void Swap<T>(ref T a, ref T b) {
            (b, a) = (a, b);
        }

        public static long GetTotalAvailableMemory() {
#if WINDOWS
            // 与 2.5 Windows 版的默认画质判定保持一致。
            return 8L * 1024 * 1024 * 1024;
#else
            return GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
#endif
        }

        public static int SizeOf<T>() where T : unmanaged => Marshal.SizeOf<T>();

        public static unsafe T PtrToStructure<T>(void* ptr) where T : unmanaged => *(T*)ptr;

        public static unsafe T PtrToStructure<T>(IntPtr ptr) where T : unmanaged => PtrToStructure<T>(ptr.ToPointer());

        public static unsafe T ArrayToStructure<T>(Array array) where T : unmanaged {
            GCHandle gCHandle = GCHandle.Alloc(array, GCHandleType.Pinned);
            try {
                return PtrToStructure<T>(gCHandle.AddrOfPinnedObject().ToPointer());
            }
            finally {
                gCHandle.Free();
            }
        }

        public static byte[] StructureToArray<T>(T structure) where T : unmanaged {
            byte[] array = new byte[SizeOf<T>()];
            GCHandle gCHandle = GCHandle.Alloc(structure, GCHandleType.Pinned);
            try {
                Marshal.Copy(gCHandle.AddrOfPinnedObject(), array, 0, array.Length);
                return array;
            }
            finally {
                gCHandle.Free();
            }
        }

        // 码段以十进制 UTF-16 码元表示，如 "32-127;8192-8303"。
        public static string ParseCodeRanges(string codeRanges) {
            try {
                StringBuilder sb = new();
                foreach (string range in codeRanges.Split(';')) {
                    string[] parts = range.Split('-');
                    if (parts.Length > 2) {
                        throw new FormatException($"Invalid code range: {range}");
                    }
                    int start = ushort.Parse(parts[0].Trim());
                    int end = parts.Length == 2 ? ushort.Parse(parts[1].Trim()) : start;
                    // U+FFFF 是合法上限，不能用 char 作为循环计数器。
                    for (int code = start; code <= end; code++) {
                        sb.Append((char)code);
                    }
                }
                return sb.ToString();
            }
            catch (Exception e) {
                throw new FormatException("Invalid code ranges string.", e);
            }
        }

        public static void Dispose<T>(ref T disposable) where T : IDisposable {
            if (disposable != null) {
                disposable.Dispose();
                disposable = default;
            }
        }

        public static void DisposeCollection<T>(ICollection<T> disposableCollection) where T : IDisposable {
            if (disposableCollection != null) {
                foreach (T item in disposableCollection) {
                    item?.Dispose();
                }
                if (!disposableCollection.IsReadOnly) {
                    disposableCollection.Clear();
                }
            }
        }
    }
}
