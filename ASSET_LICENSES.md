# 6Arena — Asset Licenses & Provenance

All assets in **6Arena** are original or built on official Unity packages. No unauthorized third-party or paid store assets are used.

| Asset Category | Source / Generation Method | License | Location |
|---|---|---|---|
| Engine & Core Packages | Unity Technologies (`URP`, `Input System`, `AI Navigation`, `UGUI`, `Netcode for GameObjects`, `Unity Transport`) | Unity Companion License / Unity Package License | `Packages/manifest.json` |
| Terrain & Environment Textures | Procedurally synthesized by C# Editor generators (and Python `numpy`/`Pillow` where used) | Original (Project-Owned) | `Assets/6Arena/Art/Textures/`, `Assets/6Arena/Art/Terrain/` |
| 3D Character Models & Rigs | Procedurally constructed rigged humanoid meshes & Unity `HumanAvatar` via C# Editor pipeline | Original (Project-Owned) | `Assets/6Arena/Art/Characters/` |
| 3D Weapon Models | Procedurally constructed multi-part meshes (AR, SMG, Sniper, Shotgun, Pistol) via C# Editor pipeline | Original (Project-Owned) | `Assets/6Arena/Art/Weapons/` |
| Environment Props & Buildings | Procedurally constructed stylized low-poly architectural, rock, and cover meshes via C# Editor pipeline | Original (Project-Owned) | `Assets/6Arena/Art/Environment/` |
| Animations | Procedurally authored `AnimationClip` curves & layered `AnimatorController` via C# Editor pipeline | Original (Project-Owned) | `Assets/6Arena/Art/Animations/` |
| Audio (Weapons, Footsteps, UI, Ambience) | Procedurally synthesized WAV files via Python (`numpy`/`scipy`) DSP | Original (Project-Owned) | `Assets/6Arena/Audio/` |
| VFX & Materials | URP Lit / Particles shaders & procedural textures | Original (Project-Owned) | `Assets/6Arena/Art/Materials/`, `Assets/6Arena/Art/VFX/` |
