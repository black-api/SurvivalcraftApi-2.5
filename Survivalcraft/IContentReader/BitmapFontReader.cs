using Engine;
using Engine.Graphics;
using Engine.Media;
using Engine.Serialization;

namespace Game.IContentReader {
    /// <summary>
    ///     位图字体读取器<br/>
    ///     可使用此工具生成 https://github.com/XiaofengdiZhu/SC-Chinese
    /// </summary>
    public class BitmapFontReader : IContentReader {
        [ThreadStatic]
        static HashSet<string> m_loadingClones;

        public override string Type => "Engine.Media.BitmapFont";
        public override string[] DefaultSuffix => ["lst", "astc", "astcsrgb", "webp", "png", "font"];

        public override object Get(ContentInfo[] contents) {
            // 优先使用模组自带的字形表和纹理，再解析 2.5 字体克隆。
            ContentInfo glyphs = contents.FirstOrDefault(c => c.ContentSuffix == ".lst");
            ContentInfo texture = contents.FirstOrDefault(c => c.ContentSuffix != ".lst" && c.ContentSuffix != ".font");
            if (glyphs != null && texture != null) {
                return BitmapFont.Initialize(ContentManager.Get<Texture2D>(texture.ContentPath, texture.ContentSuffix), glyphs.Duplicate(), Vector2.Zero);
            }
            ContentInfo clone = contents.FirstOrDefault(c => c.ContentSuffix == ".font");
            if (clone == null) {
                throw new InvalidDataException("Bitmap font requires a .lst file and a texture, or a .font clone.");
            }
            m_loadingClones ??= [];
            if (!m_loadingClones.Add(clone.ContentPath)) {
                throw new InvalidDataException($"Circular bitmap font reference: {clone.ContentPath}");
            }
            try {
                using EngineBinaryReader reader = new(new MemoryStream(clone.ContentStream.ToArray(), writable: false));
                if (reader.ReadInt32() != -1) {
                    throw new InvalidDataException($"Expected a bitmap font clone: {clone.ContentPath}");
                }
                string source = reader.ReadString();
                Vector2 spacing = reader.ReadVector2();
                float scale = reader.ReadSingle();
                return ContentManager.Get<BitmapFont>(source).Clone(scale, spacing);
            }
            finally {
                m_loadingClones.Remove(clone.ContentPath);
            }
        }
    }
}
