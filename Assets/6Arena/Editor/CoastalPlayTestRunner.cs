using System;
using System.IO;
using System.Text;
using SixArena.Movement;
using SixArena.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SixArena.Editor
{
    /// <summary>
    /// Runs an automated Play Mode gameplay, camera, obstacle-collision, and
    /// coastline-boundary test on Battlefield.unity using the realistic SciFiSoldier prefab.
    /// Does not modify saved scenes or prefabs.
    /// </summary>
    [InitializeOnLoad]
    public static class CoastalPlayTestRunner
    {
        private const string ScenePath = "Assets/6Arena/Scenes/Battlefield/Battlefield.unity";
        private const string SoldierPrefabPath = "Assets/6Arena/Prefabs/Characters/Realistic/SciFiSoldier.prefab";
        private const string PlayTestVersion = "CoastalPlayTest_v1";
        private const string PlayTestVersionFile = "Logs/6Arena_PlayMode_Version.txt";
        private const string PlayTestLogFile = "Logs/6Arena_PlayMode_Test.log";
        private const string SessionFlag = "SixArena_RunCoastalPlayTest_v1";

        private enum Phase
        {
            Idle,
            Setup,
            WalkTest,
            RunTest,
            JumpTest,
            CameraTest,
            HouseWallTest,
            RockCollisionTest,
            ContainerCollisionTest,
            FenceCollisionTest,
            TowerStairClimbTest,
            WaterBoundaryTest,
            Done
        }

        private static Phase _phase = Phase.Idle;
        private static int _ticksInPhase;
        private static GameObject _soldier;
        private static CharacterMotor _motor;
        private static ThirdPersonCameraController _cameraCtrl;
        private static CharacterAnimationDriver _animDriver;
        private static Camera _previewCamera;
        private static Vector3 _startPos;
        private static float _peakY;
        private static float _startCamYaw;
        private static readonly StringBuilder _log = new StringBuilder();
        private static bool _allPassed = true;

        static CoastalPlayTestRunner()
        {
            EditorApplication.delayCall += OnEditorDelayCall;
        }

        [MenuItem("6Arena/Run Coastal Play Mode Test", priority = 14)]
        public static void StartCoastalPlayModeTest()
        {
            if (EditorApplication.isPlaying)
                return;

            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            SessionState.SetBool(SessionFlag, true);
            EditorApplication.EnterPlaymode();
        }

        public static void ScheduleOneShotAfterGeneration()
        {
            string doneVersion = File.Exists(PlayTestVersionFile) ? File.ReadAllText(PlayTestVersionFile).Trim() : "";
            if (doneVersion == PlayTestVersion)
                return;

            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            {
                SessionState.SetBool(SessionFlag, true);
                EditorApplication.delayCall += () =>
                {
                    if (!EditorApplication.isPlayingOrWillChangePlaymode && SessionState.GetBool(SessionFlag, false))
                        EditorApplication.EnterPlaymode();
                };
            }
        }

        private static void OnEditorDelayCall()
        {
            if (!EditorApplication.isPlaying || !SessionState.GetBool(SessionFlag, false))
                return;

            SessionState.SetBool(SessionFlag, false);
            _log.Clear();
            _log.AppendLine("6Arena Coastal Play Mode Test - " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            _allPassed = true;
            _phase = Phase.Setup;
            _ticksInPhase = 0;
            EditorApplication.update += TickPlayTest;
        }

        private static void TickPlayTest()
        {
            if (!EditorApplication.isPlaying)
            {
                Cleanup();
                return;
            }

            float dt = 1f / 60f;
            _ticksInPhase++;

            switch (_phase)
            {
                case Phase.Setup:
                    SetupSoldier();
                    break;

                case Phase.WalkTest:
                    SimulateCommand(new CharacterCommand { Move = Vector2.up, WalkHeld = true }, 0f, 0f, dt);
                    if (_ticksInPhase >= 25)
                    {
                        float walked = Vector3.Distance(_startPos, _soldier.transform.position);
                        Record("WalkTest", walked > 0.45f, $"Moved {walked:F2}m while walking");
                        NextPhase(Phase.RunTest);
                    }
                    break;

                case Phase.RunTest:
                    SimulateCommand(new CharacterCommand { Move = Vector2.up, SprintHeld = true }, 0f, 0f, dt);
                    if (_ticksInPhase >= 25)
                    {
                        float ran = Vector3.Distance(_startPos, _soldier.transform.position);
                        Record("RunSprintTest", ran > 1.35f, $"Moved {ran:F2}m while sprinting");
                        NextPhase(Phase.JumpTest);
                    }
                    break;

                case Phase.JumpTest:
                    var jumpCmd = new CharacterCommand { JumpPressed = (_ticksInPhase == 1) };
                    SimulateCommand(jumpCmd, 0f, 0f, dt);
                    _peakY = Mathf.Max(_peakY, _soldier.transform.position.y);
                    if (_ticksInPhase >= 35)
                    {
                        float lift = _peakY - _startPos.y;
                        Record("JumpTest", lift > 0.40f, $"Jump vertical lift={lift:F2}m");
                        NextPhase(Phase.CameraTest);
                    }
                    break;

                case Phase.CameraTest:
                    SimulateCommand(default, 14f, -6f, dt);
                    if (_ticksInPhase >= 15)
                    {
                        float yawDelta = Mathf.Abs(Mathf.DeltaAngle(_startCamYaw, _cameraCtrl.Yaw));
                        bool camMoved = yawDelta > 8f && _cameraCtrl.PlayerCamera != null;
                        Record("CameraTest", camMoved, $"Camera yaw delta={yawDelta:F1}deg");
                        TeleportToFrontOf("SixArena_GeneratedBattlefield/Structures/House_NW_Outpost", new Vector3(2.8f, 0f, -5.4f), Vector3.forward);
                        NextPhase(Phase.HouseWallTest);
                    }
                    break;

                case Phase.HouseWallTest:
                    SimulateCommand(new CharacterCommand { Move = Vector2.up, SprintHeld = true }, 0f, 0f, dt);
                    if (_ticksInPhase >= 30)
                    {
                        float dist = Vector3.Distance(_startPos, _soldier.transform.position);
                        bool blocked = dist < 2.3f;
                        Record("HouseWallCollision", blocked, $"Soldier stopped against House wall (travel={dist:F2}m)");
                        TeleportToFrontOf("SixArena_GeneratedBattlefield/Structures/LargeRocks/LargeRock_01", new Vector3(0f, 0f, -3.5f), Vector3.forward);
                        NextPhase(Phase.RockCollisionTest);
                    }
                    break;

                case Phase.RockCollisionTest:
                    SimulateCommand(new CharacterCommand { Move = Vector2.up, SprintHeld = true }, 0f, 0f, dt);
                    if (_ticksInPhase >= 30)
                    {
                        float dist = Vector3.Distance(_startPos, _soldier.transform.position);
                        bool blocked = dist < 2.6f;
                        Record("LargeRockCollision", blocked, $"Soldier blocked by LargeRock (travel={dist:F2}m)");
                        TeleportToFrontOf("SixArena_GeneratedBattlefield/Structures/ShippingContainer_Central_Olive", new Vector3(-3.0f, 0f, 0f), Vector3.right);
                        NextPhase(Phase.ContainerCollisionTest);
                    }
                    break;

                case Phase.ContainerCollisionTest:
                    SimulateCommand(new CharacterCommand { Move = Vector2.up, SprintHeld = true }, 0f, 0f, dt);
                    if (_ticksInPhase >= 30)
                    {
                        float dist = Vector3.Distance(_startPos, _soldier.transform.position);
                        bool blocked = dist < 2.3f;
                        Record("ShippingContainerCollision", blocked, $"Soldier blocked by Container (travel={dist:F2}m)");
                        TeleportToFrontOf("SixArena_GeneratedBattlefield/Structures/Fences/Fence_07", new Vector3(0f, 0f, -2.5f), Vector3.forward);
                        NextPhase(Phase.FenceCollisionTest);
                    }
                    break;

                case Phase.FenceCollisionTest:
                    SimulateCommand(new CharacterCommand { Move = Vector2.up, SprintHeld = true }, 0f, 0f, dt);
                    if (_ticksInPhase >= 28)
                    {
                        float dist = Vector3.Distance(_startPos, _soldier.transform.position);
                        bool blocked = dist < 2.6f;
                        Record("FenceCollision", blocked, $"Soldier blocked by Fence (travel={dist:F2}m)");
                        TeleportToFrontOf("SixArena_GeneratedBattlefield/Structures/SniperTower_SW_Timber", new Vector3(-3.6f, 0f, 3.0f), Vector3.back);
                        NextPhase(Phase.TowerStairClimbTest);
                    }
                    break;

                case Phase.TowerStairClimbTest:
                    SimulateCommand(new CharacterCommand { Move = Vector2.up, SprintHeld = true }, 0f, 0f, dt);
                    if (_ticksInPhase >= 45)
                    {
                        float climbY = _soldier.transform.position.y - _startPos.y;
                        bool climbed = climbY > 1.35f;
                        Record("SniperTowerStairClimb", climbed, $"Soldier ascended SniperTower stairs (deltaY=+{climbY:F2}m)");
                        PlaceNearBeachFacingOcean();
                        NextPhase(Phase.WaterBoundaryTest);
                    }
                    break;

                case Phase.WaterBoundaryTest:
                    SimulateCommand(new CharacterCommand { Move = Vector2.up, SprintHeld = true }, 0f, 0f, dt);
                    if (_ticksInPhase >= 55)
                    {
                        float radius = Vector2.Distance(new Vector2(_soldier.transform.position.x, _soldier.transform.position.z), new Vector2(110f, 110f));
                        float theta = Mathf.Atan2(_soldier.transform.position.z - 110f, _soldier.transform.position.x - 110f);
                        float coastR = ArenaTerrainGenerator.GetOrganicCoastRadius(theta);
                        bool stayedOnLand = _soldier.transform.position.y > 4.05f && radius < coastR;
                        Record("CoastlineWaterBoundary", stayedOnLand, $"Stopped before water (posY={_soldier.transform.position.y:F2}, r={radius:F1}m < coastR={coastR:F1}m)");
                        _phase = Phase.Done;
                    }
                    break;

                case Phase.Done:
                    _log.AppendLine($"PlayModeSummary: {(_allPassed ? "ALL PASSED" : "FAILED")}");
                    Directory.CreateDirectory("Logs");
                    File.WriteAllText(PlayTestLogFile, _log.ToString());
                    File.WriteAllText(PlayTestVersionFile, PlayTestVersion);
                    Debug.Log("[CoastalPlayTest] " + _log);
                    Cleanup();
                    EditorApplication.ExitPlaymode();
                    break;
            }
        }

        private static void SetupSoldier()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPrefabPath);
            if (prefab == null)
            {
                Record("SetupSoldier", false, "Missing SciFiSoldier prefab");
                _phase = Phase.Done;
                return;
            }

            var previewObj = GameObject.Find("BattlefieldPreviewCamera");
            if (previewObj != null)
            {
                _previewCamera = previewObj.GetComponent<Camera>();
                if (_previewCamera != null) _previewCamera.enabled = false;
            }

            var spawn = GameObject.Find("Spawn_SW_OpenValley")?.transform;
            Vector3 spawnPos = spawn != null ? spawn.position + Vector3.up * 0.05f : new Vector3(72f, 10f, 75f);
            Quaternion spawnRot = spawn != null ? spawn.rotation : Quaternion.identity;

            _soldier = UnityEngine.Object.Instantiate(prefab, spawnPos, spawnRot);
            _soldier.name = "Temp_PlayTest_Soldier";
            _soldier.GetComponent<CharacterOwnership>()?.SetOwnership(0, true);

            var driver = _soldier.GetComponent<LocalCharacterDriver>();
            if (driver != null) driver.enabled = false;
            var inputSrc = _soldier.GetComponent<CharacterInputSource>();
            if (inputSrc != null) inputSrc.enabled = false;

            _motor = _soldier.GetComponent<CharacterMotor>();
            _cameraCtrl = _soldier.GetComponent<ThirdPersonCameraController>();
            _animDriver = _soldier.GetComponent<CharacterAnimationDriver>();

            Record("SetupSoldier", _motor != null && _cameraCtrl != null, $"Spawned at {spawnPos:F1}");
            NextPhase(Phase.WalkTest);
        }

        private static void SimulateCommand(CharacterCommand cmd, float lookX, float lookY, float dt)
        {
            if (_motor == null || _cameraCtrl == null) return;
            _cameraCtrl.ApplyLook(new Vector2(lookX, lookY), cmd.AimHeld);
            _motor.Simulate(cmd, _cameraCtrl.Yaw, dt);
            _animDriver?.Synchronize(cmd, _motor, dt);
            _cameraCtrl.Follow();
        }

        private static void NextPhase(Phase next)
        {
            _phase = next;
            _ticksInPhase = 0;
            if (_soldier != null)
            {
                _startPos = _soldier.transform.position;
                _peakY = _startPos.y;
            }
            if (_cameraCtrl != null)
                _startCamYaw = _cameraCtrl.Yaw;
        }

        private static void TeleportToFrontOf(string objectPath, Vector3 offset, Vector3 faceDir)
        {
            var target = GameObject.Find(objectPath);
            var terrain = Terrain.activeTerrain;
            if (target == null || terrain == null || _motor == null) return;
            Vector3 worldPos = target.transform.position + target.transform.TransformDirection(offset);
            worldPos.y = terrain.SampleHeight(worldPos) + 0.25f;
            Vector3 worldDir = target.transform.TransformDirection(faceDir);
            worldDir.y = 0f;
            Quaternion rot = Quaternion.LookRotation(worldDir.normalized, Vector3.up);
            _motor.ResetMotion(worldPos, rot);
            ForceCameraYaw(rot.eulerAngles.y);
        }

        private static void PlaceNearBeachFacingOcean()
        {
            var terrain = Terrain.activeTerrain;
            if (terrain == null || _motor == null) return;
            float rad = 200f * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad));
            float coastR = ArenaTerrainGenerator.GetOrganicCoastRadius(rad);
            Vector3 pos = new Vector3(110f + dir.x * (coastR - 7f), 0f, 110f + dir.z * (coastR - 7f));
            pos.y = terrain.SampleHeight(pos) + 0.06f;
            Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);
            _motor.ResetMotion(pos, rot);
            ForceCameraYaw(rot.eulerAngles.y);
        }

        private static void ForceCameraYaw(float yawDeg)
        {
            if (_cameraCtrl == null) return;
            var field = typeof(ThirdPersonCameraController).GetField("yaw",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            field?.SetValue(_cameraCtrl, yawDeg);
        }

        private static void Record(string testName, bool passed, string details)
        {
            if (!passed) _allPassed = false;
            _log.AppendLine($"[{(passed ? "PASS" : "FAIL")}] {testName}: {details}");
        }

        private static void Cleanup()
        {
            EditorApplication.update -= TickPlayTest;
            if (_soldier != null) UnityEngine.Object.DestroyImmediate(_soldier);
            if (_previewCamera != null) _previewCamera.enabled = true;
            _phase = Phase.Idle;
        }
    }
}
