using System.Reflection;

namespace Engine.Serialization {
    public static class TypeCache {
        public static Dictionary<string, Type> m_typesByName;

        public static Dictionary<string, string> m_shortToLong;

        public static Dictionary<string, string> m_longToShort;

        public static List<Assembly> m_loadedAssemblies;

        public static bool m_rescanAssemblies;

        public static ReadOnlyList<Assembly> LoadedAssemblies {
            get {
                lock (m_typesByName) {
                    if (m_rescanAssemblies) {
                        m_loadedAssemblies = new List<Assembly>(AppDomain.CurrentDomain.GetAssemblies());
                        m_rescanAssemblies = false;
                    }
                    return new ReadOnlyList<Assembly>(m_loadedAssemblies);
                }
            }
        }

        static TypeCache() {
            m_typesByName = [];
            m_shortToLong = [];
            m_longToShort = [];
            m_loadedAssemblies = [];
            m_rescanAssemblies = true;
            AddShortTypeName("bool", typeof(bool));
            AddShortTypeName("sbyte", typeof(sbyte));
            AddShortTypeName("byte", typeof(byte));
            AddShortTypeName("short", typeof(short));
            AddShortTypeName("ushort", typeof(ushort));
            AddShortTypeName("int", typeof(int));
            AddShortTypeName("uint", typeof(uint));
            AddShortTypeName("long", typeof(long));
            AddShortTypeName("ulong", typeof(ulong));
            AddShortTypeName("float", typeof(float));
            AddShortTypeName("double", typeof(double));
            AddShortTypeName("char", typeof(char));
            AddShortTypeName("string", typeof(string));
            // 这些内置转换器使用全名，保留原有存档类型名。
            m_typesByName.Add(typeof(decimal).FullName, typeof(decimal));
            m_typesByName.Add(typeof(DateTime).FullName, typeof(DateTime));
            m_typesByName.Add(typeof(Guid).FullName, typeof(Guid));
            m_typesByName.Add(typeof(Version).FullName, typeof(Version));
            AddShortTypeName("Vector2", typeof(Vector2));
            AddShortTypeName("Vector3", typeof(Vector3));
            AddShortTypeName("Vector4", typeof(Vector4));
            AddShortTypeName("Quaternion", typeof(Quaternion));
            AddShortTypeName("Matrix", typeof(Matrix));
            AddShortTypeName("Color", typeof(Color));
            AddShortTypeName("Point2", typeof(Point2));
            AddShortTypeName("Point3", typeof(Point3));
            AddShortTypeName("Rectangle", typeof(Rectangle));
            AddShortTypeName("Box", typeof(Box));
            AddShortTypeName("BoundingRectangle", typeof(BoundingRectangle));
            AddShortTypeName("BoundingBox", typeof(BoundingBox));
            AddShortTypeName("BoundingCircle", typeof(BoundingCircle));
            AddShortTypeName("BoundingSphere", typeof(BoundingSphere));
            AddShortTypeName("Plane", typeof(Plane));
            AddShortTypeName("Ray2", typeof(Ray2));
            AddShortTypeName("Ray3", typeof(Ray3));
            AppDomain.CurrentDomain.AssemblyLoad += delegate {
                lock (m_typesByName) {
                    m_rescanAssemblies = true;
                }
            };
        }

        public static bool IsKnownSystemAssembly(Assembly assembly) {
            string text = assembly.FullName.ToLowerInvariant();
            if (text.Contains("b77a5c561934e089")) {
                return true;
            }
            if (text.Contains("31bf3856ad364e35")) {
                return true;
            }
            if (text.Contains("b03f5f7f11d50a3a")) {
                return true;
            }
            if (text.Contains("89845dcd8080cc91")) {
                return true;
            }
            // 模组程序集可以使用下划线前缀，不能仅据该前缀跳过类型和序列化器扫描。
            if (text.Contains("7cec85d7bea7798e")
                || text.Contains("cc7b13ffcd2ddd51")
                || text.Contains("adb9793829ddae60")
                || text.Contains("84e04ff9cfb79065")) {
                return true;
            }
            return text.Contains("opentk") || text.Contains("sharpdx") || text.Contains("silk");
        }

        public static Type FindType(string typeName, bool skipSystemAssemblies, bool throwIfNotFound) {
            lock (m_typesByName) {
                if (!m_typesByName.TryGetValue(typeName, out Type value)) {
                    string longTypeName = GetLongTypeName(typeName);
                    foreach (Assembly loadedAssembly in LoadedAssemblies) {
                        if (!skipSystemAssemblies
                            || !IsKnownSystemAssembly(loadedAssembly)) {
#pragma warning disable IL2026
                            value = loadedAssembly.GetType(longTypeName);
#pragma warning restore IL2026
                            if (value != null) {
                                break;
                            }
                        }
                    }
                    if (value == null) {
                        return throwIfNotFound
                            ? throw new InvalidOperationException($"Type \"{longTypeName}\" not found in any loaded assembly.")
                            : null;
                    }
                    m_typesByName.Add(typeName, value);
                }
                return value;
            }
        }

        public static string GetShortTypeName(string longTypeName) =>
            m_longToShort.TryGetValue(longTypeName, out string value) ? value : longTypeName;

        public static string GetLongTypeName(string shortTypeName) =>
            m_shortToLong.TryGetValue(shortTypeName, out string value) ? value : shortTypeName;

        internal static IEnumerable<TypeInfo> GetSerializationTypes(Assembly assembly) {
            try {
                // 先枚举整个程序集。依赖不完整的模组不能参与注册，也不能阻塞加载失败界面本身的反序列化。
#pragma warning disable IL2026
                return assembly.GetTypes().Select(type => type.GetTypeInfo());
#pragma warning restore IL2026
            }
            catch (ReflectionTypeLoadException e) {
                Log.Warning($"Skipping serialization types in {assembly.GetName().Name}: {e.Message}");
                return [];
            }
        }

        static void AddShortTypeName(string shortTypeName, Type type) {
            m_shortToLong.Add(shortTypeName, type.FullName);
            m_longToShort.Add(type.FullName, shortTypeName);
            // 显式注册的内置类型无需扫描系统程序集，模组设置使用的别名和全名都应可用。
            m_typesByName.Add(shortTypeName, type);
            m_typesByName.Add(type.FullName, type);
        }
    }
}
