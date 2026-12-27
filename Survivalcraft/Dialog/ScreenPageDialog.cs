using Engine;

namespace Game {
    /// <summary>
    /// 让 2.5 对话框与 API 旧屏共用布局、语言、模组按钮和回调。屏幕只在托管期间挂到对话框上，
    /// 切换字体或语言重建整表后，下一次打开按名称取新实例。
    /// </summary>
    public class ScreenPageDialog : FullScreenDialog {
        readonly string m_screenName;
        readonly object[] m_parameters;
        readonly Screen m_customScreen;
        Screen m_screen;

        protected ScreenPageDialog(string name, params object[] parameters) {
            m_screenName = name;
            m_parameters = parameters;
        }

        internal ScreenPageDialog(Screen screen, params object[] parameters) {
            m_customScreen = screen;
            m_parameters = parameters;
        }

        internal static ScreenPageDialog Create(string name, Screen screen, object[] parameters) {
            return name switch {
                "Help" => HelpDialog.Instance,
                "Bestiary" => BestiaryDialog.Instance,
                "Recipaedia" => RecipaediaDialog.Instance,
                "HelpTopic" => new HelpTopicDialog((HelpTopic)parameters[0]),
                "BestiaryDescription" => new BestiaryDescriptionDialog((BestiaryCreatureInfo)parameters[0], (IList<BestiaryCreatureInfo>)parameters[1]),
                "RecipaediaDescription" => new RecipaediaDescriptionDialog(screen, parameters),
                "RecipaediaRecipes" => new RecipaediaRecipesDialog(screen, parameters),
                "Settings" => new SettingsDialog(),
                "SettingsAudio" => new SettingsAudioDialog(),
                "SettingsCompatibility" => new SettingsCompatibilityDialog(),
                "SettingsControls" => new SettingsControlsDialog(),
                "SettingsGraphics" => new SettingsGraphicsDialog(),
                "SettingsPerformance" => new SettingsPerformanceDialog(),
                "SettingsUi" => new SettingsUiDialog(),
                _ => new ScreenPageDialog(screen, parameters)
            };
        }

        protected override void Enter() {
            if (m_screen == null) {
                m_screen = m_customScreen ?? ScreensManager.FindScreen<Screen>(m_screenName);
                if (m_screen == null || m_screen.ParentWidget != null) {
                    m_screen = null;
                    Close();
                    return;
                }
                // 普通屏离场动画会保留透明颜色。
                m_screen.ColorTransform = Color.White;
                m_screen.RenderTransform = Matrix.Identity;
                Children.Add(m_screen);
            }
            m_screen.Enter(m_parameters);
            ModsManager.HookAction(
                "OnScreenEntered",
                loader => {
                    loader.OnScreenEntered(m_screen, m_parameters);
                    return false;
                }
            );
        }

        protected override void Leave() {
            if (m_screen == null) {
                return;
            }
            m_screen.Leave();
            ModsManager.HookAction(
                "OnScreenLeaved",
                loader => {
                    loader.OnScreenLeaved(m_screen);
                    return false;
                }
            );
        }

        internal override void OnHidden() {
            if (m_screen != null) {
                Children.Remove(m_screen);
                m_screen = null;
            }
            base.OnHidden();
        }
    }

    public class HelpDialog() : ScreenPageDialog("Help") {
        public static HelpDialog Instance { get; } = new();

        public static void Preload() => _ = Instance;

        public static void Show() => OpenScreen(null, "Help");

        public static HelpTopic GetTopic(string name) => ScreensManager.FindScreen<HelpScreen>("Help").GetTopic(name);
    }

    public class HelpTopicDialog(HelpTopic helpTopic) : ScreenPageDialog("HelpTopic", helpTopic) { }

    public class BestiaryDialog() : ScreenPageDialog("Bestiary") {
        public static BestiaryDialog Instance { get; } = new();

        public static void Preload() => _ = Instance;

        public static void SetupBestiaryModelWidget(BestiaryCreatureInfo info, ModelWidget modelWidget, Vector3 offset, bool autoRotate, bool autoAspect) {
            BestiaryScreen.SetupBestiaryModelWidget(info, modelWidget, offset, autoRotate, autoAspect);
        }
    }

    public class BestiaryDescriptionDialog(BestiaryCreatureInfo item, IList<BestiaryCreatureInfo> infoList)
        : ScreenPageDialog("BestiaryDescription", item, infoList) { }

    public class RecipaediaDialog() : ScreenPageDialog("Recipaedia") {
        public static RecipaediaDialog Instance { get; } = new();

        public static void Preload() => _ = Instance;
    }

    public class RecipaediaDescriptionDialog : ScreenPageDialog {
        public RecipaediaDescriptionDialog(int value, IList<int> valuesList)
            : base(BlocksManager.Blocks[Terrain.ExtractContents(value)].GetBlockDescriptionScreen(value), value, valuesList) { }

        internal RecipaediaDescriptionDialog(Screen screen, object[] parameters) : base(screen, parameters) { }
    }

    public class RecipaediaRecipesDialog : ScreenPageDialog {
        public RecipaediaRecipesDialog(int value) : base(BlocksManager.Blocks[Terrain.ExtractContents(value)].GetBlockRecipeScreen(value), value) { }

        internal RecipaediaRecipesDialog(Screen screen, object[] parameters) : base(screen, parameters) { }
    }

    public class SettingsDialog() : ScreenPageDialog("Settings") { }

    public class SettingsAudioDialog() : ScreenPageDialog("SettingsAudio") { }

    public class SettingsCompatibilityDialog() : ScreenPageDialog("SettingsCompatibility") { }

    public class SettingsControlsDialog() : ScreenPageDialog("SettingsControls") { }

    public class SettingsGraphicsDialog() : ScreenPageDialog("SettingsGraphics") { }

    public class SettingsPerformanceDialog() : ScreenPageDialog("SettingsPerformance") { }

    public class SettingsUiDialog() : ScreenPageDialog("SettingsUi") { }
}
