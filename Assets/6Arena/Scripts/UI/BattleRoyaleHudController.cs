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
            float size = localWeapon != null && localWeapon.IsAiming ? 5f : 9f;

            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(cx - size, cy - 1f, size * 2f, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(cx - 1f, cy - size, 2f, size * 2f), Texture2D.whiteTexture);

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

            float statusY = Screen.height - 128f;
            if (localHealth != null)
            {
                GUI.Label(new Rect(20f, statusY, 240f, 22f), $"HP {localHealth.CurrentHealth:0}/{localHealth.MaximumHealth:0}   ARMOR {localHealth.CurrentArmor:0}/{localHealth.MaximumArmor:0}");
                statusY += 22f;
            }
            if (localWeapon != null)
            {
                string weaponName = localWeapon.ActiveStats != null ? localWeapon.ActiveStats.displayName : "Weapon";
                GUI.Label(new Rect(20f, statusY, 280f, 22f), $"{weaponName}   {localWeapon.MagazineAmmo}/{localWeapon.ReserveAmmo}");
                statusY += 22f;
            }
            if (ZoneManager.Instance != null)
            {
                ZoneManager zone = ZoneManager.Instance;
                string zoneState = zone.NetIsShrinking.Value ? "SHRINKING" : "NEXT SHRINK";
                GUI.Label(new Rect(20f, statusY, 260f, 22f), $"ZONE {zone.NetPhaseIndex.Value + 1} - {zoneState} {zone.NetPhaseTimer.Value:0}s");
                statusY += 22f;

                if (localHealth != null)
                {
                    float outsideDistance = zone.GetDistanceOutsideSafeZone(localHealth.transform.position);
                    if (outsideDistance > 0f)
                    {
                        GUI.color = new Color(0.35f, 0.7f, 1f);
                        GUI.Label(new Rect(20f, statusY, 260f, 22f), $"OUTSIDE SAFE ZONE - {outsideDistance:0}m");
                        GUI.color = Color.white;
                    }
                }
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

        private static string FormatCompass(float yaw)
        {
            float deg = Mathf.Repeat(yaw, 360f);
            string[] cardinals = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            int idx = Mathf.RoundToInt(deg / 45f) % 8;
            return $"{cardinals[idx]} ({deg:0}°)";
        }
    }
}
