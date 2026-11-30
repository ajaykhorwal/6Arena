# 6Arena — Development Roadmap

## Phase 1 — Project Foundation
- [x] Inspect Unity version (`6000.3.23f1`), URP (`17.3.0`), installed packages, disk space, and external tools.
- [x] Create modular `Assets/6Arena` folder architecture.
- [x] Establish living documentation (`PROJECT_STATUS.md`, `DEVELOPMENT_ROADMAP.md`, `TECHNICAL_ARCHITECTURE.md`, `KNOWN_ISSUES.md`, `ASSET_LICENSES.md`, `LAN_SETUP_GUIDE.md`).
- [ ] Install `com.unity.netcode.gameobjects` (2.x) and `com.unity.transport`.
- [ ] Configure Layers, Tags, Physics Collision Matrix, `runInBackground = true`, and URP Quality Presets (`LOW`, `MEDIUM`, `HIGH`, `ULTRA`).
- [ ] Configure Assembly Definitions (`6Arena.Core`, `6Arena.Runtime`, `6Arena.Editor`) and create initial Git baseline commit.

## Phase 2 — Map and Environment (`Battlefield` Scene)
- [x] Generate the Battlefield scene, TerrainData, terrain layers/textures, structure and vegetation assets. Editor.log records generation completion; the scene and generated files exist.
- [x] Enable `Assets/6Arena/Scenes/Battlefield/Battlefield.unity` in Build Settings.
- [x] Compile the current Editor generator revision in Unity; the latest Editor log reports a successful Tundra build.
- [ ] Inspect terrain variation, ridges, valleys, slopes, and tactical combat lanes in the saved scene.
- [ ] Confirm terrain textures/materials and all generated structures, rocks, boulders, and cover are correctly placed and collision-enabled.
- [ ] Confirm the three tree types, bushes, and grass render and are distributed correctly; LOD and wind behavior are not yet verified.
- [ ] Confirm six spawn points are distinct, clear of obstacles, and NavMesh-reachable.
- [ ] Verify lighting, fog, skybox, and the persisted URP Volume Profile; clouds, particles, and weather are not implemented/verified.
- [ ] Inspect the saved scene hierarchy and Game view; no Unity window was exposed for this continuation.
- [ ] Run `6Arena > Generate Battlefield` once with the stabilized source, then run `6Arena > Validate Battlefield`.
- [ ] Confirm NavMesh bounds, terrain collision, and prop colliders in the saved scene.
- [ ] Resolve or characterize the `Nature/Soft Occlusion` warnings and verify the saved Volume Profile has non-null components.
- [ ] **Phase gate:** Do not start Phase 3 until regeneration, validation, Console review, and visual inspection succeed.

## Phase 3 — Characters and Movement
- [ ] Procedural rigged humanoid tactical soldier meshes (6 distinguishable tactical colorways/loadouts) with Unity Humanoid `Avatar` and bone hierarchy.
- [ ] Separate first-person arms/rig and third-person full-body model presentation.
- [ ] Procedural + keyframed animation clips (`Idle`, `Walk`, `Run`, `Sprint`, `TacticalSprint`, `Jump`, `Land`, `Crouch`, `Aim`, `Fire`, `Reload`, `WeaponSwitch`, `HitReact`, `Death`, `Spectate`) and layered Animator Controller (lower-body locomotion + upper-body combat).
- [ ] Responsive movement controller: acceleration/deceleration, stamina, tactical sprint, jump, crouch, slide, slope handling, camera bob/sway, ADS transitions.

## Phase 4 — Weapon System
- [ ] 5 procedural high-detail 3D weapon models + PBR textures: Assault Rifle, SMG, Sniper Rifle, Shotgun, Standard Pistol.
- [ ] `WeaponStatsSO` ScriptableObjects for all 5 weapons.
- [ ] Firing modes, recoil patterns, weapon sway, muzzle flash, tracers, shell/smoke VFX, ADS + magnified sniper scope overlay.
- [ ] Magazine tracking, reload timing, primary/secondary switching (`1` / `2`).
- [ ] 3D Weapon Selection UI with live rotating 3D weapon preview and stat bars.

## Phase 5 — Combat, Health & Survival
- [ ] Hitbox hierarchy (`Head`, `Body`, `Limb`) with damage multipliers and armor mitigation (helmet + body armor).
- [ ] Server-authoritative raycast/ballistic hit validation with lag-compensated historical hitbox rewind buffer.
- [ ] Distance-based damage falloff, shotgun multi-pellet spread, and material-aware bullet penetration.
- [ ] Health, armor, directional damage indicators, elimination state, death animations, kill feed, and last-player-standing FFA rules (with kill + health tie-breaker).

## Phase 6 — Multiplayer & Dedicated LAN Server
- [ ] Unity Netcode for GameObjects + Unity Transport configuration (authoritative server topology, 60 Hz simulation / 30 Hz state sync).
- [ ] Headless dedicated server bootstrap (`-batchmode -nographics -server` / `UNITY_SERVER`) occupying 0 player slots.
- [ ] Client-side prediction & server reconciliation for local movement; snapshot interpolation for remote players.
- [ ] UDP LAN broadcast discovery (`47777`) + manual IP/port fallback.
- [ ] Lobby scene: player list, ready states, weapon selection, host controls (start, restart, kick, match duration), pre-match countdown, weapon lock on start.

## Phase 7 — Advanced Gameplay Systems
- [ ] Spectator mode (cycle living players) and rolling-buffer Killcam replay.
- [ ] Server-synchronized destructible props (breakable glass windows, wooden crates/barriers) + pooled bullet decals/impacts.
- [ ] Spatial 3D audio engine: synthesized weapon profiles per gun, surface-specific footsteps, indoor/outdoor reverb zones, occlusion, distance attenuation.
- [ ] Minimap, compass, hit markers, match stats tracking.

## Phase 8 — UI & Presentation
- [ ] Main Menu (`Play`, `Join LAN`, `Settings`, `Controls`, `Exit`).
- [ ] Lobby & 3D Weapon Selection screen.
- [ ] Tactical In-Game HUD, Scoreboard (`Tab`), Pause Menu (`Esc`), Spectator/Killcam HUD, Match Results screen.
- [ ] Rebindable Input System controls and Audio/Graphics settings persistence.

## Phase 9 — Optimization & Profiling
- [ ] Object pooling (tracers, decals, impacts, audio sources, shell casings).
- [ ] LODGroups, static/dynamic batching, GPU instancing, Unity Occlusion Culling bake.
- [ ] Client & dedicated server CPU/memory/network bandwidth profiling and `PERFORMANCE_REPORT.md`.

## Phase 10 — Final Builds & LAN Verification
- [ ] Automated build script for Windows Player (`6Arena.exe`) and Windows Dedicated Server (`6ArenaServer.exe`).
- [ ] Single-player, multi-client loopback, and multi-PC Wi-Fi/Ethernet LAN verification tests.
