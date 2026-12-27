using System;
using System.Reflection;

using Silk.NET.Windowing;
using Silk.NET.Maths;

using W = Engine.Window;
public class MockWindow : DispatchProxy
{
    public Vector2D<int> pos = new(44, 56), size = new(940, 640);
    public WindowState state = WindowState.Normal;
    protected override object Invoke(MethodInfo m, object[] a)
    {
        switch (m.Name)
        {
            case "get_WindowState":
                return state;
            case "set_WindowState":
                state = (WindowState)a[0];
                if (state == WindowState.Fullscreen)
                {
                    pos = new(0, 0);
                    size = new(2560, 1440);
                }
                return null;
            case "set_WindowBorder":
                return null;
            case "get_Position":
                return pos;
            case "set_Position":
                pos = (Vector2D<int>)a[0];
                return null;
            case "get_Size":
                return size;
            case "set_Size":
                size = (Vector2D<int>)a[0];
                return null;
            default:
                throw new Exception(m.Name);
        }
    }
    public static void Verify()
    {
        var w = DispatchProxy.Create<IWindow, MockWindow>();
        var x = (MockWindow)w;
        W.m_gameWindow = w;
        W.m_view = w;
        try {
            W.WindowMode = Engine.WindowMode.Fullscreen;
            if (x.pos.X != 0 || x.size.X != 2560)
                throw new Exception("Fullscreen not applied");
            W.WindowMode = Engine.WindowMode.Fullscreen;
            W.WindowMode = Engine.WindowMode.Resizable;
            if (x.pos.X != 44 || x.pos.Y != 56 || x.size.X != 940 || x.size.Y != 640)
                throw new Exception("Restore failed");
        }
        finally {
            W.m_gameWindow = null;
            W.m_view = null;
        }
    }
}
