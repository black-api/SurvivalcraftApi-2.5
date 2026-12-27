using Engine.Media;
#if BROWSER
using SourceInteger = Engine.Browser.AL.SourceInteger;
using SourceBoolean = Engine.Browser.AL.SourceBoolean;
using SourceVector3 = Engine.Browser.AL.SourceVector3;
#else
using Silk.NET.OpenAL;
#endif

namespace Engine.Audio {
    public class Sound : BaseSound {
        public SoundBuffer m_soundBuffer;

        public SoundBuffer SoundBuffer => m_soundBuffer;

        public override void Dispose() {
            base.Dispose();
            if (m_soundBuffer != null) {
                m_soundBuffer.UseCount -= 1;
                m_soundBuffer = null;
            }
        }

        internal void Initialize(SoundBuffer soundBuffer) {
            ArgumentNullException.ThrowIfNull(soundBuffer);
            m_soundBuffer = soundBuffer;
            m_soundBuffer.UseCount += 1;
        }

        public Sound(SoundBuffer soundBuffer,
            float volume = 1f,
            float pitch = 1f,
            float pan = 0f,
            bool isLooped = false,
            bool disposeOnStop = false) {
            ArgumentNullException.ThrowIfNull(soundBuffer);
            if (m_source != 0) {
                Mixer.AL.SetSourceProperty((uint)m_source, SourceInteger.Buffer, soundBuffer.m_buffer);
                Mixer.CheckALError();
            }
            Initialize(soundBuffer);
            ChannelsCount = soundBuffer.ChannelsCount;
            SamplingFrequency = soundBuffer.SamplingFrequency;
            Volume = volume;
            Pitch = pitch;
            Pan = pan;
            IsLooped = isLooped;
            DisposeOnStop = disposeOnStop;
            if (m_source != 0) {
                Mixer.m_soundsToStopPoll.Add(this);
            }
        }

        // ReSharper disable once UnusedParameter.Local
        public Sound(StreamingSource streamingSource,
            SoundBuffer soundBuffer,
            float volume = 1f,
            float pitch = 1f,
            float pan = 0f,
            bool isLooped = false,
            bool disposeOnStop = false) : this(soundBuffer, volume, pitch, pan, isLooped, disposeOnStop) { }

        /// <summary>
        ///     在指定位置播放音频
        /// </summary>
        /// <param name="direction">相对于玩家的相对位置</param>
        internal override void InternalPlay(Vector3 direction) {
            if (m_source != 0) {
                uint source = (uint)m_source;
                Mixer.AL.SetSourceProperty(source, SourceVector3.Position, direction.X, direction.Y, direction.Z);
                Mixer.AL.SetSourceProperty(source, SourceBoolean.Looping, m_isLooped);
                Mixer.AL.SourcePlay(source);
                Mixer.CheckALError();
            }
            else if (m_disposeOnStop) {
                // 无音频设备时不会收到播放结束信号，及时释放一次性音效的缓冲引用。
                Dispose();
            }
        }

        internal override void InternalPause() {
            if (m_source != 0) {
                Mixer.AL.SourcePause((uint)m_source);
                Mixer.CheckALError();
            }
        }

        internal override void InternalStop() {
            if (m_source != 0) {
                Mixer.AL.SourceRewind((uint)m_source);
                Mixer.CheckALError();
            }
        }

        internal override void InternalDispose() {
            base.InternalDispose();
            Mixer.m_soundsToStopPoll.Remove(this);
        }
    }
}
