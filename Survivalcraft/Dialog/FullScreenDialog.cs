using Engine;

namespace Game {
    /// <summary>
    /// 全屏对话框共享宿主 Screen。子页打开时暂停父页输入，保持世界和网络会话更新。
    /// </summary>
    public abstract class FullScreenDialog : Dialog {
        FullScreenDialog m_childPage;
        bool m_closing;

        public FullScreenDialog ParentPage { get; private set; }

        public bool IsOpen => DialogsManager.m_dialogs.Contains(this);

        public static FullScreenDialog FindPage(Widget widget) {
            for (; widget != null; widget = widget.ParentWidget) {
                if (widget is FullScreenDialog page) {
                    return page;
                }
            }
            return null;
        }

        public static bool HasPages(ContainerWidget parent) {
            foreach (Dialog dialog in DialogsManager.m_dialogs) {
                if (dialog is FullScreenDialog && dialog.ParentWidget == parent) {
                    return true;
                }
            }
            return false;
        }

        public static bool HasOpaquePage(ContainerWidget parent) {
            foreach (Dialog dialog in DialogsManager.m_dialogs) {
                if (dialog is FullScreenDialog && dialog.ParentWidget == parent && dialog.ColorTransform == Color.White) {
                    return true;
                }
            }
            return false;
        }

        public static void Open(Widget from, FullScreenDialog dialog) {
            if (FindPage(from) is FullScreenDialog parent) {
                parent.OpenPage(dialog);
            }
            else {
                Show(null, dialog);
            }
        }

        public static void Show(ContainerWidget parentWidget, FullScreenDialog dialog) {
            ArgumentNullException.ThrowIfNull(dialog);
            if (!dialog.IsOpen) {
                dialog.ParentPage = null;
                DialogsManager.ShowDialog(parentWidget, dialog);
            }
        }

        public void OpenPage(FullScreenDialog page) {
            ArgumentNullException.ThrowIfNull(page);
            if (IsOpen && !m_closing && !page.IsOpen && m_childPage == null) {
                page.ParentPage = this;
                DialogsManager.ShowDialog(ParentWidget, page);
            }
        }

        public void Close() {
            if (IsOpen) {
                DialogsManager.HideDialog(this);
            }
        }

        public void CloseStack() {
            FullScreenDialog root = this;
            while (root.ParentPage != null) {
                root = root.ParentPage;
            }
            root.Close();
        }

        public static void CloseAll(ContainerWidget parent) {
            if (!HasPages(parent)) {
                return;
            }
            foreach (Dialog dialog in DialogsManager.m_dialogs.ToArray()) {
                if (dialog is FullScreenDialog { ParentPage: null } page && page.ParentWidget == parent) {
                    page.Close();
                }
            }
        }

        // 在 OnShowDialog / OnHideDialog 钩子决定实际对象后推进生命周期。
        internal void OnShown() {
            IsEnabled = true;
            if (ParentPage is { IsOpen: true } parent) {
                parent.Leave();
                parent.m_childPage = this;
                parent.IsEnabled = false;
            }
            else {
                ParentPage = null;
            }
            Enter();
        }

        internal bool TryLeave() {
            if (m_closing) {
                return false;
            }
            m_closing = true;
            try {
                if (m_childPage == null) {
                    Leave();
                    return true;
                }
                // 被子页覆盖时已执行 Leave。整栈退出不重新进入中间页。
                m_childPage.Close();
                return m_childPage == null;
            }
            finally {
                m_closing = false;
            }
        }

        internal virtual void OnHidden() {
            IsEnabled = false;
            if (ParentPage is FullScreenDialog parent) {
                ParentPage = null;
                parent.m_childPage = null;
                if (!parent.m_closing && parent.IsOpen) {
                    parent.IsEnabled = true;
                    parent.Enter();
                }
            }
        }

        public sealed override void Update() {
            if (IsOpen && m_childPage == null) {
                UpdatePage();
            }
        }

        protected virtual void UpdatePage() { }

        protected virtual void Enter() { }

        protected virtual void Leave() { }

        /// <summary>用全屏对话框打开已注册的 API 页面，不改动 ScreensManager 的当前屏和历史栈。</summary>
        public static void OpenScreen(Widget from, string name, params object[] parameters) {
            Screen screen = ScreensManager.FindScreen<Screen>(name);
            ModsManager.HookAction(
                "OnSwitchScreen",
                loader => {
                    loader.OnSwitchScreen(ref screen, parameters);
                    return false;
                }
            );
            if (screen == null || screen.ParentWidget != null) {
                return;
            }
            FullScreenDialog page = screen == ScreensManager.FindScreen<Screen>(name)
                ? ScreenPageDialog.Create(name, screen, parameters)
                : new ScreenPageDialog(screen, parameters);
            Open(from, page);
        }

        internal static void NavigateTo(Screen from, string name, params object[] parameters) {
            if (FindPage(from) != null) {
                OpenScreen(from, name, parameters);
            }
            else {
                ScreensManager.SwitchScreen(name, parameters);
            }
        }

        internal static void NavigateBack(Screen from) {
            if (FindPage(from) is FullScreenDialog page) {
                page.Close();
            }
            else {
                ScreensManager.GoBack();
            }
        }

        internal static void NavigateBack(Screen from, Screen previous) {
            if (FindPage(from) is FullScreenDialog page) {
                page.Close();
            }
            else {
                ScreensManager.SwitchScreen(previous);
            }
        }
    }
}
