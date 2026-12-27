using System;
using System.Reflection;
using System.IO;

using Engine;
using Engine.Media;

using Game;
class StorageAndAudioTests
{
    const BindingFlags All = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    static int n;
    static void Check(bool ok, string msg)
    {
        if (!ok)
            throw new Exception(msg);
        n++;
        Console.WriteLine("PASS " + msg);
    }
    static Type G(string name) => typeof(Game.GameManager).Assembly.GetType("Game." + name, true);
    public static void Run()
    {
        var choose = G("PackageDataFolder").GetMethod("Choose", All);
        string Folder(string name, Func<string> fn, string path, string text)
        {
            object[] args = { name, fn, path, null };
            var v = (string)choose.Invoke(null, args);
            Check(((string)args[3]).Contains(text), "package folder " + text);
            return v;
        }
        int calls = 0;
        string localRoot = Path.GetFullPath("test-local");
        string absolute = Path.GetFullPath("test-absolute");
        Check(Folder(null, () => { calls++; return "unused"; }, localRoot, "Not running") == null && calls == 0, "unpacked skips provider");
        Check(Folder("test", () => absolute, null, "LocalState") == absolute, "provider path");
        Check(Folder("test", () => "relative", localRoot, "not an absolute path") == Path.Combine(localRoot, "Packages", "test", "LocalState"), "relative fallback");
        Check(Folder("test", () => throw new Exception("missing"), null, "missing") == null, "failure no local");
        // The API distributes PNG assets and decodes them with ImageSharp.
        foreach (bool alpha in new[] { true, false }) {
            Image source = new(1, 1);
            source.SetPixel(0, 0, new Color(13, 24, 35, 46));
            using MemoryStream encoded = new();
            Image.Save(source, encoded, ImageFileFormat.Png, alpha, sync: true);
            encoded.Position = 0;
            Color pixel = Image.Load(encoded).Pixels[0];
            encoded.Position = 0;
            byte[] bytes = Game.BlocksTexturesManager.EncodeTextureForNetwork(encoded);
            Image remote = Game.BlocksTexturesManager.DecodeNetworkTexture(bytes);
            Check(remote.Pixels[0] == pixel, $"network PNG round-trip, alpha={alpha}");
            remote.Dispose();
            source.Dispose();
            Check(pixel.R == 13 && pixel.G == 24 && pixel.B == 35 && pixel.A == (alpha ? 46 : 255), $"PNG channels, alpha={alpha}");
        }
        var path = typeof(Storage).GetMethod("ProcessPath", All, null, new[] { typeof(string), typeof(bool), typeof(bool) }, null);
        try
        {
            path.Invoke(null, new object[] { "bad:/private", false, false });
            throw new Exception("invalid path accepted");
        }
        catch (TargetInvocationException ex) { Check(ex.InnerException.Message == "Invalid path.", "invalid path"); }
        Console.WriteLine("PASS StorageAndAudioTests " + n);
    }
}
