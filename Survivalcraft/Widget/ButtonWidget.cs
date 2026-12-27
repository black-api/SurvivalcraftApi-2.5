using Engine;
using Engine.Media;

namespace Game {
    public abstract class ButtonWidget : CanvasWidget {
        public abstract bool IsClicked { get; }

        public abstract bool IsChecked { get; set; }

        public abstract bool IsAutoCheckingEnabled { get; set; }

        public abstract string Text { get; set; }

        public abstract BitmapFont Font { get; set; }

        /// <summary>
        ///     矢量字体链（XML font-family 候选串经 VectorFontHumanReadableConverter 装载，语法见 FontTextWidget.VectorFont）。<br/>
        ///     基类默认空实现（兼容铁律）：旧模组编译的自定义按钮派生类 IL 中无本属性实现，
        ///     若声明为 abstract，CLR 要求具体派生类实现全部继承抽象成员，旧模组按钮实例化即 TypeLoadException；
        ///     virtual 默认使其落空实现，二进制兼容零破坏。有内部文本部件的派生类 override 转发
        ///     （BevelledButtonWidget/BitmapButtonWidget 先例）；无文本派生类无需理会。
        /// </summary>
        public virtual VectorFont VectorFont {
            get => null;
            set { }
        }

        public abstract Color Color { get; set; }
    }
}