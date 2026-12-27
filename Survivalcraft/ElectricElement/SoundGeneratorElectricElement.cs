using Engine;

namespace Game {
    public class SoundGeneratorElectricElement : RotateableElectricElement {
        public SubsystemNoise m_subsystemNoise;

        public SubsystemParticles m_subsystemParticles;

        public SoundParticleSystem m_particleSystem;

        public Random m_random = new();

        public int m_lastToneInput;

        public double m_playAllowedTime;

        public const float MinNoteInterval = 0.08f;

        readonly SubsystemNetworkEvents m_networkEvents;

        static readonly string[] DefaultTones = [
            "",
            "Bell",
            "Organ",
            "Ping",
            "String",
            "Trumpet",
            "Voice",
            "Piano",
            "PianoLong",
            "Drums",
            "Bass",
            "",
            "",
            "",
            "",
            "Piano"
        ];

        static readonly int[] DefaultMaxOctaves = [
            0,
            6,
            5,
            6,
            6,
            6,
            6,
            6,
            6,
            0,
            6,
            0,
            0,
            0,
            0,
            6
        ];

        static readonly string[] DefaultDrums = [
            "Snare",
            "BassDrum",
            "ClosedHiHat",
            "PedalHiHat",
            "OpenHiHat",
            "LowTom",
            "HighTom",
            "CrashCymbal",
            "RideCymbal",
            "HandClap"
        ];

        public string[] m_tones = [.. DefaultTones];

        public int[] m_maxOctaves = [.. DefaultMaxOctaves];

        public string[] m_drums = [.. DefaultDrums];

        public SoundGeneratorElectricElement(SubsystemElectricity subsystemElectricity, CellFace cellFace) : base(subsystemElectricity, cellFace) {
            m_subsystemNoise = subsystemElectricity.Project.FindSubsystem<SubsystemNoise>(true);
            m_subsystemParticles = subsystemElectricity.Project.FindSubsystem<SubsystemParticles>(true);
            m_networkEvents = subsystemElectricity.Project.FindSubsystem<SubsystemNetworkEvents>(false);
            m_particleSystem = CreateParticleSystem(subsystemElectricity.SubsystemTerrain, cellFace);
        }

        public override bool Simulate() {
            int pitch = 0;
            int volume = 15;
            int octave = 2;
            int tone = 0;
            int rotation = Rotation;
            foreach (ElectricConnection connection in Connections) {
                if (connection.ConnectorType != ElectricConnectorType.Output
                    && connection.NeighborConnectorType != 0) {
                    ElectricConnectorDirection? connectorDirection = SubsystemElectricity.GetConnectorDirection(
                        CellFaces[0].Face,
                        rotation,
                        connection.ConnectorFace
                    );
                    if (connectorDirection.HasValue) {
                        if (connectorDirection.Value == ElectricConnectorDirection.In
                            || connectorDirection.Value == ElectricConnectorDirection.Bottom) {
                            tone = (int)MathF.Round(15f * connection.NeighborElectricElement.GetOutputVoltage(connection.NeighborConnectorFace));
                        }
                        else if (connectorDirection.Value == ElectricConnectorDirection.Left) {
                            pitch = (int)MathF.Round(15f * connection.NeighborElectricElement.GetOutputVoltage(connection.NeighborConnectorFace));
                        }
                        else if (connectorDirection.Value == ElectricConnectorDirection.Right) {
                            octave = (int)MathF.Round(15f * connection.NeighborElectricElement.GetOutputVoltage(connection.NeighborConnectorFace));
                        }
                        else if (connectorDirection.Value == ElectricConnectorDirection.Top) {
                            volume = (int)MathF.Round(15f * connection.NeighborElectricElement.GetOutputVoltage(connection.NeighborConnectorFace));
                        }
                    }
                }
            }
            if (m_lastToneInput == 0
                && tone != 0
                && pitch != 15
                && SubsystemElectricity.SubsystemTime.GameTime >= m_playAllowedTime) {
                m_playAllowedTime = SubsystemElectricity.SubsystemTime.GameTime + MinNoteInterval;
                CellFace face = CellFaces[0];
                bool played;
                // The remote effect reproduces both the sound and the particle, so neither is captured separately.
                using (m_networkEvents?.LocalOnly()) {
                    played = PlayNoteSound(
                        SubsystemElectricity.SubsystemAudio, face, tone, pitch, octave, volume, 0f,
                        m_tones, m_maxOctaves, m_drums
                    );
                }
                if (played) {
                    Vector3 position = new(face.Point);
                    float loudness = volume < 8 ? 0.25f : 0.5f;
                    float range = MathUtils.Lerp(2f, 20f, volume / 15f);
                    m_subsystemNoise.MakeNoise(position, loudness, range);
                    using (m_networkEvents?.LocalOnly()) {
                        AddNoteParticle(m_subsystemParticles, m_particleSystem, pitch, volume, m_random);
                    }
                    if (m_networkEvents?.IsCapturing == true) {
                        m_networkEvents.Send(CreateNoteEvent(face, tone, pitch, octave, volume), position, GetNoteRange(volume));
                    }
                }
            }
            m_lastToneInput = tone;
            return false;
        }

        public static EffectEvent CreateNoteEvent(CellFace face, int tone, int pitch, int octave, int volume) => new() {
            Type = EffectType.SoundGeneratorNote,
            CellFace = face,
            Tone = (byte)tone,
            NotePitch = (byte)pitch,
            Octave = (byte)octave,
            NoteVolume = (byte)volume
        };

        public static SoundParticleSystem CreateParticleSystem(SubsystemTerrain subsystemTerrain, CellFace cellFace) {
            Vector3 direction = CellFace.FaceToVector3(cellFace.Face);
            Vector3 position = new Vector3(cellFace.Point) + new Vector3(0.5f) - 0.2f * direction;
            return new SoundParticleSystem(subsystemTerrain, position, direction);
        }

        public static bool PlayNote(
            SubsystemAudio audio, SubsystemParticles particles, SoundParticleSystem system, CellFace face,
            int tone, int pitch, int octave, int volume, Random random, float delay
        ) {
            if (!PlayNoteSound(audio, face, tone, pitch, octave, volume, delay)) {
                return false;
            }
            AddNoteParticle(particles, system, pitch, volume, random);
            return true;
        }

        public static bool PlayNoteSound(
            SubsystemAudio subsystemAudio, CellFace face, int toneInput, int pitchInput, int octaveInput, int volumeInput, float delay
        ) => PlayNoteSound(
            subsystemAudio, face, toneInput, pitchInput, octaveInput, volumeInput, delay,
            DefaultTones, DefaultMaxOctaves, DefaultDrums
        );

        static bool PlayNoteSound(
            SubsystemAudio subsystemAudio, CellFace face, int toneInput, int pitchInput, int octaveInput, int volumeInput, float delay,
            string[] tones, int[] maxOctaves, string[] drums
        ) {
            if ((uint)toneInput >= tones.Length || string.IsNullOrEmpty(tones[toneInput])) {
                return false;
            }
            string tone = tones[toneInput];
            string name;
            float ratio;
            if (tone == "Drums") {
                if ((uint)pitchInput >= drums.Length) {
                    return false;
                }
                ratio = 1f;
                name = $"Audio/SoundGenerator/Drums{drums[pitchInput]}";
            }
            else {
                float frequency = 130.8125f * MathF.Pow(1.05946314f, pitchInput + 12 * octaveInput);
                int octave = 0;
                ratio = 0f;
                for (int i = 4; i <= maxOctaves[toneInput]; i++) {
                    float candidate = frequency / (523.25f * MathF.Pow(2f, i - 5));
                    if (octave == 0 || (candidate >= 0.5f && candidate < ratio)) {
                        octave = i;
                        ratio = candidate;
                    }
                }
                if (ratio == 0f) {
                    return false;
                }
                name = $"Audio/SoundGenerator/{tone}C{octave}";
            }
            Vector3 position = new(face.Point);
            float volume = volumeInput / 15f;
            float pitch = Math.Clamp(MathF.Log(ratio) / MathF.Log(2f), -1f, 1f);
            float minDistance = 0.5f + 5f * volumeInput / 15f;
            if (delay > 0f) {
                subsystemAudio.PlaySound(name, volume, pitch, position, minDistance, delay + subsystemAudio.CalculateDelay(position));
            }
            else {
                subsystemAudio.PlaySound(name, volume, pitch, position, minDistance, autoDelay: true);
            }
            return true;
        }

        public static void AddNoteParticle(
            SubsystemParticles subsystemParticles, SoundParticleSystem particleSystem, int pitchInput, int volumeInput, Random random
        ) {
            if (particleSystem.SubsystemParticles == null) {
                subsystemParticles.AddParticleSystem(particleSystem);
            }
            Vector3 hsv = new(22.5f * pitchInput + random.Float(0f, 22f), 0.5f + volumeInput / 30f, 1f);
            particleSystem.AddNote(new Color(Color.HsvToRgb(hsv)));
        }

        public static int GetMountingFace(int value) => (Terrain.ExtractData(value) >> 2) & 7;

        public static float GetNoteRange(int volumeInput) => EffectRanges.Audible(volumeInput / 15f, 0.5f + 5f * volumeInput / 15f);
    }
}
