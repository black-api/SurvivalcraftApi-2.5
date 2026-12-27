#if RECOVERY
using System.Reflection;
using System.Runtime.InteropServices;
using Engine;
using Game;

// Only loaded into the isolated 2.5.45.0 recovery process. No game files are patched.
static class RecoveryStartup {
    const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
    static Delegate s_wndProc;

    public static void Initialize() {
        // The two Storage.ProcessPath overloads in cc7b5c6 get their data roots from different places.
        AppContext.SetData("Survivalcraft.DataRoot", Storage.DataDirectory);
        // This build sends error reports over a raw TCP connection outside of the HTTP proxy.
        typeof(AnalyticsManager).GetField("LastSendTime", PrivateStatic).SetValue(null, double.PositiveInfinity);

        // cc7b5c6 passes WNDCLASSEXW to RegisterClassW. Register the class once with the correct
        // Win32 function and the game's own callback before Window.Run tries to create the window.
        Type window = typeof(Window);
        MethodInfo register = window.GetMethod("RegisterClassW", PrivateStatic);
        if (register?.GetCustomAttribute<DllImportAttribute>()?.EntryPoint != "RegisterClassW"
            || register.GetParameters()[0].ParameterType.Name != "WNDCLASSEXW&") return;
        s_wndProc = window.GetMethod("WndProc", PrivateStatic).CreateDelegate(window.GetNestedType("WndProcDelegate", BindingFlags.NonPublic));
        WindowClass cls = new() {
            Size = (uint)Marshal.SizeOf<WindowClass>(),
            Style = 3,
            Procedure = Marshal.GetFunctionPointerForDelegate(s_wndProc),
            Instance = GetModuleHandleW(null),
            ClassName = "WindowClass"
        };
        if (RegisterClassExW(ref cls) == 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WindowClass {
        public uint Size, Style;
        public nint Procedure;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background, Menu;
        public string ClassName;
        public nint SmallIcon;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    static extern ushort RegisterClassExW(ref WindowClass cls);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern nint GetModuleHandleW(string name);
}
#endif
