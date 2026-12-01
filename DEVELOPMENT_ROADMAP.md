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
- [x] The scene has been generated and enabled in Build Settings; user-reported spawn/NavMesh validation passed, and Editor.log records a subsequent structural validation pass.
- [x] Prior `6Arena > Repair Battlefield Presentation` run logged successful terrain material/texture, lighting, atmosphere, camera, and volume repair.
- [x] Investigate tree shader warnings against installed URP 17.3: custom meshes use URP/Lit; Built-in Nature/Soft Occlusion and SpeedTree8 are not compatible substitutes. Terrain-tree advisories were still logged after the earlier repair.
- [x] Identify the previous fog/camera presentation mismatch and implement a closer preview framing and less aggressive distance fog.
- [x] Upgrade generator source to rebuild the three generated tree meshes in place with bark/foliage submeshes, brighter URP/Lit materials, instancing/shadows, and trunk capsule colliders; Unity compiled the final source, including Terrain.Flush/physics-sync ordering, successfully.
- [x] Expand structural validation for tree materials/submeshes/colliders, required landmarks, renderer state/materials, and non-empty NavMesh triangulation; the repair reuses and rebuilds the existing Navigation surface.
- [ ] In the existing Editor, run `6Arena > Repair Battlefield Presentation` once more. This applies the latest tree improvements and performs post-repair structural validation without regenerating TerrainData or rebuilding the map.
- [ ] Inspect actual Game view rendering of terrain, trees, structures, rocks, cover, lighting, and shadows; review all six Console warnings. Current user report says elevation is visible but environment details remain unclear.
- [ ] Confirm the latest post-repair structural validation, six spawns, NavMesh coverage, colliders, Volume references, and no new Console errors.
- [ ] **Phase gate:** Phase 2 remains in progress. Do not start Phase 3 until the latest repair has run and Game-view/Console inspection confirms the acceptance criteria.

## Phase 3 — Characters and Movement
- [x] Import and validate the CC0 Vuena blocky hero FBX as a Generic rig, skinned mesh, collider and reusable prefab.
- [x] Connect discovered embedded FBX clips for Idle, Walk, Run, Sprint fallback, Jump/fall fallback, Crouch fallback, Crouch Walk fallback, Aim fallback and Death fallback.
- [x] Configure and validate the `TacticalSoldier.controller` assigned to the prefab.
- [x] Implement CharacterController movement, camera-relative facing, walking/running/sprinting, jumping, gravity, slope probes, crouch, slide, and overhead clearance checks in source.
- [ ] Execute and verify movement with the local test character on the actual Battlefield terrain.
- [x] Implement separate Input System, ownership, camera, animation, motor, and health components.
- [x] Add damage, healing, death, respawn API, and clean health events.
- [x] Create and validate `Assets/6Arena/Scenes/Training/CharacterTest.unity`; Play Mode visuals and behavior remain to be tested.
- [x] Unity compilation after correction of Animator transition overload calls: Tundra build success recorded in Unity Editor.log.
- [x] Fix `ArenaQualitySetup` serialized-property assignments to use the actual property types.
- [x] Repair TacticalSoldier folder ownership recovery and preserve partial folder contents.
- [x] Replace the unreliable procedural Humanoid generator with the CC0 external FBX asset workflow.
- [x] Replace strict animation requirements with discovered clip aliases and real fallbacks.
- [x] Confirm the FBX is imported as Generic and creates a real prefab/test scene.
- [ ] Confirm Unity hot reload and Console remain free of new C#/setup errors.
- [ ] Open `Assets/6Arena/Scenes/Training/CharacterTest.unity`, enter Play Mode, and test WASD, mouse, Shift, Ctrl, Alt, Space, RMB, Escape, jump/land, crouch/slide, and camera collision.

## Phase 4 — Weapon System
- [ ] [Source written, Unity verification pending] Assult rifle ScriptableObject and raycast WeaponController.
- [ ] [Source written, Unity verification pending] Ammunition, reload, FOV aim, spread and impact damage.
- [ ] [Source written, Unity verification pending] Damageable targets and combat HUD.
- [ ] [Not tested] Play Mode firing, hit detection, reload, target elimination and ammo updates.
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
