using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SixArena.Settings
{
    [Serializable]
    public sealed class MatchHistoryEntry
    {
        public string timestampUtc;
        public string mapName;
        public int placement;
        public int totalPlayers;
        public int kills;
        public float damageDealt;
        public float survivalSeconds;
    }

    [Serializable]
    public sealed class MatchHistoryContainer
    {
        public List<MatchHistoryEntry> entries = new List<MatchHistoryEntry>();
    }

    /// <summary>
    /// Persists player settings, character selection, and match history in Application.persistentDataPath.
    /// Never stores sensitive credentials.
    /// </summary>
    public static class PlayerProfileService
    {
        private const string SettingsFileName = "sixarena_settings.json";
        private const string HistoryFileName = "sixarena_match_history.json";

        private static PlayerUserSettings cachedSettings;
        private static MatchHistoryContainer cachedHistory;

        public static PlayerUserSettings Settings => cachedSettings ??= LoadSettings();
        public static IReadOnlyList<MatchHistoryEntry> MatchHistory => (cachedHistory ??= LoadHistory()).entries;

        public static PlayerUserSettings LoadSettings()
        {
            string path = Path.Combine(Application.persistentDataPath, SettingsFileName);
            if (File.Exists(path))
            {
                try
                {
                    string json = File.ReadAllText(path);
                    PlayerUserSettings loaded = JsonUtility.FromJson<PlayerUserSettings>(json);
                    if (loaded != null)
                    {
                        loaded.Validate();
                        cachedSettings = loaded;
                        return cachedSettings;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[6Arena] Failed to read settings file, using defaults: {ex.Message}");
                }
            }

            cachedSettings = new PlayerUserSettings();
            cachedSettings.Validate();
            return cachedSettings;
        }

        public static void SaveSettings(PlayerUserSettings settings)
        {
            if (settings == null)
                return;

            settings.Validate();
            cachedSettings = settings;
            ApplyRuntimeSettings(settings);

            string path = Path.Combine(Application.persistentDataPath, SettingsFileName);
            File.WriteAllText(path, JsonUtility.ToJson(settings, true));
        }

        public static void ApplyRuntimeSettings(PlayerUserSettings settings)
        {
            if (settings == null)
                return;

            QualitySettings.SetQualityLevel((int)settings.graphicsPreset, true);
            Screen.SetResolution(
                settings.resolutionWidth,
                settings.resolutionHeight,
                settings.fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
            QualitySettings.vSyncCount = settings.vSync ? 1 : 0;
            Application.targetFrameRate = settings.frameRateLimit <= 0 ? -1 : settings.frameRateLimit;
            AudioListener.volume = settings.masterVolume;
        }

        public static void RecordMatch(MatchHistoryEntry entry)
        {
            if (entry == null)
                return;

            cachedHistory ??= LoadHistory();
            cachedHistory.entries.Insert(0, entry);
            if (cachedHistory.entries.Count > 25)
                cachedHistory.entries.RemoveRange(25, cachedHistory.entries.Count - 25);

            string path = Path.Combine(Application.persistentDataPath, HistoryFileName);
            File.WriteAllText(path, JsonUtility.ToJson(cachedHistory, true));
        }

        private static MatchHistoryContainer LoadHistory()
        {
            string path = Path.Combine(Application.persistentDataPath, HistoryFileName);
            if (File.Exists(path))
            {
                try
                {
                    string json = File.ReadAllText(path);
                    MatchHistoryContainer container = JsonUtility.FromJson<MatchHistoryContainer>(json);
                    if (container != null && container.entries != null)
                        return container;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[6Arena] Failed to load match history: {ex.Message}");
                }
            }

            return new MatchHistoryContainer();
        }
    }
}
