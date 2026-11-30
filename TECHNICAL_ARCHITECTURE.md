# 6Arena — Technical Architecture

## 1. Engine & Toolchain
- **Engine:** Unity `6000.3.23f1` (Unity 6.3 LTS), `netstandard2.1`
- **Render Pipeline:** URP `17.3.0` (Forward+ renderer with SSAO on PC)
- **Input:** Unity Input System (`com.unity.inputsystem` `1.20.0`) with runtime rebinding overrides persisted to JSON
- **Networking:** Unity Netcode for GameObjects (`com.unity.netcode.gameobjects` 2.x) + Unity Transport (`com.unity.transport`)

## 2. Project Directory Layout
```
Assets/6Arena/
  Art/          # Characters, Weapons, Environment, Terrain, Materials, Textures, Animations, VFX
  Audio/        # Synthesized WAV banks: Weapons, Footsteps, Environment, UI
  Prefabs/      # Characters, Weapons, Environment, Gameplay, UI
  Scenes/       # MainMenu, Lobby, Battlefield, Training
  Scripts/
    Core/           # Constants, enums, ScriptableObjects, MatchConfig, SceneFlow
    Player/         # Player identity, FP/TP presentation rig, camera rig
    Movement/       # Kinematic/CharacterController prediction, sprint/slide/crouch/slope
    Weapons/        # Weapon state machine, recoil, sway, reload, ADS, FX
    Combat/         # Hitboxes, lag compensation history, ballistics, penetration
    Health/         # Health, helmet/body armor, damage events, spectator state
    Multiplayer/    # NGO NetworkManager wrapper, LAN discovery, prediction/interpolation
    DedicatedServer/# Headless bootstrap, CLI args, logging, admin commands, slotless server
    Environment/    # Doors, destructibles, weather, wind/clouds, spawn points
    Audio/          # Spatial audio pool, surface footsteps, indoor reverb, occlusion
    UI/             # Menus, Lobby, 3D Weapon Select, HUD, Minimap, Compass, Killcam, Settings
    Settings/       # Graphics presets (LOW/MED/HIGH/ULTRA), Audio, Controls persistence
    Utilities/      # ObjectPool, RingBuffer, MathHelpers
  Editor/       # Procedural asset generators, scene builders, build pipeline
  Settings/     # URP quality pipeline assets, AudioMixer, InputActions
  Resources/    # Runtime-loaded ScriptableObject registries and defaults
```

## 3. Networking & Dedicated Server Architecture
- **Topology:** Dedicated authoritative server (`NetworkManager.StartServer()`) + 2–6 remote player clients (`NetworkManager.StartClient()`). The dedicated server does **not** spawn a player avatar for itself and consumes **0** player slots.
- **Tick & Sync Rates:**
  - Physics & Server Simulation Tick: **60 Hz** (`fixedDeltaTime = 1/60s`).
  - Client Input Send Rate: **60 Hz** (tick-stamped `PlayerInputState` RPCs / buffer).
  - Server Snapshot Broadcast: **30 Hz** (authoritative `PlayerNetState` with server tick, position, velocity, yaw/pitch, posture, stamina).
- **Client-Side Prediction & Reconciliation:**
  - Local player simulates movement immediately on the client using shared deterministic movement logic (`MovementSimulator.Step(...)`), storing `(tick, input, predictedState)` in a ring buffer.
  - When authoritative `PlayerNetState` arrives from the server for `lastProcessedTick`, the client compares predicted position vs. authoritative position; if error exceeds epsilon (`0.05m`), it snaps and replays unacknowledged inputs forward.
- **Remote Player Interpolation:**
  - Remote players render `~100 ms` behind latest server snapshot using Hermite/linear interpolation + animator velocity smoothing.
- **Authoritative Combat & Lag Compensation:**
  - Clients send `FireRequest(tick, origin, direction, weaponSlot)` to server.
  - Server validates: alive state, weapon ownership, ammo > 0, not reloading, fire-rate cooldown elapsed, anti-teleport movement bounds.
  - Server rewinds remote player hitbox colliders in a rolling `1.0s` `HitboxHistoryBuffer` to `clientTick` (clamped to max `250ms` rewind) before raycasting, then resolves head/body/limb hit zones, distance falloff, armor mitigation, and material penetration.
- **LAN Discovery:**
  - Dedicated server runs a lightweight UDP broadcast responder on port `47777` returning JSON server metadata (`serverName`, `mapName`, `currentPlayers`, `maxPlayers`, `gamePort`, `matchState`).
  - Clients broadcast discovery probes on `255.255.255.255:47777` (and subnet broadcast addresses) and also support direct IP + port entry.

## 4. Dedicated Server Execution Model
- **Primary Target:** Windows Dedicated Server (`UNITY_SERVER` / `StandaloneBuildSubtarget.Server`) when the Unity Hub Windows Dedicated Server module is present.
- **Compatible Fallback:** Windows Standalone Player built with graphics/audio gracefully disabled when launched with `-batchmode -nographics -server --port 7777 --maxPlayers 6`.
- Both paths execute the exact same `DedicatedServerBootstrap` component, writing structured logs to `Logs/6ArenaServer_<timestamp>.log`.
