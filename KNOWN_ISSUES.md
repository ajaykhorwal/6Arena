# 6Arena — Known Issues

**Last Updated:** 2026-11-30 14:37

| ID | Severity | Status | Description | Resolution |
|----|----------|--------|-------------|------------|
| KI-001 | Medium | ✅ RESOLVED | `SurfaceType.cs` duplicate enum collision | Deleted; replaced with `GameEnums.cs` |
| KI-002 | Low | ✅ RESOLVED | ArenaProjectSetup Transport check returning False | Fixed: use `GetAllRegisteredPackages()` |
| KI-003 | Medium | ✅ RESOLVED | TimeManager.asset not persisting 60 Hz | Fixed: SerializedObject write with rational fractions |
| KI-004 | High | ✅ RESOLVED | Physics collision matrix wrong on disk | Fixed 2026-11-29 23:16 — correct hex written, all 7 pairs verified |
| KI-005 | Low | ✅ RESOLVED | QualitySettings.asset only had Mobile/PC levels | Fixed by ArenaQualitySetup.cs: 4 URP presets created |
| KI-006 | Medium | 🔵 KNOWN | No Windows Dedicated Server module | User must install via Unity Hub. Fallback: headless standalone with `-batchmode -nographics -server --port 7777` |
| KI-007 | Low | 🔵 KNOWN | Git LFS MSYS EPERM in sandbox | Use host (non-sandboxed) terminal for all git operations |
| KI-008 | Low | 🔵 KNOWN | `dotnet build` MSB4184 registry error in sandbox | Not a Unity compilation error. Unity Editor is authoritative compiler. |
| KI-009 | High | 🔵 OPEN | An Editor log records Battlefield generation completing and saving the scene, but also contains three "Destroying assets is not permitted" errors from the prior generator implementation. The current generator now avoids destroying persistent assets and reuses generated paths; its latest Unity Tundra compilation completed successfully. Current code has not been run against the saved scene. | In the existing Unity Editor, run `6Arena > Generate Battlefield`, then `6Arena > Validate Battlefield`. Review Console and Game view; do not start Phase 3 until those checks pass. |
| KI-010 | Medium | 🔵 OPEN | Unity logged repeated warnings that the three URP/Lit tree prefabs should use `Nature/Soft Occlusion`. Visual impact is unknown; no Game-view inspection was possible. | Inspect the trees at close and far distances in Game view. Keep the warning documented unless the shader/billboard behavior is confirmed and a supported fix is available. |
| KI-011 | High | 🔵 OPEN | The saved `BattlefieldVolumeProfile.asset` contains four null component references. The current generator removes null entries and persists the volume components, but regeneration has not been performed. | Run the generator, then `6Arena > Validate Battlefield` and confirm the Volume Profile is populated in the Editor. |
