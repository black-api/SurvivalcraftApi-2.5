namespace Engine
{
    /// <summary>
    /// 语义化预设震动效果（Android 侧按设备能力降级：primitive → predefined → waveform → on/off pattern）。
    /// Spin/LowTick/Thud 无 predefined 硬件效果时退化为近似 waveform。
    /// </summary>
    public enum HapticEffect
    {
        /// <summary>短促点击感。</summary>
        Click,
        /// <summary>细密嘀嗒感。</summary>
        Tick,
        /// <summary>双击连震。</summary>
        DoubleClick,
        /// <summary>厚重敲击感。</summary>
        HeavyClick,
        /// <summary>低沉闷响（低频感、带拖尾）。</summary>
        Thud,
        /// <summary>旋转扫动感（渐强渐弱）。</summary>
        Spin,
        /// <summary>低频轻嘀嗒。</summary>
        LowTick
    }

    /// <summary>
    /// UI 触觉反馈类别（Android 上经 DecorView.PerformHapticFeedback 播放，
    /// 自动尊重系统"触摸振动"开关；语义对应 HapticFeedbackConstants，新常量在低版本系统上退化为最近似老常量）。
    /// </summary>
    public enum HapticFeedbackKind
    {
        /// <summary>虚拟按键按下。</summary>
        VirtualKey,
        /// <summary>长按。</summary>
        LongPress,
        /// <summary>时钟嘀嗒。</summary>
        ClockTick,
        /// <summary>上下文点击（API 23+）。</summary>
        ContextClick,
        /// <summary>键盘轻敲。</summary>
        KeyboardTap,
        /// <summary>虚拟按键抬起（API 27+，低版本退化为 VirtualKey）。</summary>
        VirtualKeyRelease,
        /// <summary>键盘按下（API 27+，低版本退化为 KeyboardTap）。</summary>
        KeyboardPress,
        /// <summary>键盘抬起（API 27+，低版本退化为 KeyboardTap）。</summary>
        KeyboardRelease,
        /// <summary>确认手势（API 30+，低版本退化为 VirtualKey）。</summary>
        Confirm,
        /// <summary>拒绝手势（API 30+，低版本退化为 LongPress）。</summary>
        Reject,
        /// <summary>手势开始（API 30+，低版本退化为 ClockTick）。</summary>
        GestureStart,
        /// <summary>手势结束（API 30+，低版本退化为 ClockTick）。</summary>
        GestureEnd,
        /// <summary>开关拨到开（API 33+，低版本退化为 ClockTick）。</summary>
        ToggleOn,
        /// <summary>开关拨到关（API 33+，低版本退化为 ClockTick）。</summary>
        ToggleOff
    }

    /// <summary>
    /// 震动片段。两种语义：<see cref="HapticEffect"/> 波形模式下为离散台阶（时长/幅度/频率三轴中频率被忽略）；
    /// 包络模式（Android 上 PWLE）下为控制点，段间平滑过渡且频率（Hz）真生效。
    /// </summary>
    public struct HapticSegment
    {
        /// <summary>片段时长（毫秒）。波形模式下 0 值段会被钳为 1ms（Android 波形不允许 0 时长）。</summary>
        public float DurationMs;

        /// <summary>振幅，0..1；0 表示停顿。仅 Android 8+（带幅度控制硬件）真生效，否则二值化为 on/off。</summary>
        public float Amplitude;

        /// <summary>目标频率（Hz）。&lt;=0 表示不指定（包络模式下使用默认频率）；仅频控硬件（Android 11+ 部分、Android 16+ PWLE）生效。</summary>
        public float FrequencyHz;

        public HapticSegment(float durationMs, float amplitude, float frequencyHz = 0f)
        {
            DurationMs = durationMs;
            Amplitude = amplitude;
            FrequencyHz = frequencyHz;
        }
    }
}
