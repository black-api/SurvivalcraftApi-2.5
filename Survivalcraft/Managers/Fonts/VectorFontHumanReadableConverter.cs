using Engine.Media;
using Engine.Serialization;

namespace Game {
    /// <summary>
    ///     VectorFont 的 XML 装载转换器：font-family 风格候选串 → FontManager 派生链。<br/>
    ///     空串返回 null（widget 置 VectorFont=null，Draw 走 Font 位图槽=位图逃生门）；<br/>
    ///     其余串交 <see cref="FontManager.ResolveChain"/>（候选语法见该方法文档）。<br/>
    ///     注册靠 <see cref="HumanReadableConverterAttribute"/> 程序集扫描自动发现，无需手工登记。
    /// </summary>
    [HumanReadableConverter(typeof(VectorFont))]
    public class VectorFontHumanReadableConverter : IHumanReadableConverter {
        public string ConvertToString(object value) => throw new NotSupportedException("VectorFont 不支持序列化为字符串（widget XML 装载只用 ConvertFromString）。");

        public object ConvertFromString(Type type, string data)
            => string.IsNullOrEmpty(data) ? null : FontManager.ResolveChain(data);
    }
}
