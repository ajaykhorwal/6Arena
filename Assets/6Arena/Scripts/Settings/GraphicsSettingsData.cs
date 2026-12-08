using System;
using SixArena.Core;
using UnityEngine;

namespace SixArena.Settings
{
    public enum GraphicsQualityPreset
    {
        Low = 0,
        Medium = 1,
        High = 2,
        Ultra = 3
    }

    public enum AntiAliasingChoice
    {
        Off = 0,
        FXAA = 1,
        SMAA = 2,
        MSAA2x = 3,
        MSAA4x = 4
    }

    /// <summary>
    /// Serializable player graphics, audio, and input preferences persisted locally.
    /// </summary>
    [Serializable]
    public class PlayerUserSettings
    {
        // Graphics
        public GraphicsQualityPreset graphicsPreset = GraphicsQualityPreset.Medium;
        public int resolutionWidth = 1920;
        public int resolutionHeight = 1080;
        public bool fullscreen = true;
        public int textureQuality = 0; // 0 = Full Res, 1 = Half, 2 = Quarter
        public int shadowQuality = 1;  // 0 = Low, 1 = Medium, 2 = High, 3 = Ultra
        public AntiAliasingChoice antiAliasing = AntiAliasingChoice.SMAA;
        public int effectsQuality = 2;
        public float viewDistanceScale = 1.0f;
        public bool vSync = false;
        public int frameRateLimit = 144;

        // Controls
        public float mouseSensitivity = 1.0f;
        public float adsSensitivityMultiplier = 0.65f;
        public bool invertY = false;
        public string inputBindingsJson = string.Empty;

        // Audio
        public float masterVolume = 0.85f;
        public float musicVolume = 0.45f;
        public float sfxVolume = 0.9f;

        // Identity & Camera Preference
        public string playerName = "Operator";
        public int selectedCharacterIndex = 0;
        public WeaponId selectedPrimaryWeaponId = WeaponId.AssaultRifle;
        public WeaponId selectedSecondaryWeaponId = WeaponId.SMG;
        public bool defaultFirstPerson = false;

        // Multiplayer LAN Preferences
        public string lastServerIp = "127.0.0.1";
        public int lastServerPort = GameConstants.DefaultGamePort;
        public bool useWebSockets = true;

        /// <summary>
        /// Clamps settings values to safe runtime ranges after loading from disk.
        /// </summary>
        public void Validate()
        {
            resolutionWidth = Mathf.Max(640, resolutionWidth);
            resolutionHeight = Mathf.Max(480, resolutionHeight);
            textureQuality = Mathf.Clamp(textureQuality, 0, 2);
            shadowQuality = Mathf.Clamp(shadowQuality, 0, 3);
            effectsQuality = Mathf.Clamp(effectsQuality, 0, 3);
            viewDistanceScale = Mathf.Clamp(viewDistanceScale, 0.5f, 1.5f);
            frameRateLimit = frameRateLimit <= 0 ? 0 : Mathf.Clamp(frameRateLimit, 30, 360);

            mouseSensitivity = Mathf.Clamp(mouseSensitivity, 0.05f, 10f);
            adsSensitivityMultiplier = Mathf.Clamp(adsSensitivityMultiplier, 0.1f, 2f);

            masterVolume = Mathf.Clamp01(masterVolume);
            musicVolume = Mathf.Clamp01(musicVolume);
            sfxVolume = Mathf.Clamp01(sfxVolume);

            if (selectedPrimaryWeaponId != WeaponId.AssaultRifle && selectedPrimaryWeaponId != WeaponId.SniperRifle)
                selectedPrimaryWeaponId = WeaponId.AssaultRifle;
            if (selectedSecondaryWeaponId != WeaponId.SMG && selectedSecondaryWeaponId != WeaponId.Shotgun)
                selectedSecondaryWeaponId = WeaponId.SMG;

            if (string.IsNullOrWhiteSpace(playerName))
            {
                playerName = "Operator";
            }
            else if (playerName.Length > 20)
            {
                playerName = playerName.Substring(0, 20);
            }

            if (string.IsNullOrWhiteSpace(lastServerIp))
                lastServerIp = "127.0.0.1";
            else
                lastServerIp = lastServerIp.Trim();

            if (lastServerPort <= 0 || lastServerPort > 65535)
                lastServerPort = GameConstants.DefaultGamePort;
        }
    }
}
