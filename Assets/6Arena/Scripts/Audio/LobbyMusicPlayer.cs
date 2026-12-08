using SixArena.Core;
using SixArena.Settings;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SixArena.Audio
{
    public enum LobbyTrackPreset
    {
        CyberPulseAnthem = 0,
        TacticalBassDrop = 1,
        NeonHangarDrive = 2
    }

    /// <summary>
    /// Unstoppable looping Lobby soundtrack controller that persists across all MainMenu screens
    /// (Character Select, Armory, Squad Lobby, Profile, History, Settings), pauses cleanly in Battlefield,
    /// and resumes when returning to MainMenu.
    ///
    /// HOW TO CHANGE THE LOBBY SONG IN CODE:
    /// 1) Put any .mp3/.wav/.ogg at Assets/6Arena/Resources/Audio/LobbyTheme.* and update CustomResourceTrackPath below, OR
    /// 2) Change DefaultTrackPreset below between CyberPulseAnthem / TacticalBassDrop / NeonHangarDrive, OR
    /// 3) Call LobbyMusicPlayer.Instance.SetCustomClip(yourAudioClip) or SetBuiltInTrack(LobbyTrackPreset.TacticalBassDrop).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LobbyMusicPlayer : MonoBehaviour
    {
        // =========================================================================
        // EASY CODE CONFIGURATION — CHANGE WHAT PLAYS IN LOBBY RIGHT HERE:
        // =========================================================================
        public const string CustomResourceTrackPath = "Audio/LobbyTheme";
        public static LobbyTrackPreset DefaultTrackPreset = LobbyTrackPreset.CyberPulseAnthem;
        // =========================================================================

        [SerializeField] private AudioClip overrideLobbyClip;
        [SerializeField] private LobbyTrackPreset selectedPreset = LobbyTrackPreset.CyberPulseAnthem;

        private AudioSource musicSource;
        private AudioClip activeClip;
        private LobbyTrackPreset loadedPreset;
        private bool isLobbySceneActive = true;

        public static LobbyMusicPlayer Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureLobbyMusicExists()
        {
            if (Instance != null)
                return;

            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid() && active.name == GameConstants.SceneMainMenu)
            {
                var go = new GameObject("LobbyMusicPlayer_Runtime");
                go.AddComponent<LobbyMusicPlayer>();
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            selectedPreset = DefaultTrackPreset;
            musicSource = gameObject.AddComponent<AudioSource>();
            musicSource.loop = true;
            musicSource.playOnAwake = false;
            musicSource.spatialBlend = 0f;
            musicSource.priority = 32;
            musicSource.ignoreListenerPause = true;

            SceneManager.sceneLoaded += OnSceneLoaded;
            ResolveAndPlayTrack();
            EvaluateScenePlayback(SceneManager.GetActiveScene().name);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            if (musicSource == null)
                return;

            PlayerUserSettings s = PlayerProfileService.Settings;
            float targetVol = isLobbySceneActive ? Mathf.Clamp01(s.masterVolume * s.musicVolume) : 0f;
            musicSource.volume = targetVol;

            if (isLobbySceneActive && targetVol > 0.001f && !musicSource.isPlaying && activeClip != null)
                musicSource.Play();
        }

        public void SetCustomClip(AudioClip clip)
        {
            overrideLobbyClip = clip;
            ResolveAndPlayTrack();
        }

        public void SetBuiltInTrack(LobbyTrackPreset preset)
        {
            DefaultTrackPreset = preset;
            selectedPreset = preset;
            overrideLobbyClip = null;
            ResolveAndPlayTrack();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode _)
        {
            EvaluateScenePlayback(scene.name);
        }

        private void EvaluateScenePlayback(string sceneName)
        {
            isLobbySceneActive = sceneName == GameConstants.SceneMainMenu || sceneName == GameConstants.SceneLobby;
            if (musicSource == null)
                return;

            if (isLobbySceneActive)
            {
                if (activeClip == null)
                    ResolveAndPlayTrack();
                if (!musicSource.isPlaying && activeClip != null)
                    musicSource.Play();
            }
            else if (musicSource.isPlaying)
            {
                musicSource.Pause();
            }
        }

        private void ResolveAndPlayTrack()
        {
            AudioClip nextClip = overrideLobbyClip;
            if (nextClip == null && !string.IsNullOrEmpty(CustomResourceTrackPath))
                nextClip = Resources.Load<AudioClip>(CustomResourceTrackPath);

            if (nextClip == null)
            {
                if (activeClip != null && loadedPreset == selectedPreset)
                    return;
                nextClip = SynthesizeLobbyAnthem(selectedPreset);
                loadedPreset = selectedPreset;
            }

            activeClip = nextClip;
            musicSource.clip = activeClip;
            if (isLobbySceneActive && !musicSource.isPlaying)
                musicSource.Play();
        }

        private static AudioClip SynthesizeLobbyAnthem(LobbyTrackPreset preset)
        {
            const int sampleRate = 22050;
            float bpm = preset switch
            {
                LobbyTrackPreset.TacticalBassDrop => 128f,
                LobbyTrackPreset.NeonHangarDrive => 116f,
                _ => 122f
            };
            float beatSec = 60f / bpm;
            const int totalBeats = 16; // 4-bar seamless loop
            float duration = beatSec * totalBeats;
            int sampleCount = Mathf.RoundToInt(sampleRate * duration);
            float[] data = new float[sampleCount];

            // Minor cyber-battleground chord roots (Hz): Am -> F -> C -> G
            float[] bassRoots = preset switch
            {
                LobbyTrackPreset.TacticalBassDrop => new[] { 55.00f, 43.65f, 65.41f, 49.00f },
                LobbyTrackPreset.NeonHangarDrive => new[] { 65.41f, 58.27f, 49.00f, 55.00f },
                _ => new[] { 55.00f, 43.65f, 49.00f, 61.74f }
            };
            float[] leadOffsets = { 4f, 6f, 8f, 6f, 4f, 7f, 9f, 7f };

            uint rng = 0x51A9E123u;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                float beatPos = t / beatSec;
                int beatIdx = Mathf.FloorToInt(beatPos) % totalBeats;
                float beatFrac = beatPos - Mathf.Floor(beatPos);
                int barIdx = (beatIdx / 4) % 4;

                // Kick drum on every quarter beat
                float kickEnv = Mathf.Exp(-beatFrac * 14f);
                float kickFreq = 46f + 115f * Mathf.Exp(-beatFrac * 28f);
                float kick = Mathf.Sin(2f * Mathf.PI * kickFreq * beatFrac * beatSec) * kickEnv * 0.42f;

                // Snappy cyber clap/hat on offbeats & 2/4
                rng = rng * 1664525u + 1013904223u;
                float noise = ((rng >> 16) & 0xFFFF) / 32768f - 1f;
                float hatPhase = (beatPos * 2f) - Mathf.Floor(beatPos * 2f);
                float hat = noise * Mathf.Exp(-hatPhase * 26f) * 0.08f;
                float snare = (beatIdx % 2 == 1) ? noise * Mathf.Exp(-beatFrac * 16f) * 0.16f : 0f;

                // Driving 8th-note sub/saw bass
                float eighthFrac = (beatPos * 2f) - Mathf.Floor(beatPos * 2f);
                float bassHz = bassRoots[barIdx];
                float bassWave = Mathf.Sin(2f * Mathf.PI * bassHz * t) * 0.7f +
                                 Mathf.Sin(4f * Mathf.PI * bassHz * t) * 0.3f;
                float bassEnv = 0.35f + 0.65f * Mathf.Exp(-eighthFrac * 4.5f);
                float bass = bassWave * bassEnv * 0.28f;

                // Atmospheric pad + arp lead
                int stepIdx = Mathf.FloorToInt(beatPos * 2f) % leadOffsets.Length;
                float arpHz = bassRoots[barIdx] * leadOffsets[stepIdx];
                float arpEnv = Mathf.Exp(-eighthFrac * 6.5f);
                float arp = (Mathf.Sin(2f * Mathf.PI * arpHz * t) + 0.35f * Mathf.Sin(4f * Mathf.PI * arpHz * t)) * arpEnv * 0.14f;

                float padHz = bassRoots[barIdx] * 4f;
                float pad = (Mathf.Sin(2f * Mathf.PI * padHz * t) + Mathf.Sin(2f * Mathf.PI * (padHz * 1.5f) * t)) * 0.075f;

                // Smooth micro-fade at loop edges to avoid click
                float loopFade = 1f;
                if (i < 256) loopFade = i / 256f;
                else if (sampleCount - i < 256) loopFade = (sampleCount - i) / 256f;

                data[i] = Mathf.Clamp((kick + hat + snare + bass + arp + pad) * loopFade, -0.95f, 0.95f);
            }

            AudioClip clip = AudioClip.Create($"LobbyMusic_{preset}", sampleCount, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
