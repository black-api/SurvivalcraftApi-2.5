// ReSharper disable UnusedAutoPropertyAccessor.Global

using Engine;
using Engine.Graphics;
using Engine.Input;
using Engine.Media;
#if WINDOWS
using ImeSharp;
#endif

namespace Game {
    /// <summary>
    ///     <para>
    ///         Survivalcraft Api 所添加的文本框
    ///         （支持 Windows IME 输入法, Android IME 适配待开发）。
    ///     </para>
    ///     <para>
    ///         A text box widget that added by Survivalcraft Api
    ///         (Support Windows IME, and Android IME support is pending development).
    ///     </para>
    /// </summary>
    public class TextBoxWidget : Widget {
        // 已过时成员

        #region Obsolete Members

        /// <summary>
        ///     <para>
        ///         已弃用。
        ///     </para>
        ///     <para>
        ///         Deprecated.
        ///     </para>
        /// </summary>
        [Obsolete("TextBoxWidget.JustOpened is deprecated.", true)]
        public bool JustOpened;

        [Obsolete("TextBoxWidget.MoveNextFlag is deprecated.", true)]
        public bool MoveNextFlag;

        /// <summary>
        ///     <para>
        ///         Android 文本框的 Description。
        ///     </para>
        ///     <para>
        ///         This is the description of android text box.
        ///     </para>
        /// </summary>
#if IOS
        public string Description { get; set; }
#else

        public string Description { get => field;
            set {
                if (field != value
                    && value != null) {
                    field = GetLocalizedText(value);
                }
            }
        }

#endif

        /// <summary>
        ///     <para>
        ///         Android 文本框的 Title。
        ///     </para>
        ///     <para>
        ///         This is the title of android text box.
        ///     </para>
        /// </summary>
#if IOS
        public string Title { get; set; }

#else
        public string Title {
            get => field;
            set {
                if (field != value
                    && value != null) {
                    field = GetLocalizedText(value);
                }
            }
        }
#endif
            /// <summary>
            ///     <para>
            ///         旧版文本框的光标位置，现版本不再使用。
            ///     </para>
            ///     <para>
            ///         Old caret position, now is deprecated.
            ///     </para>
            /// </summary>
            [Obsolete($"TextBoxWidget.m_caretPosition is deprecated, use {nameof(TextBoxWidget)}.{nameof(Caret)} instead.", true)]
        public int m_caretPosition;

        /// <summary>
        ///     <para>
        ///         <see cref="LegacyTextBoxWidget" /> 里的旧版 <see cref="Caret" /> 属性，现版本不再使用。
        ///     </para>
        ///     <para>
        ///         Old property of <see cref="Caret" /> in <see cref="LegacyTextBoxWidget" />, now is deprecated.
        ///     </para>
        /// </summary>
        [Obsolete($"TextBoxWidget.CaretPosition is deprecated, use {nameof(TextBoxWidget)}.{nameof(Caret)} instead.", true)]
        public int CaretPosition {
            get => Caret;
            set => Caret = value;
        }

        /// <summary>
        ///     <para>
        ///         <see cref="LegacyTextBoxWidget.HasFocus" /> 的后台字段，现版本不再使用，请用 <see cref="HasFocus" /> 替代。
        ///     </para>
        ///     <para>
        ///         The backend field of <see cref="LegacyTextBoxWidget.HasFocus" />, now is deprecated, use <see cref="HasFocus" /> instead.
        ///     </para>
        /// </summary>
        [Obsolete($"TextBoxWidget.m_hasFocus is deprecated, use {nameof(TextBoxWidget)}.{nameof(HasFocus)} instead.", true)]
        public bool m_hasFocus;

        /// <summary>
        ///     <para>
        ///         <see cref="LegacyTextBoxWidget.Size" /> 的后台字段，现版本不再使用。
        ///     </para>
        ///     <para>
        ///         The backend field of old <see cref="LegacyTextBoxWidget.Size" />, now is deprecated.
        ///     </para>
        /// </summary>
        [Obsolete($"TextBoxWidget.m_size is deprecated, use {nameof(TextBoxWidget)}.{nameof(Size)} property instead.", true)]
        public Vector2? m_size;

        /// <summary>
        ///     <para>
        ///         等效于 <see cref="FocusStartTime" />，
        ///         现版本不再使用，请用 <see cref="FocusStartTime" /> 替代。
        ///     </para>
        ///     <para>
        ///         Is the same as <see cref="FocusStartTime" />,
        ///         now is deprecated, use <see cref="FocusStartTime" /> instead.
        ///     </para>
        /// </summary>
        [Obsolete($"TextBoxWidget.m_focusStartTime is deprecated, use {nameof(TextBoxWidget)}.{nameof(FocusStartTime)} instead.", true)]
        public float m_focusStartTime = 0;

#endregion

        // 文本存储

        #region Texts

        /// <summary>
        ///     <para>
        ///         选中的字符，当 <see cref="SelectionLength" /> 为 0 时返回 null。
        ///     </para>
        /// </summary>
        public string SelectionString {
            get {
                if (SelectionLength == 0) {
                    return null;
                }
                int caret = Caret;
                int selectionLength = SelectionLength;
                if (SelectionLength < 0) {
                    caret += selectionLength;
                    selectionLength = -selectionLength;
                }
                return Text.Substring(caret, selectionLength);
            }
        }

        /// <summary>
        ///     <para>
        ///         文本框里包括 <see cref="Text" /> 和 <see cref="CompositionText" /> 的完整文本。
        ///     </para>
        ///     <para>
        ///         The full text of this text box, including <see cref="CompositionText" /> and <see cref="Text" />.
        ///     </para>
        /// </summary>
        public string FullText => Text.Insert(Caret, CompositionText ?? "");

        /// <summary>
        ///     <para>
        ///         <see cref="Text" /> 的后台字段，
        ///         不推荐直接使用，请使用 <see cref="Text" />。
        ///     </para>
        ///     <para>
        ///         The backend field of <see cref="Text" />,
        ///         it's not safe use it directly, please use <see cref="Text" /> instead.
        ///     </para>
        /// </summary>
        public string m_text = "";

        /// <summary>
        ///     <para>
        ///         文本框里已经输入的文本。
        ///     </para>
        ///     <para>
        ///         Text already inputted of this text box.
        ///     </para>
        /// </summary>
        public string Text {
            get => m_text;
            set {
                string text = value == null ? string.Empty :
                    value.Length > MaximumLength ? value.Substring(0, MaximumLength) : value;
                if (text != m_text) {
                    m_text = text;
                    Caret = Math.Clamp(Caret, 0, m_text.Length);
                    TextChanged?.Invoke(this);
                    LimitScrollValue();
                }
            }
        }

        public void ChangeTextNoEvent(string value) {
            string text = value == null ? string.Empty :
                value.Length > MaximumLength ? value.Substring(0, MaximumLength) : value;
            if (text != m_text) {
                m_text = text;
                Caret = Math.Clamp(Caret, 0, m_text.Length);
                if (!TasksQueue.OfType<SetCursorPositionTask>().Any()) {
                    TasksQueue.Enqueue(new SetCursorPositionTask());
                }
                LimitScrollValue();
            }
        }

        /// <summary>
        ///     <para>
        ///         输入法 “组合窗” 的文本， 可能为 null。
        ///     </para>
        ///     <para>
        ///         仅在 Windows 平台下可用（Android 平台始终为null）。
        ///     </para>
        ///     <para>
        ///         IME composition text, may be null.
        ///     </para>
        ///     <para>
        ///         Windows only (Always null on Android).
        ///     </para>
        /// </summary>
        public string CompositionText { get; set; }

        /// <summary>
        ///     <para>
        ///         “组合窗” 中光标的位置，可被视为 <see cref="CompositionText" /> 的索引，
        ///         等效于 <see cref="Caret" />，但是对应的字符串从 <see cref="Text" /> 变为了 <see cref="CompositionText" />，
        ///         若需要使用相对于 <see cref="FullText" /> 的光标（字符索引），请将此值与 <see cref="Caret" /> 相加。
        ///     </para>
        ///     <para>
        ///         仅在 Windows 平台下可用（Android 平台始终为 0）。
        ///     </para>
        ///     <para>
        ///         IME composition text caret position, can be considered as the index of <see cref="CompositionText" />,
        ///         Is the same as <see cref="Caret" />, but replaces <see cref="Text" /> to <see cref="CompositionText" />,
        ///         To get the index to <see cref="FullText" />, add this value and <see cref="Caret" />.
        ///     </para>
        ///     <para>
        ///         Windows only.
        ///     </para>
        /// </summary>
        public int CompositionTextCaret { get; set; }

        public int m_caret;

        /// <summary>
        ///     <para>
        ///         光标的位置，可被视为 <see cref="Text" /> 的索引。
        ///         绘制时位置为索引对应的字符的左侧，可以与 <see cref="Text" /> 的长度相等（表示光标在文本末尾）。
        ///     </para>
        ///     <para>
        ///         Text caret, can be considered as the index of <see cref="Text" />.
        ///         The caret is drawn at the left of the character that corresponds to the index.
        ///     </para>
        /// </summary>
        public int Caret {
            get => m_caret;
            set {
                if (!TasksQueue.OfType<SetCursorPositionTask>().Any()) {
                    TasksQueue.Enqueue(new SetCursorPositionTask());
                }
                m_caret = Math.Clamp(value, 0, Text.Length);
            }
        }

        #endregion

        // 交互

        #region Interacting

        public abstract class UpdateTask {
            public abstract void Run(TextBoxWidget widget);
        }

        public class SetCursorPositionTask : UpdateTask {
            public override void Run(TextBoxWidget widget) {
                SetCursorPosition(widget);
            }
        }

        /// <summary>
        ///     每帧执行一次的任务队列。
        /// </summary>
        public Queue<UpdateTask> TasksQueue { get; } = [];

        /// <summary>
        ///     <para>
        ///         当前选中的文本长度，为 0 则表示不选择任何文本，可以小于 0.
        ///     </para>
        ///     <para>
        ///         The length of the selected text, 0 means no text is selected, can be less than 0.
        ///     </para>
        /// </summary>
        public int SelectionLength { get; set; }

        /// <summary>
        ///     <para>
        ///         是否选中文本。
        ///     </para>
        ///     <para>
        ///         Whether the text is selected.
        ///     </para>
        /// </summary>
        public bool SelectionStarted { get; set; }

        /// <summary>
        ///     <para>
        ///         是否正在滚动。（注意：仅指 Drag 引发的滚动）
        ///     </para>
        ///     <para>
        ///         Whether the text is scrolling.(NOTICE: Only means drag scroll)
        ///     </para>
        /// </summary>
        public bool ScrollStarted { get; set; }

        /// <summary>
        ///     <para>
        ///         当前获得焦点的文本框。
        ///     </para>
        ///     <para>
        ///         The focused text box.
        ///     </para>
        /// </summary>
        public static TextBoxWidget FocusedTextBox { get; set; }

        public bool UsesWordList { get; set; }
        // 词库对话框使用 Tab 选择候选词，不能把焦点传回父对话框。
        internal bool CaptureTab { get; set; }
        public Func<string, string> Check { get; set; }
        public Color[] CharacterColors { get; set; }
        public string DisplayText => PasswordMode ? new string('*', Text.Length) : Text;

        internal static ContainerWidget FindWordInputHost(ContainerWidget parent) {
            // 文本框通常位于单行画布中，弹窗需要使用整个界面的布局空间。
            while (parent != null && parent is not Dialog && parent is not Screen)
                parent = parent.ParentWidget;
            return parent;
        }

        private bool NeedsWordInput => Check != null || (UsesWordList && WordList.IsInUse);

        public void ShowWordInput(Action<string> accepted, Action cancelled) {
            WordInput.Show(
                FindWordInputHost(ParentWidget),
                new WordInputRequest {
                    Title = Title,
                    Description = Description,
                    Text = Text,
                    MaximumLength = MaximumLength,
                    PasswordMode = PasswordMode,
                    UsesWordList = UsesWordList && WordList.IsInUse,
                    Check = Check,
                    AllowEmpty = true
                },
                accepted,
                cancelled
            );
        }

        /// <summary>
        ///     <para>
        ///         最后一次获取焦点的时间（<see cref="Time.RealTime" />），
        ///         用于绘制光标（请见<see cref="Draw" />方法）。
        ///     </para>
        ///     <para>
        ///         Last focus time(<see cref="Time.RealTime" />),
        ///         used to draw caret(see <see cref="Draw" /> method).
        ///     </para>
        /// </summary>
        public double FocusStartTime { get; set; }

        /// <summary>
        ///     <para>
        ///         当前文本框是否获得焦点。
        ///     </para>
        ///     <para>
        ///         Whether this text box has focus.
        ///     </para>
        /// </summary>
        public bool HasFocus {
            get => FocusedTextBox == this;
            set {
                bool originValue = HasFocus;
                if (value) {
                    if (!originValue && NeedsWordInput) {
                        ShowWordInput(text => Text = text, null);
                        return;
                    }
                    FocusedTextBox?.HasFocus = false;
                    FocusedTextBox = this;
                    if (!TasksQueue.OfType<SetCursorPositionTask>().Any()) {
                        TasksQueue.Enqueue(new SetCursorPositionTask());
                    }
                }
                else if (FocusedTextBox == this) {
                    FocusedTextBox = null;
                }
                if (originValue && !value) {
                    FocusLost?.Invoke(this);
                }
                if (!originValue && value) {
                    OnFocus?.Invoke(this);
                }
            }
        }

        /// <summary>
        ///     <para>
        ///         解析 “[Content:Name]” 形式的本地化文本，非该格式时原样返回。
        ///     </para>
        ///     <para>
        ///         Resolves localized text in the “[Content:Name]” form, returns it as is otherwise.
        ///     </para>
        /// </summary>
        private static string GetLocalizedText(string value) {
            if (value.StartsWith('[')
                && value.EndsWith(']')) {
                string[] xp = value.Substring(1, value.Length - 2).Split(':');
                return xp.Length == 2 ? LanguageControl.GetContentWidgets(xp[0], xp[1]) : LanguageControl.Get("Usual", value);
            }
            return value;
        }

        /// <summary>
        ///     <para>
        ///         供 <see cref="TextBoxWidget" /> 内部使用。
        ///     </para>
        ///     <para>
        ///         For internal use by <see cref="TextBoxWidget" />.
        ///     </para>
        /// </summary>
        /// <param name="str"></param>
        /// <param name="splitPosition"></param>
        /// <returns></returns>
        public static string[] SplitStringAt(string str, int splitPosition) {
            string left = str[..splitPosition];
            string right = str[splitPosition..];
            return [left, right];
        }

        /// <summary>
        ///     <para>
        ///         插入字符。
        ///     </para>
        ///     <para>
        ///         Enter character.
        ///     </para>
        /// </summary>
        /// <param name="value">
        ///     <para>
        ///         插入的字符。
        ///     </para>
        ///     <para>
        ///         Character to enter.
        ///     </para>
        /// </param>
        /// <param name="position">
        ///     <para>
        ///         插入的位置，默认为 -1 （-1 表示插入到光标位置）。
        ///     </para>
        ///     <para>
        ///         Position to enter, default is -1 (-1 means insert at caret position)
        ///     </para>
        /// </param>
        /// <param name="moveCaret">
        ///     <para>
        ///         是否移动光标。
        ///     </para>
        ///     <para>
        ///         Whether to move caret.
        ///     </para>
        /// </param>
        public void EnterCharacter(char value, int position = -1, bool moveCaret = true) {
            if (value is '\r') {
                return;
            }

            // 换行符的数量 + 1 即为行数 所以在此处加上 1
            if (value is '\n'
                && Text.Sum(x => x == '\n' ? 1 : 0) + 1 >= MaximumLinesCount) {
                value = ' ';
            }
            if (SelectionLength != 0) {
                DeleteSelection();
            }
            FocusStartTime = Time.RealTime;
            if (OverwriteMode) {
                OverwriteCharacter();
                return;
            }
            InsertCharacter();
            return;

            void OverwriteCharacter() {
                if (position is -1) {
                    position = Caret;
                }
                string str;
                if (value is '\t' && IndentAsSpace) {
                    int distanceToNextIndent = IndentWidth - position % IndentWidth;
                    str = new string(' ', distanceToNextIndent);
                }
                else {
                    str = value.ToString();
                }
                // 覆盖宽度：光标前有字符则覆盖之（不得越出文本末尾）；光标在末尾（含空文本）无字符
                // 可覆盖，按标准 Overwrite 语义退化为追加，受 MaximumLength 容量限制（旧公式
                // min(容量, 可覆盖数) 在末尾恒 0=完全无法输入）。选区已在此前统一删除
                int maxOverwriteLength = position < Text.Length
                    ? Math.Min(str.Length, Text.Length - position)
                    : Math.Max(0, MaximumLength - Text.Length);
                if (str.Length > maxOverwriteLength) {
                    str = str[..maxOverwriteLength];
                }
                if (str.Length == 0) {
                    return;
                }
                // Remove 宽度锚文本尾余（append 分支 position=Text.Length 无字符可删，双参 Remove
                // 超界抛异常，钳 0）
                Text = Text.Remove(position, Math.Min(str.Length, Math.Max(0, Text.Length - position)));
                Text = Text.Insert(position, str);
                // 覆盖/追加后光标前进（与 InsertCharacter 同款）——缺失时反复覆盖同一字符，观感=输入无效
                if (moveCaret) {
                    Caret += str.Length;
                }
            }

            void InsertCharacter() {
                if (Text.Length >= MaximumLength) {
                    return;
                }
                if (position is -1) {
                    position = Caret;
                }
                string str;
                if (value is '\t' && IndentAsSpace) {
                    int distanceToNextIndent = IndentWidth - position % IndentWidth;
                    str = new string(' ', distanceToNextIndent);
                }
                else {
                    str = value.ToString();
                }
                if (str.Length + Text.Length > MaximumLength) {
                    str = str[..(MaximumLength - Text.Length)];
                }
                Text = Text.Insert(position, str);
                if (moveCaret) {
                    Caret += str.Length;
                }
            }
        }

        /// <summary>
        ///     <para>
        ///         删除选中的字符。
        ///     </para>
        ///     <para>
        ///         Delete selected text.
        ///     </para>
        /// </summary>
        public void DeleteSelection() {
            int caret = Caret;
            int selectionLength = SelectionLength;
            if (SelectionLength < 0) {
                caret += selectionLength;
                selectionLength = -selectionLength;
            }
            Text = Text.Remove(caret, selectionLength);
            SelectionLength = 0;
            Caret = Math.Clamp(caret, 0, Text.Length);
        }

        /// <summary>
        ///     <para>
        ///         在光标后插入字符串。
        ///     </para>
        /// </summary>
        public void EnterText(string value) {
            // 先删除选区，使光标落在选区起点，后续插入从光标处开始。
            if (SelectionLength != 0) {
                DeleteSelection();
            }
            EnterText(value, Caret);
        }

        /// <summary>
        ///     <para>
        ///         在指定位置插入字符串。
        ///     </para>
        ///     <para>
        ///         Insert string at specified position.
        ///     </para>
        /// </summary>
        public void EnterText(string value, int index) {
            foreach (char character in value.ReplaceLineEndings("\n")) {
                EnterCharacter(character, index++);
            }
        }

        /// <summary>
        ///     <para>
        ///         字符分类表， 用于 <see cref="Delete" /> 方法 和 <see cref="BackSpace" />，
        ///         每个元素都存储着某一类字符的所有字符。
        ///     </para>
        ///     <para>
        ///         Characters table for <see cref="Delete" /> and <see cref="BackSpace" />,
        ///         Every element stores all character of a character kind.
        ///     </para>
        /// </summary>
        public static string[] CharacterKindsMap = ["abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ", "0123456789"];

        /// <summary>
        ///     <para>
        ///         向左删除字符。
        ///     </para>
        ///     <para>
        ///         Delete the character on the left of the caret.
        ///     </para>
        /// </summary>
        /// <param name="character">
        ///     <para>
        ///         删除的字符，可为 null （为 null 则匹配所有字符）。
        ///     </para>
        ///     <para>
        ///         Character to delete, can be null (if null then match all characters).
        ///     </para>
        /// </param>
        /// <param name="count">
        ///     <para>
        ///         删除字符的数量 为 -1 则表示删除所有匹配字符
        ///     </para>
        ///     <para>
        ///         Number of characters to delete, if -1 then delete all matching characters.
        ///     </para>
        /// </param>
        /// <param name="moveCaret">
        ///     <para>
        ///         是否移动光标。
        ///     </para>
        ///     <para>
        ///         Whether to move the caret.
        ///     </para>
        /// </param>
        public void BackSpace(char? character = null, int count = 1, bool moveCaret = true) {
            if (SelectionLength != 0) {
                DeleteSelection();
                return;
            }
            string map = character.HasValue ? CharacterKindsMap.FirstOrDefault(x => x.Contains(character.Value), character.ToString()) : null;
            int i;
            for (i = Caret; i > 0 && count != 0; i--) {
                if (map != null
                    && !map.Contains(Text[i - 1])) {
                    break;
                }
                Text = Text.Remove(i - 1, 1);
                count--;
            }
            if (moveCaret) {
                Caret = i;
            }
            FocusStartTime = Time.RealTime;
        }

        /// <summary>
        ///     <para>
        ///         向右删除字符。
        ///     </para>
        ///     <para>
        ///         Delete character on the right of the caret.
        ///     </para>
        /// </summary>
        /// <param name="character">
        ///     <para>
        ///         删除的字符，可为 null （为 null 则匹配所有字符）。
        ///     </para>
        ///     <para>
        ///         Character to delete, can be null (if null then match all characters).
        ///     </para>
        /// </param>
        /// <param name="count">
        ///     <para>
        ///         删除字符的数量 为 -1 则表示删除所有匹配字符.
        ///     </para>
        ///     <para>
        ///         Number of characters to delete, if -1 then delete all matching characters.
        ///     </para>
        /// </param>
        public void Delete(char? character = null, int count = 1) {
            if (SelectionLength != 0) {
                DeleteSelection();
                return;
            }
            string map = character.HasValue ? CharacterKindsMap.FirstOrDefault(x => x.Contains(character.Value), character.ToString()) : null;
            for (; count != 0 && Caret < Text.Length; count--) {
                if (map != null
                    && !map.Contains(Text[Caret])) {
                    break;
                }
                Text = Text.Remove(Caret, 1);
            }
            FocusStartTime = Time.RealTime;
        }

        static TextBoxWidget() {
#if WINDOWS
            InputMethod.TextCompositionCallback += (text, pos) => {
                if (FocusedTextBox is null) {
                    return;
                }
                if (FocusedTextBox.SelectionLength != 0) {
                    FocusedTextBox.DeleteSelection();
                }
                FocusedTextBox.CompositionText = text;
                FocusedTextBox.CompositionTextCaret = pos;
                FocusedTextBox.FocusStartTime = Time.RealTime;
            };
            InputMethod.TextInputCallback += character => {
                if (FocusedTextBox is null) {
                    return;
                }
                // 提交即组合结束：串清空同时光标归零。只清串不归零时 CompositionTextCaret 会带着组合
                // 长度残留到失焦（此前 FocusLost 才归零），污染所有 Caret+CompositionTextCaret 消费点
                // （IME 矩形定位/候选窗 caretX/光标绘制的 offset 参/横向跟随）——组合窗 caretX 虚大、
                // 横向跟随过冲 k 字符
                FocusedTextBox.CompositionText = null;
                FocusedTextBox.CompositionTextCaret = 0;
                switch (character) {
                    case '\b': {
                        FocusedTextBox.BackSpace();
                        break;
                    }
                    case (char)127: {
                        if (FocusedTextBox.Caret is 0) {
                            break;
                        }
                        FocusedTextBox.BackSpace(FocusedTextBox.Text[FocusedTextBox.Caret - 1], -1);
                        break;
                    }
                    case (char)3: {
                        // Ctrl + C（PasswordMode 下 SelectionString 是明文，禁复制防泄漏）
                        if (FocusedTextBox == null
                            || FocusedTextBox.PasswordMode) {
                            break;
                        }
                        if (Keyboard.IsKeyDown(Key.Control)
                            && Keyboard.IsKeyDownOnce(Key.C)) {
                            ClipboardManager.ClipboardString = FocusedTextBox.SelectionString;
                        }
                        break;
                    }
                    case (char)1: {
                        // Ctrl + A
                        if (FocusedTextBox == null) {
                            break;
                        }
                        FocusedTextBox.Caret = 0;
                        FocusedTextBox.SelectionLength = FocusedTextBox.Text.Length;
                        break;
                    }
                    case (char)22: {
                        // Ctrl + V
                        if (FocusedTextBox == null) {
                            break;
                        }
                        string text = ClipboardManager.ClipboardString;
                        if (text != null) {
                            FocusedTextBox.EnterText(text);
                        }
                        break;
                    }
                    case (char)24: {
                        // Ctrl + X（PasswordMode 下禁剪切，同 Ctrl+C 防泄漏；剪切整体无效含删除）
                        if (FocusedTextBox == null
                            || FocusedTextBox.PasswordMode) {
                            break;
                        }
                        ClipboardManager.ClipboardString = FocusedTextBox.SelectionString;
                        FocusedTextBox.DeleteSelection();
                        break;
                    }
                    case (char)27: {
                        // Escape
                        break;
                        // TextBoxWidget 的 Esc 处理不依赖此输入，所以直接跳过。
                    }
                    case (< (char)32 or > (char)126) and <= (char)128: { // ASCII 码表内 0-128 的字符，如果不在 32-126 范围内，则跳过。
                        break;
                    }
                    default: {
                        FocusedTextBox.EnterCharacter(character);
                        break;
                    }
                }
            };
/*#elif ANDROID
        Window.Activity.OnDispatchKeyEvent += keyEvent =>
        {
            if (FocusedTextBox == null)
            {
                return false;
            }

            if (keyEvent.Characters == "\t")
            {

                FocusedTextBox.Enter?.Invoke(FocusedTextBox);
                return true;
            }
            FocusedTextBox.EnterText(keyEvent.Characters ?? "");
            return keyEvent.Characters != null && keyEvent.Characters.Length > 0;
        };*/
#endif
        }

        /// <summary>
        ///     <para>
        ///         Drag 操作开始时 <see cref="Time.RealTime" /> 的值。
        ///     </para>
        ///     <para>
        ///         Value of <see cref="Time.RealTime" /> when drag started.
        ///     </para>
        /// </summary>
        public double DragStartTime { get; set; } = -1;

        /// <summary>
        ///     <para>
        ///         上一次 <see cref="Update" /> 方法被执行时 <see cref="WidgetInput.Drag" /> 的值。
        ///     </para>
        /// </summary>
        public Vector2? LastDragPosition { get; set; }

        /// <summary>
        ///     <para>
        ///         拖拽开始时是否位于文本框内。
        ///     </para>
        ///     <para>
        ///         Whether the drag started inside the text box.
        ///     </para>
        /// </summary>
        public bool DragStartedInsideTextBox { get; set; }

        private string m_lastText;

        private int m_lastCaret = -1;

        // 上一帧 Arrange 后的 ActualSize.X：宽度不变则跳过 ArrangeOverride 里的横向 LimitScrollValue
        // （全文本量测较贵，每帧执行不必要）
        private float m_lastArrangeActualSizeX = -1f;

        // 行间垂直移动的期望水平位置与上次落点（MoveCaretVertical desired-X 记忆，见该方法的注释）
        private float m_desiredCaretX;
        private int m_lastVerticalCaret = -1;

        /// <summary>
        ///     <para>
        ///         把屏幕坐标转换为 Update 内 CalculateClickedCharacterIndex 所使用的控件内文本坐标
        ///         （补偿水平/垂直滚动与多行顶部对齐的绘制原点偏移）。
        ///     </para>
        ///     <para>
        ///         Converts a screen position into the in-widget text coordinates expected by the
        ///         CalculateClickedCharacterIndex local function of <see cref="Update" />
        ///         (compensating horizontal/vertical scrolling and the multi-line top-aligned draw origin).
        ///     </para>
        /// </summary>
        private Vector2 ScreenToTextPosition(Vector2 screenPosition) {
            Vector2 position = ScreenToWidget(screenPosition) + new Vector2(Scroll, VerticalScroll);
            position.Y -= GetTextDrawOriginY() - ActualSize.Y / 2f;
            return position;
        }

        public override void UpdateCeases() {
            if (HasFocus) {
                CloseInputMethod();
            }
        }

        public override void Update() {
            foreach (UpdateTask task in TasksQueue) {
                task.Run(this);
            }
            TasksQueue.Clear();
            // 切换焦点可能清空当前输入，命中测试和光标定位使用同一次点击的坐标。
            if (Input.Click is { } click) {
                // 处理点击，使文本框在被点击时获取焦点。
                if (HitTestGlobal(click.Start) == this
                    && HitTestGlobal(click.End) == this) {
                    if (NeedsWordInput) {
                        HasFocus = true;
                        return;
                    }
                    FocusStartTime = Time.RealTime;
#if WINDOWS
                    ShowInputMethod();
#elif ANDROID || BROWSER
                    Keyboard.ShowKeyboard(
                        Title ?? "",
                        Description ?? "",
                        Text,
                        PasswordMode,
                        text => {
                            Text = text;
                            HasFocus = false;
                        },
                        () => HasFocus = false
                    );
#endif
                    HasFocus = true;
                    Caret = CalculateClickedCaret(click.Start);
                }
                else if (FocusedTextBox == this) {
                    // 如果点击不在文本框内，则失去焦点。
                    CloseInputMethod();
                    HasFocus = false;
                }
                SelectionLength = 0;
            }
#if !ANDROID
            if (Input.MousePosition.HasValue
                && HitTestGlobal(Input.MousePosition.Value) == this) {
                if (GetMaxVerticalScroll() > 0f) {
                    // 多行（可垂直滚动）状态下滚轮纵向滚动。
                    if (Input.Scroll.HasValue) {
                        VerticalScroll -= 40f * Input.Scroll.Value.Z;
                        LimitVerticalScrollValue();
                    }
                    else if (Input.ScrollX.HasValue) {
                        // 横向滚轮轴横向滚动（正值向右）。
                        Scroll += Input.ScrollX.Value * 40f;
                    }
                }
                else if (Input.Scroll.HasValue) {
                    // 单行状态下竖向滚轮横向滚动（向下滚=视图右移；定速 40/格，不随鼠标位置变速）。
                    Scroll -= Input.Scroll.Value.Z * 40f;
                }
                else if (Input.ScrollX.HasValue) {
                    // 单行状态下横向滚轮轴滚动（正值向右）。
                    Scroll += Input.ScrollX.Value * 40f;
                }
            }
            if (Input.Drag is { } drag) {
                if (DragStartTime < 0) {
                    // 拖拽刚开始时：
                    DragStartTime = Time.RealTime;
                    SelectionLength = 0;
                    if (HitTestGlobal(drag) == this) {
                        HasFocus = true;
                        if (!HasFocus) {
                            return;
                        }
                        SelectionStarted = true;
                        ShowInputMethod();
                        Caret = CalculateClickedCaret(drag);
                        DragStartedInsideTextBox = true;
                    }
                    else {
                        SelectionStarted = false;
                        DragStartedInsideTextBox = false;
                        HasFocus = false;
                    }
                }
                else if (Time.RealTime - DragStartTime > 0 && DragStartedInsideTextBox) {
                    // 拖拽正在进行时：
                    int caret2 = CalculateClickedCaret(drag);
                    if (SelectionStarted) {
                        SelectionLength = caret2 - Caret;
                    }
                    if (Math.Abs(caret2 - Caret) > 1) {
                        ScrollStarted = true;
                    }
                }
                LastDragPosition = drag;
            }
            else if (DragStartTime >= 0) {
                DragStartTime = -1;
                SelectionStarted = false;
                ScrollStarted = false;
            }

            // 处理光标移动。
            if (HasFocus && string.IsNullOrEmpty(CompositionText)) {
                if (Keyboard.IsKeyDownRepeat(Key.LeftArrow)) {
                    Caret = Math.Max(0, Caret - 1);
                    SelectionLength = 0;
                    SelectionStarted = false;
                    FocusStartTime = Time.RealTime;
                }
                if (Keyboard.IsKeyDownRepeat(Key.RightArrow)) {
                    Caret = Math.Min(Text.Length, Caret + 1);
                    SelectionLength = 0;
                    SelectionStarted = false;
                    FocusStartTime = Time.RealTime;
                }
                // 多行状态（可垂直滚动）：Home/End 跳当前行行首/行尾，Up/Down 行间移动光标；
                // 单行状态：Home/Up 跳文本开头，End/Down 跳文本结尾。多行判定与滚轮同口径。
                // 四分支必须独立（勿合并条件）——合并会让 Up 同时命中 Home 分支跳行首再上移、
                // 单行时 Up/Down 被短路漏处理
                if (Keyboard.IsKeyDownOnce(Key.Home)) {
                    GetLineBounds(GetCaretLine(), out int lineStart, out _);
                    Caret = HasMultiLines ? lineStart : 0;
                    SelectionLength = 0;
                    SelectionStarted = false;
                    FocusStartTime = Time.RealTime;
                }
                if (Keyboard.IsKeyDownOnce(Key.End)) {
                    GetLineBounds(GetCaretLine(), out _, out int lineEnd);
                    Caret = HasMultiLines ? lineEnd : Text.Length;
                    SelectionLength = 0;
                    SelectionStarted = false;
                    FocusStartTime = Time.RealTime;
                }
                if (Keyboard.IsKeyDownOnce(Key.UpArrow)) {
                    if (HasMultiLines) {
                        MoveCaretVertical(-1);
                    }
                    else {
                        Caret = 0;
                        SelectionLength = 0;
                        SelectionStarted = false;
                        FocusStartTime = Time.RealTime;
                    }
                }
                if (Keyboard.IsKeyDownOnce(Key.DownArrow)) {
                    if (HasMultiLines) {
                        MoveCaretVertical(1);
                    }
                    else {
                        Caret = Text.Length;
                        SelectionLength = 0;
                        SelectionStarted = false;
                        FocusStartTime = Time.RealTime;
                    }
                }
            }
            if (HasFocus && Keyboard.IsKeyDownOnce(Key.Escape)) {
                Escape?.Invoke(this);
            }

//#if !ANDROID
            // 处理 Delete 键。
            if (HasFocus
                && Caret != Text.Length
                && Keyboard.IsKeyDownRepeat(Key.Delete)) {
                if (Keyboard.IsKeyDown(Key.Control)) {
                    Delete(count: -1, character: Text[Caret]);
                }
                else {
                    Delete();
                }
            }
            if (HasFocus && Keyboard.IsKeyDownOnce(Key.Enter)) {
                if (EnterAsNewLine) {
                    EnterCharacter('\n');
                }
                else {
                    Enter?.Invoke(this);
                    HasFocus = false;
                    CloseInputMethod();
                }
            }
//#endif

            // 处理键盘输入。
            // 如果输入法已开启，就跳过。
            if (!InputMethodEnabled && HasFocus) {
                // 处理 BackSpace 键。
                // 注意不要把 Delete 键混入此条件，否则与上方的 Delete 键处理在同帧各删一个字符。
                if (Caret != 0
                    && Keyboard.IsKeyDownRepeat(Key.BackSpace)) {
                    if (Keyboard.IsKeyDown(Key.Control)) {
                        BackSpace(count: -1, character: Text[Caret - 1]);
                    }
                    else {
                        BackSpace();
                    }
                    FocusStartTime = Time.RealTime;
                }

                // 如果 Tab 键切换文本框的功能未启用，则将 Tab 键视为制表符输入。
                if (!SwitchTextBoxWhenTabbed
                    && !CaptureTab
                    && Keyboard.IsKeyDownRepeat(Key.Tab)) {
                    EnterCharacter('\t');
                }

                // 处理文本输入。
                char? lastChar = Keyboard.LastChar;
                if (lastChar != null
                    && lastChar != '\n') {
                    EnterCharacter(lastChar.Value);
                }
            }

            // 处理 Tab 键切换文本框。
            if (HasFocus
                && SwitchTextBoxWhenTabbed
                && !CaptureTab
                && Keyboard.IsKeyDownRepeat(Key.Tab)) {
                if (RootWidget is not ContainerWidget rootWidget) {
                    return;
                }
                List<TextBoxWidget> textBoxes = FindTextBoxWidgets(rootWidget);
                int thisIndex = textBoxes.IndexOf(this);
                // 通过 HasFocus 属性切换焦点，确保 FocusLost/OnFocus 事件与输入法状态正确更新。
                textBoxes[(thisIndex + 1) % textBoxes.Count].HasFocus = true;
            }
            if (HasFocus
                && SelectionLength != 0
                && !InputMethodEnabled) {
                // PasswordMode 下 Ctrl+C/Ctrl+X 禁用（SelectionString 是明文，防泄漏）；Ctrl+V 粘贴保留
                if (!PasswordMode
                    && Keyboard.IsKeyDown(Key.Control)
                    && Keyboard.IsKeyDownOnce(Key.C)) {
                    ClipboardManager.ClipboardString = SelectionString;
                }
                if (!PasswordMode
                    && Keyboard.IsKeyDown(Key.Control)
                    && Keyboard.IsKeyDownOnce(Key.X)) {
                    ClipboardManager.ClipboardString = SelectionString;
                    DeleteSelection();
                }
                if (Keyboard.IsKeyDown(Key.Control)
                    && Keyboard.IsKeyDownOnce(Key.V)) {
                    string text = ClipboardManager.ClipboardString;
                    if (text != null) {
                        EnterText(ClipboardManager.ClipboardString);
                    }
                }
            }

            return;
#endif

            // ReSharper disable UnusedLocalFunction
            static List<TextBoxWidget> FindTextBoxWidgets(ContainerWidget widget)
                // ReSharper restore UnusedLocalFunction
            {
                List<TextBoxWidget> textBoxes = new(16);
                foreach (Widget child in widget.Children) {
                    if (child is TextBoxWidget textBoxWidget) {
                        textBoxes.Add(textBoxWidget);
                    }
                    if (child is not ContainerWidget containerWidget) {
                        continue;
                    }
                    List<TextBoxWidget> result = FindTextBoxWidgets(containerWidget);
                    if (result.Count is not 0) {
                        textBoxes.AddRange(result);
                    }
                }
                return textBoxes;
            }

            static int CalculateClickedCharacterIndex(BitmapFont font,
                string text,
                Vector2 clickPosition,
                float fontScale,
                Vector2 fontSpacing,
                Vector2 widgetActualSize) {
                float scale = fontScale * font.Scale;
                Vector2 spacing = fontSpacing + font.Spacing;
                // 行进量必须与 EndOfLineDrawItem / GetLineHeight 的绘制行进一致
                // （font.LineHeight 含 Font.Spacing，绘制行进不含），否则多行文本深处
                // 的点击定位随行数漂移，会落到相邻行。
                float rowAdvance = font.GlyphHeight * font.Scale * fontScale + fontSpacing.Y;
                float currentPosition = 0f;
                float currentHeight = widgetActualSize.Y / 2f - rowAdvance / 2f;
                int i = 0;
                while (currentHeight + rowAdvance < clickPosition.Y) {
                    int nextLineStart = text.IndexOf('\n', i);
                    if (nextLineStart == -1) {
                        // 点击位置在所有行之下，光标置于文本末尾。
                        return text.Length;
                    }
                    i = nextLineStart + 1;
                    currentHeight += rowAdvance;
                }
                for (; i < text.Length; i++) {
                    char letter = text[i];
                    if (letter == '\n') {
                        return i;
                    }
                    if (letter == '\u200b') {
                        continue;
                    }
                    BitmapFont.Glyph glyph = font.GetGlyph(letter is '\u00a0' ? ' ' : letter);
                    float kerning = i + 1 < text.Length ? font.GetKerning(letter, text[i + 1]) : 0f;
                    // 半宽判据与累积 advance 同口径（同乘 scale）：字内判定点是缩放后 advance 的
                    // 中点，漏乘时 scale>1 判定点偏早（点击字前半误跳后字）、scale<1 偏晚（点击字
                    // 后半误留前字），仅 scale=1 的默认场景不暴露
                    float advance = (glyph.Width - kerning + spacing.X) * scale;
                    if (currentPosition + advance / 2 > clickPosition.X) {
                        return i;
                    }
                    currentPosition += advance;
                }
                return text.Length;
            }

            // 矢量版点击定位：逐字符 advance=MeasureString(单字符)+FontSpacing.X（含每字符尾间距，
            // 与位图版 (Width−kerning+spacing.X)×scale 同 n 口径）；矢量链无 kerning 表（FSS 无），
            // 无 kerning 差项。行进≡GetLineHeight 矢量式（与 EndOfLine 绘制行进同源，否则多行深处
            // 点击漂行——位图版同款铁律）；Font.Spacing 是位图数据参数不掺
            static int CalculateClickedCharacterIndexVector(VectorFont font,
                string text,
                Vector2 clickPosition,
                float fontScale,
                float gtScale,
                Vector2 fontSpacing,
                Vector2 widgetActualSize) {
                // 行宽量测按绘制同字号（×gt 栅格字号量完 ÷gt 回 widget 空间）：FSS advance 逐字号
                // 整数圆整，小字号度量≠大字号栅格÷gt（FontTextWidget 同款铁律，真实链 ×2.59 下
                // 41 字符实测漂 +3.84px≈一个窄字符 advance）
                float size = font.DefaultSize * fontScale * gtScale;
                float rowAdvance = font.LineHeight * fontScale + fontSpacing.Y;
                float currentPosition = 0f;
                float currentHeight = widgetActualSize.Y / 2f - rowAdvance / 2f;
                int i = 0;
                while (currentHeight + rowAdvance < clickPosition.Y) {
                    int nextLineStart = text.IndexOf('\n', i);
                    if (nextLineStart == -1) {
                        // 点击位置在所有行之下，光标置于文本末尾。
                        return text.Length;
                    }
                    i = nextLineStart + 1;
                    currentHeight += rowAdvance;
                }
                for (; i < text.Length; i++) {
                    char letter = text[i];
                    if (letter == '\n') {
                        return i;
                    }
                    if (letter == '\u200b') {
                        continue;
                    }
                    // advance=推进宽唯一出口 MeasureVectorAdvance（逐字符量测=整段量测：矢量链无 kerning；
                    // 四测教训：漏 ÷gt 则累计 ×gt 放大，caretIndex 提前命中=光标严重偏左出现在文字之间）
                    float advance = MeasureVectorAdvance(font, (letter is '\u00a0' ? ' ' : letter).ToString(), size, gtScale, fontSpacing);
                    if (currentPosition + advance / 2 > clickPosition.X) {
                        return i;
                    }
                    currentPosition += advance;
                }
                return text.Length;
            }

            // 点击→光标索引入口（三调用点共用分流；掩码串口径与位图版一致）
            int CalculateClickedCaret(Vector2 screenPosition) {
                string text = DisplayText;
                float gtScale = VectorGtScale;
                return VectorFont != null
                    ? CalculateClickedCharacterIndexVector(VectorFont, text, ScreenToTextPosition(screenPosition), FontScale, gtScale, FontSpacing, ActualSize)
                    : CalculateClickedCharacterIndex(Font, text, ScreenToTextPosition(screenPosition), FontScale, FontSpacing, ActualSize);
            }
        }

        /// <summary>
        ///     <para>
        ///         显示 Windows 系统输入法
        ///     </para>
        /// </summary>
        public static void ShowInputMethod() {
#if WINDOWS
            InputMethodEnabled = true;
#endif
        }

        public static void CloseInputMethod() {
#if WINDOWS
            InputMethodEnabled = false;
#endif
        }

        #endregion

        // 选项

        #region Options

        /// <summary>
        ///     <para>
        ///         是否显示候选窗。
        ///     </para>
        ///     <para>
        ///         Whether to show the candidates window.
        ///     </para>
        /// </summary>
        public static bool ShowCandidatesWindow { get; set; } = true;

        /// <summary>
        ///     <para>
        ///         是否把输入的制表符替换为空格
        ///         （不会影响已经输入过的制表符）。
        ///     </para>
        ///     <para>
        ///         注意：此属性和 <see cref="SwitchTextBoxWhenTabbed" /> 冲突，二者不能同时为 true，否则只有一个生效。
        ///     </para>
        ///     <para>
        ///         Whether replace indent with spaces when typing
        ///         (doesn't change the already inputted).
        ///     </para>
        ///     <para>
        ///         NOTICE: This property conflicts with <see cref="SwitchTextBoxWhenTabbed" />,
        ///         they cannot be set to true at the same time, otherwise only one will take effect.
        ///     </para>
        /// </summary>
        public bool IndentAsSpace { get; set; } = false;

        /// <summary>
        ///     <para>
        ///         是否把回车键视为换行符，而不是视为“输入完毕”的操作。
        ///     </para>
        ///     <para>
        ///         Considered as new line when typing enter when true, otherwise as “input completed”.
        ///     </para>
        /// </summary>
        public bool EnterAsNewLine { get; set; } = false;

        /// <summary>
        ///     <para>
        ///         当 <see cref="IndentAsSpace" /> 为 true 时，输入的制表符会被替换为空格，空格数量由 <see cref="IndentWidth" /> 决定。
        ///     </para>
        ///     <para>
        ///         在绘制时，制表符会被视为这个数量的空格。
        ///     </para>
        ///     <para>
        ///         When <see cref="IndentAsSpace" /> is true, inputted indents will be replaced with this number of spaces.
        ///     </para>
        ///     <para>
        ///         When drawing, indents will be considered as this number of spaces.
        ///     </para>
        /// </summary>
        public int IndentWidth { get; set; } = 4;

        /// <summary>
        ///     <para>
        ///         <see cref="MaximumLength" /> 的后台字段，
        ///         不推荐直接使用此值，请使用 <see cref="MaximumLength" />。
        ///     </para>
        ///     <para>
        ///         The backend field of <see cref="MaximumLength" />,
        ///         This is not safe to use this field directly, use <see cref="MaximumLength" /> instead
        ///     </para>
        /// </summary>
        public int m_maximumLength = 512;

        /// <summary>
        ///     <para>
        ///         文本长度限制，设置此属性时会截断超过长度的文本，不可小于 0，若需要设置为无限，请使用 <see cref="int.MaxValue" />。
        ///     </para>
        ///     <para>
        ///         Maximum length of text, the text will be cut when it is longer than this value, the value cannot be less than 0,
        ///         to set it to infinite, please use <see cref="int.MaxValue" />.
        ///     </para>
        /// </summary>
        public int MaximumLength {
            get => m_maximumLength;
            set {
                if (value < 0) {
                    throw new InvalidOperationException($"{nameof(MaximumLength)} 必须大于或等于 0.");
                }
                if (m_maximumLength > value) {
                    if (Text.Length > value) {
                        Text = Text[..value];
                    }
                    Caret = Math.Clamp(Caret, 0, value);
                }
                m_maximumLength = value;
            }
        }

        public int m_maximumLinesCount = 1;

        public int MaximumLinesCount {
            get => m_maximumLinesCount;
            set {
                if (value < 0) {
                    throw new InvalidOperationException($"{nameof(MaximumLinesCount)} 必须大于或等于 0.");
                }
                if (PasswordMode) {
                    value = 1;
                }
                if (m_maximumLinesCount > value) {
                    if (value == 0) {
                        Text = string.Empty;
                    }
                    else if (Text.Count(c => c == '\n') > value) {
                        // 截断至第 value 个换行符之前，保留前 value 行。
                        int newlineCount = 0;
                        int cutIndex = -1;
                        for (int i = 0; i < Text.Length; i++) {
                            if (Text[i] == '\n'
                                && ++newlineCount == value) {
                                cutIndex = i;
                                break;
                            }
                        }
                        if (cutIndex >= 0) {
                            Text = Text[..cutIndex];
                        }
                    }
                    Caret = Math.Clamp(Caret, 0, value);
                }
                m_maximumLinesCount = value;
            }
        }

        /// <summary>
        ///     <para>
        ///         密码模式，开启后所有文本都会被显示为 *（组合窗除外）。
        ///     </para>
        ///     <para>
        ///         Password mode, all text but composition text ill be drawn as "*".
        ///     </para>
        /// </summary>
        public bool PasswordMode {
            get;
            set {
                field = value;
                if (value) {
                    MaximumLinesCount = 1;
                }
            }
        }

        /// <summary>
        ///     <para>
        ///         为 true 时，文本框中输入的字符将覆盖已有文本。
        ///     </para>
        ///     <para>
        ///         When true, characters inputted will overwrite existing text.
        ///     </para>
        /// </summary>
        public bool OverwriteMode { get; set; }

        /// <summary>
        ///     <para>
        ///         当用户按下 Tab 键时，是否切换到下一个文本框
        ///     </para>
        ///     <para>
        ///         注意：此属性和 <see cref="SwitchTextBoxWhenTabbed" /> 冲突，二者不能同时为 true，否则只有一个生效。
        ///     </para>
        ///     <para>
        ///         If true, when the user presses the tab key, the focus will be switched to the next text box.
        ///     </para>
        ///     <para>
        ///         NOTICE: This property conflicts with <see cref="SwitchTextBoxWhenTabbed" />,
        ///         they cannot be set to true at the same time, otherwise only one will take effect.
        ///     </para>
        /// </summary>
        public bool SwitchTextBoxWhenTabbed { get; set; } = true;

        #endregion

        // 外观

        #region Appearance

        public Color Color { get; set; } = Color.White;

        public float m_scroll;

        public float Scroll {
            get => m_scroll;
            set {
                m_scroll = value;
                LimitScrollValue();
            }
        }

        /// <summary>
        ///     <para>
        ///         垂直滚动偏移量（像素）。文本总高度超过 <see cref="Widget.ActualSize" />.Y 时生效，
        ///         单行文本框恒为 0，行为与旧版一致。
        ///     </para>
        ///     <para>
        ///         Vertical scroll offset (in pixels). Takes effect when the total text height exceeds
        ///         <see cref="Widget.ActualSize" />.Y; single-line text boxes keep it at 0 and behave as before.
        ///     </para>
        /// </summary>
        public float VerticalScroll { get; set; }

        /// <summary>
        ///     <para>
        ///         多行（可垂直滚动）状态下的顶部内边距，同时参与垂直滚动范围与点击定位的计算；
        ///         单行（不可垂直滚动）状态下不生效。
        ///     </para>
        ///     <para>
        ///         Top padding used in the multi-line (vertically scrollable) state; participates in
        ///         the vertical scroll range and click hit-testing. Not applied in the single-line state.
        ///     </para>
        /// </summary>
        public float VerticalPadding { get; set; }

        /// <summary>
        ///     限制 <see cref="Scroll" /> 属性的值。
        /// </summary>
        // 末尾光标 quad 的宽度（widget px）：两路径 CaretDrawItem/VectorCaretDrawItem 构造 width 参恒同值，
        // 滚动上限与光标跟随右缘钳共用此余量
        private const float CaretWidth = 1f;

        public void LimitScrollValue() {
            const double tolerance = 0.01;
            // 矢量宽=最宽行推进宽（MeasureVectorText：拆行+与绘制同栅 ×gt 量 ÷gt）；位图 MeasureText 自带
            // spacing 且行感知（X=最宽行），两路径同口径。滚动上限用 ActualSize.X（布局后实际宽）而非
            // Size.X——Size="Infinity,…" 的 stretch 框（世界名/搜索/链接）Size.X=Infinity 会使上限恒 0，
            // 横滚与光标跟随全失效；Update 期间读到上帧布局值=垂直方向 LimitVerticalScrollValue 同口径先例。
            // PasswordMode 量掩码串（绘制/点击定位同口径，掩码宽≠原始宽）
            string measureFullText = PasswordMode ? PasswordMaskedFullText : FullText;
            float textWidth = VectorFont != null
                ? MeasureVectorText(measureFullText).X
                : Font.MeasureText(measureFullText, new Vector2(FontScale), FontSpacing).X;
            // 溢出时加 CaretWidth 余量：文本满框时光标左缘=滚动上限位置，不加余量则 1px 光标 quad 全落
            // ClampToBounds scissor 边界外被裁=满框后看不到光标；未溢出（含 AutoSize 框）保持恒 0 不滚
            float scrollRange = textWidth > ActualSize.X ? textWidth + CaretWidth - ActualSize.X : 0f;
            float newValue = Math.Clamp(m_scroll, 0, scrollRange);
            if (Math.Abs(newValue - m_scroll) > tolerance) {
                m_scroll = newValue;
                // 请勿改为 Scroll 属性，会引起无限递归
                if (!TasksQueue.OfType<SetCursorPositionTask>().Any()) {
                    TasksQueue.Enqueue(new SetCursorPositionTask());
                }
            }
        }

        /// <summary>
        ///     <para>
        ///         单行文本的高度（字形高×字体缩放×控件缩放 + 垂直间距）。
        ///     </para>
        ///     <para>
        ///         Height of a single text line (glyph height × font scale × widget scale + vertical spacing).
        ///     </para>
        /// </summary>
        public float GetLineHeight() {
            // 矢量行高=LineHeight×FontScale+FontSpacing.Y（FontTextWidget.CalculateLineHeight 矢量式同款；
            // 位图 Font.Spacing.Y 是位图数据文件参数，矢量链无对应物不掺）
            return VectorFont != null
                ? VectorFont.LineHeight * FontScale + FontSpacing.Y
                : Font.GlyphHeight * Font.Scale * FontScale + FontSpacing.Y;
        }

        /// <summary>
        ///     <para>
        ///         垂直滚动的最大偏移量；小于等于 0 表示内容未超出控件，处于单行（不可垂直滚动）状态。
        ///     </para>
        ///     <para>
        ///         Maximum vertical scroll offset; values &lt;= 0 mean the content fits the widget,
        ///         i.e. the single-line (not vertically scrollable) state.
        ///     </para>
        /// </summary>
        public float GetMaxVerticalScroll() {
            int lineCount = Math.Max(1, Text.Count(c => c == '\n') + 1);
            return Math.Max(0f, VerticalPadding * 2f + lineCount * GetLineHeight() - ActualSize.Y);
        }

        /// <summary>
        ///     <para>
        ///         限制 <see cref="VerticalScroll" /> 属性的值。
        ///     </para>
        ///     <para>
        ///         Clamps the <see cref="VerticalScroll" /> property value.
        ///     </para>
        /// </summary>
        public void LimitVerticalScrollValue() {
            VerticalScroll = Math.Clamp(VerticalScroll, 0f, GetMaxVerticalScroll());
        }

        /// <summary>
        ///     <para>
        ///         首行文本中心的 Y 坐标（控件空间）。可垂直滚动时从顶部内边距开始排布，否则垂直居中。
        ///     </para>
        ///     <para>
        ///         Y coordinate of the first text line's center (widget space). Vertically scrollable
        ///         content is laid out from the top padding; otherwise it is vertically centered.
        ///     </para>
        /// </summary>
        public float GetTextDrawOriginY() {
            return GetMaxVerticalScroll() > 0f
                ? VerticalPadding + GetLineHeight() / 2f
                : ActualSize.Y / 2f;
        }

        /// <summary>
        ///     滚动 <see cref="VerticalScroll" />，使 <see cref="Caret" /> 所在行保持可见；同时水平钳制
        ///     <see cref="Scroll" />，使光标（含组合串前缀）保持可见（方向键/打字/点击改 Caret 后经
        ///     ArrangeOverride 到达此处；文本未超出框宽时钳值恒 0，无可见效果）。
        /// </summary>
        public void EnsureCaretVisible() {
            int line = GetCaretLine();
            // 横向：光标行内 X 出可见区 [Scroll, Scroll+ActualSize.X] 则平移（Scroll 属性 setter 自带
            // LimitScrollValue 钳制）。多行须取行内区间——FullText 全前缀推进宽是跨行累计，与行内位置无关
            GetLineBounds(line, out int lineStart, out _);
            // 量测终点：CompositionTextCaret 是 IME 回调外部值（TextInputCallback 提交时已归零根治，
            // 此守卫为纵深防御——CompositionTextCaret 属性 public，模组可写任意值）——空组合串时视作 0，
            // 与绘制光标"空组合串=offset 0"口径对齐
            int compositionEnd = string.IsNullOrEmpty(CompositionText) ? Caret : Caret + CompositionTextCaret;
            // 行内切片直构（性能：免 GetCaretX 缺省路径的 FullText 整串 Insert+再切片双重分配——超长文本
            // 每次跟随省一次全文级拷贝；且切片不含跨行内容，量测串从全文降到行内）。[lineStart,
            // compositionEnd) = Text 行内前缀 + 组合串前段；PasswordMode 的 Text 段掩 '*'（与
            // PasswordMaskedFullText 的同区间切片逐字符相同）。组合串消费长度=compositionEnd−Caret，
            // 钳位（外部值纵深防御）
            string composition = CompositionText ?? "";
            int compositionLength = Math.Clamp(compositionEnd - Caret, 0, composition.Length);
            string slice = (PasswordMode ? new string('*', Caret - lineStart) : Text[lineStart..Caret])
                + composition.Substring(0, compositionLength);
            float caretX = VectorFont != null
                ? MeasureVectorAdvance(VectorFont, slice, VectorRasterSize, VectorGtScale, FontSpacing)
                : Font.MeasureText(slice, new Vector2(FontScale), FontSpacing).X;
            if (caretX < Scroll) {
                Scroll = caretX;
            }
            else if (caretX > Scroll + ActualSize.X) {
                // 右缘钳带 CaretWidth 余量：光标 quad 全宽进可视区（=LimitScrollValue 上限同源，两处
                // 不一致会被 setter 钳回把光标裁出 scissor）
                Scroll = caretX + CaretWidth - ActualSize.X;
            }
            float lineHeight = GetLineHeight();
            float caretTop = VerticalPadding + line * lineHeight;
            float caretBottom = caretTop + lineHeight;
            if (caretTop < VerticalScroll) {
                VerticalScroll = caretTop;
            }
            else if (caretBottom > VerticalScroll + ActualSize.Y) {
                VerticalScroll = caretBottom - ActualSize.Y;
            }
            LimitVerticalScrollValue();
        }

        private int GetCaretLine() {
            int line = 0;
            for (int i = 0; i < Math.Min(Caret, Text.Length); i++) {
                if (Text[i] == '\n') {
                    line++;
                }
            }
            return line;
        }

        // 多行状态（当前内容/布局呈现多行，可垂直滚动）：Up/Down/Home/End 键走行间移动/行首行尾
        // 口径；与滚轮纵向滚动判定同源（GetMaxVerticalScroll>0），仅按键帧求值，O(n) 扫描无热路径压力
        private bool HasMultiLines => GetMaxVerticalScroll() > 0f;

        // 第 line 行（0 起，超界钳到末行）的行界：lineStart=行首索引，lineEnd=行尾索引（'\n' 处或
        // Text.Length，不含 '\n'）。Caret 恰指 '\n' 时归属该 '\n' 所终止的行（光标画在该行行尾，
        // GetCaretLine 计数不含 Caret 位、绘制拆行条件同口径）
        private void GetLineBounds(int line, out int lineStart, out int lineEnd) {
            lineStart = 0;
            while (line > 0 && lineStart < Text.Length) {
                int newLineIndex = Text.IndexOf('\n', lineStart);
                if (newLineIndex == -1) {
                    break;
                }
                lineStart = newLineIndex + 1;
                line--;
            }
            lineEnd = Text.IndexOf('\n', lineStart);
            if (lineEnd == -1) {
                lineEnd = Text.Length;
            }
        }

        // 行间垂直移动光标（多行 Up/Down）：目标行内取最接近期望水平位置 m_desiredCaretX 的索引。
        // desired-X 记忆（标准编辑器语义）：长行尾→短行落点 X 收缩，再按 Down 若重新量测会以收缩后
        // 的 X 定位产生漂移——故首次垂直移动时以当前行内 X 初始化记忆并沿用；Caret 被其他操作（方向
        // 键/输入/点击）动过后重初始化，判据=Caret 与上次垂直移动落点不一致（Text 变更也会经
        // TextChanged 重置）。已在第一行按 Up、最后一行按 Down 时不移动。组合串处理被调用方 gate
        // （组合中不响应光标键）。密码框不做行间导航：正常路径多行形态已被
        // PasswordMode→MaximumLinesCount=1 联动钳死，此处早退兜模组直赋 Text 塞 '\n' 的绕过路径
        // （掩码宽≠明文宽，量测未掩码会落点错位）
        private void MoveCaretVertical(int direction) {
            if (PasswordMode) {
                return;
            }
            int line = GetCaretLine();
            GetLineBounds(line, out int lineStart, out int lineEnd);
            if (direction < 0 && lineStart == 0) {
                return; // 已在第一行
            }
            if (direction > 0 && lineEnd == Text.Length) {
                return; // 已在最后一行
            }
            if (Caret != m_lastVerticalCaret) {
                m_desiredCaretX = GetCaretX(lineStart, Caret);
                m_lastVerticalCaret = Caret;
            }
            GetLineBounds(line + direction, out int targetStart, out int targetEnd);
            Caret = GetCaretAtX(targetStart, targetEnd, m_desiredCaretX);
            m_lastVerticalCaret = Caret;
            SelectionLength = 0;
            SelectionStarted = false;
            FocusStartTime = Time.RealTime;
        }

        // 行内 [lineStart, lineEnd) 中推进宽最接近 x 的索引：量测单调不减，二分取推进宽 ≤x 的最大
        // 索引，再与 +1 索引比距 x 近者（平局落右边界，与点击定位 CalculateClickedCaret 判据一致）。
        // 仅按键帧触发
        private int GetCaretAtX(int lineStart, int lineEnd, float x) {
            int lo = lineStart, hi = lineEnd;
            while (lo < hi) {
                int mid = (lo + hi + 1) / 2;
                if (GetCaretX(lineStart, mid) <= x) {
                    lo = mid;
                }
                else {
                    hi = mid - 1;
                }
            }
            if (lo < lineEnd
                && x - GetCaretX(lineStart, lo) >= GetCaretX(lineStart, lo + 1) - x) {
                lo++;
            }
            return lo;
        }

        // PasswordMode 的掩码版 FullText（EnsureCaretVisible 横向钳量测用）：Text 前后段掩 '*'、组合串原样
        // （绘制同口径——CompositionTextDrawItem 原样画组合串）。索引与原始串一一对应（'*' 逐字符占位）
        private string PasswordMaskedFullText =>
            new string('*', Caret) + (CompositionText ?? "") + new string('*', Math.Max(0, Text.Length - Caret));

        // FullText 的 [start, end) 切片：直接从 Text/组合串三区映射拼出目标区间，免 FullText 属性的
        // 整串 Insert+再切片双重分配（超长文本每次调用省一次全文级拷贝）。索引映射：p<Caret→Text[p]，
        // p∈[Caret,Caret+组合串长)→组合串[p−Caret]，p≥Caret+组合串长→Text[p−组合串长]。区间越界钳位
        // （不依赖 BitmapFont.MeasureText 的 Clamp(start,0,Length−1)——空串会出 −1）
        private string GetFullTextSlice(int start, int end) {
            string composition = CompositionText ?? "";
            // 钳位上界=FullText 总长（Text.Length+组合串长，与 Caret 无关）
            int fullLength = Text.Length + composition.Length;
            start = Math.Clamp(start, 0, fullLength);
            end = Math.Clamp(end, start, fullLength);
            string slice = "";
            if (start < Caret) {
                // Text 前段 [start, min(end, Caret))
                slice += Text.Substring(start, Math.Min(end, Caret) - start);
            }
            if (end > Caret
                && start < Caret + composition.Length) {
                // 组合串段 [max(start, Caret), min(end, Caret+组合串长))
                slice += composition.Substring(Math.Max(start - Caret, 0), Math.Min(end, Caret + composition.Length) - Math.Max(start, Caret));
            }
            if (end > Caret + composition.Length) {
                // Text 后段 [max(start, Caret+组合串长), end)，FullText 索引扣组合串长回 Text 索引
                int textStart = Math.Max(start, Caret + composition.Length) - composition.Length;
                slice += Text.Substring(textStart, end - Math.Max(start, Caret + composition.Length));
            }
            return slice;
        }

        // 光标 X 坐标（widget 空间）：FullText 的 [start, end) 前缀推进宽——矢量走 MeasureVectorAdvance，
        // 位图走 MeasureText（自带 spacing 记账），两路径单源。切片经 GetFullTextSlice（与旧"整串
        // Insert+区间钳位"逐字符同输入，含多行 '\n'——量测行为逐位不变）；SetCursorPosition（IME 输入框
        // 定位）传 [0, caretOffset)（现状口径不变）
        private float GetCaretX(int start, int end) {
            string slice = GetFullTextSlice(start, end);
            return slice.Length == 0
                ? 0f
                : VectorFont != null
                    ? MeasureVectorAdvance(VectorFont, slice, VectorRasterSize, VectorGtScale, FontSpacing)
                    : Font.MeasureText(slice, new Vector2(FontScale), FontSpacing).X;
        }

        // 矢量栅格补偿系数（FontTextWidget.DrawVectorText 同款）：UI 全局缩放（GlobalTransform）下字形按屏上
        // 实际像素字号栅格化（清晰），量测必须与绘制同栅——×gt 量完 ÷gt 回 widget 空间（FSS advance 逐字号
        // 整数圆整，小字号度量≠大字号栅格÷gt）。M11≈0（纯旋转）守卫退 1
        float VectorGtScale => MathF.Abs(GlobalTransform.M11) is float s11 and > 0.0001f ? s11 : 1f;

        // 矢量栅格字号（进 VectorFont 的 size 参）
        float VectorRasterSize => VectorFont.DefaultSize * FontScale * VectorGtScale;

        // 剔除位图口径的不推进字符 \r 与 \u200b：BitmapFont.MeasureText / FontBatch2D.QueueText 两者都跳过
        // （不推进不计间距）；矢量路径按字形走——字体带 CR/U+200B 字形则照 FSS 推进，推进宽里的
        // n×FontSpacing.X 更必计。不剔除则含 CRLF/零宽字符的文本，光标/选区/点击定位每个此类字符偏一个
        // FontSpacing.X。量测与 DrawText 入参同施。无命中原串返回（点击定位逐字符调用，热路径零分配）
        static string StripIgnoredChars(string text) {
            if (text.AsSpan().IndexOfAny('\r', '\u200b') < 0) {
                return text;
            }
            char[] buffer = new char[text.Length];
            int count = 0;
            foreach (char c in text) {
                if (c != '\r'
                    && c != '\u200b') {
                    buffer[count++] = c;
                }
            }
            return new string(buffer, 0, count);
        }

        // 矢量推进宽（widget 空间）唯一出口：按绘制同栅格字号（size 已含 gt）量测后 ÷gt 回 widget 空间，补每字符
        // 尾间距 n×FontSpacing.X（MeasureString 不含字符间距；n 含尾间距，与 VectorFont.DrawText 的
        // characterSpacing 布局同源；n 与字形串都不含 \r/\u200b，见 StripIgnoredChars）。光标/选区/点击定位/
        // IME 框/绘制段推进全走此式，勿再手写
        static float MeasureVectorAdvance(VectorFont font, string text, float size, float gtScale, Vector2 fontSpacing) {
            text = StripIgnoredChars(text);
            return text.Length == 0
                ? 0f
                : font.MeasureString(text, size).X / gtScale + text.Length * fontSpacing.X;
        }

        // 区间版：越界索引钳位（口径同 BitmapFont.MeasureText）——caretOffset 含 IME 回调外部值
        // CompositionTextCaret，范围切片越界会抛 ArgumentOutOfRangeException
        static float MeasureVectorAdvance(VectorFont font, string text, int start, int count, float size, float gtScale, Vector2 fontSpacing) {
            start = Math.Clamp(start, 0, text.Length);
            count = Math.Clamp(count, 0, text.Length - start);
            return MeasureVectorAdvance(font, text.Substring(start, count), size, gtScale, fontSpacing);
        }

        // 矢量文本整体量测（widget 空间；AutoSize 布局与水平滚动上限共用）：X=最宽行推进宽，Y=行数×行高，
        // 口径同位图 BitmapFont.MeasureText。VectorFont.MeasureString 非行感知（'\n' 无字形走位图回退段，
        // 宽度记 0 且不换行，整串量测 X=各行宽之和），拆行由本方法负责
        Vector2 MeasureVectorText(string text) {
            float width = 0f;
            int lineCount = 1;
            int lineStart = 0;
            while (lineStart < text.Length) {
                int lineEnd = text.IndexOf('\n', lineStart);
                if (lineEnd == -1) {
                    lineEnd = text.Length;
                }
                width = MathF.Max(width, MeasureVectorAdvance(VectorFont, text, lineStart, lineEnd - lineStart, VectorRasterSize, VectorGtScale, FontSpacing));
                if (lineEnd == text.Length) {
                    break;
                }
                lineCount++;
                lineStart = lineEnd + 1;
            }
            return new Vector2(width, lineCount * GetLineHeight());
        }

        /// <summary>
        ///     <para>
        ///         文本框轮廓颜色。
        ///     </para>
        ///     <para>
        ///         Text box outline color.
        ///     </para>
        /// </summary>
        public Color OutlineColor { get; set; } = Color.White;

        /// <summary>
        ///     <para>
        ///         候选窗选中项颜色。
        ///     </para>
        ///     <para>
        ///         Candidate window selected item color.
        ///     </para>
        /// </summary>
        public Color CandidateSelectionColor { get; set; } = Color.Red;

        /// <summary>
        ///     <para>
        ///         候选窗文本颜色。
        ///     </para>
        ///     <para>
        ///         Candidate window text color.
        ///     </para>
        /// </summary>
        public Color CandidateTextColor { get; set; } = Color.White;

        /// <summary>
        ///     <para>
        ///         如果为 true 则每帧都会由 <see cref="MeasureOverride" /> 自动确定 <see cref="Size" /> 的值。
        ///     </para>
        ///     <para>
        ///         If true, the size will be set by <see cref="MeasureOverride" /> every frame.
        ///     </para>
        /// </summary>
        public bool AutoSize { get; set; } = true;

        /// <summary>
        ///     <para>
        ///         <see cref="Size" /> 的后台字段。
        ///     </para>
        ///     <para>
        ///         The backend field of <see cref="Size" />.
        ///     </para>
        /// </summary>
        public Vector2 m_sizeValue;

        /// <summary>
        ///     <para>
        ///         输入框大小（不一定是输入框的真实大小，真实大小请见 <see cref="Widget.ActualSize" />）。
        ///     </para>
        ///     <para>
        ///         Text box size (may not be the actual size of the text box, the actual size is <see cref="Widget.ActualSize" />)
        ///     </para>
        /// </summary>
        public Vector2 Size {
            get => m_sizeValue;
            set {
                m_sizeValue = value;
                AutoSize = false;
            }
        }

        /// <summary>
        ///     <para>
        ///         字体间距。
        ///     </para>
        ///     <para>
        ///         Font spacing.
        ///     </para>
        /// </summary>
        public Vector2 FontSpacing { get; set; }

        /// <summary>
        ///     <para>
        ///         字体缩放。
        ///     </para>
        ///     <para>
        ///         Font scale.
        ///     </para>
        /// </summary>
        public float FontScale { get; set; } = 1;

        /// <summary>
        ///     <para>
        ///         如果为 true，则字体使用线性过滤。
        ///     </para>
        ///     <para>
        ///         If true, font will use linear texture filtering.
        ///     </para>
        /// </summary>
        public bool TextureLinearFilter { get; set; } = true;

        /// <summary>
        ///     <para>
        ///         候选窗位置偏移量，
        ///         原点为光标延长线与文本框下边缘的交点。
        ///     </para>
        ///     <para>
        ///         Position offset of the candidate list,
        ///         zero means the intersection point of the bottom outline and the extended line of caret.
        ///     </para>
        /// </summary>
        public Vector2 CandidateListOffset { get; set; } = new(0, 16);

        /// <summary>
        ///     <para>
        ///         候选词之间的间距。
        ///     </para>
        ///     <para>
        ///         Candidates spacing.
        ///     </para>
        /// </summary>
        public float CandidatesSpacing { get; set; } = 4;

        /// <summary>
        ///     <para>
        ///         输入框字体。
        ///     </para>
        ///     <para>
        ///         Text box font.
        ///     </para>
        /// </summary>
        public BitmapFont Font { get; set; } = ContentManager.Get<BitmapFont>("Fonts/Pericles");

        /// <summary>
        ///     <para>
        ///         矢量字体链（XML font-family 候选串经 VectorFontHumanReadableConverter 装载，语法见 FontTextWidget.VectorFont）。
        ///     </para>
        ///     <para>
        ///         非 null 时量测、绘制、IME 候选窗与输入框定位全走矢量链，位图 Font 槽闲置；null 回退位图 Font 路径。
        ///     </para>
        ///     <para>
        ///         ctor 默认 FontManager.DefaultChain（FontManager 未初始化时为 null，天然回退位图）。
        ///     </para>
        /// </summary>
        public VectorFont VectorFont { get; set; }

        /// <summary>
        ///     <para>
        ///         候选窗显示的长度。
        ///     </para>
        ///     <para>
        ///         The length of the candidates window.
        ///     </para>
        /// </summary>
        public float CandidateWindowLength { get; set; } = 128;

        /// <summary>
        ///     <para>
        ///         候选窗背景颜色。
        ///     </para>
        ///     <para>
        ///         Candidate window background color.
        ///     </para>
        /// </summary>
        public Color CandidateWindowColor { get; set; } = Color.DarkGray;

        #endregion

        // 输入法 Api

        #region Input Method Api

        public TextBoxWidget() {
            VectorFont = FontManager.DefaultChain;
            TextChanged += _ => {
                // 文本变更后 desired-X 记忆作废（Caret 值可能不变——Ctrl+X 不动 Caret、模组改 Text——
                // m_lastVerticalCaret 判据失察，显式重置使下次垂直移动重新初始化目标列）
                m_lastVerticalCaret = -1;
                if (!TasksQueue.OfType<SetCursorPositionTask>().Any()) {
                    TasksQueue.Enqueue(new SetCursorPositionTask());
                }
            };
            FocusLost += widget => {
                widget.CompositionText = null;
                widget.CompositionTextCaret = 0;
            };
        }

        // ReSharper disable UnusedParameter.Local
        static void SetCursorPosition(TextBoxWidget widget)
            // ReSharper restore UnusedParameter.Local
        {
#if WINDOWS
            int caretOffset = widget.Caret + widget.CompositionTextCaret;
            // 光标 X=GetCaretX 单源（矢量 MeasureVectorAdvance 区间版/位图 MeasureText；widget 空间值——
            // 下方进 Transform(GlobalTransform) widget→屏链）
            float caretX = widget.GetCaretX(0, caretOffset);
            float lineHeight = widget.VectorFont != null
                ? widget.VectorFont.LineHeight * widget.FontScale
                : widget.Font.LineHeight;
            Vector2 windowPosition = Vector2.Transform(
                new Vector2(caretX, 0),
                Matrix.CreateTranslation(-widget.Scroll, 0, 0) * widget.GlobalTransform
            );
            InputMethod.SetTextInputRect((int)windowPosition.X, (int)(windowPosition.Y + lineHeight * widget.GlobalTransform.M11), 0, 0);
#endif
        }

        /// <summary>
        ///     <para>
        ///         是否启用输入法。
        ///     </para>
        ///     <para>
        ///         Whether to enable input method.
        ///     </para>
        /// </summary>
        public static bool InputMethodEnabled {
#if WINDOWS
            get => InputMethod.Enabled;
            set => InputMethod.Enabled = value;
#else
            get => false;
            // ReSharper disable ValueParameterNotUsed
            set { }
            // ReSharper restore ValueParameterNotUsed
#endif
        }

        /// <summary>
        ///     <para>
        ///         所有候选词。
        ///         请结合 <see cref="CandidatesSelection" /> 和 <see cref="CandidatesPageSize" /> 以获取当前候选词页的候选词。
        ///     </para>
        ///     <para>
        ///         All candidates.
        ///         Please get current candidates page's candidates with <see cref="CandidatesSelection" /> and <see cref="CandidatesPageSize" />.
        ///     </para>
        /// </summary>
        public static string[] CandidatesList =>
#if WINDOWS
            InputMethod.CandidateList.Select(x => x.ToString()).ToArray();
#else
            [];
#endif

        /// <summary>
        ///     <para>
        ///         候选窗中当前选中的词。
        ///     </para>
        ///     <para>
        ///         Current selected candidate.
        ///     </para>
        /// </summary>
        public static int CandidatesSelection =>
#if WINDOWS
            InputMethod.CandidateSelection;
#else
            -1;
#endif

        /// <summary>
        ///     <para>
        ///         候选窗中当前候选词页大小。
        ///     </para>
        ///     <para>
        ///         Size of current selected candidates page.
        ///     </para>
        /// </summary>
        public static int CandidatesPageSize =>
#if WINDOWS
            InputMethod.CandidatePageSize;
#else
            0;
#endif

        #endregion

        // 事件

        #region Events

        /// <summary>
        ///     <para>
        ///         输入框失去焦点时触发。
        ///     </para>
        ///     <para>
        ///         Events will be call when text box loses focus.
        ///     </para>
        /// </summary>
        public event Action<TextBoxWidget> FocusLost;

        /// <summary>
        ///     <para>
        ///         输入框获得焦点时触发。
        ///     </para>
        ///     <para>
        ///         Events will be call when text box gets focus.
        ///     </para>
        /// </summary>
        public event Action<TextBoxWidget> OnFocus;

        /// <summary>
        ///     <para>
        ///         按下回车时触发。
        ///     </para>
        ///     <para>
        ///         Events will be call when pressing enter.
        ///     </para>
        /// </summary>
#pragma warning disable CS0067 // 事件从未使用过
        public event Action<TextBoxWidget> Enter;

        /// <summary>
        ///     <para>
        ///         按下 Escape 时触发。
        ///     </para>
        ///     <para>
        ///         Events will be call when pressing escape.
        ///     </para>
        /// </summary>
        public event Action<TextBoxWidget> Escape;
#pragma warning restore CS0067 // 事件从未使用过

        /// <summary>
        ///     <para>
        ///         文本改变时触发。
        ///     </para>
        ///     <para>
        ///         Events will be call when text changed.
        ///     </para>
        /// </summary>
        public event Action<TextBoxWidget> TextChanged;

        #endregion

        // 绘制

        #region Render

        public override void Overdraw(DrawContext dc) {
            if (CandidatesPageSize is 0
                || !ShowCandidatesWindow
                || !HasFocus) {
                return;
            }
            if (VectorFont != null) {
                OverdrawVector(dc);
                return;
            }
            Rectangle rect = Display.ScissorRectangle;
            Display.ScissorRectangle = Display.Viewport.Rectangle;
            FlatBatch2D backgroundFlatBatch = dc.PrimitivesRenderer2D.FlatBatch();
            FlatBatch2D outlineFlatBatch = dc.PrimitivesRenderer2D.FlatBatch(1);
            FlatBatch2D foregroundFlatBatch = dc.PrimitivesRenderer2D.FlatBatch(2);
            FontBatch2D fontBatch = dc.PrimitivesRenderer2D.FontBatch(
                Font,
                3,
                samplerState: TextureLinearFilter ? SamplerState.LinearClamp : SamplerState.PointClamp
            );
            Vector2 caretPosition = Font.MeasureText(FullText, 0, Caret + CompositionTextCaret, new Vector2(FontScale), FontSpacing) * Vector2.UnitX;
            Vector2 candidateWindowCorner1 = new(caretPosition.X, ActualSize.Y);
            candidateWindowCorner1 += CandidateListOffset;

            // 绘制背景。
            backgroundFlatBatch.QueueQuad(
                Vector2.Zero,
                new Vector2(CandidateWindowLength, CandidatesPageSize * Font.GlyphHeight + CandidatesPageSize * CandidatesSpacing),
                0,
                CandidateWindowColor
            );
            outlineFlatBatch.QueueRectangle(
                Vector2.Zero,
                new Vector2(CandidateWindowLength, CandidatesPageSize * Font.GlyphHeight + CandidatesPageSize * CandidatesSpacing),
                0,
                OutlineColor
            );

            // 绘制候选词文字。
            string[] candidates = CandidatesList;
            int pageStart = CandidatesSelection / CandidatesPageSize * CandidatesPageSize;
            for (int i = pageStart; i < pageStart + CandidatesPageSize
                && i < candidates.Length; i++) {
                // 获取候选词文字，并在前面加上每页内的序号。
                string candidate = $"{i - pageStart + 1} {candidates[i]}";

                // 遍历计算当前文本长度
                float width = 0;
                int characterIndex = 0;
                while (characterIndex < candidate.Length) {
                    BitmapFont.Glyph glyph;
                    try {
                        glyph = Font.GetGlyph(candidate[characterIndex]);
                    }
                    catch {
                        glyph = Font.FallbackGlyph;
                    }
                    width += glyph.Width * FontScale * Font.Scale;
                    if (width >= CandidateWindowLength - 8 - 2 * Font.GetGlyph('.').Width) {
                        break;
                    }
                    characterIndex++;
                }

                // 如果文本长度超出窗口长度，则截断并替换位 “.."。
                if (width >= CandidateWindowLength - 8 - 2 * Font.GetGlyph('.').Width) {
                    candidate = candidate[..characterIndex];
                    candidate += "..";
                }

                // 绘制文本。
                fontBatch.QueueText(
                    candidate,
                    new Vector2(2, i * Font.GlyphHeight + i * CandidatesSpacing),
                    0,
                    CandidatesSelection == i ? CandidateSelectionColor : CandidateTextColor,
                    TextAnchor.Left | TextAnchor.Top,
                    new Vector2(FontScale),
                    FontSpacing
                );
            }
            foregroundFlatBatch.TransformTriangles(Matrix.CreateTranslation(new Vector3(candidateWindowCorner1, 0)));
            foregroundFlatBatch.TransformTriangles(GlobalTransform);
            backgroundFlatBatch.TransformTriangles(Matrix.CreateTranslation(new Vector3(candidateWindowCorner1, 0)));
            backgroundFlatBatch.TransformTriangles(GlobalTransform);
            outlineFlatBatch.TransformLines(Matrix.CreateTranslation(new Vector3(candidateWindowCorner1, 0)));
            outlineFlatBatch.TransformLines(GlobalTransform);
            fontBatch.TransformTriangles(Matrix.CreateTranslation(new Vector3(candidateWindowCorner1, 0)));
            fontBatch.TransformTriangles(GlobalTransform);
            ClampToBounds = true;
            dc.PrimitivesRenderer2D.Flush();
            Display.ScissorRectangle = rect;
        }

        // IME 候选窗矢量版（Overdraw 位图体同构）：光标 X=前缀字形宽+n×FontSpacing.X（与主绘制
        // 推进同式同源）；行高=LineHeight×FontScale（位图版 GlyphHeight 不乘缩放是既有近似，
        // 矢量版行距语义带 FontScale）；候选词截断按逐字符 MeasureString 累计（位图版 GetGlyph.Width
        // 同构，矢量链无 kerning 无差项）；文字批走 layer 3 sink（位图 fontBatch 同层），窗口平移+GT
        // 双趟变换序照抄
        void OverdrawVector(DrawContext dc) {
            Rectangle rect = Display.ScissorRectangle;
            Display.ScissorRectangle = Display.Viewport.Rectangle;
            FlatBatch2D backgroundFlatBatch = dc.PrimitivesRenderer2D.FlatBatch();
            FlatBatch2D outlineFlatBatch = dc.PrimitivesRenderer2D.FlatBatch(1);
            FlatBatch2D foregroundFlatBatch = dc.PrimitivesRenderer2D.FlatBatch(2);
            FontTextWidget.VectorGlyphSink sink = new(dc.PrimitivesRenderer2D, TextureLinearFilter ? SamplerState.LinearClamp : SamplerState.PointClamp, 3);
            // 栅格补偿同 DrawVector_：字形按屏上实际像素字号栅格化（清晰），sink quad 除回 widget 空间
            float gtScale = VectorGtScale;
            sink.Scale = 1f / gtScale;
            float size = VectorRasterSize;
            float candidateLineHeight = VectorFont.LineHeight * FontScale;
            // caretX=推进宽唯一出口（widget 空间值：窗口平移矩阵施于 widget 空间 quad，GT 在其后；
            // 区间版越界钳位）
            float caretX = MeasureVectorAdvance(VectorFont, FullText, 0, Caret + CompositionTextCaret, size, gtScale, FontSpacing);
            Vector2 candidateWindowCorner1 = new(caretX, ActualSize.Y);
            candidateWindowCorner1 += CandidateListOffset;
            float windowTextWidth = (CandidateWindowLength - 8) * gtScale - 2 * VectorFont.MeasureString(".", size).X;

            // 绘制背景。
            backgroundFlatBatch.QueueQuad(
                Vector2.Zero,
                new Vector2(CandidateWindowLength, CandidatesPageSize * (candidateLineHeight + CandidatesSpacing)),
                0,
                CandidateWindowColor
            );
            outlineFlatBatch.QueueRectangle(
                Vector2.Zero,
                new Vector2(CandidateWindowLength, CandidatesPageSize * (candidateLineHeight + CandidatesSpacing)),
                0,
                OutlineColor
            );

            // 绘制候选词文字。
            string[] candidates = CandidatesList;
            int pageStart = CandidatesSelection / CandidatesPageSize * CandidatesPageSize;
            for (int i = pageStart; i < pageStart + CandidatesPageSize
                && i < candidates.Length; i++) {
                // 获取候选词文字，并在前面加上每页内的序号。
                string candidate = $"{i - pageStart + 1} {candidates[i]}";

                // 遍历计算当前文本长度（栅格空间口径：windowTextWidth 已按 ×gt 换算，无需再除）
                float width = 0;
                int characterIndex = 0;
                while (characterIndex < candidate.Length) {
                    width += VectorFont.MeasureString(candidate[characterIndex].ToString(), size).X;
                    if (width >= windowTextWidth) {
                        break;
                    }
                    characterIndex++;
                }

                // 如果文本长度超出窗口长度，则截断并替换位 “.."。
                if (width >= windowTextWidth) {
                    candidate = candidate[..characterIndex];
                    candidate += "..";
                }

                // 绘制文本。
                // pos×gt 进栅格空间（窗口局部 widget 值×gt；不乘则候选词行距丢 GT 缩放=全部叠画窗口顶部）
                VectorFont.DrawText(
                    sink,
                    candidate,
                    new Vector2(2, i * (candidateLineHeight + CandidatesSpacing)) * gtScale,
                    CandidatesSelection == i ? CandidateSelectionColor : CandidateTextColor,
                    size,
                    characterSpacing: FontSpacing.X * gtScale
                );
            }
            foregroundFlatBatch.TransformTriangles(Matrix.CreateTranslation(new Vector3(candidateWindowCorner1, 0)));
            foregroundFlatBatch.TransformTriangles(GlobalTransform);
            backgroundFlatBatch.TransformTriangles(Matrix.CreateTranslation(new Vector3(candidateWindowCorner1, 0)));
            backgroundFlatBatch.TransformTriangles(GlobalTransform);
            outlineFlatBatch.TransformLines(Matrix.CreateTranslation(new Vector3(candidateWindowCorner1, 0)));
            outlineFlatBatch.TransformLines(GlobalTransform);
            sink.TransformTriangles(Matrix.CreateTranslation(new Vector3(candidateWindowCorner1, 0)));
            sink.TransformTriangles(GlobalTransform);
            ClampToBounds = true;
            dc.PrimitivesRenderer2D.Flush();
            Display.ScissorRectangle = rect;
        }

        public override void Draw(DrawContext dc) {
            try {
                Draw_(dc);
            }
            catch (Exception e) {
                Log.Error(e);
            }
        }

        // 调色索引对应原始文本。将制表符颜色展开到绘制坐标，密码框按统一颜色显示。
        Color[] GetDrawColors(int renderedLength) {
            Color[] colors = CharacterColors;
            if (PasswordMode || colors == null || colors.Length != Text.Length) {
                return null;
            }
            if (renderedLength == colors.Length) {
                return colors;
            }
            Color[] expanded = new Color[renderedLength];
            int offset = 0;
            for (int i = 0; i < Text.Length; i++) {
                int count = Text[i] == '\t' ? IndentWidth : 1;
                Array.Fill(expanded, colors[i], offset, count);
                offset += count;
            }
            return expanded;
        }

        static int FindColorRunEnd(Color[] colors, int lineStart, int start, int end) {
            if (colors == null) {
                return end;
            }
            Color color = colors[lineStart + start];
            while (++start < end && colors[lineStart + start] == color) { }
            return start;
        }

        public virtual void Draw_(DrawContext dc) {
            if (VectorFont != null) {
                DrawVector_(dc);
                return;
            }
            string textToDraw = Text.Replace("\t", new string(' ', IndentWidth));
            int caretIndex = Text[..Caret].Sum(c => c == '\t' ? IndentWidth : 1);
            int selectionLength = SelectionLength == 0
                ? 0
                : SelectionString.Sum(c => c == '\t' ? IndentWidth : 1) * (SelectionLength / Math.Abs(SelectionLength));
            // 保持 selectionLength 正负与 SelectionLength 一致
            int selectionStart = caretIndex;
            if (SelectionLength < 0) {
                selectionStart += selectionLength;
                selectionLength = -selectionLength;
            }
            if (PasswordMode) {
                textToDraw = new string('*', textToDraw.Length);
            }
            FlatBatch2D flatBatch = dc.PrimitivesRenderer2D.FlatBatch(blendState: BlendState.NonPremultiplied);
            FlatBatch2D outlineFlatBatch = dc.PrimitivesRenderer2D.FlatBatch(1);
            // 可垂直滚动（多行）时从顶部内边距开始排布；否则保持原有的垂直居中。
            Vector2 currentDrawPosition = (0, GetTextDrawOriginY());
            List<TextDrawItem> drawItems = new(3);
            FontBatch2D fontBatch = dc.PrimitivesRenderer2D.FontBatch(Font);
            FlatBatch2D underlineFlatBatch = dc.PrimitivesRenderer2D.FlatBatch(1);
            string[] lines = textToDraw.Split('\n');
            int charIndex = 0;
            Color[] colors = GetDrawColors(textToDraw.Length);

            void AddText(string line, int start, int length) {
                int end = start + length;
                while (start < end) {
                    int next = FindColorRunEnd(colors, charIndex, start, end);
                    Color color = colors?[charIndex + start] ?? Color;
                    drawItems.Add(new NormalDrawItem(line, start, next - start, fontBatch, FontScale, FontSpacing, color));
                    start = next;
                }
            }

            foreach (string line in lines) {
                if (selectionLength != 0
                    && selectionStart < charIndex + line.Length
                    && selectionStart + selectionLength > charIndex) { //如果这一行有字符被选中
                    int lineStart = charIndex;
                    int selectionStartInLine = Math.Max(selectionStart - lineStart, 0);
                    int selectionEndInLine = Math.Min(selectionStart + selectionLength - lineStart, line.Length);
                    int actualSelectionLength = selectionEndInLine - selectionStartInLine;
                    drawItems.Add(
                        new SelectionDrawItem(
                            flatBatch,
                            line,
                            selectionStartInLine,
                            actualSelectionLength,
                            Font,
                            FontSpacing,
                            (64, 64, 255, 128),
                            Font.GlyphHeight * FontScale * Font.Scale,
                            new Vector2(FontScale)
                        )
                    );
                }
                if (charIndex <= caretIndex
                    && charIndex + line.Length >= caretIndex) {
                    string[] split = SplitStringAt(line, caretIndex - charIndex);
                    AddText(line, 0, split[0].Length);
                    if (SelectionLength == 0
                        && FocusedTextBox == this
                        && ((Time.RealTime - FocusStartTime - 0.4) % 1.0 <= 0.3f || (Time.RealTime - FocusStartTime - 0.4) % 1.0 >= 0.8f)) {
                        drawItems.Add(
                            new CaretDrawItem(
                                flatBatch,
                                CaretWidth,
                                Font.GlyphHeight * FontScale * Font.Scale,
                                CompositionText ?? "",
                                CompositionTextCaret,
                                Font,
                                FontSpacing,
                                Color.White,
                                new Vector2(FontScale)
                            )
                        );
                    }
                    drawItems.Add(new CompositionTextDrawItem(CompositionText ?? "", fontBatch, underlineFlatBatch, FontScale, FontSpacing, Color));
                    if (split.Length > 1) {
                        AddText(line, split[0].Length, split[1].Length);
                    }
                }
                else {
                    AddText(line, 0, line.Length);
                }
                drawItems.Add(new EndOfLineDrawItem(Font, FontSpacing, FontScale));
                charIndex += line.Length + 1; // + 1 是因为换行符
            }
            foreach (TextDrawItem drawItem in drawItems) {
                drawItem.Draw(ref currentDrawPosition);
            }
            Matrix scrollTransform = Matrix.CreateTranslation(new Vector3(-Scroll, -VerticalScroll, 0f));
            flatBatch.TransformTriangles(scrollTransform);
            fontBatch.TransformTriangles(scrollTransform);
            underlineFlatBatch.TransformLines(scrollTransform);
            fontBatch.TransformTriangles(GlobalTransform);
            flatBatch.TransformTriangles(GlobalTransform);
            flatBatch.TransformLines(GlobalTransform);
            // composition 下划线与文字同属 widget 空间几何，须同施 GlobalTransform（漏施则 UI 缩放/位移下
            // 下划线画在未变换坐标=偏位；矢量路径 DrawVector_ 同步修）
            underlineFlatBatch.TransformLines(GlobalTransform);
            outlineFlatBatch.TransformLines(GlobalTransform);
        }

        // 矢量绘制路径：行列表/掩码/tab 展开/caret·selection 切分结构与位图 Draw_ 同构（头部算术
        // 各自执行，结构简单不值得抽公共）；差异只在量测与绘制源。量测口径（全链同源铁律）：
        // 推进宽一律走 MeasureVectorAdvance（字形宽+n×FontSpacing.X，含每字符尾间距，与
        // VectorFont.DrawText 的 characterSpacing 布局同源）；行进=GetLineHeight() 矢量式。
        // 字形 pos=行左上（VectorFont.DrawText 契约），currentDrawPosition.Y 是行中心（位图
        // TextAnchor.VerticalCenter 语义），故 Y 扣半行
        void DrawVector_(DrawContext dc) {
            string textToDraw = Text.Replace("\t", new string(' ', IndentWidth));
            int caretIndex = Text[..Caret].Sum(c => c == '\t' ? IndentWidth : 1);
            int selectionLength = SelectionLength == 0
                ? 0
                : SelectionString.Sum(c => c == '\t' ? IndentWidth : 1) * (SelectionLength / Math.Abs(SelectionLength));
            // 保持 selectionLength 正负与 SelectionLength 一致
            int selectionStart = caretIndex;
            if (SelectionLength < 0) {
                selectionStart += selectionLength;
                selectionLength = -selectionLength;
            }
            if (PasswordMode) {
                textToDraw = new string('*', textToDraw.Length);
            }
            FlatBatch2D flatBatch = dc.PrimitivesRenderer2D.FlatBatch(blendState: BlendState.NonPremultiplied);
            FlatBatch2D underlineFlatBatch = dc.PrimitivesRenderer2D.FlatBatch(1);
            Vector2 currentDrawPosition = (0, GetTextDrawOriginY());
            List<TextDrawItem> drawItems = new(3);
            FontTextWidget.VectorGlyphSink sink = new(dc.PrimitivesRenderer2D, TextureLinearFilter ? SamplerState.LinearClamp : SamplerState.PointClamp);
            // UI 全局缩放（GlobalTransform）下字形按屏上实际像素字号栅格化（清晰），sink 把 FSS quad
            // 除回 widget 空间——布局与度量仍按 widget 口径（FontTextWidget.DrawVectorText 同款补偿；
            // 漏做则小字号栅格被 GT 拉伸放大=模糊）。量测一律 ×gt 量完 ÷gt 回 widget 空间
            float gtScale = VectorGtScale;
            sink.Scale = 1f / gtScale;
            float lineHeight = GetLineHeight();
            // 光标/选区/composition 下划线带高=行进−垂直间距（位图版 GlyphHeight×Scale×FontScale 同口径，
            // 不含 FontSpacing.Y）
            float caretHeight = lineHeight - FontSpacing.Y;
            float size = VectorRasterSize;
            // 行级统一 Y 锚（行内所有段共用）：**内容无关**的 FSS 行带（LineHeight 语义，栅格）半值。
            // 各段若自带 measure.Y 居中会因段带高不同段间基线错位（三测"左半行下坠"实证）；
            // 若用整行 MeasureString().Y 则锚随内容漂——MeasureString Y=ink bounds，输入带 descender
            // 的字符（j/g/p/q/y）整行墨带变大→已有字符上移、删除回落（四测半"输入 j 后 a 上升"实证；
            // 位图版行高=GlyphHeight 数据常量从不随内容变，矢量必须同口径）。LineHeight×FS×gt=FSS
            // 排版行带（CJK 墨迹中心≈行带中心，居中观感不偏；Latin 小写墨偏带下=位图同观感）
            float bandHalfY = VectorFont.LineHeight * FontScale * gtScale / 2f;
            string[] lines = textToDraw.Split('\n');
            int charIndex = 0;
            Color[] colors = GetDrawColors(textToDraw.Length);

            void AddText(string line, int start, int length) {
                int end = start + length;
                while (start < end) {
                    int next = FindColorRunEnd(colors, charIndex, start, end);
                    Color color = colors?[charIndex + start] ?? Color;
                    drawItems.Add(
                        new VectorNormalDrawItem(
                            VectorFont, line, start, next - start, sink, FontSpacing, color, size, gtScale, bandHalfY
                        )
                    );
                    start = next;
                }
            }

            foreach (string line in lines) {
                if (selectionLength != 0
                    && selectionStart < charIndex + line.Length
                    && selectionStart + selectionLength > charIndex) { //如果这一行有字符被选中
                    int lineStart = charIndex;
                    int selectionStartInLine = Math.Max(selectionStart - lineStart, 0);
                    int selectionEndInLine = Math.Min(selectionStart + selectionLength - lineStart, line.Length);
                    int actualSelectionLength = selectionEndInLine - selectionStartInLine;
                    drawItems.Add(
                        new VectorSelectionDrawItem(
                            flatBatch,
                            line,
                            selectionStartInLine,
                            actualSelectionLength,
                            VectorFont,
                            FontSpacing,
                            (64, 64, 255, 128),
                            caretHeight,
                            size,
                            gtScale
                        )
                    );
                }
                if (charIndex <= caretIndex
                    && charIndex + line.Length >= caretIndex) {
                    string[] split = SplitStringAt(line, caretIndex - charIndex);
                    AddText(line, 0, split[0].Length);
                    if (SelectionLength == 0
                        && FocusedTextBox == this
                        && ((Time.RealTime - FocusStartTime - 0.4) % 1.0 <= 0.3f || (Time.RealTime - FocusStartTime - 0.4) % 1.0 >= 0.8f)) {
                        drawItems.Add(
                            new VectorCaretDrawItem(
                                flatBatch,
                                CaretWidth,
                                caretHeight,
                                CompositionText ?? "",
                                CompositionTextCaret,
                                VectorFont,
                                FontSpacing,
                                Color.White,
                                size,
                                gtScale
                            )
                        );
                    }
                    drawItems.Add(new VectorCompositionTextDrawItem(VectorFont, CompositionText ?? "", sink, underlineFlatBatch, FontSpacing, Color, caretHeight, size, gtScale, bandHalfY));
                    if (split.Length > 1) {
                        AddText(line, split[0].Length, split[1].Length);
                    }
                }
                else {
                    AddText(line, 0, line.Length);
                }
                drawItems.Add(new VectorEndOfLineDrawItem(lineHeight));
                charIndex += line.Length + 1; // + 1 是因为换行符
            }
            foreach (TextDrawItem drawItem in drawItems) {
                drawItem.Draw(ref currentDrawPosition);
            }
            Matrix scrollTransform = Matrix.CreateTranslation(new Vector3(-Scroll, -VerticalScroll, 0f));
            flatBatch.TransformTriangles(scrollTransform);
            sink.TransformTriangles(scrollTransform);
            underlineFlatBatch.TransformLines(scrollTransform);
            sink.TransformTriangles(GlobalTransform);
            flatBatch.TransformTriangles(GlobalTransform);
            flatBatch.TransformLines(GlobalTransform);
            // composition 下划线同施 GlobalTransform（位图路径同款修复；漏施=下划线画在未变换坐标偏位）
            underlineFlatBatch.TransformLines(GlobalTransform);
        }

        /// <inheritdoc />
        public override void MeasureOverride(Vector2 parentAvailableSize) {
            DesiredSize = Size;
            IsDrawRequired = true;
            IsOverdrawRequired = true;
            ClampToBounds = true;
            if (!AutoSize) {
                return;
            }
            string measureText = Text.Length == 0 ? " " : Text;
            // 矢量量测按行拆+与绘制同栅（MeasureVectorText）：多行 X=最宽行、Y=行数×行高，口径同位图 MeasureText
            DesiredSize = VectorFont != null
                ? MeasureVectorText(measureText)
                : Font.MeasureText(measureText, new Vector2(FontScale), FontSpacing);
            base.MeasureOverride(parentAvailableSize);
        }

        /// <inheritdoc />
        public override void ArrangeOverride() {
            base.ArrangeOverride();
            // 垂直滚动修正必须在 Arrange 后进行：Update 先于 Measure/Arrange 执行，
            // 首帧 ActualSize 为 0，旧实现据此把 VerticalScroll 钉在错误值
            // （文字/光标整体上移约一行），且之后没有任何时机再将其钳回。
            if (!string.Equals(Text, m_lastText, StringComparison.Ordinal) || Caret != m_lastCaret) {
                EnsureCaretVisible();
                m_lastText = Text;
                m_lastCaret = Caret;
            }
            else {
                LimitVerticalScrollValue();
            }
            // 布局后 ActualSize.X 才就绪：宽度变化（首帧 0→实际值、窗口 resize、父级重排）时重钳横向
            // Scroll（LimitScrollValue 全文本量测较贵，仅宽度实际变化时执行；Text/Caret 变化路径由
            // EnsureCaretVisible→Scroll setter→LimitScrollValue 覆盖）
            if (!ActualSize.X.Equals(m_lastArrangeActualSizeX)) {
                LimitScrollValue();
                m_lastArrangeActualSizeX = ActualSize.X;
            }
        }

        public abstract class TextDrawItem {
            public abstract void Draw(ref Vector2 position);
        }

        public class NormalDrawItem(string fullText,
            int start,
            int length,
            FontBatch2D fontBatch,
            float fontScale,
            Vector2 fontSpacing,
            Color color) : TextDrawItem {
            public override void Draw(ref Vector2 position) {
                if (length == 0) {
                    return;
                }
                BitmapFont font = fontBatch.Font;
                Vector2 size = font.MeasureText(fullText, start, length, new Vector2(fontScale), fontSpacing);
                fontBatch.QueueText(
                    fullText.Substring(start, length),
                    position,
                    0,
                    color,
                    TextAnchor.VerticalCenter,
                    new Vector2(fontScale),
                    fontSpacing
                );
                position.X += size.X;
            }
        }

        public class CompositionTextDrawItem(string compositionText,
            FontBatch2D fontBatch,
            FlatBatch2D underlineFlatBatch,
            float fontScale,
            Vector2 fontSpacing,
            Color color) : TextDrawItem {
            public override void Draw(ref Vector2 position) {
                BitmapFont font = fontBatch.Font;
                Vector2 size = font.MeasureText(compositionText, 0, compositionText.Length, new Vector2(fontScale), Vector2.Zero);
                fontBatch.QueueText(
                    compositionText,
                    position,
                    0,
                    color,
                    TextAnchor.VerticalCenter,
                    new Vector2(fontScale),
                    fontSpacing
                );
                underlineFlatBatch.QueueLine(
                    position + size / 2 * Vector2.UnitY,
                    position + size / 2 * Vector2.UnitY + new Vector2(size.X, 0),
                    0,
                    Color.White
                );
                position.X += size.X;
            }
        }

        public class CaretDrawItem(FlatBatch2D flatBatch,
            float width,
            float height,
            string compositionText,
            int compositionTextCaret,
            BitmapFont font,
            Vector2 fontSpacing,
            Color color,
            Vector2 fontScale) : TextDrawItem {
            public override void Draw(ref Vector2 position) {
                Vector2 offset = font.MeasureText(compositionText, 0, compositionTextCaret, fontScale, fontSpacing) * Vector2.UnitX;
                flatBatch.QueueQuad(position + offset + (0, -height / 2), position + offset + (width, height / 2), 0, color);
            }
        }

        public class SelectionDrawItem(FlatBatch2D flatBatch,
            string text,
            int relativeCaretPosition,
            int selectionLength,
            BitmapFont font,
            Vector2 fontSpacing,
            Color color,
            float height,
            Vector2 fontScale) : TextDrawItem {
            int m_relativeCaretPosition = relativeCaretPosition;
            int m_selectionLength = selectionLength;

            public override void Draw(ref Vector2 position) {
                if (m_relativeCaretPosition < 0) {
                    // 起点为负时，先把负偏移并入选区长度，再把起点归零。
                    m_selectionLength += m_relativeCaretPosition;
                    m_relativeCaretPosition = 0;
                }
                if (m_relativeCaretPosition + m_selectionLength + 1 > text.Length) {
                    m_selectionLength = text.Length - m_relativeCaretPosition;
                }
                float length = font.MeasureText(text, m_relativeCaretPosition, m_selectionLength, fontScale, fontSpacing).X;
                float offset = font.MeasureText(text, 0, m_relativeCaretPosition, fontScale, fontSpacing).X;
                flatBatch.QueueQuad(position + (offset, -height / 2), position + (offset + length, height / 2), 0, color);
            }
        }

        public class EndOfLineDrawItem(BitmapFont font, Vector2 fontSpacing, float fontScale) : TextDrawItem {
            public override void Draw(ref Vector2 position) {
                position.X = 0;
                position.Y += font.GlyphHeight * font.Scale * fontScale + fontSpacing.Y;
            }
        }

        // 矢量变体（private）：public 位图 DrawItem 类签名不动（模组可引用），矢量分流走私有嵌套类。
        // 量测口径=绘制口径：段宽一律走 MeasureVectorAdvance（字形宽+n×FontSpacing.X，含尾间距 n 口径，
        // 与 VectorFont.DrawText(characterSpacing) 布局逐位同源）；pos.Y 扣半行（行中心→行左上换算）
        sealed class VectorNormalDrawItem(VectorFont font,
            string fullText,
            int start,
            int length,
            FontTextWidget.VectorGlyphSink sink,
            Vector2 fontSpacing,
            Color color,
            float size,
            float gtScale,
            float bandHalfY) : TextDrawItem {
            public override void Draw(ref Vector2 position) {
                if (length == 0) {
                    return;
                }
                // \r/\u200b 不推进不绘制（位图 QueueText 同口径；与 MeasureVectorAdvance 同剔）
                string sub = StripIgnoredChars(fullText.Substring(start, length));
                // pos 必须×gt 进栅格空间（FSS 把 pos 当栅格坐标用，sink 出 quad 时统一÷gt——传
                // widget 值则 GT 缩放对 pos 失效：行 Y 不随 GT 放大=整行偏上，段间 X 推进不放大=挤叠）。
                // Y 锚=行级 bandHalfY（内容无关的 FSS 行带半高常量，见 DrawVector_）——段内各自
                // measure.Y 居中会因段带高不同段间基线错位，且 ink bounds 随内容漂。characterSpacing
                // 是 pos 空间字距，×gt 进栅格与字形同栅。推进=MeasureVectorAdvance（÷gt 回 widget 空间）
                font.DrawText(sink, sub, position * gtScale - (0, bandHalfY), color, size, characterSpacing: fontSpacing.X * gtScale);
                position.X += MeasureVectorAdvance(font, sub, size, gtScale, fontSpacing);
            }
        }

        sealed class VectorCompositionTextDrawItem(VectorFont font,
            string compositionText,
            FontTextWidget.VectorGlyphSink sink,
            FlatBatch2D underlineFlatBatch,
            Vector2 fontSpacing,
            Color color,
            float caretHeight,
            float size,
            float gtScale,
            float bandHalfY) : TextDrawItem {
            public override void Draw(ref Vector2 position) {
                // \r/\u200b 不推进不绘制（位图 QueueText 同口径；与 MeasureVectorAdvance 同剔）
                string stripped = StripIgnoredChars(compositionText);
                float width = MeasureVectorAdvance(font, stripped, size, gtScale, fontSpacing);
                // pos×gt 进栅格空间（同 VectorNormalDrawItem——widget 值进 FSS 会丢 GT 缩放）；
                // Y 锚=行级 bandHalfY 与正文段同线
                font.DrawText(sink, stripped, position * gtScale - (0, bandHalfY), color, size, characterSpacing: fontSpacing.X * gtScale);
                // composition 下划线=字面带中线（位图版 QueueLine position+size/2×UnitY 同款；caretHeight
                // 是 widget 空间行高不含间距）
                underlineFlatBatch.QueueLine(
                    position + (0, caretHeight / 2f),
                    position + (width, caretHeight / 2f),
                    0,
                    Color.White
                );
                position.X += width;
            }
        }

        sealed class VectorCaretDrawItem(FlatBatch2D flatBatch,
            float width,
            float height,
            string compositionText,
            int compositionTextCaret,
            VectorFont font,
            Vector2 fontSpacing,
            Color color,
            float size,
            float gtScale) : TextDrawItem {
            public override void Draw(ref Vector2 position) {
                // composition 前缀 offset=推进宽唯一出口（区间版，compositionTextCaret 越界钳位）
                float offset = MeasureVectorAdvance(font, compositionText, 0, compositionTextCaret, size, gtScale, fontSpacing);
                flatBatch.QueueQuad(position + (offset, -height / 2), position + (offset + width, height / 2), 0, color);
            }
        }

        sealed class VectorSelectionDrawItem(FlatBatch2D flatBatch,
            string text,
            int relativeCaretPosition,
            int selectionLength,
            VectorFont font,
            Vector2 fontSpacing,
            Color color,
            float height,
            float size,
            float gtScale) : TextDrawItem {
            int m_relativeCaretPosition = relativeCaretPosition;
            int m_selectionLength = selectionLength;

            public override void Draw(ref Vector2 position) {
                if (m_relativeCaretPosition < 0) {
                    // 起点为负时，先把负偏移并入选区长度，再把起点归零。
                    m_selectionLength += m_relativeCaretPosition;
                    m_relativeCaretPosition = 0;
                }
                if (m_relativeCaretPosition + m_selectionLength + 1 > text.Length) {
                    m_selectionLength = text.Length - m_relativeCaretPosition;
                }
                // 选段宽/前缀 offset=推进宽唯一出口（区间版；上方已把索引收进 text 范围）
                float length = MeasureVectorAdvance(font, text, m_relativeCaretPosition, m_selectionLength, size, gtScale, fontSpacing);
                float offset = MeasureVectorAdvance(font, text, 0, m_relativeCaretPosition, size, gtScale, fontSpacing);
                flatBatch.QueueQuad(position + (offset, -height / 2), position + (offset + length, height / 2), 0, color);
            }
        }

        sealed class VectorEndOfLineDrawItem(float lineHeight) : TextDrawItem {
            public override void Draw(ref Vector2 position) {
                position.X = 0;
                position.Y += lineHeight;
            }
        }

        #endregion
    }
}
