using System.Globalization;
using System.Reflection;
using System.Text;
using System.Xml.Linq;
using Engine;
using Engine.Graphics;
using Engine.Input;
using Engine.Serialization;
using TemplatesDatabase;
using XmlUtilities;

namespace Game {
    public static class SettingsManager {
        public static float m_soundsVolume;

        public static float m_musicVolume;

        public static float m_brightness;

        public static ResolutionMode m_resolutionMode;

        public static WindowMode m_windowMode;

        public static Point2 m_resizableWindowPosition;

        public static Point2 m_resizableWindowSize;

        public static bool UsePrimaryMemoryBank { get; set; }

        public static bool AllowInitialIntro { get; set; }
        public static bool DeleteWorldNeedToText { get; set; }

        public static bool CreativeDragMaxStacking { get; set; }

        public static float Touchoffset { get; set; }

        public const string fName = "SettingsManager";

        public static float SoundsVolume {
            get => m_soundsVolume;
            set => m_soundsVolume = MathUtils.Saturate(value);
        }

        public static float MusicVolume {
            get => m_musicVolume;
            set => m_musicVolume = MathUtils.Saturate(value);
        }

        public static int VisibilityRange { get; set; }

        public static bool UseVr { get; set; }

        public static float UIScale { get; set; }

        public static float VrGuiSize { get; set; }

        public static bool VrGuiDockLeftHand { get; set; }

        public static float VrEyeHeightOffset { get; set; }

        public static VrLookControlMode VrLookControlMode { get; set; }

        public static VrMoveControlMode VrMoveControlMode { get; set; }

        public static ResolutionMode ResolutionMode {
            get => m_resolutionMode;
            set {
                if (value != m_resolutionMode) {
                    m_resolutionMode = value;
                    SettingChanged?.Invoke("ResolutionMode");
                }
            }
        }

        public static float ViewAngle { get; set; }

        public static SkyRenderingMode SkyRenderingMode { get; set; }

        public static bool TerrainMipmapsEnabled { get; set; }

        public static bool ObjectsShadowsEnabled { get; set; }

        public static float Brightness {
            get => m_brightness;
            set {
                value = Math.Clamp(value, 0f, 1f);
                if (value != m_brightness) {
                    m_brightness = value;
                    SettingChanged?.Invoke("Brightness");
                }
            }
        }

        public static int PresentationInterval { get; set; }

        public static bool ShowGuiInScreenshots { get; set; }

        public static bool ShowLogoInScreenshots { get; set; }

        public static ScreenshotSize ScreenshotSize { get; set; }
#pragma warning disable CS0649
        private static Point2 m_screenshotSizeCustom;
#pragma warning restore CS0649

        public static Point2 ScreenshotSizeCustom {
            get { return m_screenshotSizeCustom; }
            set {
                int max = Math.Min(Display.MaxTextureSize, 16384);
                int width = MathUtils.Clamp(value.X, 120, max);
                int height = MathUtils.Clamp(value.Y, 120, max);
                value = new Point2(width, height);
            }
        }
        public static int[] ScreenshotSizeCustomWidths = [
            80,
            160,
            320,
            480,
            640,
            800,
            960,
            1280,
            1600,
            1920, //default
            2560,
            3840,
            5120,
            6144,
            7680,
            10240,
            12288,
            15360
        ];
        private static int m_screenshotSizeCustomWidthIndex;

        public static int ScreenshotSizeCustomWidthIndex {
            get => m_screenshotSizeCustomWidthIndex;
            set {
                m_screenshotSizeCustomWidthIndex = MathUtils.Clamp(value, 0, ScreenshotSizeCustomWidths.Length - 1);
                int widthMax = Math.Min(Display.MaxTextureSize, 16384);
                if (widthMax <= ScreenshotSizeCustomWidths[m_screenshotSizeCustomWidthIndex]) {
                    value = ScreenshotSizeCustomWidths.GetLastIndexOfAnyInRange(0,widthMax);
                }
                m_screenshotSizeCustomWidthIndex = value;
            }
        }

        private static int GetLastIndexOfAnyInRange(this int[] array,int minValue,int maxValue) {
            for (int i = array.Length - 1; i >= 0; i--) {
                if (array[i] >= minValue && array[i] <= maxValue)
                    return i;
            }
            return 0;
        }

        public static float[] ScreenshotSizeCustomAspectRatios = [
            1f,
            4f / 5f,
            3f / 4f,
            2f / 3f,
            10f / 16f,
            9f / 16f, //default
            0.5f,
            27f / 64f,
            9f / 32f,
            27f / 128f
        ];

        public static string[] ScreenshotSizeCustomAspectRatiosNames = [
            "1:1",
            "5:4",
            "4:3",
            "3:2",
            "16:10",
            "16:9",
            "18:9",
            "21:9",
            "32:9",
            "42:9"
        ];
        private static int m_screenshotSizeCustomAspectRatioIndex;
        public static int ScreenshotSizeCustomAspectRatioIndex {
            get {  return m_screenshotSizeCustomAspectRatioIndex; }
            set {
                m_screenshotSizeCustomAspectRatioIndex = MathUtils.Clamp(value, 0, ScreenshotSizeCustomAspectRatios.Length - 1);
            }
        }

        public static WindowMode WindowMode {
#if BROWSER
            get => Window.WindowMode;
            set {
                value = value == WindowMode.Fullscreen ? WindowMode.Fullscreen : WindowMode.Fixed;
                Window.WindowMode = value;
                m_windowMode = value;
            }
#else
            get => m_windowMode;
            set {
                if (value != m_windowMode) {
                    if (value == WindowMode.Borderless) {
                        m_resizableWindowSize = Window.Size;
                        m_resizableWindowPosition = Window.Position;
                        Window.Position = Point2.Zero;
                        Window.Size = Window.ScreenSize;
                    }
                    else if (value == WindowMode.Fullscreen
                        && m_windowMode != WindowMode.Borderless) {
                        m_resizableWindowSize = Window.Size;
                        m_resizableWindowPosition = Window.Position;
                    }
                    Window.WindowMode = value;
                    m_windowMode = value;
                    if (value == WindowMode.Resizable) {
                        Window.Position = m_resizableWindowPosition;
                        Window.Size = m_resizableWindowSize;
                    }
                }
                ModsManager.HookAction(
                    "WindowModeChanged",
                    loader => {
                        loader.WindowModeChanged(value);
                        return false;
                    }
                );
            }
#endif
        }

        #region 简单设置项

        public static GuiSize GuiSize { get; set; }

        public static bool HideMoveLookPads { get; set; }

        public static bool HideCrosshair { get; set; }

        public static string BlocksTextureFileName { get; set; }

        public static MoveControlMode MoveControlMode { get; set; }

        public static LookControlMode LookControlMode { get; set; }

        public static bool LeftHandedLayout { get; set; }

        public static bool FlipVerticalAxis { get; set; }

        public static float MoveSensitivity { get; set; }

        public static float LookSensitivity { get; set; }

        public static float GamepadDeadZone { get; set; }

        public static float GamepadCursorSpeed { get; set; }

        /// <summary>
        ///     手柄扳机触发阈值，范围0~1，默认0.5。扳机的按压幅度只有超过这个数时才会被视为“按下”状态，越小则越容易触发。
        /// </summary>
        public static float GamepadTriggerThreshold { get; set; }

        public static float CreativeDigTime { get; set; }

        public static float CreativeReach { get; set; }

        public static float MinimumHoldDuration { get; set; }

        public static float MinimumDragDistance { get; set; }

        public static bool AutoJump { get; set; }

        public static bool HorizontalCreativeFlight { get; set; }

        public static string DropboxAccessToken { get; set; }

        public static string MotdUpdateUrl { get; set; }

        public static string MotdUpdateCheckUrl { get; set; }

        // 已废置：getter 恒空、写值丢弃，仅为旧代码编译保留。社区认证改由
        // AuthSessionManager + AuthenticationSessionStore（per-URL 加密凭据文件）承载。
#pragma warning disable CS9266 // 属性 '{1}' 的 '{0}' 访问器应使用 'field'，因为另一个访问器正在使用它。
        [Obsolete]
        [SkipSave]
        public static string ScpboxAccessToken { get => string.Empty; set; }

        // 已废置：旧昵称/账号展示缓存（仅剩旧社区屏读取）；新栈用户信息在 AuthSessionManager.CurrentUser。
        [Obsolete]
        [SkipSave]
        public static string ScpboxUserInfo { get => string.Empty; set; }
#pragma warning restore CS9266 // 属性 '{1}' 的 '{0}' 访问器应使用 'field'，因为另一个访问器正在使用它。

        public static bool MotdUseBackupUrl { get; set; }

        public static double MotdUpdatePeriodHours { get; set; }

        public static DateTime MotdLastUpdateTime { get; set; }

        public static string MotdLastDownloadedData { get; set; }

        public static string UserId { get; set; }

        // 联机玩家身份独立于社区帐号和分屏角色。
        public static Guid PlayerGuid { get; set; }

        public static string PlayerName {
            get;
            set {
                value ??= string.Empty;
                if (value.Length > 0 && !PlayerData.VerifyName(value)) {
                    throw new ArgumentException($"Invalid player name \"{value}\".", nameof(value));
                }
                field = value;
            }
        } = string.Empty;

        public static DateTime WordChangesNextUpdateTime { get; set; }

        public static bool SettingsLoadFailed { get; private set; }

        public static string LastLaunchedVersion { get; set; }

        [Obsolete]
        [SkipSave]
        public static CommunityContentMode CommunityContentMode {
            get => CommunityContentMode.Normal;
            set {}
        }

        public static CommunityContentMode OriginalCommunityContentMode { get; set; }

        // 每次手动选择下载源；false = 直接使用 CommunityDownloadSourceManager.CurrentDefaultInfo。
        // 旧 SelectionMode 枚举（Default/ManualSelect/CustomDefault）已删：Default 与 CustomDefault
        // + 默认线路语义重复，ManualSelect 收编为本布尔；已存枚举整数值载入时类型不符按默认处理
        public static bool CommunityDownloadSourceManualSelectEnabled { get; set; }

        // 用户自建下载源列表；须先于 CommunityDefaultDownloadSourceName 反序列化（默认源可能指向自建条目）
        public static string CommunityDownloadSourceUserInfos {
            get {
                if (CommunityDownloadSourceManager.UserInfos.Count == 0) {
                    return string.Empty;
                }
                List<string> results = [];
                foreach (CommunityDownloadSourceManager.Info info in CommunityDownloadSourceManager.UserInfos) {
                    results.Add(info.ToString());
                }
                return string.Join("||", results);
            }
            set {
                if (string.IsNullOrEmpty(value)) {
                    return;
                }
                string[] array1 = value.Split("||", StringSplitOptions.RemoveEmptyEntries);
                foreach (string str in array1) {
                    CommunityDownloadSourceManager.Info info = CommunityDownloadSourceManager.Info.FromString(str);
                    if (info != null) {
                        CommunityDownloadSourceManager.UserInfos.Add(info);
                    }
                }
                // 默认源名可能先于本列表到达（Settings.xml 键序不保证），到齐后重放解析
                CommunityDownloadSourceManager.ApplyPendingDefaultName();
                // 同序依赖：LastSelected* 服务器恢复可能先于此列表，到齐后重放
                CommunityServerManager.ApplyPendingRestoredInfos();
            }
        }

        // 默认下载源按名称存取（身份即名称）；指向尚未载入/已删除条目时由管理器 pending 机制兜底
        public static string CommunityDefaultDownloadSourceName {
            get => CommunityDownloadSourceManager.CurrentDefaultInfo.Name;
            set => CommunityDownloadSourceManager.SetPendingDefaultName(value);
        }

        public static bool CommunityApplyDownloadSourceToUpdates { get; set; }

        public static bool CommunityPlayedTimeReportingEnabled { get; set; } = true;

        public static bool CommunityPostDetailsAutoTranslateEnabled { get; set; }

        public static bool MultithreadedTerrainUpdate { get; set; }

        public static int IsolatedStorageMigrationCounter { get; set; }

        public static bool DisplayFpsCounter { get; set; }

        public static bool DisplayFpsRibbon { get; set; }

        public static int NewYearCelebrationLastYear { get; set; }

        public static ScreenLayout ScreenLayout1 { get; set; }

        public static ScreenLayout ScreenLayout2 { get; set; }

        public static ScreenLayout ScreenLayout3 { get; set; }

        public static ScreenLayout ScreenLayout4 { get; set; }

        public static bool UpsideDownLayout { get; set; }

        #endregion

        #region 字体设置（全局 TTF 矢量字体，解析/消费见 FontManager）

        // 原版英文字形开关：true=链条头部保留 PericlesPro（拉丁用原版字形），false=拉丁也走后续槽位/系统字体
        public static bool FontVanilaEnglish { get; set; }

        // 字体槽位值格式 "builtin"|"system"|"ref:body"|"ref:mono"|"user:<file>"，与 FontManager.FontSlotSetting 互转。
        // Body 四槽分别作正文链 Regular/Bold/Italic/BoldItalic 的首选条目，Mono 四槽同构作用于等宽链
        public static string FontBody { get; set; }

        public static string FontBodyBold { get; set; }

        public static string FontBodyItalic { get; set; }

        public static string FontBodyBoldItalic { get; set; }

        public static string FontMono { get; set; }

        public static string FontMonoBold { get; set; }

        public static string FontMonoItalic { get; set; }

        public static string FontMonoBoldItalic { get; set; }

        #endregion

        public static bool FullScreenMode {
            get => Window.WindowMode == WindowMode.Fullscreen;
            set {
                if (value && Window.WindowMode != WindowMode.Fullscreen) {
                    Window.WindowMode = WindowMode.Fullscreen;
                }
                else if (!value
                    && Window.WindowMode == WindowMode.Fullscreen) {
                    Window.WindowMode = WindowMode.Resizable;
                }
#if !BROWSER
                ModsManager.HookAction(
                    "WindowModeChanged",
                    loader => {
                        loader.WindowModeChanged(WindowMode);
                        return false;
                    }
                );
#endif
            }
        }

        public static bool DisplayLog { get; set; }

        public static string BulletinTime { get; set; }

        public static bool DragHalfInSplit { get; set; }

        public static bool ShortInventoryLooping { get; set; }

        public static float LowFPSToTimeDeceleration { get; set; }

        public static bool UseAPISleepTimeAcceleration { get; set; }

        public static float MoveWidgetMarginX { get; set; }
        public static float MoveWidgetMarginY { get; set; }

        [Obsolete("该变量目前尚未使用，有待后续API版本完善。后续完善后模组可能用到，为了向未来兼容别删")]
        public static float MoveWidgetSize { get; set; }

        public static int AnimatedTextureRefreshLimit { get; set; }

        public static bool FileAssociationEnabled {
            get {
#if WINDOWS
                return field;
#elif ANDROID
                return true;
#else
                return false;
#endif
            }
            set {
#if WINDOWS
                field = value;
#endif
            }
        }

        public static string DisabledMods {
            get {
                List<string> result = [];
                foreach ((string packageName, HashSet<string> versions) in ModsManager.DisabledMods) {
                    if (versions.Count == 0) {
                        continue;
                    }
                    result.Add(packageName);
                    result.Add(versions.Count.ToString());
                    foreach (string version in versions) {
                        result.Add(version);
                    }
                }
                return string.Join(";", result);
            }
            set {
                if (string.IsNullOrEmpty(value)) {
                    return;
                }
                string[] array = value.Split(';');
                Dictionary<string, HashSet<string>> result = [];
                int i = 0;
                while (i < array.Length) {
                    string packageName = array[i++];
                    if (int.TryParse(array[i++], out int count)) {
                        HashSet<string> versions = new(count);
                        int end = i + count;
                        while (i < end) {
                            versions.Add(array[i++]);
                        }
                        result.Add(packageName, versions);
                    }
                }
                ModsManager.DisabledMods = result;
            }
        }

        //因为赋值时ModsManager还没准备好，所以不在此处理get和set
        public static string ModLoadAfters { get; set; }

        public static bool SafeMode { get; set; }

        public static bool ForceThirtyTwoBitsIndexFormat { get; set; }

        /// <summary>
        /// 旧版全面屏适配开关，仅供旧 Settings.xml 反射加载迁移与模组兼容，勿在新代码使用<br/>
        /// 旧语义 true=按钮回避（对应模式 0），false=全面沉浸（对应模式 1）
        /// </summary>
        [Obsolete]
        [SkipSave]
        public static bool AdaptEdgeToEdgeDisplay {
            get => AdaptEdgeToEdgeDisplayMode == 0;
            set => AdaptEdgeToEdgeDisplayMode = value ? 0 : 1;
        }

        private static int m_adaptEdgeToEdgeDisplayMode;

        /// <summary>
        /// 全面屏适配模式<br/>
        /// 0：画面沉浸（默认），画面显示到刘海区，按钮回避<br/>
        /// 1：全面沉浸，画面和按钮都显示到刘海区<br/>
        /// 2：回避，画面和按钮都不显示到刘海区
        /// </summary>
        public static int AdaptEdgeToEdgeDisplayMode {
            get => m_adaptEdgeToEdgeDisplayMode;
            //手改档/模组可能写入越界值：不钳会落成"未知值=最激进的全面沉浸"且三态循环跳变，兜底回默认
            set => m_adaptEdgeToEdgeDisplayMode = value is >= 0 and <= 2 ? value : 0;
        }

        public static event Action<string> SettingChanged;
        public static ValuesDictionary KeyboardMappingSettings { get; set; }
        public static ValuesDictionary GamepadMappingSettings { get; set; }
        public static ValuesDictionary CameraManageSettings { get; set; }
        public static ValuesDictionary VrMappingSettings { get; set; }
        public static VrControllerType VrActiveControllerType { get; set; } = VrControllerType.Unknown;

        public static string CommunityServerUserInfos {
            get {
                if (CommunityServerManager.UserInfos.Count == 0) {
                    return string.Empty;
                }
                List<string> results = [];
                foreach (CommunityServerManager.Info info in CommunityServerManager.UserInfos) {
                    results.Add(info.ToString());
                }
                return string.Join("||", results);
            }
            set {
                if (string.IsNullOrEmpty(value)) {
                    return;
                }
                string[] array1 = value.Split("||", StringSplitOptions.RemoveEmptyEntries);
                foreach (string str in array1) {
                    CommunityServerManager.Info info = CommunityServerManager.Info.FromString(str);
                    if (info != null) {
                        CommunityServerManager.UserInfos.Add(info);
                    }
                }
            }
        }

        public static string LastSelectedOriginalCommunityInfo {
            get => CommunityServerManager.CurrentOriginalInfo.ToString();
            // 按值匹配解析回列表内引用身份；指向已删除条目时维持默认（pending 机制见管理器）
            set => CommunityServerManager.RestoreOriginalInfo(CommunityServerManager.Info.FromString(value));
        }

        public static string LastSelectedChineseCommunityInfo {
            get => CommunityServerManager.CurrentChineseInfo.ToString();
            set => CommunityServerManager.RestoreChineseInfo(CommunityServerManager.Info.FromString(value));
        }

        /// <summary>
        ///     重启直达目标屏名（ScreensManager.RestartGameToScreen 写入，
        ///     LoadingScreen 完成加载时消费并清空）。瞬态值，正常驻留不超过一次重启。
        /// </summary>
        public static string RestartReturnScreen { get; set; } = string.Empty;

        static string m_databaseClassSubstitutes;

        public static string DatabaseClassSubstitutes {
            get {
                if (m_databaseClassSubstitutes == null) {
                    if (ModsManager.ClassSubstitutes.Count > 0) {
                        StringBuilder sb = new();
                        foreach ((string guid, List<ModsManager.ClassSubstitute> substitutes) in ModsManager.ClassSubstitutes) {
                            if (substitutes.Count == 0) {
                                continue;
                            }
                            sb.Append($"{guid},");
                            foreach (ModsManager.ClassSubstitute substitute in substitutes) {
                                sb.Append($"{substitute.PackageName},{substitute.ClassName},");
                            }
                            sb.Length--;
                            sb.Append(";");
                        }
                        m_databaseClassSubstitutes = sb.ToString();
                    }
                    else {
                        m_databaseClassSubstitutes = string.Empty;
                    }
                }
                return m_databaseClassSubstitutes;
            }
            set {
                ModsManager.OldClassSubstitutes.Clear();
                if (string.IsNullOrEmpty(value)) {
                    return;
                }
                string[] array1 = value.Split(';');
                foreach (string str in array1) {
                    string[] array2 = str.Split(',');
                    if (array2.Length < 5) {
                        continue;
                    }
                    string guid = array2[0];
                    List<ModsManager.ClassSubstitute> substitutes = [];
                    for (int i = 1; i < array2.Length; i += 2) {
                        substitutes.Add(new ModsManager.ClassSubstitute(array2[i], array2[i + 1]));
                    }
                    ModsManager.OldClassSubstitutes.Add(guid, substitutes);
                }
            }
        }

        public static string DatabaseSelectedClassSubstitutes {
            get {
                if (ModsManager.SelectedClassSubstitutes.Count > 0) {
                    StringBuilder sb = new();
                    foreach ((string guid, ModsManager.ClassSubstitute substitute) in ModsManager.SelectedClassSubstitutes) {
                        sb.Append($"{guid},{substitute.PackageName},{substitute.ClassName};");
                    }
                    sb.Length--;
                    return sb.ToString();
                }
                return string.Empty;
            }
            set {
                if (string.IsNullOrEmpty(value)) {
                    return;
                }
                string[] array = value.Split(';');
                foreach (string str in array) {
                    string[] array2 = str.Split(',');
                    if (array2.Length == 3) {
                        ModsManager.SelectedClassSubstitutes.Add(array2[0], new ModsManager.ClassSubstitute(array2[1], array2[2]));
                    }
                }
            }
        }

        static readonly Lock m_saveLock = new();

        public static void Initialize() {
            {
                DisplayLog = false;
                DragHalfInSplit = true;
                ShortInventoryLooping = false;
                m_resolutionMode = ResolutionMode.High;
                VisibilityRange = 128;
                ViewAngle = 1f;
                TerrainMipmapsEnabled = false;
                SkyRenderingMode = SkyRenderingMode.Full;
                ObjectsShadowsEnabled = true;
                PresentationInterval = 1;
                m_soundsVolume = 1.0f;
                m_musicVolume = 0.2f;
                m_brightness = 0.8f;
                ShowGuiInScreenshots = false;
                ShowLogoInScreenshots = true;
                ScreenshotSize = ScreenshotSize.ScreenSize;
                ScreenshotSizeCustomWidthIndex = 9;
                ScreenshotSizeCustomAspectRatioIndex = 5;
                MoveControlMode = MoveControlMode.Buttons;
                HideMoveLookPads = false;
                HideCrosshair = false;
                AllowInitialIntro = true;
                DeleteWorldNeedToText = false;
                BlocksTextureFileName = string.Empty;
                LookControlMode = LookControlMode.EntireScreen;
                FlipVerticalAxis = false;
#if ANDROID || BROWSER
                UIScale = 0.9f;
                AutoJump = true;
#else
                UIScale = 0.75f;
                AutoJump = false;
#endif
                VrGuiSize = 1f;
                VrEyeHeightOffset = 0f;
                MoveSensitivity = 0.5f;
                LookSensitivity = 0.5f;
                GamepadDeadZone = 0.16f;
                GamepadCursorSpeed = 1f;
                GamepadTriggerThreshold = 0.5f;
                CreativeDigTime = 0.33f;
                CreativeReach = 7.5f;
                MinimumHoldDuration = 0.25f;
                MinimumDragDistance = 10f;
                HorizontalCreativeFlight = false;
                DropboxAccessToken = string.Empty;
                //ScpboxAccessToken = string.Empty;
                MotdUpdateUrl = $"{CommunityServerManager.CurrentApiBaseUrl}/com/motd?v={0}&l={1}";
                MotdUpdateCheckUrl = $"{CommunityServerManager.CurrentApiBaseUrl}/com/motd?v={0}&cmd=version_check&platform={1}&apiv={2}&l={3}";
                MotdUpdatePeriodHours = 12.0;
                MotdLastUpdateTime = DateTime.MinValue;
                MotdLastDownloadedData = string.Empty;
                UserId = string.Empty;
                PlayerGuid = Guid.Empty;
                PlayerName = string.Empty;
                WordChangesNextUpdateTime = DateTime.MinValue;
                LastLaunchedVersion = string.Empty;
                OriginalCommunityContentMode = CommunityContentMode.Normal;
                CommunityDownloadSourceManualSelectEnabled = false;
                CommunityDefaultDownloadSourceName = CommunityDownloadSourceManager.DefaultCnInfo.Name;
                CommunityApplyDownloadSourceToUpdates = false;
                CommunityPlayedTimeReportingEnabled = true;
                CommunityPostDetailsAutoTranslateEnabled = false;
                RestartReturnScreen = string.Empty;
                MultithreadedTerrainUpdate = true;
                NewYearCelebrationLastYear = 2025;
                ScreenLayout1 = ScreenLayout.Single;
                ScreenLayout2 = Window.ScreenSize.X / (float)Window.ScreenSize.Y > 1.33333337f
                    ? ScreenLayout.DoubleVertical
                    : ScreenLayout.DoubleHorizontal;
                ScreenLayout3 = Window.ScreenSize.X / (float)Window.ScreenSize.Y > 1.33333337f
                    ? ScreenLayout.TripleVertical
                    : ScreenLayout.TripleHorizontal;
                ScreenLayout4 = ScreenLayout.Quadruple;
                BulletinTime = string.Empty;
                HorizontalCreativeFlight = true;
                CreativeDragMaxStacking = true;
                LowFPSToTimeDeceleration = 10;
                UseAPISleepTimeAcceleration = false;
                //MoveWidgetSize = 1f;
                MoveWidgetMarginX = 0f;
                MoveWidgetMarginY = 0f;
#if BROWSER
                AnimatedTextureRefreshLimit = 2;
#else
                AnimatedTextureRefreshLimit = 7;
#endif
                FileAssociationEnabled = true;
                SafeMode = false;
                ForceThirtyTwoBitsIndexFormat = false;
                AdaptEdgeToEdgeDisplayMode = 0;
                FontVanilaEnglish = true;
                // 浏览器基础槽默认内置字体（用户裁定）：系统字体须经 queryLocalFonts 权限弹窗+
                // 手势扫描才可得，"system" 槽在扫描前恒解析 null（链退化），默认落 builtin 显式语义
#if BROWSER
                FontBody = "builtin";
#else
                FontBody = "system";
#endif
                // 样式槽默认"基于正文字体/基于等宽字体"（引用基础槽），跟随之联动，不再满屏"系统默认"
                FontBodyBold = "ref:body";
                FontBodyItalic = "ref:body";
                FontBodyBoldItalic = "ref:body";
#if BROWSER
                FontMono = "builtin";
#else
                FontMono = "system";
#endif
                FontMonoBold = "ref:mono";
                FontMonoItalic = "ref:mono";
                FontMonoBoldItalic = "ref:mono";
                InitializeKeyboardMappingSettings();
                InitializeGamepadMappingSettings();
                InitializeVrMappingSettings();
                InitializeCameraManageSettings();
            }
            LoadSettingsAndPlayerGuid();
            IndexBuffer.ForceThirtyTwoBits = ForceThirtyTwoBitsIndexFormat;
            TextBoxWidget.ShowCandidatesWindow = FullScreenMode;
            Window.Deactivated += delegate { SaveSettings(); };
        }

        public static void InitializeKeyboardMappingSettings() {
            KeyboardMappingSettings = new ValuesDictionary();
            KeyboardMappingSettings.SetValue("MoveLeft", Key.A);
            KeyboardMappingSettings.SetValue("MoveRight", Key.D);
            KeyboardMappingSettings.SetValue("MoveFront", Key.W);
            KeyboardMappingSettings.SetValue("MoveBack", Key.S);
            KeyboardMappingSettings.SetValue("MoveUp", Key.Space);
            KeyboardMappingSettings.SetValue("MoveDown", Key.Shift);
            KeyboardMappingSettings.SetValue("Jump", Key.Space);
            KeyboardMappingSettings.SetValue("Dig", MouseButton.Left);
            KeyboardMappingSettings.SetValue("Hit", MouseButton.Left);
            KeyboardMappingSettings.SetValue("Interact", MouseButton.Right);
            KeyboardMappingSettings.SetValue("Aim", MouseButton.Right);
            KeyboardMappingSettings.SetValue("ToggleCrouch", Key.Shift);
            KeyboardMappingSettings.SetValue("ToggleMount", Key.R);
            KeyboardMappingSettings.SetValue("ToggleFly", Key.F);
            KeyboardMappingSettings.SetValue("PickBlockType", MouseButton.Middle);
            KeyboardMappingSettings.SetValue("ToggleInventory", Key.E);
            KeyboardMappingSettings.SetValue("ToggleClothing", Key.C);
            KeyboardMappingSettings.SetValue("TakeScreenshot", Key.P);
            KeyboardMappingSettings.SetValue("SwitchCameraMode", Key.V);
            KeyboardMappingSettings.SetValue("TimeOfDay", Key.T);
            KeyboardMappingSettings.SetValue("Lightning", Key.L);
            KeyboardMappingSettings.SetValue("Precipitation", Key.K);
            KeyboardMappingSettings.SetValue("Fog", Key.J);
            KeyboardMappingSettings.SetValue("Drop", Key.Q);
            KeyboardMappingSettings.SetValue("EditItem", Key.G);
            KeyboardMappingSettings.SetValue("KeyboardHelp", Key.H);
        }

        public static void InitializeGamepadMappingSettings() {
            GamepadMappingSettings = new ValuesDictionary();
            GamepadMappingSettings.SetValue("MoveUp", GamePadButton.A);
            GamepadMappingSettings.SetValue("MoveDown", GamePadButton.RightShoulder);
            GamepadMappingSettings.SetValue("Jump", GamePadButton.A);
            GamepadMappingSettings.SetValue("Dig", GamePadTrigger.Right);
            GamepadMappingSettings.SetValue("Hit", GamePadTrigger.Right);
            GamepadMappingSettings.SetValue("Interact", GamePadTrigger.Left);
            GamepadMappingSettings.SetValue("Aim", GamePadTrigger.Left);
            GamepadMappingSettings.SetValue("ToggleCrouch", GamePadButton.RightShoulder);
            GamepadMappingSettings.SetValue("ToggleMount", GamePadButton.DPadUp);
            GamepadMappingSettings.SetValue("ToggleFly", GamePadButton.Null);
            GamepadMappingSettings.SetValue("PickBlockType", GamePadButton.Null);
            GamepadMappingSettings.SetValue("ToggleInventory", GamePadButton.X);
            GamepadMappingSettings.SetValue("ToggleClothing", GamePadButton.Y);
            GamepadMappingSettings.SetValue("TakeScreenshot", GamePadButton.Null);
            GamepadMappingSettings.SetValue("SwitchCameraMode", GamePadButton.DPadDown);
            GamepadMappingSettings.SetValue("TimeOfDay", GamePadButton.Null);
            GamepadMappingSettings.SetValue("Lightning", GamePadButton.Null);
            GamepadMappingSettings.SetValue("Precipitation", GamePadButton.Null);
            GamepadMappingSettings.SetValue("Fog", GamePadButton.Null);
            GamepadMappingSettings.SetValue("Drop", GamePadButton.B);
            GamepadMappingSettings.SetValue("EditItem", GamePadButton.LeftShoulder);
            GamepadMappingSettings.SetValue("GamepadHelp", GamePadButton.Start);
            GamepadMappingSettings.SetValue("Back", GamePadButton.Back);
        }

        public static void InitializeCameraManageSettings() { //键表示摄像机的类名，值表示摄像机的排序（小于0则禁用）
            CameraManageSettings = new ValuesDictionary();
            CameraManageSettings.SetValue("Game.FppCamera", 0);
            CameraManageSettings.SetValue("Game.TppCamera", 1);
            CameraManageSettings.SetValue("Game.OrbitCamera", 2);
            CameraManageSettings.SetValue("Game.FixedCamera", 3);
        }

        public static void InitializeVrMappingSettings() {
            VrMappingSettings = new ValuesDictionary();
        }

        static ValuesDictionary GetActiveVrMappingDict() {
            VrControllerType type = VrActiveControllerType;
            if (type == VrControllerType.Unknown) type = VrControllerType.MetaQuestTouch;
            string typeName = type.ToString();
            if (!VrMappingSettings.TryGetValue(typeName, out object val) || val is not ValuesDictionary dict) {
                dict = new ValuesDictionary();
                VrMappingSettings.SetValue(typeName, dict);
            }
            return dict;
        }

        static void SetVrBinding(string name, VrController ctrl, VrControllerButton btn) {
            var dict = GetActiveVrMappingDict();
            if (btn == VrControllerButton.Null) {
                dict.SetValue(name, VrControllerButton.Null);
                return;
            }
            ValuesDictionary vd = [];
            vd.SetValue("Controller", ctrl);
            vd.SetValue("Button", btn);
            dict.SetValue(name, vd);
        }

        public static (VrController Controller, VrControllerButton Button) GetVrMapping(string name) {
            var dict = GetActiveVrMappingDict();
            if (dict.TryGetValue(name, out object val)) {
                if (val is VrControllerButton btn) return (VrController.Left, btn); // Null case
                if (val is ValuesDictionary vd)
                    return (vd.GetValue<VrController>("Controller"), vd.GetValue<VrControllerButton>("Button"));
            }
            return (VrController.Left, VrControllerButton.Null);
        }

        public static void SetVrMapping(string name, VrController ctrl, VrControllerButton btn) {
            SetVrBinding(name, ctrl, btn);
        }

        public static void EnsureVrMappingDefaults(VrControllerType type) {
            if (type == VrControllerType.Unknown) {
                type = VrControllerType.MetaQuestTouch;
            }
            VrActiveControllerType = type;
            string typeName = type.ToString();
            if (VrMappingSettings.TryGetValue(typeName, out object val) && val is ValuesDictionary vd && vd.Count > 0) {
                return; // Already has saved settings for this controller type
            }
            SetDefaultVrBindings();
            ApplyControllerSpecificDefaults(type);
        }

        public static void ResetVrMappingDefaults() {
            // Clear and recreate defaults for the active controller type
            VrControllerType type = VrActiveControllerType;
            if (type == VrControllerType.Unknown) type = VrControllerType.MetaQuestTouch;
            string typeName = type.ToString();
            // Replace sub-dict entirely
            VrMappingSettings.SetValue(typeName, new ValuesDictionary());
            SetDefaultVrBindings();
            ApplyControllerSpecificDefaults(type);
        }

        static void SetDefaultVrBindings() {
            // Left controller defaults (Quest-style)
            SetVrBinding("VrInteract", VrController.Left, VrControllerButton.Trigger);
            SetVrBinding("VrAim", VrController.Left, VrControllerButton.Trigger);
            SetVrBinding("VrEditItem", VrController.Left, VrControllerButton.Grip);
            SetVrBinding("VrToggleMount", VrController.Left, VrControllerButton.Secondary);
            SetVrBinding("VrToggleCrouch", VrController.Left, VrControllerButton.Primary);
            SetVrBinding("VrToggleInventory", VrController.Left, VrControllerButton.Thumbrest);
            SetVrBinding("VrToggleClothing", VrController.Left, VrControllerButton.Null);
            SetVrBinding("VrJump", VrController.Left, VrControllerButton.Trackpad);
            // Right controller defaults
            SetVrBinding("VrHit", VrController.Right, VrControllerButton.Trigger);
            SetVrBinding("VrDig", VrController.Right, VrControllerButton.Trigger);
            SetVrBinding("VrDrop", VrController.Right, VrControllerButton.Grip);
            SetVrBinding("VrScrollLeft", VrController.Right, VrControllerButton.Secondary);
            SetVrBinding("VrScrollRight", VrController.Right, VrControllerButton.Primary);
            SetVrBinding("VrToggleFly", VrController.Right, VrControllerButton.Thumbrest);
            SetVrBinding("VrSwitchCameraMode", VrController.Right, VrControllerButton.Null);
        }

        static readonly Dictionary<string, VrControllerButton> VrActionAlternatives = new() {
            ["VrToggleMount"] = VrControllerButton.TrackpadUp,
            ["VrToggleCrouch"] = VrControllerButton.TrackpadDown,
            ["VrToggleInventory"] = VrControllerButton.Thumbrest,
            ["VrScrollLeft"] = VrControllerButton.TrackpadLeft,
            ["VrScrollRight"] = VrControllerButton.TrackpadRight,
            ["VrToggleFly"] = VrControllerButton.TrackpadUp,
        };

        public static VrControllerButton? GetVrActionAlternative(string name) {
            return VrActionAlternatives.TryGetValue(name, out var alt) ? alt : null;
        }

        public static void ApplyControllerSpecificDefaults(VrControllerType type) {
            switch (type) {
            case VrControllerType.HtcVive:
            case VrControllerType.MicrosoftMRMotion:
                SetVrBinding("VrToggleMount", VrController.Left, VrControllerButton.TrackpadUp);
                SetVrBinding("VrToggleCrouch", VrController.Left, VrControllerButton.TrackpadDown);
                SetVrBinding("VrToggleInventory", VrController.Left, VrControllerButton.TrackpadLeft);
                SetVrBinding("VrToggleClothing", VrController.Left, VrControllerButton.TrackpadRight);
                SetVrBinding("VrToggleFly", VrController.Right, VrControllerButton.TrackpadUp);
                SetVrBinding("VrSwitchCameraMode", VrController.Right, VrControllerButton.TrackpadDown);
                break;
            case VrControllerType.ValveIndex:
                SetVrBinding("VrToggleMount", VrController.Left, VrControllerButton.Primary);
                SetVrBinding("VrToggleCrouch", VrController.Left, VrControllerButton.TrackpadDown);
                SetVrBinding("VrToggleInventory", VrController.Left, VrControllerButton.TrackpadLeft);
                SetVrBinding("VrToggleClothing", VrController.Left, VrControllerButton.TrackpadRight);
                SetVrBinding("VrToggleFly", VrController.Right, VrControllerButton.TrackpadUp);
                SetVrBinding("VrSwitchCameraMode", VrController.Right, VrControllerButton.TrackpadDown);
                break;
            case VrControllerType.PICO:
                // PICO has no Thumbrest — disable actions that use it
                SetVrBinding("VrToggleInventory", VrController.Left, VrControllerButton.Null);
                SetVrBinding("VrToggleFly", VrController.Right, VrControllerButton.Null);
                break;
            // QuestTouch/ViveFocus3 use SetDefaultVrBindings defaults
            }
        }

        public static object GetKeyboardMapping(string keyName, bool throwIfNotFound = true) {
            if (KeyboardMappingSettings.TryGetValue(keyName, out object result)) { //原版设置
                return result;
            }
            foreach (ValuesDictionary item in ModSettingsManager.ModKeyboardMapSettings.Values) { //模组设置
                if (item.TryGetValue(keyName, out object result2)) {
                    return result2;
                }
            }
            return throwIfNotFound ? throw new ArgumentException(string.Format(LanguageControl.Get(fName, "1"), keyName)) : null;
        }

        public static object GetGamepadMapping(string keyName, bool throwIfNotFound = true) {
            if (GamepadMappingSettings.TryGetValue(keyName, out object result)) { //原版设置
                return result;
            }
            foreach (ValuesDictionary item in ModSettingsManager.ModGamepadMapSettings.Values) { //模组设置
                if (item.TryGetValue(keyName, out object result2)) {
                    return result2;
                }
            }
            return throwIfNotFound ? throw new ArgumentException(string.Format(LanguageControl.Get(fName, "1"), keyName)) : null;
        }

        public static int GetCameraManageSetting(string keyName, bool throwIfNotFound = true) {
            if (CameraManageSettings.TryGetValue(keyName, out object result)) { //原版设置
                return Convert.ToInt32(result);
            }
            foreach (ValuesDictionary item in ModSettingsManager.ModCameraManageSettings.Values) { //模组设置
                if (item.TryGetValue(keyName, out object result2)) {
                    return Convert.ToInt32(result2);
                }
            }
            return throwIfNotFound ? throw new ArgumentException(string.Format(LanguageControl.Get(fName, "2"), keyName)) : -1;
        }

        /// <summary>
        ///     仅用于修改现有键盘鼠标键位，添加键位请使用<see cref="ModLoader.GetKeyboardMappings" />
        /// </summary>
        /// <param name="keyName"></param>
        /// <param name="value"></param>
        public static void SetKeyboardMapping(string keyName, object value) {
            if (KeyboardMappingSettings.ContainsKey(keyName)) { //原版设置
                KeyboardMappingSettings[keyName] = value;
            }
            else {
                foreach (ValuesDictionary item in ModSettingsManager.ModKeyboardMapSettings.Values) { //模组设置
                    if (item.ContainsKey(keyName)) {
                        item[keyName] = value;
                        break;
                    }
                }
            }
        }

        /// <summary>
        ///     仅用于修改现有手柄键位，添加键位请使用<see cref="ModLoader.GetGamepadMappings" />
        /// </summary>
        /// <param name="keyName"></param>
        /// <param name="value"></param>
        public static void SetGamepadMapping(string keyName, object value) {
            if (GamepadMappingSettings.ContainsKey(keyName)) { //原版设置
                GamepadMappingSettings[keyName] = value;
            }
            else {
                foreach (ValuesDictionary item in ModSettingsManager.ModGamepadMapSettings.Values) { //模组设置
                    if (item.ContainsKey(keyName)) {
                        item[keyName] = value;
                        break;
                    }
                }
            }
        }

        /// <summary>
        ///     仅用于修改现有相机配置，添加相机配置请使用<see cref="ModLoader.GetCameraList" />
        /// </summary>
        /// <param name="keyName"></param>
        /// <param name="value"></param>
        public static void SetCameraManageSetting(string keyName, int value) {
            if (CameraManageSettings.ContainsKey(keyName)) { //原版设置
                CameraManageSettings[keyName] = value;
            }
            else {
                foreach (ValuesDictionary item in ModSettingsManager.ModCameraManageSettings.Values) { //模组设置
                    if (item.ContainsKey(keyName)) {
                        item[keyName] = value;
                        break;
                    }
                }
            }
        }

        /// <summary>加载设置，返回是否生成了新的联机玩家标识。</summary>
        public static bool LoadSettingsAndPlayerGuid() {
            LoadSettings();
            return InitializePlayerGuid();
        }

        public static bool InitializePlayerGuid() {
            lock (m_saveLock) {
                if (PlayerGuid != Guid.Empty) {
                    return false;
                }
                PlayerGuid = Guid.NewGuid();
                if (SettingsLoadFailed) {
                    Log.Warning("New PlayerGuid not saved because settings could not be loaded.");
                    return true;
                }
                try {
                    // 首次升级时模组尚未加载，只补写标识，防止完整存盘冲掉模组类替换、键位等配置。
                    XElement settings = ReadSettingsXml() ?? new XElement("Settings");
                    settings.Elements().Where(e => (e.Name == "Value" || e.Name == "Setting")
                        && (string)e.Attribute("Name") == nameof(PlayerGuid)).Remove();
                    ValuesDictionary identity = new();
                    identity.SetValue(nameof(PlayerGuid), PlayerGuid);
                    identity.Save(settings);
                    WriteSettingsXml(settings);
                }
                catch (Exception ex) {
                    Log.Warning($"New PlayerGuid could not be saved. Reason: {ex.Message}");
                }
                return true;
            }
        }

        static XElement ReadSettingsXml() {
            if (!Storage.FileExists(ModsManager.SettingPath)) {
                return null;
            }
            using Stream stream = Storage.OpenFile(ModsManager.SettingPath, OpenFileMode.Read);
            return XmlUtils.LoadXmlFromStream(stream, null, true);
        }

        static void WriteSettingsXml(XElement settings) {
            Storage.CreateDirectory(ModsManager.DocPath);
            string tempPath = $"{ModsManager.SettingPath}.{Guid.NewGuid():N}.tmp";
            try {
                using (Stream stream = Storage.OpenFile(tempPath, OpenFileMode.Create)) {
                    XmlUtils.SaveXmlToStream(settings, stream, Encoding.UTF8, true);
                }
                Storage.MoveFileSafely(tempPath, ModsManager.SettingPath);
            }
            finally {
                Storage.TryDeleteFile(tempPath);
            }
        }

        /// <summary>文件存在且读取成功则返回真。缺少文件属于首次启动，不标记为读取失败。</summary>
        public static bool LoadSettings() {
            ModsManager.LoadConfigs();
            SettingsLoadFailed = false;
            if (!TryReadSettings(out XElement settings, out ValuesDictionary values, out Exception error)) {
                Log.Warning($"Loading settings failed, retrying. Reason: {error.Message}");
#if !BROWSER
                Thread.Sleep(250);
#endif
                if (!TryReadSettings(out settings, out values, out error)) {
                    SettingsLoadFailed = true;
                    BackupUnreadableSettings();
                    if (!LanguageControl.TryGet(out string str, fName, "5")) {
                        str = "Loading settings failed.";
                    }
                    ExceptionManager.ReportExceptionToUser(str, error);
                    return false;
                }
            }
            if (settings == null) {
                return false;
            }
            // 旧版 API 将 Configs 放在 Settings.xml 内。读取完成后才调用 setter，避免重试重复注册。
            if (settings.Element("Configs") is XElement configs) {
                ModsManager.LoadConfigsFromXml(configs);
            }
            foreach ((string name, object value) in values) {
                try {
                    PropertyInfo property = typeof(SettingsManager).GetProperty(name, BindingFlags.Public | BindingFlags.Static);
                    if (property?.SetMethod?.IsPublic != true) {
                        continue;
                    }
                    if (value is ValuesDictionary overrides && property.GetValue(null) is ValuesDictionary defaults) {
                        defaults.ApplyOverrides(overrides);
                    }
                    else {
                        property.SetValue(null, value);
                    }
                }
                catch (Exception ex) {
                    if (!LanguageControl.TryGet(out string str, fName, "3")) {
                        str = "Setting \"{0}\" could not be loaded. Reason: {1}";
                    }
                    Log.Warning(string.Format(str, name, ex.InnerException ?? ex));
                }
            }
            if (!LanguageControl.TryGet(out string info, fName, "4")) {
                info = "Loaded settings.";
            }
            Log.Information(info);
            return true;
        }

        static bool TryReadSettings(out XElement settings, out ValuesDictionary values, out Exception error) {
            settings = null;
            values = new ValuesDictionary();
            error = null;
            try {
                settings = ReadSettingsXml();
                if (settings != null) {
                    if (settings.Name != "Settings") {
                        throw new InvalidDataException("Expected Settings as the root element.");
                    }
                    XElement typedValues = new("Settings", settings.Elements().Where(e => e.Name == "Value" || e.Name == "Values"));
                    values.ApplyOverrides(typedValues);
                    // 原版使用无 Type 的 Setting 节点，插件版使用 Value/Values。优先保留插件版已解析的值。
                    foreach (XElement node in settings.Elements("Setting")) {
                        string name = (string)node.Attribute("Name");
                        if (string.IsNullOrEmpty(name) || values.ContainsKey(name)) {
                            continue;
                        }
                        PropertyInfo property = typeof(SettingsManager).GetProperty(name, BindingFlags.Public | BindingFlags.Static);
                        if (property?.SetMethod?.IsPublic == true
                            && HumanReadableConverter.TryConvertFromString(property.PropertyType, (string)node.Attribute("Value"), out object value)) {
                            values.SetValue(name, value);
                        }
                    }
                }
                return true;
            }
            catch (Exception ex) {
                error = ex;
                return false;
            }
        }

        static void BackupUnreadableSettings() {
            string timestamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string prefix = $"{ModsManager.SettingPath}.bad-{timestamp}";
            string path = prefix;
            try {
                for (int i = 2; Storage.FileExists(path); i++) {
                    path = $"{prefix}-{i}";
                }
                Storage.CopyFile(ModsManager.SettingPath, path);
                Log.Warning($"Unreadable settings copied to \"{path}\".");
            }
            catch (Exception ex) {
                Log.Warning($"Unreadable settings could not be copied to \"{path}\". Reason: {ex.Message}");
            }
        }

        public static void SaveSettings() {
            if (!m_saveLock.TryEnter(0)) {
                return;
            }
            try {
                try {
                    ModsManager.SaveConfigs();
                    ModSettingsManager.SaveModSettings();
                }
                catch (Exception) {
                    //ignore
                }
                if (SettingsLoadFailed) {
                    // 自动保存（包括窗口失焦）不能让临时身份覆盖原始设置。
                    return;
                }
                ValuesDictionary settingsValuesDictionary = new();
                //原生设置
                XElement xElement = new("Settings");
                //SkipSave 属性跳过存盘：映射壳/废置壳（getter 恒空或派生值）存了无意义且有害——
                //如 AdaptEdgeToEdgeDisplay 的派生 bool 会在下次加载经 setter 回写覆盖新模式值（模式 2 被降级）。
                //勿用 Obsolete 做判据：MoveWidgetSize 等 [Obsolete] 属性有真实后备状态（模组 API），须照常持久化
                foreach (PropertyInfo item in from pi in typeof(SettingsManager).GetRuntimeProperties()
                    where pi.GetMethod.IsStatic && pi.GetMethod.IsPublic && pi.SetMethod?.IsPublic == true
                        && pi.GetCustomAttribute<SkipSaveAttribute>() is null
                    select pi) {
                    try {
                        object value = item.GetValue(null, null);
                        settingsValuesDictionary.SetValue(item.Name, value);
                    }
                    catch (Exception ex) {
                        if (!LanguageControl.TryGet(out string str, fName, "6")) {
                            str = "Setting \"{0}\" could not be saved. Reason: {1}";
                        }
                        Log.Warning(string.Format(str, item.Name, ex));
                    }
                }
                settingsValuesDictionary.Save(xElement);
                WriteSettingsXml(xElement);
                if (!LanguageControl.TryGet(out string info, fName, "7")) {
                    info = "Saved settings.";
                }
                Log.Information(info);
            }
            catch (Exception e) {
                if (!LanguageControl.TryGet(out string str, fName, "8")) {
                    str = "Saving settings failed.";
                }
                ExceptionManager.ReportExceptionToUser(str, e);
            }
            finally {
                m_saveLock.Exit();
            }
        }
    }

    /// <summary>
    /// 标记 SettingsManager 上不参与存盘的静态属性（映射壳/废置壳）；
    /// 有真实后备状态的属性（含 [Obsolete] 的）勿标，模组写入的值须照常持久化
    /// </summary>
    internal sealed class SkipSaveAttribute : Attribute { }
}
