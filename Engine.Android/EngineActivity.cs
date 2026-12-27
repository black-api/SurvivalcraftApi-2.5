#pragma warning disable CA1416
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Database;
using Android.Graphics;
using Android.Media;
using Android.OS;
using Android.Provider;
using Android.Runtime;
using Android.Views;
using AndroidX.Core.View;
using Engine.Input;
using Silk.NET.Windowing.Sdl.Android;
using Environment = System.Environment;
using Insets = AndroidX.Core.Graphics.Insets;
using Path = System.IO.Path;
using Stream = Android.Media.Stream;
using Uri = Android.Net.Uri;
// ReSharper disable BitwiseOperatorOnEnumWithoutFlags

namespace Engine {
    public class EngineActivity : SilkActivity {
        internal static EngineActivity m_activity;

        public event Action Paused;

        public event Action Resumed;

        public event Action Destroyed;

        public event Action<Intent> NewIntent;

        public event Func<KeyEvent, bool> OnDispatchKeyEvent;

        public static string BasePath = RunPath.AndroidFilePath;
        public static string ConfigPath = RunPath.AndroidFilePath;

        const int PickFileRequestCode = 1001;
        TaskCompletionSource<(System.IO.Stream Stream, string FileName)> filePickTcs;

        AudioManager AudioManager {
            get {
                if (field == null) {
                    field = GetAudioManager();
                }
                return field;
            }
        }

        /// <summary>包络控制点未指定频率时使用的默认频率（Hz，典型 LRA 马达谐振区间）。</summary>
        const float DefaultEnvelopeFrequencyHz = 120f;

        Vibrator Vibrator {
            get {
                if (field == null) {
                    field = GetVibrator();
                }
                return field;
            }
        }

        /// <summary>设备是否具备震动马达。</summary>
        public bool HasVibrator => Vibrator?.HasVibrator ?? false;

        /// <summary>波形震动是否支持连续振幅控制（Android 8+ 且硬件支持）；false 时振幅二值化为 on/off。</summary>
        public bool HasAmplitudeControl => Build.VERSION.SdkInt >= (BuildVersionCodes)26 && (Vibrator?.HasAmplitudeControl ?? false);

        /// <summary>是否支持频率控制（PWLE 包络）；Android 16+ 且硬件支持（绑定层用 envelope 能力探测）。PWLE 层对越界频率无框架回退（整条不播）；<see cref="VibrateEnvelope"/> 会在构建/提交失败时降级台阶波形。</summary>
        public bool HasFrequencyControl => Build.VERSION.SdkInt >= (BuildVersionCodes)36 && (Vibrator?.AreEnvelopeEffectsSupported() ?? false);

        public EngineActivity() => m_activity = this;

        protected override void OnCreate(Bundle savedInstanceState) {
            RequestWindowFeature(WindowFeatures.NoTitle);
            base.OnCreate(savedInstanceState);
            Window?.AddFlags(WindowManagerFlags.Fullscreen | WindowManagerFlags.TranslucentStatus | WindowManagerFlags.TranslucentNavigation);
            EnableImmersiveMode();
            VolumeControlStream = Stream.Music;
            RequestedOrientation = ScreenOrientation.SensorLandscape;
            if (Build.VERSION.SdkInt >= (BuildVersionCodes)28 && Window != null) {
                ViewCompat.SetOnApplyWindowInsetsListener(Window.DecorView, new ApplyWindowInsetsListener());
            }
            _ = Vibrator; // 预热缓存：消除后台线程并发初始化竞态（API 26-30 Cancel 按实例作用域，双实例会互相停不掉）
        }

        /// <summary>按系统默认振幅震动指定时长（简单时长重载）。</summary>
        public void Vibrate(long ms) {
            Vibrator vibrator = Vibrator;
            if (vibrator == null) {
                return;
            }
            if (Build.VERSION.SdkInt >= (BuildVersionCodes)26) {
                vibrator.Vibrate(VibrationEffect.CreateOneShot(ms, VibrationEffect.DefaultAmplitude));
            }
            else {
#pragma warning disable CA1422
                vibrator.Vibrate(ms);
#pragma warning restore CA1422
            }
        }

        /// <summary>单段带振幅震动（时长 + 强度重载）。</summary>
        public void Vibrate(long ms, float amplitude) => Vibrate(new[] { new HapticSegment(ms, amplitude) });

        /// <summary>播放语义化预设震动效果，强度 1。</summary>
        public void Vibrate(HapticEffect effect) => Vibrate(effect, 1f);

        /// <summary>
        /// 播放语义化预设震动效果（系统预设重载）。
        /// 降级链：primitive（Android 11+ 且硬件支持，scale 真生效）→ predefined（Android 10+，HAL 硬件效果，
        /// 无强度参数）→ 近似 waveform（Android 8 及以下；官方 fallback 波形在 vendor HAL 无 Java 层公开表，
        /// 此处数值为通用近似）。
        /// </summary>
        public void Vibrate(HapticEffect effect, float scale) {
            Vibrator vibrator = Vibrator;
            if (vibrator == null) {
                return;
            }
            scale = MathUtils.Clamp(scale, 0f, 1f);
            if (float.IsNaN(scale) || scale <= 0f) {
                return;
            }
            int version = (int)Build.VERSION.SdkInt;
            if (version >= 30) {
                VibrationEffectCompositionPrimitive? primitive = ToPrimitive(effect);
                if (primitive.HasValue && vibrator.AreAllPrimitivesSupported((int)primitive.Value)) {
                    vibrator.Vibrate(VibrationEffect.StartComposition().AddPrimitive((int)primitive.Value, scale).Compose());
                    return;
                }
            }
            if (version >= 29) {
                int predefined = ToPredefined(effect);
                if (predefined > 0) {
                    vibrator.Vibrate(VibrationEffect.CreatePredefined(predefined));
                    return;
                }
            }
            VibrateWaveformCore(vibrator, ToFallbackSegments(effect, scale), -1);
        }

        /// <summary>
        /// 按片段序列播放台阶波形（片段数组重载）：每段为离散的时长/振幅台阶，振幅 0 段为停顿。
        /// <paramref name="repeat"/> 为循环起始段索引（-1 = 不循环），索引对应原数组（0 时长段钳为 1ms，
        /// 规避框架忽略 0 时长条目导致的索引漂移）；非法值钳为不循环。
        /// 不支持频率（Android 上频率靠 on/off 节拍密度表达）。
        /// </summary>
        public void Vibrate(HapticSegment[] segments, int repeat = -1) {
            if (segments == null || segments.Length == 0) {
                return;
            }
            Vibrator vibrator = Vibrator;
            if (vibrator == null) {
                return;
            }
            if (repeat >= segments.Length || repeat < -1) {
                repeat = -1;
            }
            VibrateWaveformCore(vibrator, segments, repeat);
        }

        /// <summary>按片段序列播放台阶波形，不循环。</summary>
        public void Vibrate(params HapticSegment[] segments) => Vibrate(segments, -1);

        /// <summary>
        /// 按控制点序列播放 PWLE 平滑包络（Android 16+ 且频控硬件）：段间振幅/频率连续过渡，频率（Hz）真生效。
        /// PWLE 无框架自动回退（频率越界/超控制点上限时整条不播），故构建/提交失败捕获后降级台阶波形（频率被丢弃）；无频控时同样降级。一次性播放。
        /// </summary>
        public void VibrateEnvelope(HapticSegment[] controlPoints) {
            Vibrator vibrator = Vibrator;
            if (vibrator == null || controlPoints == null || controlPoints.Length == 0) {
                return;
            }
            if (Build.VERSION.SdkInt >= (BuildVersionCodes)36 && vibrator.AreEnvelopeEffectsSupported()) {
                // PWLE 无自动 fallback，构建或提交失败时不震；WaveformEnvelopeBuilder 自动从 0 振幅起步
                try {
                    VibrationEffect.WaveformEnvelopeBuilder builder = new();
                    foreach (HapticSegment segment in controlPoints) {
                        float frequencyHz = segment.FrequencyHz > 0f ? segment.FrequencyHz : DefaultEnvelopeFrequencyHz;
                        builder.AddControlPoint(MathUtils.Clamp(segment.Amplitude, 0f, 1f), frequencyHz, Math.Max(1, (long)MathF.Round(segment.DurationMs)));
                    }
                    vibrator.Vibrate(builder.Build());
                    return;
                }
                catch {
                    // 频率越界/超硬件控制点数等，整条不播；落到下方波形降级（裸吞与 GetStreamFromUri 同风格，排查"为什么不震"先查此处）
                }
            }
            Vibrate(controlPoints);
        }

        /// <summary>
        /// 播放 UI 触觉反馈（HapticFeedbackConstants 通道）：经 DecorView 播放，
        /// 自动尊重系统"触摸振动"开关；新常量在低版本系统上按枚举文档退化为最近似老常量。
        /// </summary>
        public void PerformHapticFeedback(HapticFeedbackKind kind) {
            View decorView = Window?.DecorView;
            if (decorView == null) {
                return;
            }
            int version = (int)Build.VERSION.SdkInt;
            decorView.PerformHapticFeedback(kind switch {
                HapticFeedbackKind.VirtualKey => FeedbackConstants.VirtualKey,
                HapticFeedbackKind.LongPress => FeedbackConstants.LongPress,
                HapticFeedbackKind.ClockTick => FeedbackConstants.ClockTick,
                HapticFeedbackKind.ContextClick => FeedbackConstants.ContextClick,
                HapticFeedbackKind.KeyboardTap => FeedbackConstants.KeyboardTap,
                HapticFeedbackKind.VirtualKeyRelease => version >= 27 ? FeedbackConstants.VirtualKeyRelease : FeedbackConstants.VirtualKey,
                HapticFeedbackKind.KeyboardPress => version >= 27 ? FeedbackConstants.KeyboardPress : FeedbackConstants.KeyboardTap,
                HapticFeedbackKind.KeyboardRelease => version >= 27 ? FeedbackConstants.KeyboardRelease : FeedbackConstants.KeyboardTap,
                HapticFeedbackKind.Confirm => version >= 30 ? FeedbackConstants.Confirm : FeedbackConstants.VirtualKey,
                HapticFeedbackKind.Reject => version >= 30 ? FeedbackConstants.Reject : FeedbackConstants.LongPress,
                HapticFeedbackKind.GestureStart => version >= 30 ? FeedbackConstants.GestureStart : FeedbackConstants.ClockTick,
                HapticFeedbackKind.GestureEnd => version >= 30 ? FeedbackConstants.GestureEnd : FeedbackConstants.ClockTick,
                HapticFeedbackKind.ToggleOn => version >= 33 ? FeedbackConstants.ToggleOn : FeedbackConstants.ClockTick,
                HapticFeedbackKind.ToggleOff => version >= 33 ? FeedbackConstants.ToggleOff : FeedbackConstants.ClockTick,
                _ => FeedbackConstants.VirtualKey
            });
        }

        /// <summary>停止当前震动（循环波形不会自停，需显式取消）。</summary>
        public void Cancel() => Vibrator?.Cancel();

        /// <summary>指定预设效果是否被硬件 primitive 支持（Android 11+；不支持时该效果会走降级链）。</summary>
        public bool IsPrimitiveSupported(HapticEffect effect) {
            if (Build.VERSION.SdkInt < (BuildVersionCodes)30) {
                return false;
            }
            VibrationEffectCompositionPrimitive? primitive = ToPrimitive(effect);
            return primitive.HasValue && (Vibrator?.AreAllPrimitivesSupported((int)primitive.Value) ?? false);
        }

        Vibrator GetVibrator() => Build.VERSION.SdkInt >= (BuildVersionCodes)31
            ? (GetSystemService("vibrator_manager") as VibratorManager)?.DefaultVibrator
            : GetSystemService("vibrator") as Vibrator;

        void VibrateWaveformCore(Vibrator vibrator, HapticSegment[] segments, int repeat) {
            if (Build.VERSION.SdkInt >= (BuildVersionCodes)26) {
                long[] timings = new long[segments.Length];
                int[] amplitudes = new int[segments.Length];
                for (int i = 0; i < segments.Length; i++) {
                    timings[i] = Math.Max(1, (long)MathF.Round(segments[i].DurationMs));
                    float amplitude = MathUtils.Clamp(segments[i].Amplitude, 0f, 1f);
                    if (float.IsNaN(amplitude)) {
                        amplitude = 0f;
                    }
                    amplitudes[i] = (int)MathF.Round(amplitude * 255f);
                }
                // 统一走三参形式：无幅度控制硬件上 0 幅度仍严格解释为 off（停顿保留），
                // 非零幅度在每步设置振幅时被静默忽略（等效默认强度 on），恰好是正确的二值化；
                // 两参重载是 off/on 交替语义（首项为等待），与片段语义不符，勿用
                vibrator.Vibrate(VibrationEffect.CreateWaveform(timings, amplitudes, repeat));
                return;
            }
            // API 23-25：旧 pattern 语义为 off/on 交替数组（首项为等待），需按幅度是否为零合并片段
            (long[] patternTimings, int patternRepeat) = ToOffOnPattern(segments, repeat);
#pragma warning disable CA1422
            vibrator.Vibrate(patternTimings, patternRepeat);
#pragma warning restore CA1422
        }

        static (long[] Timings, int Repeat) ToOffOnPattern(HapticSegment[] segments, int repeat) {
            List<long> durations = new(segments.Length);
            List<bool> states = new(segments.Length);
            int[] originalToMerged = new int[segments.Length];
            for (int i = 0; i < segments.Length; i++) {
                float amplitude = MathUtils.Clamp(segments[i].Amplitude, 0f, 1f);
                bool on = !float.IsNaN(amplitude) && amplitude > 0f;
                long duration = Math.Max(1, (long)MathF.Round(segments[i].DurationMs));
                if (states.Count > 0 && states[^1] == on) {
                    durations[^1] += duration;
                }
                else {
                    durations.Add(duration);
                    states.Add(on);
                }
                originalToMerged[i] = states.Count - 1;
            }
            // 首合并段为 on 时前置 1ms off（0 时长条目会被框架忽略，不能前置 0）
            if (states.Count > 0 && states[0]) {
                durations.Insert(0, 1);
                states.Insert(0, false);
                for (int i = 0; i < originalToMerged.Length; i++) {
                    originalToMerged[i]++;
                }
            }
            int repeatIndex = -1;
            if (repeat >= 0 && repeat < segments.Length) {
                repeatIndex = originalToMerged[repeat];
            }
            return (durations.ToArray(), repeatIndex);
        }

        static VibrationEffectCompositionPrimitive? ToPrimitive(HapticEffect effect) => effect switch {
            HapticEffect.Click => VibrationEffectCompositionPrimitive.Click,
            HapticEffect.Tick => VibrationEffectCompositionPrimitive.Tick,
            HapticEffect.Thud => VibrationEffectCompositionPrimitive.Thud,
            // 刻意与 Thud 共用：primitive 层 HeavyClick 无独立硬件原语，两者仅在 predefined 档（API 29+）有区分，勿"修"
            HapticEffect.HeavyClick => VibrationEffectCompositionPrimitive.Thud,
            HapticEffect.Spin => VibrationEffectCompositionPrimitive.Spin,
            HapticEffect.LowTick => VibrationEffectCompositionPrimitive.LowTick,
            _ => null
        };

        static int ToPredefined(HapticEffect effect) => effect switch {
            HapticEffect.Click => VibrationEffect.EffectClick,
            HapticEffect.Tick => VibrationEffect.EffectTick,
            HapticEffect.DoubleClick => VibrationEffect.EffectDoubleClick,
            HapticEffect.HeavyClick => VibrationEffect.EffectHeavyClick,
            _ => -1
        };

        // Click/DoubleClick/HeavyClick/Tick 转录自 AOSP android-9.0.0_r61 官方 fallback
        // （VibratorService.mFallbackEffects + frameworks config.xml 资源默认值，交替 off/on 数组中
        // 首项等待与 TICK 的 125ms 前置等待被丢弃，其余原样）；Thud/Spin/LowTick 无官方参考（API 28 无对应效果），为手写近似
        static HapticSegment[] ToFallbackSegments(HapticEffect effect, float scale) {
            HapticSegment Seg(float durationMs, float amplitude) => new(durationMs, amplitude * scale);
            return effect switch {
                // 官方 CLICK fallback = config_virtualKeyVibePattern [0, 10, 20, 30]：双脉冲
                HapticEffect.Click => new[] { Seg(10f, 1f), Seg(20f, 0f), Seg(30f, 1f) },
                // 官方 TICK fallback = config_clockTickVibePattern [125, 30]
                HapticEffect.Tick => new[] { Seg(30f, 1f) },
                // 官方 DOUBLE_CLICK fallback = { 0, 30, 100, 30 }
                HapticEffect.DoubleClick => new[] { Seg(30f, 1f), Seg(100f, 0f), Seg(30f, 1f) },
                // 官方 HEAVY_CLICK fallback = config_longPressVibePattern [0, 1, 20, 21]，形状官方如此勿"修"
                HapticEffect.HeavyClick => new[] { Seg(1f, 1f), Seg(20f, 0f), Seg(21f, 1f) },
                HapticEffect.Thud => new[] { Seg(50f, 1f), Seg(40f, 0.5f), Seg(30f, 0.25f) },
                HapticEffect.Spin => new[] { Seg(20f, 0.4f), Seg(20f, 0.7f), Seg(20f, 1f), Seg(20f, 1f), Seg(20f, 0.7f), Seg(20f, 0.4f) },
                HapticEffect.LowTick => new[] { Seg(15f, 0.3f) },
                _ => new[] { Seg(20f, 1f) }
            };
        }

        public void OpenLink(string link) {
            StartActivity(new Intent(Intent.ActionView, Uri.Parse(link)));
        }

        public void OpenFile(string path, string chooserTitle = null, string mimeType = null) {
            string processedAndroidFilePath = Storage.ProcessPath(RunPath.AndroidFilePath, false, false);
            if (!path.StartsWith(processedAndroidFilePath)) {
                throw new ArgumentException($"Open {path} failed, because it is not in {processedAndroidFilePath}.");
            }
            Java.IO.File file = new(path);
            if (!file.Exists()) {
                throw new FileNotFoundException($"Open {path} failed, because it is not exists.");
            }
            Uri uri = Build.VERSION.SdkInt >= BuildVersionCodes.N
                ? AndroidX.Core.Content.FileProvider.GetUriForFile(this, $"{PackageName}.fileprovider", file)
                : Uri.FromFile(file);
            Intent intent = new(Intent.ActionView);
            mimeType ??= Android.Webkit.MimeTypeMap.Singleton?.GetMimeTypeFromExtension(Storage.GetExtension(path));
            if (mimeType == null) {
                intent.SetData(uri);
            }
            else {
                intent.SetDataAndType(uri, mimeType);
            }
            intent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.NewTask);
            if (Application.Context.PackageManager?.QueryIntentActivities(intent, PackageInfoFlags.MatchDefaultOnly).Any() ?? false) {
                StartActivity(Intent.CreateChooser(intent, chooserTitle ?? Storage.GetFileName(path)));
            }
            else {
                throw new InvalidOperationException($"Open {path} failed, because no app can open it.");
            }
        }

        public void ShareFile(string path, string chooserTitle = null, string mimeType = null) {
            string processedAndroidFilePath = Storage.ProcessPath(RunPath.AndroidFilePath, false, false);
            if (!path.StartsWith(processedAndroidFilePath)) {
                throw new ArgumentException($"Share {path} failed, because it is not in {processedAndroidFilePath}.");
            }
            Java.IO.File file = new(path);
            if (!file.Exists()) {
                throw new FileNotFoundException($"Share {path} failed, because it does not exist.");
            }
            Uri uri = Build.VERSION.SdkInt >= BuildVersionCodes.N
                ? AndroidX.Core.Content.FileProvider.GetUriForFile(this, $"{PackageName}.fileprovider", file)
                : Uri.FromFile(file);
            Intent intent = new(Intent.ActionSend);
            mimeType ??= Android.Webkit.MimeTypeMap.Singleton?.GetMimeTypeFromExtension(Storage.GetExtension(path)) ?? "*/*";
            intent.SetType(mimeType);
            intent.PutExtra(Intent.ExtraStream, uri);
            intent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.NewTask);
            StartActivity(Intent.CreateChooser(intent, chooserTitle ?? Storage.GetFileName(path)));
        }

        public Task<(System.IO.Stream Stream, string FileName)> ChooseFileAsync(string chooserTitle = null) {
            Intent intent = new(Intent.ActionOpenDocument);
            intent.AddCategory(Intent.CategoryOpenable);
            intent.SetType("*/*");
            filePickTcs = new TaskCompletionSource<(System.IO.Stream, string)>();
            StartActivityForResult(string.IsNullOrEmpty(chooserTitle) ? intent : Intent.CreateChooser(intent, chooserTitle), PickFileRequestCode);
            return filePickTcs.Task;
        }

        protected override void OnActivityResult(int requestCode, [GeneratedEnum] Result resultCode, Intent data) {
            base.OnActivityResult(requestCode, resultCode, data);
            if (requestCode == PickFileRequestCode) {
                if (resultCode == Result.Ok
                    && data != null) {
                    try {
                        System.IO.Stream stream = GetStreamFromUri(data.Data, out string fileName);
                        filePickTcs?.TrySetResult((stream, fileName));
                    }
                    catch (Exception ex) {
                        filePickTcs?.TrySetException(ex);
                    }
                }
                else {
                    filePickTcs?.TrySetResult((null, null));
                }
            }
        }

        protected override void OnPause() {
            base.OnPause();
            Paused?.Invoke();
        }

        protected override void OnResume() {
            base.OnResume();
            Resumed?.Invoke();
        }

        protected override void OnNewIntent(Intent intent) {
            base.OnNewIntent(intent);
            NewIntent?.Invoke(intent);
        }

        protected override void OnRun() { }

        protected override void OnDestroy() {
            try {
                base.OnDestroy();
                Destroyed?.Invoke();
            }
            finally {
                Thread.Sleep(250);
                Environment.Exit(0);
            }
        }

        public override bool DispatchTouchEvent(MotionEvent e) {
            if (e == null) {
                return true;
            }
            if ((e.Source & InputSourceType.Touchscreen) == InputSourceType.Touchscreen) {
                Touch.HandleTouchEvent(e);
            }
            else if ((e.Source & InputSourceType.Mouse) == InputSourceType.Mouse
                || (e.Source & InputSourceType.ClassPointer) == InputSourceType.ClassPointer
                || (e.Source & InputSourceType.MouseRelative) == InputSourceType.MouseRelative) {
                Mouse.HandleMotionEvent(e);
            }
            return true;
        }

        public override bool DispatchKeyEvent(KeyEvent e) {
            if (e == null) {
                return true;
            }
            /*Debug.WriteLine(
                $"[DispatchKeyEvent]action:{e.Action} keyCode:{e.KeyCode} unicodeChar:{e.UnicodeChar} flags:{e.Flags} metaState:{e.MetaState} source:{e.Source} deviceId:{e.DeviceId}"
            );*/
            bool handled = false;
            Delegate[] invocationList = OnDispatchKeyEvent?.GetInvocationList();
            if (invocationList != null) {
                foreach (Delegate invocation in invocationList) {
                    handled |= (bool)invocation.DynamicInvoke(e)!;
                }
            }
            if (!handled) {
                _ = e.Action switch {
                    KeyEventActions.Down => OnKeyDown(e.KeyCode, e),
                    KeyEventActions.Up => OnKeyUp(e.KeyCode, e),
                    _ => false
                };
            }
            return true;
        }

        public override bool OnKeyDown(Keycode keyCode, KeyEvent e) {
            switch (keyCode) {
                case Keycode.VolumeUp:
                    AudioManager?.AdjustStreamVolume(Stream.Music, Adjust.Raise, VolumeNotificationFlags.ShowUi);
                    EnableImmersiveMode();
                    break;
                case Keycode.VolumeDown:
                    AudioManager?.AdjustStreamVolume(Stream.Music, Adjust.Lower, VolumeNotificationFlags.ShowUi);
                    EnableImmersiveMode();
                    break;
            }
            if (e == null) {
                return true;
            }
            if ((e.Source & InputSourceType.Gamepad) == InputSourceType.Gamepad
                || (e.Source & InputSourceType.Joystick) == InputSourceType.Joystick) {
                GamePad.HandleKeyEvent(e);
            }
            else {
                Keyboard.HandleKeyEvent(e);
            }
            return true;
        }

        AudioManager GetAudioManager() => Build.VERSION.SdkInt >= (BuildVersionCodes)21 ? GetSystemService("audio") as AudioManager : null;

        public override bool OnKeyUp(Keycode keyCode, KeyEvent e) {
            if (e == null) {
                return true;
            }
            if ((e.Source & InputSourceType.Gamepad) == InputSourceType.Gamepad
                || (e.Source & InputSourceType.Joystick) == InputSourceType.Joystick) {
                GamePad.HandleKeyEvent(e);
            }
            else {
                Keyboard.HandleKeyEvent(e);
            }
            return true;
        }

        public override bool DispatchGenericMotionEvent(MotionEvent e) {
            if (e == null) {
                return true;
            }
            //Debug.WriteLine($"[OnGenericMotionEvent]source:{e.Source} action:{e.Action}");
            if (((e.Source & InputSourceType.Gamepad) == InputSourceType.Gamepad || (e.Source & InputSourceType.Joystick) == InputSourceType.Joystick)
                && e.Action == MotionEventActions.Move) {
                GamePad.HandleMotionEvent(e);
            }
            if ((e.Source & InputSourceType.Mouse) == InputSourceType.Mouse
                || (e.Source & InputSourceType.ClassPointer) == InputSourceType.ClassPointer
                || (e.Source & InputSourceType.MouseRelative) == InputSourceType.MouseRelative) {
                Mouse.HandleMotionEvent(e);
            }
            return true;
        }

        public void EnableImmersiveMode() {
            if (Window != null) {
                switch (Build.VERSION.SdkInt) {
                    case >= (BuildVersionCodes)30:
                        IWindowInsetsController insetsController = Window.InsetsController;
                        if (insetsController != null) {
                            insetsController.Hide(WindowInsets.Type.SystemBars());
                            insetsController.SystemBarsBehavior = (int)WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
                        }
                        break;
#pragma warning disable CA1422
                    case > (BuildVersionCodes)19:
                        Window.DecorView.SystemUiFlags = SystemUiFlags.Fullscreen
                            | SystemUiFlags.HideNavigation
                            | SystemUiFlags.Immersive
                            | SystemUiFlags.ImmersiveSticky; break;
#pragma warning restore CA1422
                }
            }
        }

        public void GetGlEsVersion(out int major, out int minor) {
            try {
                int reqGlEsVersion = ((ActivityManager)GetSystemService(ActivityService))?.DeviceConfigurationInfo?.ReqGlEsVersion ?? 0x20000;
                major = reqGlEsVersion >> 16;
                minor = reqGlEsVersion & 0xFFFF;
            }
            catch {
                major = 2;
                minor = 0;
            }
        }

        public int GetScreenRefreshRate() => (int)Display.RefreshRate;

        public System.IO.Stream GetStreamFromUri(Uri uri, out string fileName) {
            System.IO.Stream stream = null;
            fileName = null;
            try {
                using (ICursor cursor = ContentResolver?.Query(uri, null, null, null, null)) {
                    if (cursor != null
                        && cursor.MoveToFirst()) {
                        int nameIndex = cursor.GetColumnIndex(IOpenableColumns.DisplayName);
                        if (nameIndex >= 0) {
                            fileName = cursor.GetString(nameIndex);
                        }
                    }
                }
                stream = ContentResolver?.OpenInputStream(uri);
            }
            catch {
                // ignored
            }
            if (string.IsNullOrEmpty(fileName)) {
                fileName = Path.GetFileName(uri.Path);
            }
            return stream;
        }

        public class ApplyWindowInsetsListener : Java.Lang.Object, IOnApplyWindowInsetsListener {
            public WindowInsetsCompat OnApplyWindowInsets(View v, WindowInsetsCompat insets) {
                IList<Rect> boundingRects = insets?.DisplayCutout?.BoundingRects;
                if (boundingRects == null
                    || boundingRects.Count == 0) {
                    return WindowInsetsCompat.Consumed;
                }
                bool hasWideNotch = false;
                if (boundingRects.Count >= 2) {
                    hasWideNotch = true;
                }
                else {
                    Rect rect = boundingRects[0];
                    if (Math.Max(rect.Width(), rect.Height()) > 200) {
                        hasWideNotch = true;
                    }
                }
                Insets cutoutInsets = insets.GetInsets(WindowInsetsCompat.Type.DisplayCutout());
                if (cutoutInsets != null) {
                    Engine.Window.DisplayCutoutInsetsChangedHandler(
                        new Vector4(cutoutInsets.Left, cutoutInsets.Top, cutoutInsets.Right, cutoutInsets.Bottom),
                        hasWideNotch
                    );
                }
                return WindowInsetsCompat.Consumed;
            }
        }
    }
}