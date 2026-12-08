using System;
using System.Collections.Generic;
using SixArena.Audio;
using SixArena.Core;
using SixArena.Multiplayer;
using SixArena.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace SixArena.Combat
{
    /// <summary>
    /// Smart autonomous AI combatant for offline Training mode only:
    /// patrols cover, traces enemies via line-of-sight + last-known-position prediction + gunfire/hit awareness,
    /// engages both the player and other bots in Free-For-All, and stays eliminated when killed (single life).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SmartTrainingBot : MonoBehaviour
    {
        public static readonly List<SmartTrainingBot> ActiveBots = new List<SmartTrainingBot>();
        public static event Action<string, string, WeaponId, bool> TrainingKillOccurred;

        private enum AiState
        {
            Patrol,
            Engage,
            TraceLastKnown,
            MoveToZone
        }

        [Header("Smart AI Settings")]
        [SerializeField, Min(10f)] private float sightRange = 80f;
        [SerializeField, Min(1f)] private float preferredMinDist = 14f;
        [SerializeField, Min(5f)] private float preferredMaxDist = 28f;
        [SerializeField, Min(1f)] private float patrolSpeed = 2.6f;
        [SerializeField, Min(1f)] private float combatSpeed = 3.4f;
        [SerializeField, Min(1f)] private float sprintSpeed = 5.4f;
        [SerializeField, Min(1f)] private float zoneCatchSpeed = 6.9f;
        [SerializeField, Min(0.08f)] private float shotInterval = 0.20f;
        [SerializeField, Min(0.2f)] private float burstCooldown = 1.25f;
        [SerializeField, Min(1)] private int shotsPerBurst = 3;
        [SerializeField, Range(1f, 25f)] private float spreadDegrees = 6.8f;
        [SerializeField, Min(1f)] private float baseDamage = 15f;
        [SerializeField] private bool allowRespawn = false;
        [SerializeField, Min(1f)] private float respawnDelay = 5.5f;

        private static readonly string[] BotCallsigns =
        {
            "BOT-ALPHA", "BOT-BRAVO", "BOT-CHARLIE", "BOT-DELTA", "BOT-ECHO"
        };

        private readonly RaycastHit[] rayHits = new RaycastHit[16];
        private CharacterHealth botHealth;
        private CharacterController controller;
        private Animator animator;
        private NavMeshAgent navAgent;
        private WeaponVisualRig weaponRig;
        private Transform weaponMount;
        private GameObject weaponVisualGo;
        private TextMesh teammateNameplate;
        private WeaponId botWeaponId = WeaponId.AssaultRifle;
        private string displayName = "BOT";

        private CharacterHealth currentTarget;
        private Vector3 lastTargetPos;
        private Vector3 lastTargetVel;
        private Vector3 patrolDestination;
        private float lastSeenTargetTime = -99f;
        private float scanTimer;
        private float strafeSign = 1f;
        private float strafeSwapTimer;
        private float patrolPauseTimer;
        private float engageMoveHoldTimer;
        private float zoneDamageTimer;
        private float zoneStuckTimer;
        private Vector3 zoneProgressAnchor;
        private float zoneSideEscapeSign = 1f;
        private bool holdAimPosition;
        private bool isReviveTeammate;
        private float teammateReviveTimer;
        private bool teammateReviveAnimationPlayed;
        private float fireTimer = 1.8f;
        private int burstRemaining;
        private float respawnTimer;
        private float verticalVelocity;
        private float spawnFreezeTimer = 5.2f;
        private bool wasDead;
        private AiState state = AiState.Patrol;
        private Vector3 prevTargetSamplePos;
        private Vector3 prevPosition;

        public CharacterHealth Health => botHealth;
        public string DisplayName => displayName;
        public bool IsReviveTeammate => isReviveTeammate;
        public float TeammateReviveProgress => isReviveTeammate ? Mathf.Clamp01(teammateReviveTimer / 3f) : 0f;

        public static bool TryGetTeammateReviveProgress(out float progress)
        {
            for (int i = 0; i < ActiveBots.Count; i++)
            {
                SmartTrainingBot bot = ActiveBots[i];
                if (bot != null && bot.isReviveTeammate && bot.teammateReviveTimer > 0f
                    && bot.botHealth != null && !bot.botHealth.IsDead)
                {
                    progress = bot.TeammateReviveProgress;
                    return true;
                }
            }

            progress = 0f;
            return false;
        }

        private void OnEnable()
        {
            if (!ActiveBots.Contains(this))
                ActiveBots.Add(this);
        }

        private void OnDisable()
        {
            ActiveBots.Remove(this);
        }

        public static void SpawnSmartBotSquad(Vector3 playerSpawnPos, PlayerNetworkController[] characterPool)
        {
            const int botCount = 5;
            if (ActiveBots.Count >= botCount)
                return;

            GameObject[] spawns = GameObject.FindGameObjectsWithTag(GameConstants.TagSpawnPoint);
            var candidateSpawns = new List<Vector3>();
            foreach (GameObject sp in spawns)
            {
                if (sp != null && Vector3.Distance(sp.transform.position, playerSpawnPos) > 12f)
                    candidateSpawns.Add(sp.transform.position);
            }

            if (candidateSpawns.Count == 0)
            {
                for (int k = 0; k < botCount; k++)
                {
                    float ang = (k / (float)botCount) * Mathf.PI * 2f;
                    candidateSpawns.Add(playerSpawnPos + new Vector3(Mathf.Cos(ang) * 32f, 0f, Mathf.Sin(ang) * 32f));
                }
            }

            for (int i = ActiveBots.Count; i < botCount; i++)
            {
                Vector3 pos = i == 0
                    ? playerSpawnPos + new Vector3(2.5f, 0f, -2.5f)
                    : candidateSpawns[(i - 1) % candidateSpawns.Count];
                pos.y = SampleGroundHeight(pos) + 0.1f;

                Vector3 lookDir = (playerSpawnPos - pos);
                lookDir.y = 0f;
                Quaternion rot = lookDir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(lookDir.normalized) : Quaternion.identity;

                GameObject prefab = null;
                WeaponStatsSO weaponStats = null;
                if (characterPool != null && characterPool.Length > 0)
                {
                    int charIdx = (i * 2 + 1) % characterPool.Length;
                    if (characterPool[charIdx] != null)
                    {
                        prefab = characterPool[charIdx].gameObject;
                        WeaponController wc = characterPool[charIdx].GetComponent<WeaponController>();
                        if (wc != null)
                            weaponStats = (i % 2 == 0) ? wc.PrimarySlotWeapon?.stats : wc.SecondarySlotWeapon?.stats;
                    }
                }

                SpawnSingleBot(i, pos, rot, prefab, weaponStats);
            }
        }

        private static SmartTrainingBot SpawnSingleBot(
            int index,
            Vector3 spawnPos,
            Quaternion spawnRot,
            GameObject characterPrefab,
            WeaponStatsSO botWeaponStats)
        {
            GameObject botGo;
            if (characterPrefab != null)
            {
                botGo = Instantiate(characterPrefab, spawnPos, spawnRot);
                DestroyIfExists<LocalCharacterDriver>(botGo);
                DestroyIfExists<PlayerNetworkController>(botGo);
                DestroyIfExists<CharacterInputSource>(botGo);
                DestroyIfExists<ThirdPersonCameraController>(botGo);
                DestroyIfExists<SixArena.Movement.CharacterMotor>(botGo);
                DestroyIfExists<WeaponController>(botGo);
                DestroyIfExists<PlayerInventoryController>(botGo);
                DestroyIfExists<PlayerInteractionController>(botGo);
                DestroyIfExists<SpectatorController>(botGo);
                DestroyIfExists<NetworkObject>(botGo);
                DestroyIfExists<CharacterAnimationDriver>(botGo);

                Transform camPivot = botGo.transform.Find("CameraPivot");
                if (camPivot != null)
                    Destroy(camPivot.gameObject);
            }
            else
            {
                botGo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                botGo.transform.SetPositionAndRotation(spawnPos, spawnRot);
            }

            string callsign = BotCallsigns[index % BotCallsigns.Length];
            botGo.name = callsign;
            SetLayerRecursive(botGo, 0);

            CharacterController cc = botGo.GetComponent<CharacterController>();
            if (cc == null)
            {
                cc = botGo.AddComponent<CharacterController>();
                cc.height = 1.8f;
                cc.radius = 0.34f;
                cc.center = new Vector3(0f, 0.9f, 0f);
                cc.slopeLimit = 50f;
                cc.stepOffset = 0.35f;
            }
            cc.enabled = true;

            CharacterHealth health = botGo.GetComponent<CharacterHealth>();
            if (health == null)
                health = botGo.AddComponent<CharacterHealth>();
            health.SetKnockdownEnabled(false);
            health.SetAutoRegenEnabled(true);
            health.Respawn();

            HitboxZone mainZone = botGo.GetComponent<HitboxZone>();
            if (mainZone == null)
                mainZone = botGo.AddComponent<HitboxZone>();
            mainZone.Configure(HitZone.Body, health);

            SmartTrainingBot bot = botGo.AddComponent<SmartTrainingBot>();
            bot.displayName = callsign;
            bot.isReviveTeammate = index == 0;
            bot.botHealth = health;
            bot.controller = cc;
            bot.animator = botGo.GetComponent<Animator>();
            bot.strafeSign = (index % 2 == 0) ? 1f : -1f;
            bot.prevPosition = spawnPos;
            bot.PickNewPatrolPoint();
            if (bot.isReviveTeammate)
                bot.CreateTeammateNameplate();

            if (NavMesh.SamplePosition(spawnPos, out NavMeshHit navHit, 4f, NavMesh.AllAreas))
            {
                NavMeshAgent agent = botGo.AddComponent<NavMeshAgent>();
                agent.speed = bot.combatSpeed;
                agent.angularSpeed = 360f;
                agent.acceleration = 18f;
                agent.stoppingDistance = 1.2f;
                agent.radius = 0.38f;
                agent.height = 1.8f;
                agent.updateRotation = false;
                agent.updatePosition = false;
                bot.navAgent = agent;
            }

            if (bot.animator != null)
            {
                bot.animator.applyRootMotion = false;
                bot.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                bot.animator.SetBool("IsGrounded", true);
                bot.animator.SetInteger("WeaponType", 1);
                if (bot.animator.layerCount > 1)
                    bot.animator.SetLayerWeight(1, 1f);
            }

            bot.AttachWeaponVisual(botWeaponStats);
            health.DetailedDamaged += bot.OnDamagedReact;
            return bot;
        }

        private void OnDestroy()
        {
            if (botHealth != null)
                botHealth.DetailedDamaged -= OnDamagedReact;
        }

        private void AttachWeaponVisual(WeaponStatsSO weaponStats)
        {
            weaponMount = FindChildRecursive(transform, "WeaponMount");
            if (weaponMount == null)
            {
                weaponMount = new GameObject("BotWeaponMount").transform;
                weaponMount.SetParent(transform, false);
                weaponMount.localPosition = new Vector3(0.16f, 1.32f, 0.32f);
            }

            if (weaponStats == null)
            {
                weaponStats = ScriptableObject.CreateInstance<WeaponStatsSO>();
                weaponStats.weaponId = WeaponId.AssaultRifle;
                weaponStats.displayName = "AK-47";
            }

            botWeaponId = weaponStats.weaponId;
            weaponRig = WeaponVisualBuilder.BuildWeaponVisual(weaponStats, weaponMount, isHolsteredOnBack: false);
            if (weaponRig != null)
            {
                weaponVisualGo = weaponRig.gameObject;
                SetLayerRecursive(weaponVisualGo, 0);
            }
        }

        private void OnDamagedReact(float dmg, Vector3 sourcePos, HitZone _)
        {
            if (botHealth == null || botHealth.IsDead || sourcePos == Vector3.zero)
                return;

            lastTargetPos = sourcePos;
            lastSeenTargetTime = Time.time;
            if (currentTarget == null)
                state = AiState.TraceLastKnown;

            // Find closest alive enemy near damage source
            CharacterHealth best = FindClosestEnemyNear(sourcePos, 4f);
            if (best != null)
            {
                currentTarget = best;
                prevTargetSamplePos = best.transform.position;
                state = AiState.Engage;
            }
        }

        private void Update()
        {
            if (botHealth == null)
                return;

            if (spawnFreezeTimer > 0f)
            {
                spawnFreezeTimer -= Time.deltaTime;
                UpdateAnimatorLocomotion(Vector3.zero, false, false);
                return;
            }

            if (botHealth.IsDead)
            {
                if (!wasDead)
                {
                    wasDead = true;
                    respawnTimer = respawnDelay;
                    OnBotDied();
                }

                if (allowRespawn)
                {
                    respawnTimer -= Time.deltaTime;
                    if (respawnTimer <= 0f)
                        RespawnBot();
                }
                return;
            }

            if (wasDead)
            {
                wasDead = false;
                OnBotRevived();
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            if (isReviveTeammate)
            {
                UpdateReviveTeammate(dt);
                return;
            }

            strafeSwapTimer -= dt;
            if (strafeSwapTimer <= 0f)
            {
                strafeSwapTimer = UnityEngine.Random.Range(2.6f, 4.5f);
                strafeSign = -strafeSign;
            }

            engageMoveHoldTimer -= dt;
            if (engageMoveHoldTimer <= 0f)
            {
                holdAimPosition = !holdAimPosition;
                engageMoveHoldTimer = holdAimPosition
                    ? UnityEngine.Random.Range(1.2f, 2.2f)
                    : UnityEngine.Random.Range(0.75f, 1.35f);
            }

            scanTimer -= dt;
            if (scanTimer <= 0f)
            {
                scanTimer = 0.22f;
                EvaluateTargets();
            }

            ZoneManager zm = ZoneManager.Instance;
            bool zoneActive = zm != null && zm.IsZoneActive;
            bool outsideSafeZone = zoneActive && !zm.IsPositionInSafeZone(transform.position);
            if (outsideSafeZone)
            {
                zoneDamageTimer += dt;
                if (zoneDamageTimer >= 1.0f)
                {
                    zoneDamageTimer -= 1.0f;
                    float zoneDps = Mathf.Max(2f, zm.CurrentDamagePerSecond);
                    if (botHealth.ApplyDamage(zoneDps, 0f, ulong.MaxValue, transform.position, HitZone.Body) && botHealth.IsDead)
                    {
                        TrainingKillOccurred?.Invoke("SAFE ZONE", displayName, botWeaponId, false);
                        return;
                    }
                }
            }
            else
            {
                zoneDamageTimer = 0f;
            }

            bool zoneHasPlayableArea = zoneActive && zm.CurrentRadius > 0.5f;
            bool shouldPreRotateToNext = zoneHasPlayableArea && (zm.IsShrinking || zm.PhaseTimer <= 12f);
            bool outsideNextZone = shouldPreRotateToNext &&
                Vector2.Distance(
                    new Vector2(transform.position.x, transform.position.z),
                    new Vector2(zm.NextCenter.x, zm.NextCenter.z)) > Mathf.Max(2f, zm.NextRadius * 0.88f);

            Vector3 desiredMoveVel = Vector3.zero;
            Vector3 lookTargetDir = transform.forward;
            bool aiming = false;
            bool sprinting = false;

            if (currentTarget != null && !currentTarget.IsDead)
            {
                Vector3 tPos = currentTarget.transform.position;
                lastTargetVel = Vector3.Lerp(lastTargetVel, (tPos - prevTargetSamplePos) / Mathf.Max(0.02f, dt), dt * 6f);
                prevTargetSamplePos = tPos;

                bool hasLos = HasLineOfSight(currentTarget);
                if (hasLos)
                {
                    lastTargetPos = tPos;
                    lastSeenTargetTime = Time.time;
                    state = AiState.Engage;
                }
                else if (Time.time - lastSeenTargetTime <= 7.5f)
                {
                    state = AiState.TraceLastKnown;
                }
                else
                {
                    currentTarget = null;
                    state = AiState.Patrol;
                }
            }
            else if (Time.time - lastSeenTargetTime <= 5.0f)
            {
                state = AiState.TraceLastKnown;
            }
            else
            {
                state = AiState.Patrol;
            }

            if (zoneHasPlayableArea && (outsideSafeZone || ((zm.IsShrinking || zm.PhaseTimer <= 10f) && outsideNextZone)))
                state = AiState.MoveToZone;

            if (state == AiState.MoveToZone && zm != null)
            {
                Vector3 safeTarget = zm.NextRadius > 0.05f ? zm.NextCenter : zm.CurrentCenter;
                safeTarget.y = SampleGroundHeight(safeTarget);
                float distToSafeCenter = Vector2.Distance(
                    new Vector2(transform.position.x, transform.position.z),
                    new Vector2(safeTarget.x, safeTarget.z));

                if (distToSafeCenter > 1.8f)
                {
                    Vector3 flatToSafe = safeTarget - transform.position;
                    flatToSafe.y = 0f;
                    Vector3 fallbackDir = flatToSafe.sqrMagnitude > 0.01f ? flatToSafe.normalized : transform.forward;
                    Vector3 navDir = ComputeNavigationDirection(safeTarget);
                    // Ensure chosen nav direction doesn't lead away from the safe center when closing fast
                    if (Vector3.Dot(navDir, fallbackDir) < -0.15f)
                        navDir = fallbackDir;

                    // Recover cleanly if trapped against cliff/rock geometry while running into zone
                    if ((transform.position - zoneProgressAnchor).sqrMagnitude > 0.35f)
                    {
                        zoneProgressAnchor = transform.position;
                        zoneStuckTimer = 0f;
                    }
                    else
                    {
                        zoneStuckTimer += dt;
                        if (zoneStuckTimer > 0.75f)
                        {
                            zoneSideEscapeSign = -zoneSideEscapeSign;
                            navDir = (Quaternion.Euler(0f, 65f * zoneSideEscapeSign, 0f) * fallbackDir).normalized;
                            if (zoneStuckTimer > 1.4f)
                                zoneStuckTimer = 0f;
                        }
                    }

                    lookTargetDir = navDir.sqrMagnitude > 0.01f ? navDir : transform.forward;
                    sprinting = true;
                    desiredMoveVel = SteerAroundObstacles(navDir) * zoneCatchSpeed;
                }
                else
                {
                    desiredMoveVel = Vector3.zero;
                }

                // First priority is reaching safety: only take quick opportunistic shots while moving if inside or aimed forward
                if (currentTarget != null && !currentTarget.IsDead && HasLineOfSight(currentTarget))
                {
                    Vector3 toTarget = currentTarget.transform.position - transform.position;
                    toTarget.y = 0f;
                    if (toTarget.magnitude <= 26f && (!outsideSafeZone || Vector3.Angle(lookTargetDir, toTarget) < 55f))
                    {
                        aiming = true;
                        UpdateCombatFiring(dt, currentTarget);
                    }
                }
            }
            else if (state == AiState.Engage && currentTarget != null)
            {
                Vector3 toTarget = currentTarget.transform.position - transform.position;
                toTarget.y = 0f;
                float dist = toTarget.magnitude;
                Vector3 dir = dist > 0.01f ? toTarget / dist : transform.forward;
                Vector3 right = new Vector3(dir.z, 0f, -dir.x);

                lookTargetDir = dir;
                aiming = true;

                Vector3 moveDir = Vector3.zero;
                if (dist > preferredMaxDist)
                {
                    moveDir += dir * 0.85f;
                    sprinting = dist > 38f;
                }
                else if (dist < preferredMinDist)
                {
                    moveDir -= dir * 0.70f;
                }
                else if (!holdAimPosition)
                {
                    moveDir += right * (strafeSign * 0.55f);
                }

                if (moveDir.sqrMagnitude > 0.01f)
                {
                    float spd = sprinting ? sprintSpeed : combatSpeed;
                    desiredMoveVel = SteerAroundObstacles(moveDir.normalized) * spd;
                }

                if (dist <= sightRange)
                    UpdateCombatFiring(dt, currentTarget);
            }
            else if (state == AiState.TraceLastKnown)
            {
                Vector3 predictedTarget = lastTargetPos + Vector3.ClampMagnitude(lastTargetVel, 6f) * 0.65f;
                Vector3 navDir = ComputeNavigationDirection(predictedTarget);
                lookTargetDir = navDir.sqrMagnitude > 0.01f ? navDir : transform.forward;
                sprinting = true;
                desiredMoveVel = SteerAroundObstacles(navDir) * sprintSpeed;

                if (Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(predictedTarget.x, predictedTarget.z)) < 2.2f)
                {
                    lastSeenTargetTime = -99f;
                    patrolPauseTimer = UnityEngine.Random.Range(1.4f, 2.6f);
                    PickNewPatrolPoint();
                    state = AiState.Patrol;
                }
            }
            else
            {
                if (patrolPauseTimer > 0f)
                {
                    patrolPauseTimer -= dt;
                    desiredMoveVel = Vector3.zero;
                }
                else
                {
                    if (Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(patrolDestination.x, patrolDestination.z)) < 3.0f)
                    {
                        patrolPauseTimer = UnityEngine.Random.Range(1.8f, 3.6f);
                        PickNewPatrolPoint();
                    }

                    Vector3 navDir = ComputeNavigationDirection(patrolDestination);
                    lookTargetDir = navDir.sqrMagnitude > 0.01f ? navDir : transform.forward;
                    desiredMoveVel = SteerAroundObstacles(navDir) * patrolSpeed;
                }
            }

            MoveBotCharacter(desiredMoveVel, lookTargetDir, dt);
            UpdateAnimatorLocomotion(desiredMoveVel, aiming, sprinting);
        }

        private void LateUpdate()
        {
            if (weaponMount != null && botHealth != null && !botHealth.IsDead
                && (state == AiState.Engage || state == AiState.MoveToZone) && currentTarget != null && !currentTarget.IsDead)
            {
                Vector3 aimPoint = currentTarget.transform.position + Vector3.up * 1.25f;
                Vector3 aimDir = (aimPoint - weaponMount.position).normalized;
                if (aimDir.sqrMagnitude > 0.001f)
                    weaponMount.rotation = Quaternion.Slerp(weaponMount.rotation, Quaternion.LookRotation(aimDir, Vector3.up), Time.deltaTime * 14f);
            }

            if (teammateNameplate != null && Camera.main != null)
            {
                Vector3 toCamera = teammateNameplate.transform.position - Camera.main.transform.position;
                if (toCamera.sqrMagnitude > 0.001f)
                    teammateNameplate.transform.rotation = Quaternion.LookRotation(toCamera, Vector3.up);
            }
        }

        private void MoveBotCharacter(Vector3 desiredVel, Vector3 lookDir, float dt)
        {
            if (lookDir.sqrMagnitude > 0.001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, 420f * dt);
            }

            if (controller != null && controller.enabled)
            {
                if (controller.isGrounded && verticalVelocity < 0f)
                    verticalVelocity = -2f;
                else
                    verticalVelocity = Mathf.Max(verticalVelocity - 22f * dt, -30f);

                Vector3 step = (desiredVel + Vector3.up * verticalVelocity) * dt;
                controller.Move(step);
            }
            else
            {
                Vector3 nextPos = transform.position + desiredVel * dt;
                nextPos.y = SampleGroundHeight(nextPos);
                transform.position = nextPos;
            }

            if (navAgent != null && navAgent.enabled)
                navAgent.nextPosition = transform.position;
        }

        private Vector3 ComputeNavigationDirection(Vector3 targetWorldPos)
        {
            targetWorldPos.y = SampleGroundHeight(targetWorldPos);
            if (navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
            {
                Vector3 navDest = targetWorldPos;
                if (NavMesh.SamplePosition(targetWorldPos, out NavMeshHit navHit, 25f, NavMesh.AllAreas))
                    navDest = navHit.position;

                navAgent.SetDestination(navDest);
                if (navAgent.hasPath && navAgent.pathStatus == NavMeshPathStatus.PathComplete && navAgent.path.corners.Length > 1)
                {
                    Vector3 corner = navAgent.path.corners[1];
                    Vector3 toCorner = corner - transform.position;
                    toCorner.y = 0f;
                    if (toCorner.sqrMagnitude > 0.04f)
                        return toCorner.normalized;
                }
            }

            Vector3 flat = targetWorldPos - transform.position;
            flat.y = 0f;
            return flat.sqrMagnitude > 0.01f ? flat.normalized : transform.forward;
        }

        private Vector3 SteerAroundObstacles(Vector3 desiredDir)
        {
            if (desiredDir.sqrMagnitude < 0.001f)
                return Vector3.zero;

            desiredDir.y = 0f;
            if (desiredDir.sqrMagnitude < 0.001f)
                return Vector3.zero;
            desiredDir.Normalize();

            Vector3 origin = transform.position + Vector3.up * 1.15f;
            if (!IsWallBlocked(origin, desiredDir, 2.0f))
                return desiredDir;

            float[] angles = { 35f, -35f, 65f, -65f, 95f * strafeSign, -95f * strafeSign };
            for (int i = 0; i < angles.Length; i++)
            {
                Vector3 candidate = Quaternion.Euler(0f, angles[i], 0f) * desiredDir;
                if (!IsWallBlocked(origin, candidate, 2.1f))
                    return candidate.normalized;
            }

            return desiredDir;
        }

        private bool IsWallBlocked(Vector3 origin, Vector3 dir, float dist)
        {
            int count = Physics.RaycastNonAlloc(origin, dir, rayHits, dist, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = rayHits[i];
                if (h.transform == transform || h.transform.IsChildOf(transform))
                    continue;
                // Ignore walkable ground slopes and terrains below ~50 degrees so uphill bots run straight into the zone.
                if (h.normal.y > 0.62f)
                    continue;
                if (h.collider.GetComponentInParent<CharacterHealth>() != null)
                    continue;
                return true;
            }
            return false;
        }

        private void UpdateAnimatorLocomotion(Vector3 worldVel, bool aiming, bool sprinting)
        {
            if (animator == null)
                return;

            Vector3 localVel = transform.InverseTransformDirection(worldVel);
            float normSpeed = Mathf.Clamp01(new Vector2(worldVel.x, worldVel.z).magnitude / Mathf.Max(1f, sprintSpeed));

            animator.SetBool("IsGrounded", true);
            animator.SetBool("IsDead", false);
            animator.SetBool("IsAiming", aiming);
            animator.SetBool("IsSprinting", sprinting && normSpeed > 0.55f);
            animator.SetFloat("Speed", normSpeed);
            animator.SetFloat("MoveX", Mathf.Clamp(localVel.x / sprintSpeed, -1f, 1f));
            animator.SetFloat("MoveY", Mathf.Clamp(localVel.z / sprintSpeed, -1f, 1f));
            animator.SetInteger("WeaponType", 1);
            if (animator.layerCount > 1)
                animator.SetLayerWeight(1, 1f);
        }

        private void UpdateCombatFiring(float dt, CharacterHealth target)
        {
            fireTimer -= dt;
            if (fireTimer > 0f)
                return;

            if (burstRemaining <= 0)
                burstRemaining = shotsPerBurst;

            FireAtTarget(target);
            burstRemaining--;
            fireTimer = burstRemaining > 0 ? shotInterval : burstCooldown;
        }

        private void FireAtTarget(CharacterHealth target)
        {
            Vector3 muzzlePos = weaponRig != null && weaponRig.MuzzlePoint != null
                ? weaponRig.MuzzlePoint.position
                : transform.position + Vector3.up * 1.40f + transform.forward * 0.55f;

            // Balanced middle-ground spread + mild sway so bots land fair hits without laser-beaming.
            float targetDist = Vector3.Distance(muzzlePos, target.transform.position);
            float distSpread = spreadDegrees + Mathf.Clamp(targetDist * 0.08f, 0f, 3.2f);
            float wanderSeed = GetInstanceID() * 0.37f;
            Vector3 organicJitter = transform.right * (Mathf.Sin(Time.time * 2.4f + wanderSeed) * 0.25f)
                + Vector3.up * (Mathf.Cos(Time.time * 1.8f + wanderSeed) * 0.12f);
            Vector3 aimPoint = target.transform.position + Vector3.up * 1.18f + lastTargetVel * 0.04f + organicJitter;
            Vector3 baseDir = (aimPoint - muzzlePos).normalized;

            float yawErr = UnityEngine.Random.Range(-distSpread, distSpread);
            float pitchErr = UnityEngine.Random.Range(-distSpread * 0.70f, distSpread * 0.70f);
            Vector3 shotDir = Quaternion.Euler(pitchErr, yawErr, 0f) * baseDir;

            if (animator != null)
                animator.SetTrigger("Fire");
            weaponRig?.TriggerBoltKick();

            CombatEffectsService.Instance.SpawnMuzzleBlast(muzzlePos, shotDir, botWeaponId);
            AudioClip shotClip = CombatEffectsService.GetGunshotClip(botWeaponId);
            if (shotClip != null && AudioManager.Instance != null)
                AudioManager.Instance.PlayClipAtPosition(shotClip, muzzlePos, 0.58f);

            int hitCount = Physics.RaycastNonAlloc(muzzlePos, shotDir, rayHits, sightRange, ~0, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            RaycastHit bestHit = default;
            bool found = false;

            for (int i = 0; i < hitCount; i++)
            {
                Transform hitTr = rayHits[i].transform;
                if (hitTr == transform || hitTr.IsChildOf(transform))
                    continue;
                if (rayHits[i].distance < bestDist)
                {
                    bestDist = rayHits[i].distance;
                    bestHit = rayHits[i];
                    found = true;
                }
            }

            Vector3 tracerEnd = found ? bestHit.point : muzzlePos + shotDir * 60f;
            CombatEffectsService.Instance.SpawnBulletTracer(muzzlePos, tracerEnd, isHeavyOrSniper: false, isEnemyShot: true);

            if (!found)
                return;

            HitboxZone hz = bestHit.collider.GetComponent<HitboxZone>();
            CharacterHealth hitHealth = hz != null ? hz.OwnerHealth : bestHit.collider.GetComponentInParent<CharacterHealth>();
            if (hitHealth != null && hitHealth.gameObject != gameObject && !hitHealth.IsDead)
            {
                HitZone zone = hz != null ? hz.Zone : HitZone.Body;
                float hitDmg = zone == HitZone.Head ? baseDamage * 1.45f : baseDamage;
                if (hitHealth.ApplyDamage(hitDmg, 0.25f, 999, transform.position, zone))
                {
                    CombatEffectsService.Instance.SpawnBloodSplatter(bestHit.point, bestHit.normal, shotDir, zone == HitZone.Head);
                    if (hitHealth.IsDead)
                    {
                        SmartTrainingBot victimBot = hitHealth.GetComponent<SmartTrainingBot>();
                        string victimName = victimBot != null ? victimBot.DisplayName : "YOU";
                        TrainingKillOccurred?.Invoke(displayName, victimName, botWeaponId, zone == HitZone.Head);
                    }
                }
            }
            else
            {
                CombatEffectsService.Instance.SpawnSurfaceImpact(bestHit.point, bestHit.normal);
            }
        }

        private void EvaluateTargets()
        {
            CharacterHealth bestTarget = null;
            float bestScore = float.MaxValue;

            if (IsProtectedTrainingTarget(currentTarget))
            {
                currentTarget = null;
                lastSeenTargetTime = -99f;
                state = AiState.Patrol;
            }

            // Enemy bots target the player while standing, then leave them alone while down.
            LocalCharacterDriver local = FindFirstObjectByType<LocalCharacterDriver>();
            CharacterHealth playerHealth = local != null ? local.GetComponent<CharacterHealth>() : null;
            if (playerHealth != null && !playerHealth.IsDead && !playerHealth.IsKnockedDown)
            {
                float playerDistance = Vector3.Distance(transform.position, playerHealth.transform.position);
                if (playerDistance <= sightRange && HasLineOfSight(playerHealth))
                {
                    bestTarget = playerHealth;
                    bestScore = playerDistance * 0.9f;
                }
            }

            // Enemy bots can fight each other, but never target the revive teammate.
            for (int i = 0; i < ActiveBots.Count; i++)
            {
                SmartTrainingBot other = ActiveBots[i];
                if (other == null || other == this || other.isReviveTeammate || other.botHealth == null || other.botHealth.IsDead)
                    continue;

                float d = Vector3.Distance(transform.position, other.transform.position);
                if (d <= sightRange && d < bestScore && HasLineOfSight(other.botHealth))
                {
                    bestTarget = other.botHealth;
                    bestScore = d;
                }
            }

            if (bestTarget != null)
            {
                if (currentTarget != bestTarget)
                    prevTargetSamplePos = bestTarget.transform.position;
                currentTarget = bestTarget;
                lastTargetPos = bestTarget.transform.position;
                lastSeenTargetTime = Time.time;
            }
        }

        private void UpdateReviveTeammate(float dt)
        {
            LocalCharacterDriver localPlayer = FindFirstObjectByType<LocalCharacterDriver>();
            CharacterHealth playerHealth = localPlayer != null ? localPlayer.GetComponent<CharacterHealth>() : null;
            if (playerHealth == null || playerHealth.IsDead)
            {
                teammateReviveTimer = 0f;
                teammateReviveAnimationPlayed = false;
                MoveBotCharacter(Vector3.zero, transform.forward, dt);
                UpdateAnimatorLocomotion(Vector3.zero, false, false);
                return;
            }

            Vector3 toPlayer = playerHealth.transform.position - transform.position;
            toPlayer.y = 0f;
            float distance = toPlayer.magnitude;
            Vector3 towardPlayer = distance > 0.01f ? toPlayer / distance : transform.forward;

            if (playerHealth.IsKnockedDown)
            {
                if (distance > 1.8f)
                {
                    teammateReviveTimer = 0f;
                    teammateReviveAnimationPlayed = false;
                    Vector3 approach = SteerAroundObstacles(ComputeNavigationDirection(playerHealth.transform.position));
                    MoveBotCharacter(approach * combatSpeed, towardPlayer, dt);
                    UpdateAnimatorLocomotion(approach * combatSpeed, false, false);
                    return;
                }

                MoveBotCharacter(Vector3.zero, towardPlayer, dt);
                UpdateAnimatorLocomotion(Vector3.zero, false, false);
                if (!teammateReviveAnimationPlayed && animator != null && HasAnimatorTrigger("Revive"))
                {
                    animator.SetTrigger("Revive");
                    teammateReviveAnimationPlayed = true;
                }

                teammateReviveTimer += dt;
                if (teammateReviveTimer >= 3f)
                {
                    playerHealth.Revive();
                    teammateReviveTimer = 0f;
                    teammateReviveAnimationPlayed = false;
                }
                return;
            }

            teammateReviveTimer = 0f;
            teammateReviveAnimationPlayed = false;
            if (distance > 4.5f)
            {
                Vector3 follow = SteerAroundObstacles(ComputeNavigationDirection(playerHealth.transform.position));
                MoveBotCharacter(follow * patrolSpeed, towardPlayer, dt);
                UpdateAnimatorLocomotion(follow * patrolSpeed, false, false);
            }
            else
            {
                MoveBotCharacter(Vector3.zero, towardPlayer, dt);
                UpdateAnimatorLocomotion(Vector3.zero, false, false);
            }
        }

        private static bool IsProtectedTrainingTarget(CharacterHealth target)
        {
            if (target == null)
                return false;

            LocalCharacterDriver localPlayer = FindFirstObjectByType<LocalCharacterDriver>();
            if (localPlayer != null && target == localPlayer.GetComponent<CharacterHealth>())
                return target.IsDead || target.IsKnockedDown;

            SmartTrainingBot targetBot = target.GetComponent<SmartTrainingBot>();
            return targetBot != null && targetBot.isReviveTeammate;
        }

        private bool HasAnimatorTrigger(string parameterName)
        {
            if (animator == null)
                return false;

            foreach (AnimatorControllerParameter parameter in animator.parameters)
                if (parameter.name == parameterName && parameter.type == AnimatorControllerParameterType.Trigger)
                    return true;
            return false;
        }

        private void CreateTeammateNameplate()
        {
            GameObject labelObject = new GameObject("TeammateNameplate");
            labelObject.transform.SetParent(transform, false);
            labelObject.transform.localPosition = new Vector3(0f, 2.2f, 0f);

            teammateNameplate = labelObject.AddComponent<TextMesh>();
            teammateNameplate.text = displayName;
            teammateNameplate.anchor = TextAnchor.MiddleCenter;
            teammateNameplate.alignment = TextAlignment.Center;
            teammateNameplate.fontSize = 64;
            teammateNameplate.characterSize = 0.045f;
            teammateNameplate.color = new Color(0.20f, 0.68f, 1f, 1f);
            teammateNameplate.fontStyle = FontStyle.Bold;
        }

        private bool HasLineOfSight(CharacterHealth target)
        {
            if (target == null)
                return false;

            Vector3 eye = transform.position + Vector3.up * 1.50f;
            Vector3 targetCenter = target.transform.position + Vector3.up * 1.25f;
            Vector3 toTarget = targetCenter - eye;
            float dist = toTarget.magnitude;
            if (dist > sightRange)
                return false;

            if (Physics.Raycast(eye, toTarget.normalized, out RaycastHit hit, dist, ~0, QueryTriggerInteraction.Ignore))
                return hit.transform == target.transform || hit.transform.IsChildOf(target.transform);

            return true;
        }

        private CharacterHealth FindClosestEnemyNear(Vector3 pos, float radius)
        {
            CharacterHealth best = null;
            float bestDist = radius;

            LocalCharacterDriver local = FindFirstObjectByType<LocalCharacterDriver>();
            CharacterHealth playerHealth = local != null ? local.GetComponent<CharacterHealth>() : null;
            if (playerHealth != null && !playerHealth.IsDead && !playerHealth.IsKnockedDown)
            {
                float playerDistance = Vector3.Distance(pos, playerHealth.transform.position);
                if (playerDistance <= bestDist)
                {
                    bestDist = playerDistance;
                    best = playerHealth;
                }
            }

            for (int i = 0; i < ActiveBots.Count; i++)
            {
                SmartTrainingBot other = ActiveBots[i];
                if (other == null || other == this || other.isReviveTeammate || other.botHealth == null || other.botHealth.IsDead)
                    continue;
                float d = Vector3.Distance(pos, other.transform.position);
                if (d <= bestDist) { bestDist = d; best = other.botHealth; }
            }

            return best;
        }

        private void PickNewPatrolPoint()
        {
            ZoneManager zm = ZoneManager.Instance;
            if (zm != null && zm.IsZoneActive)
            {
                Vector3 zoneCenter = zm.NextRadius > 1f ? zm.NextCenter : zm.CurrentCenter;
                float safeR = Mathf.Max(4f, zm.NextRadius * 0.78f);
                Vector2 randOffset = UnityEngine.Random.insideUnitCircle * safeR;
                Vector3 zonePt = zoneCenter + new Vector3(randOffset.x, 0f, randOffset.y);
                zonePt.y = SampleGroundHeight(zonePt);
                patrolDestination = zonePt;
                return;
            }

            GameObject[] spawns = GameObject.FindGameObjectsWithTag(GameConstants.TagSpawnPoint);
            if (spawns != null && spawns.Length > 0)
            {
                GameObject chosen = spawns[UnityEngine.Random.Range(0, spawns.Length)];
                Vector2 jitter = UnityEngine.Random.insideUnitCircle * 12f;
                Vector3 pt = chosen.transform.position + new Vector3(jitter.x, 0f, jitter.y);
                pt.y = SampleGroundHeight(pt);
                patrolDestination = pt;
                return;
            }

            Vector2 offset = UnityEngine.Random.insideUnitCircle * 35f;
            Vector3 fallback = new Vector3(110f + offset.x, 0f, 110f + offset.y);
            fallback.y = SampleGroundHeight(fallback);
            patrolDestination = fallback;
        }

        private void OnBotDied()
        {
            if (navAgent != null)
                navAgent.enabled = false;
            if (controller != null)
                controller.enabled = false;
            foreach (Collider col in GetComponentsInChildren<Collider>(true))
                col.enabled = false;
            if (weaponVisualGo != null)
                weaponVisualGo.SetActive(false);

            if (animator != null)
            {
                animator.SetBool("IsDead", true);
                if (animator.layerCount > 1)
                    animator.SetLayerWeight(1, 0f);
                if (animator.HasState(0, Animator.StringToHash("Death")))
                    animator.CrossFadeInFixedTime("Death", 0.08f, 0);
            }
        }

        private void RespawnBot()
        {
            GameObject[] spawns = GameObject.FindGameObjectsWithTag(GameConstants.TagSpawnPoint);
            if (spawns != null && spawns.Length > 0)
            {
                Vector3 chosen = spawns[UnityEngine.Random.Range(0, spawns.Length)].transform.position;
                chosen.y = SampleGroundHeight(chosen) + 0.1f;
                transform.position = chosen;
            }

            botHealth.Respawn();
            wasDead = false;
            currentTarget = null;
            lastSeenTargetTime = -99f;
            PickNewPatrolPoint();
            OnBotRevived();
        }

        private void OnBotRevived()
        {
            if (navAgent != null)
                navAgent.enabled = true;
            if (controller != null)
                controller.enabled = true;
            foreach (Collider col in GetComponentsInChildren<Collider>(true))
                col.enabled = true;
            if (weaponVisualGo != null)
                weaponVisualGo.SetActive(true);

            if (animator != null)
            {
                animator.SetBool("IsDead", false);
                animator.SetBool("IsGrounded", true);
                animator.SetInteger("WeaponType", 1);
                if (animator.layerCount > 1)
                    animator.SetLayerWeight(1, 1f);
                if (animator.HasState(0, Animator.StringToHash("Locomotion")))
                    animator.CrossFadeInFixedTime("Locomotion", 0.1f, 0);
            }
        }

        private static float SampleGroundHeight(Vector3 pos)
        {
            if (Terrain.activeTerrain != null)
                return Terrain.activeTerrain.SampleHeight(pos) + Terrain.activeTerrain.transform.position.y;
            if (Physics.Raycast(pos + Vector3.up * 30f, Vector3.down, out RaycastHit hit, 80f))
                return hit.point.y;
            return pos.y;
        }

        private static Transform FindChildRecursive(Transform parent, string targetName)
        {
            if (parent.name == targetName)
                return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform hit = FindChildRecursive(parent.GetChild(i), targetName);
                if (hit != null)
                    return hit;
            }
            return null;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursive(child.gameObject, layer);
        }

        private static void DestroyIfExists<T>(GameObject go) where T : Component
        {
            T comp = go.GetComponent<T>();
            if (comp != null)
                Destroy(comp);
        }
    }
}
