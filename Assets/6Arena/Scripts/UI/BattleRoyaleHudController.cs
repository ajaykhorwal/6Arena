using System.Collections.Generic;
using SixArena.Combat;
using SixArena.Core;
using SixArena.Multiplayer;
using SixArena.Player;
using SixArena.Settings;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace SixArena.UI
{
    /// <summary>
    /// Unified Battleground HUD for both FPS and TPS perspectives: health, armor, weapon/ammo,
    /// hit markers, kill feed, alive count, compass, minimap, interaction prompt, inventory, and settings.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleRoyaleHudController : MonoBehaviour
    {
        [Header("Optional uGUI Bindings")]
        [SerializeField] private Text healthText;
        [SerializeField] private Text armorText;
        [SerializeField] private Text ammoText;
        [SerializeField] private Text weaponText;
        [SerializeField] private Text alivePlayersText;
        [SerializeField] private Text killsText;
        [SerializeField] private Text zoneTimerText;
        [SerializeField] private Text compassText;
        [SerializeField] private Text killFeedText;
        [SerializeField] private GameObject matchResultPanel;
        [SerializeField] private Text matchResultText;
        [SerializeField] private bool drawFallbackHud = true;

        private readonly Queue<string> killFeedLines = new Queue<string>();
        private CharacterHealth localHealth;
        private WeaponController localWeapon;
        private ThirdPersonCameraController localCamera;
        private PlayerNetworkController localNet;
        private PlayerInventoryController localInventory;
        private PlayerInteractionController localInteraction;
        private LocalCharacterDriver localDriver;

        private float hitMarkerTimer;
        private bool hitMarkerHeadshot;
        private bool hitMarkerKilled;
        private bool matchEndedVisible;
        private bool showInventory;
        private bool showPauseSettings;
        private string matchSummaryBanner = string.Empty;
        private Texture2D scopeVignetteTexture;

        private void OnEnable()
        {
            PlayerNetworkController.LocalHitMarkerConfirmed += OnLocalHitMarker;
            if (MatchManager.Instance != null)
            {
                MatchManager.Instance.KillFeedReceived += OnKillFeedLine;
                MatchManager.Instance.LocalMatchEnded += OnLocalMatchEnded;
            }
        }

        private void OnDisable()
        {
            PlayerNetworkController.LocalHitMarkerConfirmed -= OnLocalHitMarker;
            if (MatchManager.Instance != null)
            {
                MatchManager.Instance.KillFeedReceived -= OnKillFeedLine;
                MatchManager.Instance.LocalMatchEnded -= OnLocalMatchEnded;
            }
            if (localDriver != null)
            {
                localDriver.InventoryToggleRequested -= ToggleInventory;
                localDriver.PauseToggleRequested -= TogglePauseSettings;
            }
        }

        private void Update()
        {
            ResolveLocalPlayer();
            if (hitMarkerTimer > 0f)
                hitMarkerTimer = Mathf.Max(0f, hitMarkerTimer - Time.deltaTime);

            UpdateBoundTexts();
        }

        private void ToggleInventory()
        {
            showInventory = !showInventory;
            if (showInventory) showPauseSettings = false;
        }

        private void TogglePauseSettings()
        {
            showPauseSettings = !showPauseSettings;
            if (showPauseSettings) showInventory = false;
        }

        private void ResolveLocalPlayer()
        {
            if (localHealth != null && localHealth.gameObject.activeInHierarchy)
                return;

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClient != null && NetworkManager.Singleton.LocalClient.PlayerObject != null)
            {
                BindToPlayer(NetworkManager.Singleton.LocalClient.PlayerObject.gameObject);
                return;
            }

            LocalCharacterDriver driver = FindFirstObjectByType<LocalCharacterDriver>();
            if (driver != null)
                BindToPlayer(driver.gameObject);
        }

        private void BindToPlayer(GameObject playerGo)
        {
            localHealth = playerGo.GetComponent<CharacterHealth>();
            localWeapon = playerGo.GetComponent<WeaponController>();
            localCamera = playerGo.GetComponent<ThirdPersonCameraController>();
            localNet = playerGo.GetComponent<PlayerNetworkController>();
            localInventory = playerGo.GetComponent<PlayerInventoryController>();
            localInteraction = playerGo.GetComponent<PlayerInteractionController>();
            localDriver = playerGo.GetComponent<LocalCharacterDriver>();

            if (localWeapon != null)
                localWeapon.HitConfirmed += OnLocalHitMarker;
            if (localDriver != null)
            {
                localDriver.InventoryToggleRequested += ToggleInventory;
                localDriver.PauseToggleRequested += TogglePauseSettings;
            }
        }

        private void OnLocalHitMarker(HitZone zone, float damage, bool killed)
        {
            hitMarkerTimer = killed ? 0.35f : 0.2f;
            hitMarkerHeadshot = zone == HitZone.Head;
            hitMarkerKilled = killed;
        }

        private void OnKillFeedLine(string line)
        {
            killFeedLines.Enqueue(line);
            while (killFeedLines.Count > 5)
                killFeedLines.Dequeue();

            if (killFeedText != null)
                killFeedText.text = string.Join("\n", killFeedLines);
        }

        private void OnLocalMatchEnded(ulong winnerClientId, int placement, int totalPlayers, float survivalSeconds)
        {
            matchEndedVisible = true;
            int kills = localNet != null ? localNet.NetKills.Value : 0;
            matchSummaryBanner = placement == 1
                ? $"VICTORY ROYALE (#1/{totalPlayers})\nKills: {kills} | Survived: {survivalSeconds:0}s"
                : $"ELIMINATED (#{placement}/{totalPlayers})\nKills: {kills} | Survived: {survivalSeconds:0}s";

            if (matchResultPanel != null)
                matchResultPanel.SetActive(true);
            if (matchResultText != null)
                matchResultText.text = matchSummaryBanner;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void UpdateBoundTexts()
        {
            if (healthText != null && localHealth != null)
                healthText.text = $"HP {localHealth.CurrentHealth:0}/{localHealth.MaximumHealth:0}";
            if (armorText != null && localHealth != null)
                armorText.text = $"ARMOR {localHealth.CurrentArmor:0}/{localHealth.MaximumArmor:0}";
            if (ammoText != null && localWeapon != null)
                ammoText.text = $"{localWeapon.MagazineAmmo} / {localWeapon.ReserveAmmo}";
            if (weaponText != null && localWeapon != null)
                weaponText.text = localWeapon.ActiveStats != null ? localWeapon.ActiveStats.displayName : "Weapon";

            if (alivePlayersText != null && MatchManager.Instance != null)
                alivePlayersText.text = $"ALIVE {MatchManager.Instance.NetAlivePlayers.Value}";
            if (killsText != null && localNet != null)
                killsText.text = $"KILLS {localNet.NetKills.Value}";

            if (zoneTimerText != null && ZoneManager.Instance != null)
            {
                string state = ZoneManager.Instance.NetIsShrinking.Value ? "SHRINKING" : "SAFE";
                zoneTimerText.text = $"ZONE {ZoneManager.Instance.NetPhaseIndex.Value + 1} [{state}] {ZoneManager.Instance.NetPhaseTimer.Value:0}s";
            }

            if (compassText != null && localCamera != null)
                compassText.text = FormatCompass(localCamera.Yaw);
        }

        private void OnGUI()
        {
            if (!drawFallbackHud)
                return;

            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;
            float scopeBlend = localWeapon != null ? localWeapon.ScopeBlend : 0f;

            if (scopeBlend > 0.08f)
                DrawSniperScopeOverlay(cx, cy, scopeBlend);

            if (scopeBlend < 0.65f)
            {
                float size = localWeapon != null && localWeapon.IsAiming ? 5f : 9f;
                GUI.color = localWeapon != null && localWeapon.IsUnarmed ? new Color(1f, 1f, 1f, 0.45f) : Color.white;
                GUI.DrawTexture(new Rect(cx - size, cy - 1f, size * 2f, 2f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(cx - 1f, cy - size, 2f, size * 2f), Texture2D.whiteTexture);
            }

            if (hitMarkerTimer > 0f)
            {
                GUI.color = hitMarkerKilled ? Color.red : (hitMarkerHeadshot ? new Color(1f, 0.78f, 0.1f) : Color.white);
                GUI.DrawTexture(new Rect(cx - 12f, cy - 12f, 6f, 2f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(cx + 6f, cy - 12f, 6f, 2f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(cx - 12f, cy + 10f, 6f, 2f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(cx + 6f, cy + 10f, 6f, 2f), Texture2D.whiteTexture);
            }

            GUI.color = Color.white;
            if (localCamera != null)
            {
                string modeLabel = localCamera.IsFirstPerson ? "FPS [C]" : "TPS [C]";
                GUI.Label(new Rect(20f, 20f, 220f, 24f), $"{modeLabel} | {FormatCompass(localCamera.Yaw)}");
            }

            if (localWeapon != null)
            {
                if (localWeapon.IsReloading)
                {
                    DrawActionProgressBar(cx, cy + 68f, localWeapon.ReloadProgress, $"RELOADING {(localWeapon.ActiveStats != null ? localWeapon.ActiveStats.displayName : "WEAPON")}...");
                }
                else if (localWeapon.IsSwitchingWeapon)
                {
                    string actionLabel = localWeapon.IsUnarmed ? "HOLSTERING WEAPONS..." : $"EQUIPPING {(localWeapon.ActiveStats != null ? localWeapon.ActiveStats.displayName : "WEAPON")}...";
                    DrawActionProgressBar(cx, cy + 68f, localWeapon.SwitchProgress, actionLabel);
                }

                DrawLoadoutStatusPanel();
            }

            if (localInteraction != null && !string.IsNullOrEmpty(localInteraction.CurrentPrompt))
                GUI.Box(new Rect(cx - 110f, cy + 45f, 220f, 28f), localInteraction.CurrentPrompt);

            if (ZoneManager.Instance != null && localHealth != null && !ZoneManager.Instance.IsPositionInSafeZone(localHealth.transform.position))
            {
                GUI.color = new Color(0.35f, 0.7f, 1f);
                GUI.Label(new Rect(cx - 110f, 54f, 220f, 28f), "OUTSIDE SAFE ZONE!");
                GUI.color = Color.white;
            }

            if (localHealth != null && localHealth.IsDead)
                GUI.Label(new Rect(cx - 140f, Screen.height - 95f, 280f, 28f), "SPECTATING — Click / Space to cycle players");

            if (showInventory && localInventory != null)
                DrawInventoryOverlay(cx, cy);

            if (showPauseSettings)
                DrawSettingsOverlay(cx, cy);

            if (matchEndedVisible)
            {
                GUI.Box(new Rect(cx - 180f, cy - 60f, 360f, 130f), matchSummaryBanner);
                if (GUI.Button(new Rect(cx - 80f, cy + 25f, 160f, 32f), "Return to Lobby"))
                    GameManager.Instance?.ReturnToLobby();
            }
        }

        private void DrawInventoryOverlay(float cx, float cy)
        {
            GUI.Box(new Rect(cx - 210f, cy - 160f, 420f, 320f), "BACKPACK INVENTORY [I]");
            if (GUI.Button(new Rect(cx + 95f, cy - 132f, 100f, 24f), "Sort"))
                localInventory.SortInventory();

            float y = cy - 95f;
            for (int i = 0; i < localInventory.Items.Count; i++)
            {
                InventorySlotEntry entry = localInventory.Items[i];
                if (entry?.item == null) continue;
                GUI.Label(new Rect(cx - 190f, y, 270f, 24f), $"[{entry.item.rarity}] {entry.item.displayName} x{entry.quantity}");
                if (GUI.Button(new Rect(cx + 95f, y, 90f, 22f), "Drop"))
                    localInventory.RequestDropItemRpc(i);
                y += 28f;
            }
        }

        private void DrawSettingsOverlay(float cx, float cy)
        {
            PlayerUserSettings s = PlayerProfileService.Settings;
            GUI.Box(new Rect(cx - 180f, cy - 150f, 360f, 300f), "SETTINGS [ESC]");

            GUI.Label(new Rect(cx - 155f, cy - 110f, 140f, 24f), $"Mouse Sens: {s.mouseSensitivity:F2}");
            s.mouseSensitivity = GUI.HorizontalSlider(new Rect(cx - 10f, cy - 104f, 150f, 20f), s.mouseSensitivity, 0.2f, 4.0f);

            GUI.Label(new Rect(cx - 155f, cy - 75f, 140f, 24f), $"Volume: {s.masterVolume:F2}");
            s.masterVolume = GUI.HorizontalSlider(new Rect(cx - 10f, cy - 69f, 150f, 20f), s.masterVolume, 0f, 1f);

            if (GUI.Button(new Rect(cx - 155f, cy - 35f, 310f, 28f), $"Toggle Default View: {(s.defaultFirstPerson ? "FPS" : "TPS")}"))
            {
                s.defaultFirstPerson = !s.defaultFirstPerson;
                localCamera?.TogglePerspective();
            }

            if (GUI.Button(new Rect(cx - 155f, cy + 5f, 150f, 28f), "Save & Resume"))
            {
                PlayerProfileService.SaveSettings(s);
                localDriver?.ApplyUserSettings();
                showPauseSettings = false;
            }

            if (GUI.Button(new Rect(cx + 5f, cy + 5f, 150f, 28f), "Return to Lobby"))
                GameManager.Instance?.ReturnToLobby();
        }

        private void DrawSniperScopeOverlay(float cx, float cy, float scopeBlend)
        {
            EnsureScopeVignetteTexture();

            WeaponId weaponId = localWeapon?.ActiveStats != null ? localWeapon.ActiveStats.weaponId : WeaponId.SniperRifle;
            bool isAwm8x = weaponId == WeaponId.SniperRifle;
            bool isHolo = weaponId == WeaponId.SMG;

            float alpha = Mathf.Clamp01((scopeBlend - 0.08f) / 0.75f);
            float breathX = isAwm8x ? Mathf.Sin(Time.time * 1.4f) * 3.5f * alpha : 0f;
            float breathY = isAwm8x ? Mathf.Cos(Time.time * 2.1f) * 4.5f * alpha : 0f;
            float scx = cx + breathX;
            float scy = cy + breathY;

            float lensDiameter = Mathf.Min(Screen.width, Screen.height) * (isAwm8x ? 0.86f : (isHolo ? 0.54f : 0.62f));
            float lensRadius = lensDiameter * 0.5f;

            // Peripheral vignette (dense black for AWM 8x, lighter optic housing tint for 2x / Holo)
            Rect lensRect = new Rect(scx - lensRadius, scy - lensRadius, lensDiameter, lensDiameter);
            float borderAlpha = isAwm8x ? 0.96f : (isHolo ? 0.38f : 0.56f);
            GUI.color = new Color(0f, 0f, 0f, alpha * borderAlpha);
            if (lensRect.x > 0f) GUI.DrawTexture(new Rect(0f, 0f, lensRect.x, Screen.height), Texture2D.whiteTexture);
            if (lensRect.xMax < Screen.width) GUI.DrawTexture(new Rect(lensRect.xMax, 0f, Screen.width - lensRect.xMax, Screen.height), Texture2D.whiteTexture);
            if (lensRect.y > 0f) GUI.DrawTexture(new Rect(lensRect.x, 0f, lensRect.width, lensRect.y), Texture2D.whiteTexture);
            if (lensRect.yMax < Screen.height) GUI.DrawTexture(new Rect(lensRect.x, lensRect.yMax, lensRect.width, Screen.height - lensRect.yMax), Texture2D.whiteTexture);
            GUI.DrawTexture(lensRect, scopeVignetteTexture);

            if (isAwm8x)
            {
                // Precision Mil-Dot crosshairs for AWM 8x
                GUI.color = new Color(0.05f, 0.07f, 0.09f, alpha * 0.92f);
                GUI.DrawTexture(new Rect(scx - lensRadius, scy - 1f, lensDiameter, 2f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(scx - 1f, scy - lensRadius, 2f, lensDiameter), Texture2D.whiteTexture);

                for (int tick = 1; tick <= 4; tick++)
                {
                    float d = tick * (lensRadius * 0.14f);
                    float tickLen = tick % 2 == 0 ? 10f : 6f;
                    GUI.DrawTexture(new Rect(scx - tickLen * 0.5f, scy + d, tickLen, 2f), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(scx - tickLen * 0.5f, scy - d, tickLen, 2f), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(scx + d, scy - tickLen * 0.5f, 2f, tickLen), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(scx - d, scy - tickLen * 0.5f, 2f, tickLen), Texture2D.whiteTexture);
                }

                GUI.color = new Color(1f, 0.25f, 0.2f, alpha);
                GUI.DrawTexture(new Rect(scx - 3f, scy - 3f, 6f, 6f), Texture2D.whiteTexture);

                GUI.color = new Color(0.75f, 0.95f, 1f, alpha);
                GUI.Label(new Rect(scx + lensRadius * 0.22f, scy + lensRadius * 0.45f, 220f, 24f), "8x TACTICAL OPTIC [RMB/Q]");
            }
            else if (isHolo)
            {
                // Holographic reticle brackets + glowing center dot (UMP-45)
                GUI.color = new Color(1f, 0.30f, 0.22f, alpha * 0.92f);
                float r = 22f;
                GUI.DrawTexture(new Rect(scx - r, scy - 1f, 8f, 2f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(scx + r - 8f, scy - 1f, 8f, 2f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(scx - 1f, scy - r, 2f, 8f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(scx - 1f, scy + r - 8f, 2f, 8f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(scx - 3f, scy - 3f, 6f, 6f), Texture2D.whiteTexture);

                GUI.color = new Color(0.78f, 0.96f, 1f, alpha);
                GUI.Label(new Rect(scx + lensRadius * 0.16f, scy + lensRadius * 0.45f, 200f, 24f), "HOLO OPTIC [RMB/Q]");
            }
            else
            {
                // 2x Red-Dot T-post & dot optic (AK-47)
                GUI.color = new Color(0.15f, 0.92f, 0.45f, alpha * 0.55f);
                GUI.DrawTexture(new Rect(scx - 42f, scy - 1f, 30f, 2f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(scx + 12f, scy - 1f, 30f, 2f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(scx - 1f, scy + 12f, 2f, 28f), Texture2D.whiteTexture);
                GUI.color = new Color(1f, 0.22f, 0.22f, alpha * 0.98f);
                GUI.DrawTexture(new Rect(scx - 3.5f, scy - 3.5f, 7f, 7f), Texture2D.whiteTexture);

                GUI.color = new Color(0.75f, 0.95f, 1f, alpha);
                GUI.Label(new Rect(scx + lensRadius * 0.18f, scy + lensRadius * 0.45f, 210f, 24f), "2x RED DOT OPTIC [RMB/Q]");
            }

            GUI.color = Color.white;
        }

        private void EnsureScopeVignetteTexture()
        {
            if (scopeVignetteTexture != null)
                return;

            const int size = 256;
            scopeVignetteTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            scopeVignetteTexture.wrapMode = TextureWrapMode.Clamp;
            Color32[] pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    byte a = dist >= 0.96f
                        ? (byte)255
                        : (dist >= 0.90f ? (byte)Mathf.RoundToInt(((dist - 0.90f) / 0.06f) * 255f) : (byte)0);
                    pixels[y * size + x] = new Color32(0, 0, 0, a);
                }
            }

            scopeVignetteTexture.SetPixels32(pixels);
            scopeVignetteTexture.Apply();
        }

        private static void DrawActionProgressBar(float cx, float y, float progress, string label)
        {
            const float width = 240f;
            GUI.Box(new Rect(cx - width * 0.5f, y, width, 34f), label);
            GUI.color = new Color(0.25f, 0.8f, 1f, 0.95f);
            GUI.DrawTexture(new Rect(cx - width * 0.5f + 6f, y + 24f, (width - 12f) * Mathf.Clamp01(progress), 5f), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private void DrawLoadoutStatusPanel()
        {
            float w = 345f;
            float h = 118f;
            float x = Screen.width - w - 20f;
            float y = Screen.height - h - 20f;
            GUI.Box(new Rect(x, y, w, h), "LOADOUT & STANCE");

            string pName = localWeapon.PrimarySlotWeapon?.stats != null ? localWeapon.PrimarySlotWeapon.stats.displayName : "None";
            string sName = localWeapon.SecondarySlotWeapon?.stats != null ? localWeapon.SecondarySlotWeapon.stats.displayName : "None";

            string pState = localWeapon.ActiveSlot == WeaponSlot.Primary ? "IN HAND" : "ON BACK";
            string sState = localWeapon.ActiveSlot == WeaponSlot.Secondary ? "IN HAND" : "ON BACK";

            GUI.color = localWeapon.ActiveSlot == WeaponSlot.Primary ? new Color(0.45f, 1f, 0.55f) : Color.white;
            GUI.Label(new Rect(x + 12f, y + 24f, w - 24f, 20f), $"[1] {pName}  ({pState})");

            GUI.color = localWeapon.ActiveSlot == WeaponSlot.Secondary ? new Color(0.45f, 1f, 0.55f) : Color.white;
            GUI.Label(new Rect(x + 12f, y + 44f, w - 24f, 20f), $"[2] {sName}  ({sState})");

            GUI.color = localWeapon.IsUnarmed ? new Color(1f, 0.85f, 0.35f) : new Color(0.8f, 0.85f, 0.9f);
            string handText = localWeapon.IsUnarmed
                ? "[X] UNARMED HANDS (Both guns on back)"
                : $"[X] Holster | Ammo: {localWeapon.MagazineAmmo} / {localWeapon.ReserveAmmo}";
            GUI.Label(new Rect(x + 12f, y + 66f, w - 24f, 20f), handText);

            GUI.color = new Color(0.75f, 0.82f, 0.9f);
            GUI.Label(new Rect(x + 12f, y + 88f, w - 24f, 20f), "[RMB / Q] Scope  [R] Reload  [C] FPS/TPS");
            GUI.color = Color.white;
        }

        private static string FormatCompass(float yaw)
        {
            float deg = Mathf.Repeat(yaw, 360f);
            string[] cardinals = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            int idx = Mathf.RoundToInt(deg / 45f) % 8;
            return $"{cardinals[idx]} ({deg:0}°)";
        }
    }
}
