using System.Collections.Generic;
using SixArena.Combat;
using SixArena.Core;
using SixArena.Multiplayer;
using SixArena.Player;
using SixArena.Settings;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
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
        private SpectatorController localSpectator;
        private MatchManager subscribedMatchManager;

        private float hitMarkerTimer;
        private bool hitMarkerHeadshot;
        private bool hitMarkerKilled;
        private bool matchEndedVisible;
        private bool isEliminatedSpectating;
        private int eliminatedPlacement;
        private int eliminatedTotalPlayers;
        private bool showInventory;
        private bool showPauseSettings;
        private string matchSummaryBanner = string.Empty;
        private Texture2D scopeVignetteTexture;

        private Font hudFont;
        private GUIStyle labelStyle;
        private GUIStyle boldLabelStyle;
        private GUIStyle badgeValueStyle;
        private GUIStyle badgeTitleStyle;
        private GUIStyle ammoMagStyle;
        private GUIStyle ammoReserveStyle;
        private GUIStyle hpValueStyle;
        private GUIStyle compassStyle;
        private GUIStyle centeredLabelStyle;
        private GUIStyle boxStyle;
        private GUIStyle buttonStyle;

        private const int MinimapResolution = 192;
        private Texture2D minimapTerrainTex;
        private Texture2D minimapZoneTex;
        private Texture2D bluePlayerMarkerTex;
        private Texture2D damageVignetteTex;
        private Texture2D damageArrowTex;
        private Terrain cachedMinimapTerrain;
        private Color32[] zoneOverlayPixels;
        private Vector3 cachedZoneCenter = new Vector3(float.NaN, 0f, float.NaN);
        private Vector3 cachedNextZoneCenter = new Vector3(float.NaN, 0f, float.NaN);
        private float cachedZoneRadius = -1f;
        private float cachedNextZoneRadius = -1f;
        private float damageFlashTimer;
        private Vector3 lastDamageWorldPos;
        private bool hasDamageWorldPos;

        private void Awake()
        {
            hudFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Bahnschrift", "Segoe UI Semibold", "Arial Black", "Trebuchet MS", "Arial" },
                16);
        }

        private void OnDestroy()
        {
            if (scopeVignetteTexture != null) Destroy(scopeVignetteTexture);
            if (minimapTerrainTex != null) Destroy(minimapTerrainTex);
            if (minimapZoneTex != null) Destroy(minimapZoneTex);
            if (bluePlayerMarkerTex != null) Destroy(bluePlayerMarkerTex);
            if (damageVignetteTex != null) Destroy(damageVignetteTex);
            if (damageArrowTex != null) Destroy(damageArrowTex);
        }

        private void OnEnable()
        {
            PlayerNetworkController.LocalHitMarkerConfirmed += OnLocalHitMarker;
            EnsureMatchManagerSubscription();
        }

        private void OnDisable()
        {
            PlayerNetworkController.LocalHitMarkerConfirmed -= OnLocalHitMarker;
            if (subscribedMatchManager != null)
            {
                subscribedMatchManager.KillFeedReceived -= OnKillFeedLine;
                subscribedMatchManager.LocalEliminatedSpectating -= OnLocalEliminatedSpectating;
                subscribedMatchManager.LocalMatchEnded -= OnLocalMatchEnded;
                subscribedMatchManager = null;
            }
            if (localDriver != null)
            {
                localDriver.InventoryToggleRequested -= ToggleInventory;
                localDriver.PauseToggleRequested -= TogglePauseSettings;
            }
            if (localHealth != null)
            {
                localHealth.DetailedDamaged -= OnLocalDetailedDamaged;
                localHealth.Died -= OnLocalDied;
            }
        }

        private void Update()
        {
            EnsureMatchManagerSubscription();
            ResolveLocalPlayer();
            if (hitMarkerTimer > 0f)
                hitMarkerTimer = Mathf.Max(0f, hitMarkerTimer - Time.deltaTime);
            if (damageFlashTimer > 0f)
                damageFlashTimer = Mathf.Max(0f, damageFlashTimer - Time.deltaTime);

            if (localHealth != null && localHealth.IsDead && !matchEndedVisible &&
                Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                TogglePauseSettings();
                Cursor.lockState = showPauseSettings ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = showPauseSettings;
            }

            UpdateBoundTexts();
        }

        private void EnsureMatchManagerSubscription()
        {
            if (subscribedMatchManager == MatchManager.Instance)
                return;

            if (subscribedMatchManager != null)
            {
                subscribedMatchManager.KillFeedReceived -= OnKillFeedLine;
                subscribedMatchManager.LocalEliminatedSpectating -= OnLocalEliminatedSpectating;
                subscribedMatchManager.LocalMatchEnded -= OnLocalMatchEnded;
            }

            subscribedMatchManager = MatchManager.Instance;
            if (subscribedMatchManager != null)
            {
                subscribedMatchManager.KillFeedReceived += OnKillFeedLine;
                subscribedMatchManager.LocalEliminatedSpectating += OnLocalEliminatedSpectating;
                subscribedMatchManager.LocalMatchEnded += OnLocalMatchEnded;
            }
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
            if (localHealth != null)
            {
                localHealth.DetailedDamaged -= OnLocalDetailedDamaged;
                localHealth.Died -= OnLocalDied;
            }

            localHealth = playerGo.GetComponent<CharacterHealth>();
            localWeapon = playerGo.GetComponent<WeaponController>();
            localCamera = playerGo.GetComponent<ThirdPersonCameraController>();
            localNet = playerGo.GetComponent<PlayerNetworkController>();
            localInventory = playerGo.GetComponent<PlayerInventoryController>();
            localInteraction = playerGo.GetComponent<PlayerInteractionController>();
            localDriver = playerGo.GetComponent<LocalCharacterDriver>();
            localSpectator = playerGo.GetComponent<SpectatorController>();

            if (localHealth != null)
            {
                localHealth.DetailedDamaged += OnLocalDetailedDamaged;
                localHealth.Died += OnLocalDied;
            }
            if (localWeapon != null)
                localWeapon.HitConfirmed += OnLocalHitMarker;
            if (localDriver != null)
            {
                localDriver.InventoryToggleRequested += ToggleInventory;
                localDriver.PauseToggleRequested += TogglePauseSettings;
            }
        }

        private void OnLocalDetailedDamaged(float damage, Vector3 sourcePos, HitZone _)
        {
            damageFlashTimer = 0.60f;
            if (sourcePos != Vector3.zero)
            {
                lastDamageWorldPos = sourcePos;
                hasDamageWorldPos = true;
            }
        }

        private void OnLocalDied()
        {
            if (MatchManager.Instance == null)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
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

        private void OnLocalEliminatedSpectating(int placement, int totalPlayers, float survivalSeconds)
        {
            isEliminatedSpectating = true;
            eliminatedPlacement = placement;
            eliminatedTotalPlayers = totalPlayers;
            if (!showPauseSettings)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private void OnLocalMatchEnded(ulong winnerClientId, int placement, int totalPlayers, float survivalSeconds)
        {
            isEliminatedSpectating = false;
            matchEndedVisible = true;
            int kills = localNet != null ? localNet.NetKills.Value : 0;
            float dmg = localNet != null ? localNet.NetDamageDealt.Value : 0f;
            string winnerName = MatchManager.Instance != null ? MatchManager.Instance.NetWinnerName.Value.ToString() : string.Empty;

            if (placement == 1)
            {
                matchSummaryBanner = $"VICTORY ROYALE (#1/{totalPlayers})\nKills: {kills}  |  Damage: {dmg:0}  |  Survived: {survivalSeconds:0}s";
            }
            else if (winnerClientId != ulong.MaxValue && !string.IsNullOrEmpty(winnerName))
            {
                matchSummaryBanner = $"MATCH OVER — WINNER: {winnerName}\nYour Kills: {kills}  |  Damage: {dmg:0}  |  Survived: {survivalSeconds:0}s";
            }
            else
            {
                matchSummaryBanner = $"ELIMINATED (#{placement}/{totalPlayers})\nKills: {kills}  |  Damage: {dmg:0}  |  Survived: {survivalSeconds:0}s";
            }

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
                string state = ZoneManager.Instance.IsShrinking ? "SHRINKING" : "SAFE";
                zoneTimerText.text = $"ZONE {ZoneManager.Instance.PhaseIndex + 1} [{state}] {ZoneManager.Instance.PhaseTimer:0}s";
            }

            if (compassText != null && localCamera != null)
                compassText.text = FormatCompass(localCamera.Yaw);
        }

        private void OnGUI()
        {
            if (!drawFallbackHud)
                return;

            EnsureHudStyles();
            EnsureMinimapAssets();

            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;
            float scopeBlend = localWeapon != null ? localWeapon.ScopeBlend : 0f;

            if (scopeBlend > 0.08f)
                DrawSniperScopeOverlay(cx, cy, scopeBlend);

            DrawOutsideZoneEdgeEffect();
            DrawDamageAndHealEffects(cx, cy);
            DrawFloatingDamagePopups();
            DrawVisibleRemotePlayerNameplates();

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

            DrawTopLeftBadges();
            DrawTopCompass(cx);
            DrawTopRightMiniMapAndZone();

            if (localHealth != null)
                DrawBottomCenterHealthAndArmor(cx);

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
                GUI.Box(new Rect(cx - 120f, cy + 45f, 240f, 28f), localInteraction.CurrentPrompt, boxStyle);

            if (ZoneManager.Instance != null && ZoneManager.Instance.IsZoneActive && localHealth != null &&
                !ZoneManager.Instance.IsPositionInSafeZone(localHealth.transform.position))
            {
                DrawSolidRect(new Rect(cx - 155f, 58f, 310f, 24f), new Color(0.05f, 0.2f, 0.45f, 0.85f));
                DrawShadowLabel(
                    new Rect(cx - 155f, 59f, 310f, 22f),
                    $"OUTSIDE SAFE ZONE  (-{ZoneManager.Instance.CurrentDamagePerSecond:0.#} HP/s)",
                    centeredLabelStyle,
                    new Color(0.48f, 0.82f, 1f));
            }

            if (localHealth != null && localHealth.IsDead && !matchEndedVisible)
            {
                if (MatchManager.Instance == null)
                {
                    Rect deathCard = new Rect(cx - 170f, cy - 58f, 340f, 126f);
                    DrawSolidRect(deathCard, new Color(0.06f, 0.04f, 0.05f, 0.90f));
                    DrawBorderRect(deathCard, new Color(0.95f, 0.24f, 0.20f, 0.85f));
                    DrawShadowLabel(new Rect(deathCard.x, deathCard.y + 14f, deathCard.width, 28f), "ELIMINATED", badgeValueStyle, new Color(1f, 0.32f, 0.28f));
                    DrawShadowLabel(new Rect(deathCard.x, deathCard.y + 42f, deathCard.width, 22f), "You Were Eliminated — Return to Lobby", centeredLabelStyle, new Color(0.85f, 0.88f, 0.92f));

                    if (GUI.Button(new Rect(cx - 95f, deathCard.y + 76f, 190f, 32f), "RETURN TO LOBBY", buttonStyle))
                        GameManager.Instance?.ReturnToLobby();
                }
                else
                {
                    string targetName = localSpectator != null && !string.IsNullOrEmpty(localSpectator.CurrentTargetName)
                        ? localSpectator.CurrentTargetName
                        : "Survivor";
                    bool isHost = NetworkSessionManager.Instance != null && NetworkSessionManager.Instance.IsHost;
                    string placementTag = isEliminatedSpectating ? $"ELIMINATED (#{eliminatedPlacement}/{eliminatedTotalPlayers})  •  " : string.Empty;
                    string hostNote = isHost ? "  [HOST LIVE — MATCH CONTINUES]" : string.Empty;
                    string bannerText = $"{placementTag}SPECTATING: {targetName}{hostNote}\n[LMB / SPACE] Next Player   •   [ESC] Menu";

                    Rect specRect = new Rect(cx - 250f, Screen.height - 134f, 500f, 44f);
                    DrawSolidRect(specRect, new Color(0.04f, 0.06f, 0.12f, 0.84f));
                    DrawBorderRect(specRect, new Color(0.24f, 0.84f, 1f, 0.72f));
                    DrawShadowLabel(specRect, bannerText, centeredLabelStyle, Color.white);
                }
            }

            if (showInventory && localInventory != null)
                DrawInventoryOverlay(cx, cy);

            if (showPauseSettings)
                DrawSettingsOverlay(cx, cy);

            if (matchEndedVisible)
            {
                GUI.Box(new Rect(cx - 180f, cy - 60f, 360f, 130f), matchSummaryBanner, boxStyle);
                if (GUI.Button(new Rect(cx - 80f, cy + 25f, 160f, 32f), "Return to Lobby", buttonStyle))
                    GameManager.Instance?.ReturnToLobby();
            }

            GUI.color = Color.white;
        }

        private void DrawInventoryOverlay(float cx, float cy)
        {
            GUI.Box(new Rect(cx - 210f, cy - 160f, 420f, 320f), "BACKPACK INVENTORY [I]", boxStyle);
            if (GUI.Button(new Rect(cx + 95f, cy - 132f, 100f, 24f), "Sort", buttonStyle))
                localInventory.SortInventory();

            float y = cy - 95f;
            for (int i = 0; i < localInventory.Items.Count; i++)
            {
                InventorySlotEntry entry = localInventory.Items[i];
                if (entry?.item == null) continue;
                GUI.Label(new Rect(cx - 190f, y, 270f, 24f), $"[{entry.item.rarity}] {entry.item.displayName} x{entry.quantity}", labelStyle);
                if (GUI.Button(new Rect(cx + 95f, y, 90f, 22f), "Drop", buttonStyle))
                    localInventory.RequestDropItemRpc(i);
                y += 28f;
            }
        }

        private void DrawSettingsOverlay(float cx, float cy)
        {
            PlayerUserSettings s = PlayerProfileService.Settings;
            GUI.Box(new Rect(cx - 180f, cy - 150f, 360f, 300f), "SETTINGS [ESC]", boxStyle);

            GUI.Label(new Rect(cx - 155f, cy - 110f, 140f, 24f), $"Mouse Sens: {s.mouseSensitivity:F2}", labelStyle);
            s.mouseSensitivity = GUI.HorizontalSlider(new Rect(cx - 10f, cy - 104f, 150f, 20f), s.mouseSensitivity, 0.2f, 4.0f);

            GUI.Label(new Rect(cx - 155f, cy - 75f, 140f, 24f), $"Volume: {s.masterVolume:F2}", labelStyle);
            s.masterVolume = GUI.HorizontalSlider(new Rect(cx - 10f, cy - 69f, 150f, 20f), s.masterVolume, 0f, 1f);

            if (GUI.Button(new Rect(cx - 155f, cy - 35f, 310f, 28f), $"Toggle Default View: {(s.defaultFirstPerson ? "FPS" : "TPS")}", buttonStyle))
            {
                s.defaultFirstPerson = !s.defaultFirstPerson;
                localCamera?.TogglePerspective();
            }

            if (GUI.Button(new Rect(cx - 155f, cy + 5f, 150f, 28f), "Save & Resume", buttonStyle))
            {
                PlayerProfileService.SaveSettings(s);
                localDriver?.ApplyUserSettings();
                showPauseSettings = false;
                if (localHealth != null && localHealth.IsDead && !matchEndedVisible)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }

            bool isHostingMatch = NetworkSessionManager.Instance != null && NetworkSessionManager.Instance.IsHost && MatchManager.Instance != null;
            string exitLabel = isHostingMatch ? "Close Server" : "Return to Lobby";
            if (GUI.Button(new Rect(cx + 5f, cy + 5f, 150f, 28f), exitLabel, buttonStyle))
            {
                if (isHostingMatch)
                    MatchManager.Instance.HostForceCloseMatchServer();
                else
                    GameManager.Instance?.ReturnToLobby();
            }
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

        private void DrawActionProgressBar(float cx, float y, float progress, string label)
        {
            const float width = 250f;
            DrawSolidRect(new Rect(cx - width * 0.5f, y, width, 34f), new Color(0.06f, 0.09f, 0.14f, 0.88f));
            DrawBorderRect(new Rect(cx - width * 0.5f, y, width, 34f), new Color(1f, 1f, 1f, 0.22f));
            DrawShadowLabel(new Rect(cx - width * 0.5f, y + 3f, width, 20f), label, centeredLabelStyle, Color.white);
            DrawSolidRect(new Rect(cx - width * 0.5f + 8f, y + 24f, width - 16f, 5f), new Color(1f, 1f, 1f, 0.15f));
            DrawSolidRect(new Rect(cx - width * 0.5f + 8f, y + 24f, (width - 16f) * Mathf.Clamp01(progress), 5f), new Color(0.24f, 0.80f, 1f, 0.96f));
        }

        private void DrawTopLeftBadges()
        {
            float x = 16f;
            float y = 14f;
            int alive = MatchManager.Instance != null ? MatchManager.Instance.NetAlivePlayers.Value : 1;
            int kills = localNet != null ? localNet.NetKills.Value : 0;

            DrawStatBadge(new Rect(x, y, 68f, 40f), alive.ToString(), "ALIVE", new Color(0.95f, 0.96f, 0.98f));
            DrawStatBadge(new Rect(x + 74f, y, 68f, 40f), kills.ToString(), "KILLS", new Color(0.97f, 0.72f, 0.20f));

            if (localCamera != null)
            {
                string mode = localCamera.IsFirstPerson ? "FPS" : "TPS";
                DrawStatBadge(new Rect(x + 148f, y, 68f, 40f), mode, "[C] VIEW", new Color(0.32f, 0.80f, 1f));
            }

            if (NetworkSessionManager.Instance != null && NetworkSessionManager.Instance.IsRunning)
            {
                string pingVal = NetworkSessionManager.Instance.IsHost ? "HOST" : $"{NetworkSessionManager.Instance.GetLocalRttMs()}ms";
                string proto = NetworkSessionManager.Instance.UsingWebSockets ? "WS 60Hz" : "UDP 60Hz";
                DrawStatBadge(new Rect(x + 222f, y, 76f, 40f), pingVal, proto, new Color(0.32f, 0.94f, 0.62f));
            }

            if (killFeedLines.Count > 0)
            {
                float fy = y + 48f;
                foreach (string line in killFeedLines)
                {
                    DrawSolidRect(new Rect(x, fy, 260f, 20f), new Color(0.05f, 0.08f, 0.13f, 0.65f));
                    DrawShadowLabel(new Rect(x + 6f, fy + 1f, 248f, 18f), line, labelStyle, new Color(0.94f, 0.95f, 0.98f));
                    fy += 22f;
                }
            }
        }

        private void DrawStatBadge(Rect rect, string value, string title, Color accentColor)
        {
            DrawSolidRect(rect, new Color(0.06f, 0.09f, 0.15f, 0.84f));
            DrawSolidRect(new Rect(rect.x, rect.y, rect.width, 3f), accentColor);
            DrawShadowLabel(new Rect(rect.x, rect.y + 4f, rect.width, 20f), value, badgeValueStyle, Color.white);
            DrawShadowLabel(new Rect(rect.x, rect.y + 23f, rect.width, 15f), title, badgeTitleStyle, accentColor);
        }

        private void DrawTopCompass(float cx)
        {
            float yaw = localCamera != null ? Mathf.Repeat(localCamera.Yaw, 360f) : 0f;
            const float width = 390f;
            const float height = 36f;
            float left = cx - width * 0.5f;
            float top = 14f;

            DrawSolidRect(new Rect(left, top, width, height), new Color(0.06f, 0.09f, 0.15f, 0.76f));
            DrawSolidRect(new Rect(left, top + height - 2f, width, 2f), new Color(0.95f, 0.72f, 0.22f, 0.85f));
            DrawSolidRect(new Rect(cx - 1.5f, top + 2f, 3f, 8f), new Color(1f, 0.78f, 0.22f, 1f));

            const float visibleRange = 130f;
            float pxPerDeg = width / visibleRange;
            int startStep = Mathf.FloorToInt((yaw - visibleRange * 0.5f) / 15f) * 15;
            int endStep = Mathf.CeilToInt((yaw + visibleRange * 0.5f) / 15f) * 15;

            for (int degStep = startStep; degStep <= endStep; degStep += 15)
            {
                float delta = degStep - yaw;
                float tickX = cx + delta * pxPerDeg;
                if (tickX < left + 10f || tickX > left + width - 10f)
                    continue;

                int normDeg = Mathf.RoundToInt(Mathf.Repeat(degStep, 360f));
                string mark = CardinalForAngle(normDeg, out bool isMajor);
                DrawSolidRect(new Rect(tickX - 0.5f, top + 25f, 1f, isMajor ? 8f : 5f),
                    isMajor ? new Color(1f, 1f, 1f, 0.9f) : new Color(0.75f, 0.82f, 0.92f, 0.5f));
                DrawShadowLabel(
                    new Rect(tickX - 18f, top + 9f, 36f, 18f),
                    mark,
                    compassStyle,
                    isMajor ? new Color(1f, 0.88f, 0.45f) : new Color(0.84f, 0.89f, 0.96f, 0.85f));
            }
        }

        private void DrawTopRightMiniMapAndZone()
        {
            const float mapSize = 184f;
            const float pad = 8f;
            const float footerH = 62f;
            float cardW = mapSize + pad * 2f;
            float cardH = mapSize + pad * 2f + footerH;
            float cardX = Screen.width - cardW - 16f;
            float cardY = 14f;

            DrawSolidRect(new Rect(cardX, cardY, cardW, cardH), new Color(0.06f, 0.09f, 0.15f, 0.88f));
            DrawBorderRect(new Rect(cardX, cardY, cardW, cardH), new Color(0.45f, 0.78f, 1f, 0.35f));

            Rect mapRect = new Rect(cardX + pad, cardY + pad, mapSize, mapSize);
            if (minimapTerrainTex != null)
                GUI.DrawTexture(mapRect, minimapTerrainTex, ScaleMode.StretchToFill);

            GetWorldBounds(out float minX, out float minZ, out float sizeX, out float sizeZ);
            ZoneManager zm = ZoneManager.Instance;
            if (zm != null && zm.IsZoneActive)
            {
                UpdateZoneOverlayTexture(minX, minZ, sizeX, sizeZ);
                if (minimapZoneTex != null)
                    GUI.DrawTexture(mapRect, minimapZoneTex, ScaleMode.StretchToFill);
            }

            DrawBorderRect(mapRect, new Color(1f, 1f, 1f, 0.25f));
            DrawShadowLabel(new Rect(mapRect.x + 5f, mapRect.y + 3f, 20f, 16f), "N", boldLabelStyle, new Color(1f, 0.88f, 0.42f));

            Vector3 playerPos = GetPlayerWorldPosition();
            Vector2 playerMapPt = WorldToMinimapPoint(playerPos, mapRect, minX, minZ, sizeX, sizeZ);

            if (zm != null && zm.IsZoneActive)
            {
                Vector3 nextCenter = zm.NextCenter;
                float nextDist = Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(nextCenter.x, nextCenter.z));
                if (nextDist > zm.NextRadius)
                {
                    Vector2 safeMapPt = WorldToMinimapPoint(nextCenter, mapRect, minX, minZ, sizeX, sizeZ);
                    DrawDottedGuideLine(playerMapPt, safeMapPt, 8);
                }
            }

            if (bluePlayerMarkerTex != null)
            {
                float yaw = localCamera != null
                    ? localCamera.Yaw
                    : (localHealth != null ? localHealth.transform.eulerAngles.y : 0f);
                const float iconSize = 20f;
                Matrix4x4 prev = GUI.matrix;
                GUIUtility.RotateAroundPivot(yaw, playerMapPt);
                GUI.DrawTexture(
                    new Rect(playerMapPt.x - iconSize * 0.5f, playerMapPt.y - iconSize * 0.5f, iconSize, iconSize),
                    bluePlayerMarkerTex);
                GUI.matrix = prev;
            }

            // Zone Timer & Safe Distance Footer
            float fy = mapRect.yMax + 6f;
            float fw = cardW - pad * 2f;
            if (zm != null && zm.IsZoneActive)
            {
                bool shrinking = zm.IsShrinking;
                string phaseLabel = shrinking ? $"ZONE {zm.PhaseIndex + 1} CLOSING" : $"SAFE ZONE {zm.PhaseIndex + 1}";
                Color phaseColor = shrinking ? new Color(0.32f, 0.78f, 1f) : new Color(0.95f, 0.97f, 1f);

                DrawShadowLabel(new Rect(cardX + pad, fy, fw - 44f, 18f), phaseLabel, boldLabelStyle, phaseColor);
                DrawShadowLabel(new Rect(cardX + cardW - pad - 44f, fy, 44f, 18f), $"{zm.PhaseTimer:0}s", badgeValueStyle,
                    shrinking ? new Color(0.35f, 0.82f, 1f) : new Color(1f, 0.85f, 0.35f));

                float barProgress = shrinking ? Mathf.Clamp01(zm.PhaseTimer / 25f) : Mathf.Clamp01(zm.PhaseTimer / 28f);
                DrawSolidRect(new Rect(cardX + pad, fy + 21f, fw, 5f), new Color(1f, 1f, 1f, 0.14f));
                DrawSolidRect(new Rect(cardX + pad, fy + 21f, fw * barProgress, 5f), phaseColor);

                bool inCurrentSafe = zm.IsPositionInSafeZone(playerPos);
                float distToNextEdge = Vector2.Distance(
                    new Vector2(playerPos.x, playerPos.z),
                    new Vector2(zm.NextCenter.x, zm.NextCenter.z)) - zm.NextRadius;

                string statusMsg = distToNextEdge <= 0f
                    ? "INSIDE NEXT SAFE ZONE"
                    : $"SAFE RING: {distToNextEdge:0}m";
                Color statusCol = distToNextEdge <= 0f
                    ? new Color(0.36f, 0.90f, 0.52f)
                    : (inCurrentSafe ? new Color(1f, 0.84f, 0.36f) : new Color(1f, 0.42f, 0.36f));
                DrawShadowLabel(new Rect(cardX + pad, fy + 31f, fw, 18f), statusMsg, labelStyle, statusCol);

                // Legend dots
                DrawSolidRect(new Rect(cardX + pad, fy + 50f, 8f, 4f), new Color(0.24f, 0.68f, 1f));
                DrawShadowLabel(new Rect(cardX + pad + 12f, fy + 44f, 52f, 16f), "BLUE", badgeTitleStyle, new Color(0.68f, 0.84f, 1f));
                DrawSolidRect(new Rect(cardX + pad + 64f, fy + 50f, 8f, 4f), Color.white);
                DrawShadowLabel(new Rect(cardX + pad + 76f, fy + 44f, 52f, 16f), "SAFE", badgeTitleStyle, Color.white);
                DrawSolidRect(new Rect(cardX + pad + 128f, fy + 50f, 8f, 4f), new Color(0.12f, 0.56f, 1f));
                DrawShadowLabel(new Rect(cardX + pad + 140f, fy + 44f, 48f, 16f), "YOU", badgeTitleStyle, new Color(0.35f, 0.80f, 1f));
            }
            else
            {
                DrawShadowLabel(new Rect(cardX + pad, fy + 10f, fw, 20f), "MINIMAP ACTIVE (BLUE = YOU)", labelStyle, new Color(0.75f, 0.88f, 1f));
            }
        }

        private void DrawBottomCenterHealthAndArmor(float cx)
        {
            const float barW = 360f;
            float left = cx - barW * 0.5f;
            float bottom = Screen.height - 18f;

            float maxHp = Mathf.Max(1f, localHealth.MaximumHealth);
            float hp = Mathf.Clamp(localHealth.CurrentHealth, 0f, maxHp);
            float hpFrac = hp / maxHp;

            float maxArmor = Mathf.Max(1f, localHealth.MaximumArmor);
            float armor = Mathf.Clamp(localHealth.CurrentArmor, 0f, maxArmor);
            float armorFrac = armor / maxArmor;

            // Armor bar above HP bar (PUBG / Free Fire vest line)
            float armorY = bottom - 44f;
            DrawSolidRect(new Rect(left, armorY, barW, 8f), new Color(0.06f, 0.09f, 0.14f, 0.85f));
            if (armorFrac > 0.001f)
                DrawSolidRect(new Rect(left + 1f, armorY + 1f, (barW - 2f) * armorFrac, 6f), new Color(0.24f, 0.72f, 1f, 0.95f));
            DrawBorderRect(new Rect(left, armorY, barW, 8f), new Color(1f, 1f, 1f, 0.18f));
            DrawShadowLabel(new Rect(left, armorY - 17f, 140f, 16f), $"VEST {armor:0}/{maxArmor:0}", badgeTitleStyle, new Color(0.65f, 0.86f, 1f));

            // Main 100-Health baseline bar
            float hpY = bottom - 30f;
            const float hpH = 26f;
            DrawSolidRect(new Rect(left, hpY, barW, hpH), new Color(0.06f, 0.09f, 0.14f, 0.90f));

            Color hpColor;
            if (localHealth.IsKnockedDown || hp <= 25f)
            {
                float pulse = 0.78f + 0.22f * Mathf.Sin(Time.unscaledTime * 8f);
                hpColor = new Color(0.95f * pulse, 0.22f, 0.20f, 0.96f);
            }
            else if (hp <= 60f)
            {
                hpColor = new Color(0.96f, 0.65f, 0.16f, 0.96f);
            }
            else
            {
                hpColor = new Color(0.92f, 0.95f, 0.98f, 0.95f);
            }

            if (hpFrac > 0.001f)
                DrawSolidRect(new Rect(left + 2f, hpY + 2f, (barW - 4f) * hpFrac, hpH - 4f), hpColor);

            // 25 / 50 / 75 segment ticks on the 100 HP baseline
            for (int seg = 1; seg <= 3; seg++)
            {
                float tx = left + barW * (seg * 0.25f);
                DrawSolidRect(new Rect(tx, hpY + 2f, 1.5f, hpH - 4f), new Color(0.05f, 0.07f, 0.12f, 0.55f));
            }

            DrawBorderRect(new Rect(left, hpY, barW, hpH), new Color(1f, 1f, 1f, 0.30f));

            string hpLabel = localHealth.IsKnockedDown
                ? $"KNOCKED  {hp:0} / {maxHp:0}"
                : $"HP  {hp:0} / {maxHp:0}";
            Color hpTextCol = hpFrac > 0.6f ? new Color(0.06f, 0.10f, 0.16f) : Color.white;
            GUI.Label(new Rect(left + 10f, hpY + 3f, barW - 20f, hpH - 4f), hpLabel, hpValueStyle);
            // Subtle crisp overlay readout on right side + passive healing state
            DrawShadowLabel(new Rect(left + barW - 70f, hpY - 17f, 70f, 16f), $"{hp:0}/{maxHp:0}", badgeTitleStyle, hpTextCol == Color.white ? new Color(1f, 0.6f, 0.5f) : new Color(0.85f, 0.95f, 0.9f));

            if (!localHealth.IsDead && !localHealth.IsKnockedDown && hp < maxHp)
            {
                if (localHealth.IsAutoHealing)
                {
                    float pulse = 0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * 6f);
                    DrawSolidRect(new Rect(left + 2f, hpY + 2f, (barW - 4f) * hpFrac, hpH - 4f), new Color(0.25f, 0.95f, 0.52f, 0.35f * pulse));
                    DrawShadowLabel(
                        new Rect(left + 110f, hpY - 17f, 150f, 16f),
                        $"+{localHealth.AutoRegenRatePerSecond:0} HP/s HEALING",
                        badgeTitleStyle,
                        new Color(0.32f, 0.96f, 0.55f));
                }
                else
                {
                    float waitLeft = Mathf.Max(0f, localHealth.AutoRegenDelaySeconds - localHealth.TimeSinceLastDamage);
                    DrawShadowLabel(
                        new Rect(left + 115f, hpY - 17f, 140f, 16f),
                        $"HEAL IN {waitLeft:0.0}s",
                        badgeTitleStyle,
                        new Color(0.95f, 0.78f, 0.35f));
                }
            }
        }

        private void DrawLoadoutStatusPanel()
        {
            const float panelW = 326f;
            float rightX = Screen.width - panelW - 16f;
            float bottomY = Screen.height - 16f;

            // Legend micro strip
            DrawShadowLabel(
                new Rect(rightX, bottomY - 17f, panelW, 16f),
                "[1/2] Swap   [X] Holster   [R] Reload   [RMB/Q] Scope   [I] Bag",
                badgeTitleStyle,
                new Color(0.72f, 0.80f, 0.90f));

            // Dual Weapon Cards (Secondary at bottom, Primary above it)
            DrawWeaponSlotCard(new Rect(rightX, bottomY - 56f, panelW, 34f), 2, localWeapon.SecondarySlotWeapon, localWeapon.ActiveSlot == WeaponSlot.Secondary);
            DrawWeaponSlotCard(new Rect(rightX, bottomY - 94f, panelW, 34f), 1, localWeapon.PrimarySlotWeapon, localWeapon.ActiveSlot == WeaponSlot.Primary);

            // Ammo Readout Pill right above gun cards
            Rect ammoRect = new Rect(rightX, bottomY - 144f, panelW, 44f);
            DrawSolidRect(ammoRect, new Color(0.06f, 0.09f, 0.15f, 0.88f));
            DrawBorderRect(ammoRect, localWeapon.IsUnarmed ? new Color(0.97f, 0.72f, 0.22f, 0.55f) : new Color(1f, 1f, 1f, 0.20f));

            if (localWeapon.IsUnarmed)
            {
                DrawShadowLabel(new Rect(ammoRect.x + 12f, ammoRect.y + 11f, ammoRect.width - 24f, 22f), "UNARMED HANDS — Press [1] or [2]", boldLabelStyle, new Color(1f, 0.84f, 0.34f));
            }
            else
            {
                string activeName = localWeapon.ActiveStats != null ? localWeapon.ActiveStats.displayName : "WEAPON";
                string fireMode = localWeapon.ActiveStats != null ? localWeapon.ActiveStats.defaultFireMode.ToString().ToUpperInvariant() : "AUTO";
                int mag = localWeapon.MagazineAmmo;
                int cap = localWeapon.ActiveStats != null ? Mathf.Max(1, localWeapon.ActiveStats.magazineCapacity) : 30;
                Color magCol = mag <= Mathf.CeilToInt(cap * 0.25f) ? new Color(1f, 0.35f, 0.30f) : Color.white;

                DrawShadowLabel(new Rect(ammoRect.x + 10f, ammoRect.y + 4f, 165f, 20f), activeName, boldLabelStyle, new Color(0.95f, 0.80f, 0.32f));
                DrawShadowLabel(new Rect(ammoRect.x + 10f, ammoRect.y + 23f, 120f, 16f), fireMode, badgeTitleStyle, new Color(0.65f, 0.78f, 0.92f));

                DrawShadowLabel(new Rect(ammoRect.x + 175f, ammoRect.y + 4f, 70f, 34f), mag.ToString(), ammoMagStyle, magCol);
                DrawShadowLabel(new Rect(ammoRect.x + 245f, ammoRect.y + 13f, 72f, 22f), $"/ {localWeapon.ReserveAmmo}", ammoReserveStyle, new Color(0.75f, 0.82f, 0.90f));
            }
        }

        private void DrawWeaponSlotCard(Rect rect, int slotNum, EquippedWeaponInstance slotWeapon, bool isEquipped)
        {
            Color bg = isEquipped ? new Color(0.11f, 0.17f, 0.26f, 0.92f) : new Color(0.05f, 0.08f, 0.13f, 0.78f);
            Color accent = isEquipped ? new Color(0.97f, 0.74f, 0.22f, 1f) : new Color(0.32f, 0.42f, 0.56f, 0.75f);

            DrawSolidRect(rect, bg);
            DrawSolidRect(new Rect(rect.x, rect.y, 4f, rect.height), accent);
            DrawBorderRect(rect, isEquipped ? new Color(0.97f, 0.74f, 0.22f, 0.55f) : new Color(1f, 1f, 1f, 0.12f));

            string wName = slotWeapon?.stats != null ? slotWeapon.stats.displayName : "EMPTY SLOT";
            string wCat = slotWeapon?.stats != null ? slotWeapon.stats.categoryLabel.ToUpperInvariant() : "--";
            string state = isEquipped ? "EQUIPPED" : (slotWeapon?.stats != null ? "ON BACK" : "");
            string slotAmmo = slotWeapon?.stats != null ? $"{slotWeapon.magazineAmmo}/{slotWeapon.reserveAmmo}" : "";

            DrawShadowLabel(new Rect(rect.x + 10f, rect.y + 6f, 24f, 22f), $"[{slotNum}]", boldLabelStyle, accent);
            DrawShadowLabel(new Rect(rect.x + 36f, rect.y + 6f, 145f, 22f), wName, isEquipped ? boldLabelStyle : labelStyle, isEquipped ? Color.white : new Color(0.75f, 0.82f, 0.90f));
            DrawShadowLabel(new Rect(rect.x + 182f, rect.y + 8f, 75f, 18f), wCat, badgeTitleStyle, new Color(0.60f, 0.74f, 0.88f));
            DrawShadowLabel(new Rect(rect.x + rect.width - 78f, rect.y + 7f, 70f, 20f), string.IsNullOrEmpty(state) ? slotAmmo : $"{slotAmmo} {state}", badgeTitleStyle, isEquipped ? new Color(0.42f, 0.92f, 0.56f) : new Color(0.65f, 0.72f, 0.82f));
        }

        private void DrawOutsideZoneEdgeEffect()
        {
            ZoneManager zm = ZoneManager.Instance;
            if (zm == null || !zm.IsZoneActive || localHealth == null || zm.IsPositionInSafeZone(localHealth.transform.position))
                return;

            float pulse = 0.26f + 0.18f * Mathf.Sin(Time.unscaledTime * 5f);
            Color edgeCol = new Color(0.14f, 0.54f, 1f, pulse);
            const float t = 5f;
            DrawSolidRect(new Rect(0f, 0f, Screen.width, t), edgeCol);
            DrawSolidRect(new Rect(0f, Screen.height - t, Screen.width, t), edgeCol);
            DrawSolidRect(new Rect(0f, 0f, t, Screen.height), edgeCol);
            DrawSolidRect(new Rect(Screen.width - t, 0f, t, Screen.height), edgeCol);
        }

        private void DrawDamageAndHealEffects(float cx, float cy)
        {
            if (localHealth == null)
                return;

            EnsureEffectTextures();

            float hitAlpha = damageFlashTimer > 0f ? Mathf.Clamp01(damageFlashTimer / 0.60f) * 0.72f : 0f;
            float lowHpAlpha = (!localHealth.IsDead && localHealth.CurrentHealth < 35f)
                ? (0.20f + 0.16f * Mathf.Sin(Time.unscaledTime * 7f)) * (1f - localHealth.CurrentHealth / 35f)
                : 0f;
            float redAlpha = Mathf.Max(hitAlpha, lowHpAlpha);

            if (redAlpha > 0.01f && damageVignetteTex != null)
            {
                Color prev = GUI.color;
                GUI.color = new Color(0.92f, 0.05f, 0.05f, redAlpha);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), damageVignetteTex);
                GUI.color = prev;
            }

            if (hitAlpha > 0.05f && hasDamageWorldPos && damageArrowTex != null)
            {
                Vector3 toThreat = lastDamageWorldPos - localHealth.transform.position;
                toThreat.y = 0f;
                if (toThreat.sqrMagnitude > 0.04f)
                {
                    Vector3 camFwd = localCamera != null && localCamera.PlayerCamera != null
                        ? localCamera.PlayerCamera.transform.forward
                        : localHealth.transform.forward;
                    camFwd.y = 0f;
                    float signedAngle = Vector3.SignedAngle(camFwd.normalized, toThreat.normalized, Vector3.up);
                    Matrix4x4 prevMatrix = GUI.matrix;
                    GUIUtility.RotateAroundPivot(signedAngle, new Vector2(cx, cy));
                    GUI.color = new Color(1f, 0.16f, 0.14f, Mathf.Clamp01(hitAlpha * 1.4f));
                    GUI.DrawTexture(new Rect(cx - 28f, cy - 165f, 56f, 34f), damageArrowTex);
                    GUI.color = Color.white;
                    GUI.matrix = prevMatrix;
                }
            }

            if (localHealth.IsAutoHealing && damageVignetteTex != null)
            {
                float healAlpha = 0.14f + 0.08f * Mathf.Sin(Time.unscaledTime * 4f);
                Color prev = GUI.color;
                GUI.color = new Color(0.18f, 0.92f, 0.48f, healAlpha);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), damageVignetteTex);
                GUI.color = prev;
            }
        }

        private void DrawFloatingDamagePopups()
        {
            Camera cam = localCamera != null && localCamera.PlayerCamera != null ? localCamera.PlayerCamera : Camera.main;
            if (cam == null)
                return;

            var popups = Combat.CombatEffectsService.Instance.ActiveDamagePopups;
            for (int i = 0; i < popups.Count; i++)
            {
                var p = popups[i];
                Vector3 sp = cam.WorldToScreenPoint(p.WorldPosition);
                if (sp.z <= 0.1f)
                    continue;

                float alpha = Mathf.Clamp01(p.RemainingTime / Mathf.Max(0.01f, p.TotalDuration));
                float guiX = sp.x;
                float guiY = Screen.height - sp.y;
                Color col = p.IsHeadshot ? new Color(1f, 0.25f, 0.20f, alpha) : new Color(1f, 0.88f, 0.30f, alpha);
                string txt = p.IsHeadshot ? $"{p.Damage}!" : p.Damage.ToString();
                DrawShadowLabel(new Rect(guiX - 30f, guiY - 14f, 60f, 24f), txt, p.IsHeadshot ? badgeValueStyle : boldLabelStyle, col);
            }
        }

        private void DrawVisibleRemotePlayerNameplates()
        {
            Camera cam = localCamera != null && localCamera.PlayerCamera != null ? localCamera.PlayerCamera : Camera.main;
            if (cam == null)
                return;

            var players = PlayerNetworkController.ActivePlayers;
            for (int i = 0; i < players.Count; i++)
            {
                PlayerNetworkController remote = players[i];
                if (remote == null || remote.IsOwner || remote.NetIsDead.Value)
                    continue;

                Vector3 worldTop = remote.transform.position + Vector3.up * 2.05f;
                Vector3 toTarget = worldTop - cam.transform.position;
                float dist = toTarget.magnitude;
                if (dist > 22f || dist < 0.8f)
                    continue;

                Vector3 sp = cam.WorldToScreenPoint(worldTop);
                if (sp.z <= 0.5f)
                    continue;

                // Only show nameplate when player has clear line-of-sight (no wallhacks)
                if (Physics.Linecast(cam.transform.position, remote.transform.position + Vector3.up * 1.45f, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.transform != remote.transform && !hit.transform.IsChildOf(remote.transform) &&
                        (localNet == null || (hit.transform != localNet.transform && !hit.transform.IsChildOf(localNet.transform))))
                        continue;
                }

                float gx = sp.x;
                float gy = Screen.height - sp.y;
                const float w = 110f;
                string pName = remote.NetPlayerName.Value.ToString();
                DrawShadowLabel(new Rect(gx - w * 0.5f, gy - 16f, w, 16f), pName, badgeTitleStyle, new Color(0.96f, 0.92f, 0.55f));
            }
        }

        private void EnsureEffectTextures()
        {
            if (damageVignetteTex == null)
            {
                const int size = 128;
                damageVignetteTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                damageVignetteTex.wrapMode = TextureWrapMode.Clamp;
                Color32[] px = new Color32[size * size];
                float half = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x - half) / half;
                        float dy = (y - half) / half;
                        float edge = Mathf.Clamp01((Mathf.Sqrt(dx * dx + dy * dy) - 0.55f) / 0.65f);
                        byte a = (byte)Mathf.RoundToInt(edge * edge * 255f);
                        px[y * size + x] = new Color32(255, 255, 255, a);
                    }
                }
                damageVignetteTex.SetPixels32(px);
                damageVignetteTex.Apply(false);
            }

            if (damageArrowTex == null)
            {
                const int w = 48;
                const int h = 28;
                damageArrowTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                damageArrowTex.wrapMode = TextureWrapMode.Clamp;
                Color32[] px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                {
                    float v = y / (float)(h - 1);
                    float halfSpan = Mathf.Lerp(0.48f, 0.05f, 1f - v);
                    for (int x = 0; x < w; x++)
                    {
                        float u = Mathf.Abs((x / (float)(w - 1)) - 0.5f);
                        bool inBand = u <= halfSpan && u >= halfSpan - 0.16f && v >= 0.15f;
                        byte a = inBand ? (byte)235 : (byte)0;
                        px[y * w + x] = new Color32(255, 255, 255, a);
                    }
                }
                damageArrowTex.SetPixels32(px);
                damageArrowTex.Apply(false);
            }
        }

        private void EnsureHudStyles()
        {
            if (labelStyle != null)
                return;

            Font activeFont = hudFont != null ? hudFont : GUI.skin.font;

            labelStyle = new GUIStyle(GUI.skin.label)
            {
                font = activeFont,
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft
            };
            boldLabelStyle = new GUIStyle(labelStyle)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold
            };
            badgeValueStyle = new GUIStyle(boldLabelStyle)
            {
                fontSize = 15,
                alignment = TextAnchor.MiddleCenter
            };
            badgeTitleStyle = new GUIStyle(labelStyle)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            ammoMagStyle = new GUIStyle(boldLabelStyle)
            {
                fontSize = 24,
                alignment = TextAnchor.MiddleRight
            };
            ammoReserveStyle = new GUIStyle(boldLabelStyle)
            {
                fontSize = 14,
                alignment = TextAnchor.MiddleLeft
            };
            hpValueStyle = new GUIStyle(boldLabelStyle)
            {
                fontSize = 14,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(0.08f, 0.11f, 0.16f) }
            };
            compassStyle = new GUIStyle(boldLabelStyle)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter
            };
            centeredLabelStyle = new GUIStyle(boldLabelStyle)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleCenter
            };
            boxStyle = new GUIStyle(GUI.skin.box)
            {
                font = activeFont,
                fontSize = 13,
                fontStyle = FontStyle.Bold
            };
            buttonStyle = new GUIStyle(GUI.skin.button)
            {
                font = activeFont,
                fontSize = 13,
                fontStyle = FontStyle.Bold
            };
        }

        private void EnsureMinimapAssets()
        {
            Terrain active = Terrain.activeTerrain;
            if (minimapTerrainTex == null || cachedMinimapTerrain != active)
                BakeMinimapTerrainTexture(active);

            if (minimapZoneTex == null)
            {
                minimapZoneTex = new Texture2D(MinimapResolution, MinimapResolution, TextureFormat.RGBA32, false);
                minimapZoneTex.wrapMode = TextureWrapMode.Clamp;
                zoneOverlayPixels = new Color32[MinimapResolution * MinimapResolution];
                cachedZoneRadius = -1f;
            }

            if (bluePlayerMarkerTex == null)
                BuildBluePlayerMarkerTexture();
        }

        private void BakeMinimapTerrainTexture(Terrain terrain)
        {
            cachedMinimapTerrain = terrain;
            if (minimapTerrainTex == null)
            {
                minimapTerrainTex = new Texture2D(MinimapResolution, MinimapResolution, TextureFormat.RGBA32, false);
                minimapTerrainTex.wrapMode = TextureWrapMode.Clamp;
            }

            Color32[] pixels = new Color32[MinimapResolution * MinimapResolution];
            TerrainData data = terrain != null ? terrain.terrainData : null;
            float maxHeight = data != null && data.size.y > 0.01f ? data.size.y : 30f;
            Vector3 lightDir = new Vector3(0.45f, 0.78f, 0.42f).normalized;

            for (int ty = 0; ty < MinimapResolution; ty++)
            {
                float v = ty / (MinimapResolution - 1f);
                for (int tx = 0; tx < MinimapResolution; tx++)
                {
                    float u = tx / (MinimapResolution - 1f);
                    float hNorm;
                    float light;

                    if (data != null)
                    {
                        hNorm = data.GetInterpolatedHeight(u, v) / maxHeight;
                        Vector3 normal = data.GetInterpolatedNormal(u, v);
                        light = Mathf.Clamp(0.55f + 0.55f * Vector3.Dot(normal, lightDir), 0.45f, 1.15f);
                    }
                    else
                    {
                        float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f));
                        hNorm = Mathf.Clamp01(0.48f - d * 0.75f);
                        light = 0.92f;
                    }

                    Color c;
                    if (hNorm <= 0.08f)
                        c = new Color(0.06f, 0.18f, 0.34f);
                    else if (hNorm <= 0.15f)
                        c = new Color(0.72f, 0.64f, 0.44f);
                    else if (hNorm <= 0.42f)
                        c = Color.Lerp(new Color(0.19f, 0.40f, 0.21f), new Color(0.32f, 0.52f, 0.27f), (hNorm - 0.15f) / 0.27f);
                    else
                        c = Color.Lerp(new Color(0.36f, 0.43f, 0.33f), new Color(0.52f, 0.53f, 0.49f), Mathf.Clamp01((hNorm - 0.42f) / 0.35f));

                    c *= light;
                    if (tx % 32 == 0 || ty % 32 == 0)
                        c = Color.Lerp(c, new Color(0.85f, 0.92f, 1f), 0.10f);

                    c.a = 1f;
                    pixels[ty * MinimapResolution + tx] = c;
                }
            }

            minimapTerrainTex.SetPixels32(pixels);
            minimapTerrainTex.Apply(false);
        }

        private void UpdateZoneOverlayTexture(float minX, float minZ, float sizeX, float sizeZ)
        {
            ZoneManager zm = ZoneManager.Instance;
            if (zm == null || minimapZoneTex == null || zoneOverlayPixels == null)
                return;

            Vector3 curC = zm.CurrentCenter;
            float curR = zm.CurrentRadius;
            Vector3 nxtC = zm.NextCenter;
            float nxtR = zm.NextRadius;

            if ((curC - cachedZoneCenter).sqrMagnitude < 0.04f &&
                Mathf.Abs(curR - cachedZoneRadius) < 0.1f &&
                (nxtC - cachedNextZoneCenter).sqrMagnitude < 0.04f &&
                Mathf.Abs(nxtR - cachedNextZoneRadius) < 0.1f)
                return;

            cachedZoneCenter = curC;
            cachedZoneRadius = curR;
            cachedNextZoneCenter = nxtC;
            cachedNextZoneRadius = nxtR;

            float worldPerPixel = Mathf.Max(sizeX, sizeZ) / MinimapResolution;
            float blueRingHalfWidth = worldPerPixel * 1.6f;
            float safeRingHalfWidth = worldPerPixel * 1.25f;

            for (int ty = 0; ty < MinimapResolution; ty++)
            {
                float wz = minZ + (ty / (MinimapResolution - 1f)) * sizeZ;
                for (int tx = 0; tx < MinimapResolution; tx++)
                {
                    float wx = minX + (tx / (MinimapResolution - 1f)) * sizeX;
                    float dxCur = wx - curC.x;
                    float dzCur = wz - curC.z;
                    float distCur = Mathf.Sqrt(dxCur * dxCur + dzCur * dzCur);

                    float dxNxt = wx - nxtC.x;
                    float dzNxt = wz - nxtC.z;
                    float distNxt = Mathf.Sqrt(dxNxt * dxNxt + dzNxt * dzNxt);

                    Color32 px = new Color32(0, 0, 0, 0);
                    if (distCur > curR)
                        px = new Color32(18, 92, 232, 92);

                    if (Mathf.Abs(distCur - curR) <= blueRingHalfWidth)
                        px = new Color32(55, 175, 255, 250);

                    if (Mathf.Abs(distNxt - nxtR) <= safeRingHalfWidth)
                        px = new Color32(255, 255, 255, 242);

                    zoneOverlayPixels[ty * MinimapResolution + tx] = px;
                }
            }

            minimapZoneTex.SetPixels32(zoneOverlayPixels);
            minimapZoneTex.Apply(false);
        }

        private void BuildBluePlayerMarkerTexture()
        {
            const int size = 32;
            bluePlayerMarkerTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            bluePlayerMarkerTex.wrapMode = TextureWrapMode.Clamp;
            Color32[] pixels = new Color32[size * size];

            Vector2 tip = new Vector2(15.5f, 28.5f);
            Vector2 left = new Vector2(5.5f, 4.5f);
            Vector2 notch = new Vector2(15.5f, 10.5f);
            Vector2 right = new Vector2(25.5f, 4.5f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = Mathf.Min(
                        DistanceToTriangle(p, tip, left, notch),
                        DistanceToTriangle(p, tip, notch, right));

                    if (d <= 0f)
                        pixels[y * size + x] = new Color32(28, 148, 255, 255); // Vibrant Blue player arrow
                    else if (d <= 1.6f)
                        pixels[y * size + x] = new Color32(255, 255, 255, 255); // Crisp white rim
                    else if (d <= 2.7f)
                        pixels[y * size + x] = new Color32(8, 16, 28, 220); // Dark contrast halo
                    else
                        pixels[y * size + x] = new Color32(0, 0, 0, 0);
                }
            }

            bluePlayerMarkerTex.SetPixels32(pixels);
            bluePlayerMarkerTex.Apply(false);
        }

        private static float DistanceToTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            Vector2 e0 = b - a, e1 = c - b, e2 = a - c;
            Vector2 v0 = p - a, v1 = p - b, v2 = p - c;
            Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Vector2.Dot(e0, e0));
            Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Vector2.Dot(e1, e1));
            Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Vector2.Dot(e2, e2));
            float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            Vector2 d = Vector2.Min(
                Vector2.Min(new Vector2(Vector2.Dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x)),
                            new Vector2(Vector2.Dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x))),
                new Vector2(Vector2.Dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x)));
            return -Mathf.Sqrt(d.x) * Mathf.Sign(d.y);
        }

        private void GetWorldBounds(out float minX, out float minZ, out float sizeX, out float sizeZ)
        {
            Terrain t = Terrain.activeTerrain;
            if (t != null && t.terrainData != null)
            {
                Vector3 pos = t.transform.position;
                Vector3 s = t.terrainData.size;
                minX = pos.x;
                minZ = pos.z;
                sizeX = Mathf.Max(10f, s.x);
                sizeZ = Mathf.Max(10f, s.z);
                return;
            }

            minX = 0f;
            minZ = 0f;
            sizeX = 220f;
            sizeZ = 220f;
        }

        private Vector3 GetPlayerWorldPosition()
        {
            if (localHealth != null)
                return localHealth.transform.position;
            if (localCamera != null)
                return localCamera.transform.position;
            return new Vector3(110f, 0f, 110f);
        }

        private static Vector2 WorldToMinimapPoint(Vector3 worldPos, Rect mapRect, float minX, float minZ, float sizeX, float sizeZ)
        {
            float u = Mathf.Clamp01((worldPos.x - minX) / sizeX);
            float v = Mathf.Clamp01((worldPos.z - minZ) / sizeZ);
            return new Vector2(mapRect.x + u * mapRect.width, mapRect.y + (1f - v) * mapRect.height);
        }

        private static void DrawDottedGuideLine(Vector2 from, Vector2 to, int dotCount)
        {
            GUI.color = new Color(1f, 1f, 1f, 0.72f);
            for (int i = 1; i <= dotCount; i++)
            {
                float t = i / (float)(dotCount + 1);
                Vector2 pt = Vector2.Lerp(from, to, t);
                GUI.DrawTexture(new Rect(pt.x - 1.5f, pt.y - 1.5f, 3f, 3f), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
        }

        private static void DrawSolidRect(Rect rect, Color color)
        {
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = prev;
        }

        private static void DrawBorderRect(Rect rect, Color color)
        {
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, 1f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x, rect.y, 1f, rect.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.xMax - 1f, rect.y, 1f, rect.height), Texture2D.whiteTexture);
            GUI.color = prev;
        }

        private static void DrawShadowLabel(Rect rect, string text, GUIStyle style, Color textColor)
        {
            Color prev = style.normal.textColor;
            style.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
            GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, style);
            style.normal.textColor = textColor;
            GUI.Label(rect, text, style);
            style.normal.textColor = prev;
        }

        private static string CardinalForAngle(int normDeg, out bool isMajor)
        {
            switch (normDeg)
            {
                case 0: isMajor = true; return "N";
                case 45: isMajor = true; return "NE";
                case 90: isMajor = true; return "E";
                case 135: isMajor = true; return "SE";
                case 180: isMajor = true; return "S";
                case 225: isMajor = true; return "SW";
                case 270: isMajor = true; return "W";
                case 315: isMajor = true; return "NW";
                default: isMajor = false; return normDeg.ToString();
            }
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
