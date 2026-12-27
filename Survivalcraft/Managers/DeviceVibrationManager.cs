using Engine;

namespace Game {
    public static class DeviceVibrationManager {
        /// <summary>设备是否具备震动马达。</summary>
        public static bool HasVibrator {
            get {
#if ANDROID
                return Engine.Window.Activity.HasVibrator;
#else
                return false;
#endif
            }
        }

        /// <summary>波形震动是否支持连续振幅控制（Android 8+ 且硬件支持）。</summary>
        public static bool HasAmplitudeControl {
            get {
#if ANDROID
                return Engine.Window.Activity.HasAmplitudeControl;
#else
                return false;
#endif
            }
        }

        /// <summary>是否支持频率控制包络（Android 16+ 且硬件支持）。</summary>
        public static bool HasFrequencyControl {
            get {
#if ANDROID
                return Engine.Window.Activity.HasFrequencyControl;
#else
                return false;
#endif
            }
        }

        /// <summary>按系统默认振幅震动指定时长。</summary>
        public static void Vibrate(long ms) {
#if ANDROID
            Engine.Window.Activity.Vibrate(ms);
#endif
        }

        /// <summary>单段带振幅震动（振幅 0..1）。</summary>
        public static void Vibrate(long ms, float amplitude) {
#if ANDROID
            Engine.Window.Activity.Vibrate(ms, amplitude);
#endif
        }

        /// <summary>播放语义化预设震动效果，强度 1。</summary>
        public static void Vibrate(HapticEffect effect) {
#if ANDROID
            Engine.Window.Activity.Vibrate(effect);
#endif
        }

        /// <summary>播放语义化预设震动效果并缩放强度（0..1；低版本系统上仅 primitive/waveform 层真生效）。</summary>
        public static void Vibrate(HapticEffect effect, float scale) {
#if ANDROID
            Engine.Window.Activity.Vibrate(effect, scale);
#endif
        }

        /// <summary>按片段序列播放台阶波形（时长/振幅离散台阶），repeat 为循环起始段索引（-1 不循环）。</summary>
        public static void Vibrate(HapticSegment[] segments, int repeat = -1) {
#if ANDROID
            Engine.Window.Activity.Vibrate(segments, repeat);
#endif
        }

        /// <summary>按控制点序列播放 PWLE 平滑包络（频率 Hz 真生效，须在设备支持范围），无频控时降级台阶波形。</summary>
        public static void VibrateEnvelope(HapticSegment[] controlPoints) {
#if ANDROID
            Engine.Window.Activity.VibrateEnvelope(controlPoints);
#endif
        }

        /// <summary>播放 UI 触觉反馈，自动尊重系统"触摸振动"开关。</summary>
        public static void PerformHapticFeedback(HapticFeedbackKind kind) {
#if ANDROID
            Engine.Window.Activity.PerformHapticFeedback(kind);
#endif
        }

        /// <summary>停止当前震动（循环波形不会自停，需显式取消）。</summary>
        public static void Cancel() {
#if ANDROID
            Engine.Window.Activity.Cancel();
#endif
        }

        /// <summary>指定预设效果是否被硬件 primitive 支持（Android 11+）。</summary>
        public static bool IsPrimitiveSupported(HapticEffect effect) {
#if ANDROID
            return Engine.Window.Activity.IsPrimitiveSupported(effect);
#else
            return false;
#endif
        }
    }
}