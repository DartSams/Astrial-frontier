using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    [DefaultExecutionOrder(500)] // LateUpdate runs after BossAnimator so the visual recoil jolt is not overwritten
    public class CrystalBeastBoss : MonoBehaviour
    {
        [Header("Stats")]
        public string bossName = "ASTRAL CRYSTAL BEAST";
        public float maxHealth = 1400f;
        public float currentHealth;
        public bool isDead;
        public bool isStaggered;

        [Header("AI & Combat")]
        public float detectionRange = 36f;
        public float moveSpeed = 4.0f;
        public float lungeSpeed = 11.5f;
        public float attackCooldown = 3.8f;
        public float lungeDamage = 16f;
        public float slamDamage = 20f;
        public float slamRadius = 5.8f;
        public float gravity = 24f;

        [Header("Parts")]
        public List<BreakableBossPart> breakableParts = new List<BreakableBossPart>();

        [Header("Respawn")]
        [Tooltip("Seconds after death before the boss may return. It only returns during post-extraction Free Roam.")]
        public float bossRespawnCooldown = 120f;
        [Tooltip("Length of the boss death animation before the body dissolves away.")]
        public float deathAnimationDuration = 2.2f;

        public string CurrentTelegraph { get; private set; } = string.Empty;

        private CharacterController _cc;
        private PlayerController _player;
        private BossAnimator _bossAnim;
        private EnemyAnimationController _anim;
        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;
        private float _nextAttackTime;
        private bool _isAttacking;
        private float _staggerUntil;
        private float _patrolAngle;
        private float _verticalVelocity;
        private float _worldRadius = 1.35f;
        private float _worldHeight = 2.75f;
        private float _diedAt = -9999f;
        private Transform _visualBody;

        // Hit reaction: remember part health so a body-damage callback from a part can identify the struck part
        private readonly Dictionary<BreakableBossPart, float> _lastPartHealth = new Dictionary<BreakableBossPart, float>();
        private Vector3 _recoilOffset;
        private Transform _recoilChild;
        private Vector3 _recoilChildBase;
        private bool _recoilChildCaptured;
        private Vector3 _recoilAppliedLocal;
        private Vector3 _recoilWrittenLocal;
        private bool _recoilWasApplied;

        private void Awake()
        {
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;
            currentHealth = maxHealth;
            _bossAnim = GetComponent<BossAnimator>();
            SetupCharacterController();
            EnsureBossVisualBody();
            ApplyVoidlessBossMaterial();
            DiscoverParts();
        }

        public const string BossVisualBodyName = "Boss_Body";
        private static Material _voidlessBossMaterial;

        /// <summary>
        /// Loads and applies the 2048x2048 Voidless Hive Ascendant Knight albedo + soulfire emission
        /// textures from Resources/AstralFrontierTextures so the boss never renders untextured in Unity.
        /// </summary>
        private void ApplyVoidlessBossMaterial()
        {
            // Search the whole boss hierarchy (not just the visual body child): a rigged FBX can keep its
            // SkinnedMeshRenderer on the root or on sibling children of the visual body. Renderer covers
            // both MeshRenderer and SkinnedMeshRenderer.
            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0) return;

            if (_voidlessBossMaterial == null)
            {
                Texture2D albedo = Resources.Load<Texture2D>("AstralFrontierTextures/Boss_Voidless_Albedo");
                if (albedo == null) return;

                Texture2D emission = Resources.Load<Texture2D>("AstralFrontierTextures/Boss_Voidless_Emission");
                Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                    ?? Shader.Find("Standard")
                    ?? Shader.Find("AstralFrontier/AstralCelShader");
                if (shader == null) return;

                Material mat = new Material(shader) { name = "Voidless_AscendantKnight_RuntimeMat" };
                mat.enableInstancing = true;

                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", albedo);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", albedo);
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.32f);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.48f);

                if (emission != null)
                {
                    if (mat.HasProperty("_EmissionMap")) mat.SetTexture("_EmissionMap", emission);
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", new Color(1.55f, 2.35f, 1.75f, 1f));
                    mat.EnableKeyword("_EMISSION");
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }

                _voidlessBossMaterial = mat;
            }

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                if (r.gameObject.name == CollisionUtility.EnemyHitboxName) continue;
                if (r.GetComponent<BreakableBossPart>() != null) continue;
                r.sharedMaterial = _voidlessBossMaterial;
            }
        }

        /// <summary>
        /// The CrystalBeastBoss FBX is a single mesh living on the root GameObject (no "Boss_Body" child),
        /// and the only child created at runtime is the invisible "EnemyHitbox" trigger. Previously
        /// EnsureAnimController fell back to GetChild(0) = EnemyHitbox, so the walk, attack, flinch and
        /// death animations were applied to an invisible hitbox while the visible boss mesh never moved.
        /// Move the root mesh onto a dedicated "Boss_Body" visual child so the animation controller and
        /// the recoil jolt drive the visible model. The physics root (CharacterController) is untouched.
        /// </summary>
        private void EnsureBossVisualBody()
        {
            if (_visualBody != null) return;

            Transform named = transform.Find(BossVisualBodyName);
            if (named != null && named.GetComponentInChildren<Renderer>(true) != null)
            {
                _visualBody = named;
                return;
            }

            // Rigged FBX (Armature + SkinnedMeshRenderer, usually on child GameObjects of the imported root):
            // never copy, move or destroy renderers/bones here, or the skin's bone bindings break.
            // Group the rig under a dedicated Boss_Body pivot instead (world-preserving reparent keeps
            // every bone reference intact) so animation, recoil and dissolve drive the visible rig
            // without rotating the physics root.
            if (HasRiggedSkin())
            {
                _visualBody = BuildRiggedBossVisualBody(named);
                return;
            }

            MeshFilter rootFilter = GetComponent<MeshFilter>();
            MeshRenderer rootRenderer = GetComponent<MeshRenderer>();
            if (rootFilter != null && rootRenderer != null && rootFilter.sharedMesh != null)
            {
                GameObject body = named != null ? named.gameObject : new GameObject(BossVisualBodyName);
                body.layer = gameObject.layer;
                body.transform.SetParent(transform, false);
                body.transform.localPosition = Vector3.zero;
                body.transform.localRotation = Quaternion.identity;
                body.transform.localScale = Vector3.one;

                MeshFilter mf = body.GetComponent<MeshFilter>();
                if (mf == null) mf = body.AddComponent<MeshFilter>();
                mf.sharedMesh = rootFilter.sharedMesh;

                MeshRenderer mr = body.GetComponent<MeshRenderer>();
                if (mr == null) mr = body.AddComponent<MeshRenderer>();
                mr.sharedMaterials = rootRenderer.sharedMaterials;
                mr.shadowCastingMode = rootRenderer.shadowCastingMode;
                mr.receiveShadows = rootRenderer.receiveShadows;
                mr.lightProbeUsage = rootRenderer.lightProbeUsage;
                mr.reflectionProbeUsage = rootRenderer.reflectionProbeUsage;
                mr.renderingLayerMask = rootRenderer.renderingLayerMask;
                mr.enabled = rootRenderer.enabled;

                // Remove immediately so no system (hit flash, dissolve, visibility toggles) ever finds a
                // duplicate renderer on the root, and so respawn's SetVisualsVisible cannot re-enable it.
                DestroyImmediate(rootRenderer);
                DestroyImmediate(rootFilter);

                _visualBody = body.transform;
                return;
            }

            // Multi-mesh boss rig: animate the first child that actually renders something (never the hitbox).
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform c = transform.GetChild(i);
                if (c.name == CollisionUtility.EnemyHitboxName) continue;
                if (c.GetComponentInChildren<Renderer>(true) != null)
                {
                    _visualBody = c;
                    return;
                }
            }
        }

        private bool HasRiggedSkin()
        {
            if (GetComponentInChildren<SkinnedMeshRenderer>(true) != null) return true;
            Transform[] all = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;
                string n = all[i].name;
                if (n.Equals("Armature", System.StringComparison.OrdinalIgnoreCase)
                    || n.Equals("Hips", System.StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool IsBossAuxiliaryChild(Transform c)
        {
            if (c == null) return true;
            if (c.name == CollisionUtility.EnemyHitboxName) return true;
            string n = c.name;
            // Runtime-created UI / VFX children must stay on the root.
            return n.IndexOf("Health", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Bar", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Telegraph", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Canvas", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private Transform BuildRiggedBossVisualBody(Transform named)
        {
            Transform body = named;
            if (body == null)
            {
                GameObject go = new GameObject(BossVisualBodyName);
                go.layer = gameObject.layer;
                body = go.transform;
                body.SetParent(transform, false);
                body.localPosition = Vector3.zero;
                body.localRotation = Quaternion.identity;
                body.localScale = Vector3.one;
            }

            int count = transform.childCount;
            Transform[] children = new Transform[count];
            for (int i = 0; i < count; i++) children[i] = transform.GetChild(i);
            for (int i = 0; i < count; i++)
            {
                Transform c = children[i];
                if (c == null || c == body) continue;
                if (IsBossAuxiliaryChild(c)) continue;
                // worldPositionStays = true: bone transforms keep their exact world pose, and the
                // SkinnedMeshRenderer's bone references are untouched.
                c.SetParent(body, true);
            }

            SkinnedMeshRenderer[] skins = body.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < skins.Length; i++)
            {
                if (skins[i] != null) skins[i].updateWhenOffscreen = true;
            }
            return body;
        }

        private void SetupCharacterController()
        {
            _cc = GetComponent<CharacterController>();
            if (_cc == null)
            {
                _cc = gameObject.AddComponent<CharacterController>();
            }

            Vector3 lossy = transform.lossyScale;
            float horizScale = Mathf.Max(0.1f, Mathf.Max(Mathf.Abs(lossy.x), Mathf.Abs(lossy.z)));
            float vertScale = Mathf.Max(0.1f, Mathf.Abs(lossy.y));

            _worldRadius = 1.35f;
            _worldHeight = 2.75f;

            _cc.radius = _worldRadius / horizScale;
            _cc.height = _worldHeight / vertScale;
            _cc.center = new Vector3(0f, (_worldHeight * 0.5f) / vertScale, 0f);
            _cc.slopeLimit = 48f;
            _cc.stepOffset = Mathf.Min(0.55f, _worldHeight * 0.25f);
            _cc.skinWidth = 0.08f;
            _cc.minMoveDistance = 0f;

            CollisionUtility.IgnoreOwnHierarchyColliders(_cc);
            // Bullet hitbox sized to the visible Crystal Beast model (3.40m tall, tail/head reaching ~1.78m forward).
            // The CharacterController is only 2.75m tall with radius 1.35m, so head/horn and tail shots missed.
            CollisionUtility.EnsureEnemyHitbox(transform, new Vector3(-1.28f, -0.02f, -0.72f), new Vector3(1.28f, 3.55f, 1.98f));
        }

        private void Start()
        {
            _player = FindPlayer();

            // Snap boss onto verified solid floor so it never spawns floating or embedded
            Physics.SyncTransforms();
            SnapToSafeGround(_spawnPosition);
            _spawnPosition = transform.position;
            CollisionUtility.IgnoreOwnHierarchyColliders(_cc);
            DiscoverParts();
            SnapshotPartHealth();
            ApplyVoidlessBossMaterial();
            EnsureAnimController();
        }

        private void EnsureAnimController()
        {
            if (_bossAnim == null) _bossAnim = GetComponent<BossAnimator>();
            if (_bossAnim != null) _bossAnim.enabled = false;

            if (_anim == null) _anim = GetComponent<EnemyAnimationController>();
            if (_anim == null) _anim = gameObject.AddComponent<EnemyAnimationController>();

            EnsureBossVisualBody();
            Transform vis = _visualBody;
            if (vis != null && _anim.VisualRoot != vis)
            {
                _anim.Init(vis, EnemyAnimArchetype.HiveBoss, new Color(0.22f, 1.0f, 0.58f));
            }
        }

        private void SnapToSafeGround(Vector3 desiredPos)
        {
            Vector3 safePos = CollisionUtility.FindSafeGroundPosition(
                desiredPos, _worldRadius, _worldHeight, transform, 6.0f);
            if (_cc != null) _cc.enabled = false;
            transform.position = safePos;
            if (_cc != null) _cc.enabled = true;
            _verticalVelocity = -2.5f;
        }

        public void DiscoverParts()
        {
            breakableParts.Clear();
            _lastPartHealth.Clear();
            BreakableBossPart[] found = GetComponentsInChildren<BreakableBossPart>(true);
            for (int i = 0; i < found.Length; i++)
            {
                found[i].ownerBoss = this;
                breakableParts.Add(found[i]);
                _lastPartHealth[found[i]] = found[i].currentHealth;
            }
            if (_cc != null)
            {
                CollisionUtility.IgnoreOwnHierarchyColliders(_cc);
            }
        }

        private PlayerController FindPlayer()
        {
#if UNITY_2023_1_OR_NEWER
            return FindFirstObjectByType<PlayerController>();
#else
            return FindObjectOfType<PlayerController>();
#endif
        }

        private void UpdateGravity(float dt)
        {
            if (_cc != null && _cc.enabled && _cc.isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -3.0f;
            }
            else
            {
                _verticalVelocity = Mathf.Max(-32f, _verticalVelocity - gravity * dt);
            }
        }

        private bool IsWithinArenaLeash(Vector3 pos, float maxRadius)
        {
            float dx = pos.x - _spawnPosition.x;
            float dz = pos.z - _spawnPosition.z;
            return (dx * dx + dz * dz) < (maxRadius * maxRadius);
        }

        private void Update()
        {
            UpdateRecoilVisual();

            if (isDead || !GameMenuManager.IsGameplayActive) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);

            // Safety recovery if boss ever falls below the arena
            if (transform.position.y < -25f)
            {
                SnapToSafeGround(_spawnPosition);
                return;
            }

            if (_player == null)
            {
                _player = FindPlayer();
                UpdateGravity(dt);
                if (_cc != null && _cc.enabled) _cc.Move(Vector3.up * (_verticalVelocity * dt));
                return;
            }

            if (Time.time < _staggerUntil)
            {
                isStaggered = true;
                CurrentTelegraph = "STAGGERED!";
                UpdateGravity(dt);
                if (_cc != null && _cc.enabled) _cc.Move(Vector3.up * (_verticalVelocity * dt));
                return;
            }
            isStaggered = false;

            if (_isAttacking) return;

            UpdateGravity(dt);

            // If player is stealthed, boss briefly loses lock and patrols
            if (_player.IsStealthed)
            {
                CurrentTelegraph = "SEARCHING (STEALTHED)";
                PatrolArena(dt);
                return;
            }

            Vector3 toPlayer = _player.transform.position - transform.position;
            toPlayer.y = 0f;
            float dist = toPlayer.magnitude;

            if (dist > detectionRange)
            {
                CurrentTelegraph = string.Empty;
                PatrolArena(dt);
                return;
            }

            // Face player smoothly
            if (toPlayer.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt * 4.5f);
            }

            if (Time.time >= _nextAttackTime)
            {
                if (dist <= slamRadius * 1.15f)
                {
                    StartCoroutine(CrystalSlamRoutine());
                    return;
                }
                if (dist <= 16.5f)
                {
                    StartCoroutine(LungeAttackRoutine());
                    return;
                }
            }

            // Approach player using solid CharacterController movement + wall avoidance + plateau edge check
            Vector3 separation = CollisionUtility.ComputeEntitySeparation(transform, _worldRadius, 2.8f);
            Vector3 horizVel = separation;

            if (dist > 4.2f)
            {
                Vector3 desiredDir = toPlayer.sqrMagnitude > 0.01f ? toPlayer.normalized : transform.forward;
                Vector3 steered = CollisionUtility.ComputeObstacleAvoidanceDirection(_cc, desiredDir, _player.transform, 2.8f);
                Vector3 candidatePos = transform.position + steered * (moveSpeed * dt);

                if (IsWithinArenaLeash(candidatePos, 17.5f) && CollisionUtility.HasGroundAhead(_cc, steered, 2.0f, 4.0f))
                {
                    horizVel += steered * moveSpeed;
                }
            }

            if (_cc != null && _cc.enabled)
            {
                Vector3 totalMove = new Vector3(horizVel.x, _verticalVelocity, horizVel.z) * dt;
                CollisionUtility.MoveCharacterSwept(_cc, totalMove, 0.40f, false);
            }
        }

        private void PatrolArena(float dt)
        {
            _patrolAngle += dt * 0.4f;
            Vector3 target = new Vector3(_spawnPosition.x + Mathf.Cos(_patrolAngle) * 7.5f, transform.position.y, _spawnPosition.z + Mathf.Sin(_patrolAngle) * 7.5f);
            Vector3 dir = target - transform.position;
            dir.y = 0f;

            Vector3 horizVel = CollisionUtility.ComputeEntitySeparation(transform, _worldRadius, 2.4f);

            if (dir.sqrMagnitude > 0.05f)
            {
                Vector3 steered = CollisionUtility.ComputeObstacleAvoidanceDirection(_cc, dir.normalized, null, 2.6f);
                Quaternion look = Quaternion.LookRotation(steered, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, look, dt * 2.5f);

                if (CollisionUtility.HasGroundAhead(_cc, steered, 2.0f, 4.0f))
                {
                    horizVel += steered * (moveSpeed * 0.55f);
                }
            }

            if (_cc != null && _cc.enabled)
            {
                Vector3 totalMove = new Vector3(horizVel.x, _verticalVelocity, horizVel.z) * dt;
                CollisionUtility.MoveCharacterSwept(_cc, totalMove, 0.40f, false);
            }
        }

        private IEnumerator LungeAttackRoutine()
        {
            _isAttacking = true;
            CurrentTelegraph = "TELEGRAPH: CRYSTAL LUNGE!";
            EnsureAnimController();
            if (_anim != null) _anim.TriggerBossAttack(EnemyAnimationController.BossAttackStyle.Cleave, 0.65f, 0.48f, 0.35f);

            // Brief crouch/rear telegraph using physics movement (never raw transform teleport)
            float t = 0f;
            float prevSin = 0f;
            while (t < 0.65f)
            {
                if (isDead || Time.time < _staggerUntil) { EndAttack(); yield break; }
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                t += dt;
                UpdateGravity(dt);

                float curSin = Mathf.Sin(Mathf.Clamp01(t / 0.65f) * Mathf.PI);
                float backDelta = (curSin - prevSin) * 0.6f;
                prevSin = curSin;

                Vector3 move = -transform.forward * backDelta + Vector3.up * (_verticalVelocity * dt);
                if (_cc != null && _cc.enabled)
                {
                    CollisionUtility.MoveCharacterSwept(_cc, move, 0.35f, false);
                }
                yield return null;
            }

            // Swept forward lunge (stops solidly at walls, spires, and island edges)
            CurrentTelegraph = "LUNGING!";
            bool hitPlayer = false;
            float lungeTime = 0f;
            Vector3 lungeDir = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
            if (lungeDir.sqrMagnitude < 0.01f) lungeDir = Vector3.forward;

            while (lungeTime < 0.48f)
            {
                if (isDead || Time.time < _staggerUntil) { EndAttack(); yield break; }
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                lungeTime += dt;
                UpdateGravity(dt);

                Vector3 stepHoriz = lungeDir * (lungeSpeed * dt);
                Vector3 candidatePos = transform.position + stepHoriz;
                bool canAdvance = IsWithinArenaLeash(candidatePos, 18.0f) && CollisionUtility.HasGroundAhead(_cc, lungeDir, 1.8f, 4.0f);

                Vector3 delta = (canAdvance ? stepHoriz : Vector3.zero) + Vector3.up * (_verticalVelocity * dt);
                if (_cc != null && _cc.enabled)
                {
                    CollisionFlags flags = CollisionUtility.MoveCharacterSwept(_cc, delta, 0.38f, true);
                    if ((flags & CollisionFlags.Sides) != 0)
                    {
                        // Blocked by wall/pillar — end lunge cleanly
                        break;
                    }
                }

                if (!hitPlayer && _player != null && Vector3.Distance(transform.position, _player.transform.position) < 3.4f)
                {
                    _player.TakeDamage(lungeDamage, lungeDir);
                    hitPlayer = true;
                }
                yield return null;
            }

            EndAttack();
        }

        private IEnumerator CrystalSlamRoutine()
        {
            _isAttacking = true;
            CurrentTelegraph = "TELEGRAPH: CRYSTAL SLAM AoE!";
            EnsureAnimController();
            if (_anim != null) _anim.TriggerBossAttack(EnemyAnimationController.BossAttackStyle.Slam, 0.85f, 0.26f, 0.42f);

            // Spawn a temporary glowing telegraph ring on the ground
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(ring.GetComponent<Collider>());
            ring.transform.position = new Vector3(transform.position.x, transform.position.y + 0.08f, transform.position.z);
            ring.transform.localScale = new Vector3(slamRadius * 2f, 0.04f, slamRadius * 2f);
            Renderer rr = ring.GetComponent<Renderer>();
            if (rr != null)
            {
                Shader sh = Shader.Find("AstralFrontier/AstralCelShader") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                Material m = new Material(sh);
                m.color = new Color(0.85f, 0.15f, 1.0f, 0.5f);
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", new Color(0.85f, 0.15f, 1.0f) * 2.2f);
                rr.material = m;
            }

            float t = 0f;
            while (t < 0.85f)
            {
                if (isDead || Time.time < _staggerUntil)
                {
                    Destroy(ring);
                    EndAttack();
                    yield break;
                }
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                t += dt;
                UpdateGravity(dt);
                if (_cc != null && _cc.enabled) _cc.Move(Vector3.up * (_verticalVelocity * dt));
                yield return null;
            }

            Destroy(ring);
            AstralVFX.SpawnBossSlamShockwave(transform.position, slamRadius);

            if (_player != null && Vector3.Distance(transform.position, _player.transform.position) <= slamRadius)
            {
                Vector3 hitDir = (_player.transform.position - transform.position).normalized;
                _player.TakeDamage(slamDamage, hitDir);
            }

            EndAttack();
        }

        private void EndAttack()
        {
            _isAttacking = false;
            CurrentTelegraph = string.Empty;
            _nextAttackTime = Time.time + attackCooldown;
        }

        public void TakeBodyDamage(float amount, bool fromPart = false)
        {
            if (isDead) return;

            Vector3 pendingPoint;
            Vector3 pendingDir;
            HitFeelKind kind;
            bool hasPending = HitFeelSystem.TryGetPendingHit(out pendingPoint, out pendingDir, out kind);
            if (!hasPending) kind = HitFeelKind.Rifle;

            if (fromPart)
            {
                ReactToPartHits(hasPending, pendingPoint, pendingDir, kind);
            }
            else
            {
                Vector3 dir = hasPending ? pendingDir : (_player != null ? transform.position - _player.transform.position : -transform.forward);
                dir.y = 0f;
                dir = dir.sqrMagnitude > 0.001f ? dir.normalized : transform.forward;
                Vector3 point = hasPending ? pendingPoint : transform.position + Vector3.up * (_worldHeight * 0.55f) - dir * _worldRadius;
                ReactToBodyHit(point, dir, kind);
            }

            currentHealth = Mathf.Max(0f, currentHealth - amount);
            EnsureAnimController();
            if (_anim != null && currentHealth > 0f)
            {
                Vector3 hitDir = hasPending ? pendingDir : (_player != null ? transform.position - _player.transform.position : -transform.forward);
                _anim.TriggerHitFlinch(hitDir, HitFeelSystem.IsMeleeKind(kind) ? 1.25f : 0.85f);
            }
            if (currentHealth <= 0f)
            {
                Die();
            }
        }

        public void ApplyStagger(float duration)
        {
            _staggerUntil = Mathf.Max(_staggerUntil, Time.time + duration);
            if (_bossAnim != null) _bossAnim.TriggerStagger(duration);
        }

        private BreakableBossPart FindStruckPart(bool hasPending, Vector3 pendingPoint)
        {
            BreakableBossPart best = null;
            float bestDrop = 0.001f;
            for (int i = 0; i < breakableParts.Count; i++)
            {
                BreakableBossPart p = breakableParts[i];
                if (p == null) continue;
                float prev;
                if (!_lastPartHealth.TryGetValue(p, out prev)) prev = p.maxHealth;
                float drop = prev - p.currentHealth;
                if (p.isBroken && prev > 0f) drop = Mathf.Max(drop, prev);
                if (drop > bestDrop)
                {
                    bestDrop = drop;
                    best = p;
                }
            }
            if (best == null && hasPending)
            {
                float bestDist = float.MaxValue;
                for (int i = 0; i < breakableParts.Count; i++)
                {
                    BreakableBossPart p = breakableParts[i];
                    if (p == null) continue;
                    float d = (p.transform.position - pendingPoint).sqrMagnitude;
                    if (d < bestDist) { bestDist = d; best = p; }
                }
            }
            return best;
        }

        private void SnapshotPartHealth()
        {
            for (int i = 0; i < breakableParts.Count; i++)
            {
                BreakableBossPart p = breakableParts[i];
                if (p == null) continue;
                _lastPartHealth[p] = p.isBroken ? 0f : p.currentHealth;
            }
        }

        private void ReactToPartHits(bool hasPending, Vector3 pendingPoint, Vector3 pendingDir, HitFeelKind kind)
        {
            // Splash damage (shockwave / nova) can nick several parts at once; react to each that lost health.
            bool any = false;
            bool melee = HitFeelSystem.IsMeleeKind(kind);
            for (int i = 0; i < breakableParts.Count; i++)
            {
                BreakableBossPart p = breakableParts[i];
                if (p == null) continue;
                float prev;
                if (!_lastPartHealth.TryGetValue(p, out prev)) prev = p.maxHealth;
                bool damaged = p.currentHealth < prev - 0.001f || (p.isBroken && prev > 0f);
                if (!damaged) continue;
                any = true;

                Vector3 point = hasPending && (p.transform.position - pendingPoint).sqrMagnitude < 9f ? pendingPoint : p.transform.position;
                Vector3 dir = hasPending ? pendingDir : (_player != null ? point - _player.transform.position : -transform.forward);
                if (dir.sqrMagnitude < 0.001f) dir = -transform.forward;
                dir.Normalize();

                if (!p.isBroken && p.gameObject.activeInHierarchy)
                {
                    HitFeelSystem.FlashRenderers(p.gameObject, new Color(1f, 0.95f, 0.65f), 0.10f);
                }
                AstralVFX.SpawnDirectionalImpactBurst(point, -dir, true, melee);
                AddRecoil(dir, melee ? 0.22f : 0.13f);
            }

            if (!any)
            {
                BreakableBossPart p = FindStruckPart(hasPending, pendingPoint);
                if (p != null && !p.isBroken) HitFeelSystem.FlashRenderers(p.gameObject, new Color(1f, 0.95f, 0.65f), 0.10f);
            }
            SnapshotPartHealth();

            // Weakpoint/part hit: electric crit impact, micro hit-stop and camera punch
            Vector3 d = hasPending ? pendingDir : Vector3.zero;
            HitFeelSystem.ReactMonsterHit(kind, true, true, d);
            if (_bossAnim == null) _bossAnim = GetComponent<BossAnimator>();
        }

        private void ReactToBodyHit(Vector3 point, Vector3 dir, HitFeelKind kind)
        {
            bool melee = HitFeelSystem.IsMeleeKind(kind);
            bool crit = kind == HitFeelKind.RifleCrit || kind == HitFeelKind.MeleeCrit;
            HitFeelSystem.FlashRenderersExcludingParts(gameObject, crit ? new Color(1f, 0.93f, 0.62f) : Color.white, crit || melee ? 0.10f : 0.085f);
            AstralVFX.SpawnDirectionalImpactBurst(point, -dir, crit, melee);
            AddRecoil(dir, melee ? 0.26f : (crit ? 0.16f : 0.11f));
            HitFeelSystem.ReactMonsterHit(kind, crit, false, dir);
        }

        private void AddRecoil(Vector3 dir, float amount)
        {
            Vector3 flat = new Vector3(dir.x, 0f, dir.z);
            if (flat.sqrMagnitude < 0.001f) return;
            _recoilOffset += flat.normalized * amount;
            if (_recoilOffset.magnitude > 0.35f) _recoilOffset = _recoilOffset.normalized * 0.35f;
        }

        /// <summary>Visual-only recoil jolt on the boss body child (never moves the physics root).</summary>
        private void UpdateRecoilVisual()
        {
            if (!_recoilChildCaptured)
            {
                _recoilChildCaptured = true;
                EnsureBossVisualBody();
                _recoilChild = _visualBody;
                if (_recoilChild != null) _recoilChildBase = _recoilChild.localPosition;
            }
            if (_recoilChild == null) return;

            if (_recoilOffset.sqrMagnitude > 0.000001f)
            {
                _recoilOffset = Vector3.Lerp(_recoilOffset, Vector3.zero, Mathf.Clamp01(Time.unscaledDeltaTime * 14f));
                if (_recoilOffset.sqrMagnitude < 0.000001f) _recoilOffset = Vector3.zero;
            }
            // BossAnimator rewrites the child local position every LateUpdate from its base, so apply additively here in Update
            // only if the animator is absent; otherwise nudge via a stored offset applied after it in LateUpdate.
        }

        private void LateUpdate()
        {
            if (isDead || _recoilChild == null) return;

            // If nobody (e.g. BossAnimator) rewrote the child since our last nudge, undo our previous nudge first
            // so the offset never accumulates or drifts (also while paused / hit-stopped).
            if (_recoilWasApplied && (_recoilChild.localPosition - _recoilWrittenLocal).sqrMagnitude < 1e-10f)
            {
                _recoilChild.localPosition -= _recoilAppliedLocal;
            }
            _recoilWasApplied = false;

            if (_recoilOffset.sqrMagnitude < 0.000001f) return;
            Vector3 local = transform.InverseTransformDirection(_recoilOffset);
            Vector3 ls = transform.localScale;
            local = new Vector3(
                Mathf.Abs(ls.x) > 0.001f ? local.x / ls.x : local.x,
                Mathf.Abs(ls.y) > 0.001f ? local.y / ls.y : local.y,
                Mathf.Abs(ls.z) > 0.001f ? local.z / ls.z : local.z);
            _recoilChild.localPosition += local;
            _recoilAppliedLocal = local;
            _recoilWrittenLocal = _recoilChild.localPosition;
            _recoilWasApplied = true;
        }

        public void OnPartBroken(BreakableBossPart part)
        {
            ApplyStagger(2.2f);
            if (part != null)
            {
                Vector3 bp = part.transform.position;
                Vector3 away = _player != null ? (bp - _player.transform.position) : transform.forward;
                AstralVFX.SpawnDirectionalImpactBurst(bp, away.sqrMagnitude > 0.001f ? -away.normalized : Vector3.up, true, true, true);
                AddRecoil(away, 0.32f);
            }
            HitFeelSystem.ReactPartBreak(transform.position);
            SnapshotPartHealth();
            if (_player != null)
            {
                _player.ShowNotification($"PART BROKEN: {part.partDisplayName}! Boss STAGGERED! Collect the glowing drop!");
            }
        }

        private void Die()
        {
            isDead = true;
            _isAttacking = false;
            _diedAt = Time.time;
            CurrentTelegraph = "DEFEATED";
            var drops = LootTables.RollBossDrops();
            for (int i = 0; i < drops.Count; i++)
            {
                LootDropPickup.SpawnDrop(transform.position + Vector3.up * 1.4f, drops[i]);
            }
            if (_player != null)
            {
                _player.ShowNotification("CRYSTAL BEAST DEFEATED! High-tier loot dropped — collect & extract at the Golden Beacon!");
            }
            StopAllCoroutines();
            _recoilOffset = Vector3.zero;
            Vector3 killerPos = _player != null ? _player.transform.position : transform.position + transform.forward * 3f;
            EnsureAnimController();
            if (_anim != null)
            {
                _anim.PlayDeathSequence(killerPos, Mathf.Max(2.2f, deathAnimationDuration), () => SetVisualsVisible(false));
            }
            else
            {
                SetVisualsVisible(false);
            }
            StartCoroutine(RespawnRoutine());
        }

        /// <summary>Seconds left on the 120s boss respawn cooldown (0 once elapsed).</summary>
        public float RespawnCooldownRemaining => isDead ? Mathf.Max(0f, (_diedAt + bossRespawnCooldown) - Time.time) : 0f;

        private bool RespawnAllowedNow()
        {
            if (!isDead) return false;
            if (Time.time < _diedAt + Mathf.Max(0f, bossRespawnCooldown)) return false;
            // Only during post-extraction Free Roam, and never while an extraction is running.
            return ExpeditionFlowManager.IsBossRespawnAllowed();
        }

        private IEnumerator RespawnRoutine()
        {
            // Wait out the full cooldown, then keep waiting until post-extraction Free Roam.
            while (isDead)
            {
                if (RespawnAllowedNow())
                {
                    RespawnBoss();
                    yield break;
                }
                yield return null;
            }
        }

        public void RespawnBoss()
        {
            // Hard guard: never bring the boss back before the cooldown ends or outside Free Roam.
            if (isDead && !RespawnAllowedNow()) return;

            StopAllCoroutines();
            isDead = false;
            isStaggered = false;
            _isAttacking = false;
            CurrentTelegraph = string.Empty;
            currentHealth = maxHealth;

            transform.rotation = _spawnRotation;
            Physics.SyncTransforms();
            SnapToSafeGround(_spawnPosition);

            SetVisualsVisible(true);
            EnsureAnimController();
            if (_anim != null) _anim.ResetFromDeath();
            _recoilOffset = Vector3.zero;
            for (int i = 0; i < breakableParts.Count; i++)
            {
                if (breakableParts[i] != null) breakableParts[i].ResetPart();
            }
            SnapshotPartHealth();
            CollisionUtility.IgnoreOwnHierarchyColliders(_cc);
        }

        private void SetVisualsVisible(bool visible)
        {
            Renderer[] rends = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++) rends[i].enabled = visible;
            Collider[] cols = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++) cols[i].enabled = visible;
        }
    }
}
