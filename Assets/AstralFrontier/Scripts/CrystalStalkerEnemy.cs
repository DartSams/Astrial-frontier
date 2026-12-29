using System.Collections;
using UnityEngine;

namespace AstralFrontier
{
    public class CrystalStalkerEnemy : MonoBehaviour
    {
        [Header("Stats")]
        public string enemyName = "Crystal Stalker";
        public float maxHealth = 140f;
        public float currentHealth = 140f;
        public bool isDead;

        [Header("Movement & AI")]
        public float patrolRadius = 8f;
        public float patrolSpeed = 2.8f;
        public float chaseSpeed = 5.3f;
        public float aggroRange = 28f;
        public float attackRange = 3.6f;
        public float attackDamage = 10f;
        public float attackCooldown = 2.6f;
        public float gravity = 22f;

        private CharacterController _cc;
        private Vector3 _homePosition;
        private Vector3 _patrolTarget;
        private Transform _playerTransform;
        private PlayerController _player;


        private Transform _visualRoot;
        private EnemyAnimationController _anim;

        // Hit reaction: swept knockback
        private Vector3 _knockbackVelocity;

        private bool _forceAggro;
        private bool _isAttacking;
        private float _nextAttackTime;
        private float _nextPatrolPickTime;
        private float _verticalVelocity;
        private const float LeapWindup = 0.42f;
        private float _worldRadius = 0.52f;
        private float _worldHeight = 1.08f;

        private void Awake()
        {
            currentHealth = maxHealth;
            _homePosition = transform.position;
            _patrolTarget = _homePosition;


            SetupVisualRoot();
            SetupCharacterController();
            EnsureAnimController();
        }

        private void SetupVisualRoot()
        {
            Transform existing = transform.Find("HiveReaver_Model") ?? transform.Find("VisualRoot");
            if (existing != null)
            {
                _visualRoot = existing;
                return;
            }

            GameObject rootObj = new GameObject("VisualRoot");
            rootObj.transform.SetParent(transform, false);
            rootObj.transform.localPosition = Vector3.zero;
            rootObj.transform.localRotation = Quaternion.identity;
            rootObj.transform.localScale = Vector3.one;

            int count = transform.childCount;
            Transform[] children = new Transform[count];
            for (int i = 0; i < count; i++) children[i] = transform.GetChild(i);
            for (int i = 0; i < count; i++)
            {
                Transform c = children[i];
                if (c == null || c == rootObj.transform) continue;
                string nm = c.name;
                if (nm.IndexOf("Health", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    nm.IndexOf("Bar", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }
                c.SetParent(rootObj.transform, true);
            }
            _visualRoot = rootObj.transform;
        }

        private void EnsureAnimController()
        {
            if (_anim == null) _anim = GetComponent<EnemyAnimationController>();
            if (_anim == null) _anim = gameObject.AddComponent<EnemyAnimationController>();
            Transform target = transform.Find("HiveReaver_Model") ?? _visualRoot;
            if (target != null)
            {
                _anim.Init(target, EnemyAnimArchetype.HiveReaver, new Color(0.24f, 0.96f, 0.56f));
            }
        }

        private void SetupCharacterController()
        {
            // Remove redundant root BoxCollider so CharacterController is the single solid root collider
            BoxCollider rootBox = GetComponent<BoxCollider>();
            if (rootBox != null)
            {
                Destroy(rootBox);
            }

            _cc = GetComponent<CharacterController>();
            if (_cc == null)
            {
                _cc = gameObject.AddComponent<CharacterController>();
            }

            Vector3 lossy = transform.lossyScale;
            float horizScale = Mathf.Max(0.05f, Mathf.Max(Mathf.Abs(lossy.x), Mathf.Abs(lossy.z)));
            float vertScale = Mathf.Max(0.05f, Mathf.Abs(lossy.y));

            _worldRadius = 0.52f;
            _worldHeight = 1.08f;

            _cc.radius = _worldRadius / horizScale;
            _cc.height = _worldHeight / vertScale;
            _cc.center = new Vector3(0f, (_worldHeight * 0.5f) / vertScale, 0f);
            _cc.slopeLimit = 46f;
            _cc.stepOffset = Mathf.Min(0.32f, _worldHeight * 0.32f);
            _cc.skinWidth = 0.05f;
            _cc.minMoveDistance = 0f;

            CollisionUtility.IgnoreOwnHierarchyColliders(_cc);
            // Bullet hitbox sized to the visible Hive Reaver model. The CharacterController is only 1.08m tall,
            // but HighDetailVisualUpgrade swaps in the HiveReaver FBX normalized to 1.88m, so shots at the
            // upper body/head used to pass straight over the collider. Root is scaled 0.36; helper converts to local.
            CollisionUtility.EnsureEnemyHitbox(transform, new Vector3(-0.64f, -0.02f, -0.40f), new Vector3(0.64f, 2.02f, 0.92f));
        }

        private PlayerController FindPlayer()
        {
#if UNITY_2023_1_OR_NEWER
            return FindFirstObjectByType<PlayerController>();
#else
            return FindObjectOfType<PlayerController>();
#endif
        }

        private void Start()
        {
            _player = FindPlayer();
            if (_player != null)
            {
                _playerTransform = _player.transform;
            }

            // Snap cleanly onto solid ground and out of any wall/pillar overlap
            Physics.SyncTransforms();
            SnapToSafeGround(transform.position);
            _homePosition = transform.position;
            _patrolTarget = _homePosition;
        }

        private void SnapToSafeGround(Vector3 desiredPos)
        {
            Vector3 safePos = CollisionUtility.FindSafeGroundPosition(
                desiredPos, _worldRadius, _worldHeight, transform, 5.5f);
            if (_cc != null) _cc.enabled = false;
            transform.position = safePos;
            if (_cc != null) _cc.enabled = true;
            _verticalVelocity = -2f;
        }

        public void ForceAggro(Transform target)
        {
            _forceAggro = true;
            if (target != null)
            {
                _playerTransform = target;
                _player = target.GetComponent<PlayerController>();
            }
        }

        // Visual gait, melee lunge, hit flinch & death collapse are driven by EnemyAnimationController

        /// <summary>Knockback slides through the swept CharacterController mover so it can never push through walls.</summary>
        private void ApplyKnockback(float dt)
        {
            if (_knockbackVelocity.sqrMagnitude < 0.0025f)
            {
                _knockbackVelocity = Vector3.zero;
                return;
            }
            if (_cc != null && _cc.enabled)
            {
                CollisionFlags flags = CollisionUtility.MoveCharacterSwept(_cc, _knockbackVelocity * dt, 0.20f, true);
                if ((flags & CollisionFlags.Sides) != 0)
                {
                    _knockbackVelocity = Vector3.zero;
                    return;
                }
            }
            _knockbackVelocity = Vector3.MoveTowards(_knockbackVelocity, Vector3.zero, 34f * dt);
        }

        private void Update()
        {
            if (isDead || !GameMenuManager.IsGameplayActive) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);

            ApplyKnockback(dt);

            // Safety recovery if knocked off a floating island
            if (transform.position.y < -25f)
            {
                SnapToSafeGround(_homePosition);
                return;
            }

            // Gait, flinch & attack animations are driven by EnemyAnimationController

            if (_player == null)
            {
                _player = FindPlayer();
                if (_player != null) _playerTransform = _player.transform;
            }

            if (_isAttacking) return;

            UpdateGravity(dt);

            bool canSeePlayer = _playerTransform != null &&
                                (_player == null || !_player.IsStealthed || _forceAggro);

            float distToPlayer = _playerTransform != null
                ? Vector3.Distance(transform.position, _playerTransform.position)
                : float.MaxValue;

            if (canSeePlayer && (_forceAggro || distToPlayer <= aggroRange))
            {
                if (distToPlayer <= attackRange && Time.time >= _nextAttackTime)
                {
                    StartCoroutine(TelegraphedLeapBite());
                }
                else
                {
                    MoveToward(_playerTransform.position, chaseSpeed, dt, true);
                }
            }
            else
            {
                PatrolBehavior(dt);
            }
        }

        private void UpdateGravity(float dt)
        {
            if (_cc != null && _cc.enabled && _cc.isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2.5f;
            }
            else
            {
                _verticalVelocity = Mathf.Max(-30f, _verticalVelocity - gravity * dt);
            }
        }

        private void PatrolBehavior(float dt)
        {
            Vector3 flatDiff = _patrolTarget - transform.position;
            flatDiff.y = 0f;
            if (Time.time >= _nextPatrolPickTime || flatDiff.magnitude < 1.2f)
            {
                Vector2 rnd = Random.insideUnitCircle * patrolRadius;
                _patrolTarget = new Vector3(_homePosition.x + rnd.x, transform.position.y, _homePosition.z + rnd.y);
                _nextPatrolPickTime = Time.time + Random.Range(2.5f, 5.0f);
            }
            MoveToward(_patrolTarget, patrolSpeed, dt, false);
        }

        private void MoveToward(Vector3 target, float speed, float dt, bool isChasing)
        {
            Vector3 flatDir = target - transform.position;
            flatDir.y = 0f;

            Vector3 separation = CollisionUtility.ComputeEntitySeparation(transform, _worldRadius, 3.2f);
            Vector3 horizVel = separation;

            if (flatDir.sqrMagnitude > 0.04f)
            {
                Vector3 steeredDir = CollisionUtility.ComputeObstacleAvoidanceDirection(
                    _cc, flatDir.normalized, isChasing ? _playerTransform : null, 2.0f);

                // Avoid walking off floating island edges
                if (!CollisionUtility.HasGroundAhead(_cc, steeredDir, 1.15f, 3.5f))
                {
                    if (!isChasing)
                    {
                        _patrolTarget = _homePosition;
                        _nextPatrolPickTime = Time.time + 1.2f;
                    }
                    steeredDir = Vector3.zero;
                }

                if (steeredDir.sqrMagnitude > 0.01f)
                {
                    Quaternion targetRot = Quaternion.LookRotation(steeredDir, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt * 8f);
                    horizVel += steeredDir * speed;
                }
            }

            if (_cc != null && _cc.enabled)
            {
                Vector3 totalMove = new Vector3(horizVel.x, _verticalVelocity, horizVel.z) * dt;
                CollisionUtility.MoveCharacterSwept(_cc, totalMove, 0.35f, false);
            }
        }

        private IEnumerator TelegraphedLeapBite()
        {
            _isAttacking = true;
            _nextAttackTime = Time.time + attackCooldown;

            Vector3 startPos = transform.position;
            Vector3 targetPos = _playerTransform != null ? _playerTransform.position : startPos + transform.forward * 3f;
            Vector3 lungeDir = new Vector3(targetPos.x - startPos.x, 0f, targetPos.z - startPos.z);
            lungeDir = lungeDir.sqrMagnitude > 0.01f ? lungeDir.normalized : transform.forward;
            lungeDir.y = 0f;
            if (lungeDir.sqrMagnitude > 0.01f)
            {
                lungeDir.Normalize();
                transform.rotation = Quaternion.LookRotation(lungeDir, Vector3.up);
            }

            EnsureAnimController();
            if (_anim != null) _anim.TriggerMeleeAttack(LeapWindup, 0.30f, 0.25f);
            float windup = 0f;
            while (windup < LeapWindup && !isDead)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                windup += dt;

                // Keep grounded during windup
                UpdateGravity(dt);
                if (_cc != null && _cc.enabled)
                {
                    _cc.Move(Vector3.up * (_verticalVelocity * dt));
                }
                yield return null;
            }

            // Swept physics forward leap (never teleports through walls or floors)
            float leapTime = 0.30f;
            float leapDist = Mathf.Min(2.7f, attackRange);
            float leapSpeed = leapDist / leapTime;
            _verticalVelocity = 5.4f;

            float elapsed = 0f;
            while (elapsed < leapTime && !isDead)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                elapsed += dt;

                _verticalVelocity = Mathf.Max(-28f, _verticalVelocity - gravity * dt);
                Vector3 horizStep = CollisionUtility.HasGroundAhead(_cc, lungeDir, 0.9f, 4.5f)
                    ? lungeDir * (leapSpeed * dt)
                    : Vector3.zero;
                Vector3 delta = horizStep + Vector3.up * (_verticalVelocity * dt);

                if (_cc != null && _cc.enabled)
                {
                    CollisionFlags flags = CollisionUtility.MoveCharacterSwept(_cc, delta, 0.30f, true);
                    if ((flags & CollisionFlags.Sides) != 0)
                    {
                        // Hit a wall/pillar mid-leap; stop horizontal lunge cleanly
                        leapSpeed = 0f;
                    }
                }

                if (lungeDir.sqrMagnitude > 0.01f)
                {
                    transform.rotation = Quaternion.LookRotation(lungeDir, Vector3.up);
                }
                yield return null;
            }

            if (!isDead)
            {
                // Ensure upright pitch after leap
                Vector3 fwd = new Vector3(transform.forward.x, 0f, transform.forward.z);
                if (fwd.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(fwd.normalized, Vector3.up);

                if (_player != null && Vector3.Distance(transform.position, _player.transform.position) <= attackRange + 0.8f)
                {
                    Vector3 hitDir = (_player.transform.position - transform.position).normalized;
                    _player.TakeDamage(attackDamage, hitDir);
                }
            }

            float recover = 0f;
            while (recover < 0.25f && !isDead)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                recover += dt;
                UpdateGravity(dt);
                if (_cc != null && _cc.enabled)
                {
                    _cc.Move(Vector3.up * (_verticalVelocity * dt));
                }
                yield return null;
            }

            _isAttacking = false;
        }

        public void TakeDamage(float amount, bool isCrit = false)
        {
            if (isDead) return;

            // Recover where/how we were struck (set by the weapon right before dealing damage)
            Vector3 hitPoint;
            Vector3 hitDir;
            HitFeelKind kind;
            if (!HitFeelSystem.TryGetPendingHit(out hitPoint, out hitDir, out kind))
            {
                kind = HitFeelKind.Rifle;
                hitDir = _playerTransform != null ? (transform.position - _playerTransform.position) : -transform.forward;
                hitPoint = transform.position + Vector3.up * (_worldHeight * 0.55f) - new Vector3(hitDir.x, 0f, hitDir.z).normalized * _worldRadius;
            }
            hitDir.y = 0f;
            if (hitDir.sqrMagnitude < 0.001f)
            {
                hitDir = _playerTransform != null ? (transform.position - _playerTransform.position) : -transform.forward;
                hitDir.y = 0f;
            }
            hitDir = hitDir.sqrMagnitude > 0.001f ? hitDir.normalized : transform.forward;

            ReactToHit(hitPoint, hitDir, kind, isCrit);

            _forceAggro = true;
            currentHealth = Mathf.Max(0f, currentHealth - amount);

            if (currentHealth <= 0f)
            {
                Die();
            }
        }

        private void ReactToHit(Vector3 hitPoint, Vector3 hitDir, HitFeelKind kind, bool isCrit)
        {
            bool melee = HitFeelSystem.IsMeleeKind(kind);
            bool crit = isCrit || kind == HitFeelKind.RifleCrit || kind == HitFeelKind.MeleeCrit;

            // 1) Bright emissive hit-flash so the strike is instantly visible
            Color flash = crit ? new Color(1f, 0.93f, 0.62f) : Color.white;
            HitFeelSystem.FlashRenderers(gameObject, flash, crit || melee ? 0.10f : 0.085f);

            // 2) Physical knockback away from the attacker (swept, wall-safe)
            float kb = melee ? 8.5f : (kind == HitFeelKind.Nova ? 7.0f : (crit ? 5.2f : 3.4f));
            if (kind == HitFeelKind.Overcharged) kb *= 1.35f;
            _knockbackVelocity = hitDir * kb;

            // 3) Flinch: crisp additive hit-stagger driven by EnemyAnimationController
            EnsureAnimController();
            if (_anim != null) _anim.TriggerHitFlinch(hitDir, melee ? 1.45f : (crit ? 1.2f : 1.0f));

            // 4) Crisp directional sparks/shards spraying back toward the attacker
            AstralVFX.SpawnDirectionalImpactBurst(hitPoint, -hitDir, crit, melee);

            // 5) Meaty impact sound (+ hit-stop / camera punch for melee & crits)
            HitFeelSystem.ReactMonsterHit(kind, crit, false, hitDir);
        }

        private void Die()
        {
            isDead = true;
            var drops = LootTables.RollStalkerDrops();
            for (int i = 0; i < drops.Count; i++)
            {
                LootDropPickup.SpawnDrop(transform.position + Vector3.up * 0.65f, drops[i]);
            }
            if (_player != null)
            {
                _player.ShowNotification(enemyName + " eliminated! Loot dropped nearby.");
            }
            StopAllCoroutines();
            Vector3 killerPos = _playerTransform != null ? _playerTransform.position : transform.position + transform.forward * 2f;
            EnsureAnimController();
            if (_anim != null)
            {
                _anim.PlayDeathSequence(killerPos, 1.35f);
            }
            else
            {
                Destroy(gameObject);
            }
        }


    }
}
