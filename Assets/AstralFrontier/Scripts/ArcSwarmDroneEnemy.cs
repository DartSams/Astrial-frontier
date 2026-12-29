using System.Collections;
using UnityEngine;

namespace AstralFrontier
{
    /// <summary>
    /// Arc Skirmisher Drone: sleek 1.1m hovering electric-cyan octahedral crystal core
    /// surrounded by 2 spinning metallic orbital rings and twin arc-emitter wings.
    /// Uses 3D Physics.SphereCast swept movement to never clip through walls, ceilings, or floors,
    /// orbits/strafes 2.6m-4.2m above ground, and fires rapid 3-round crackling Arc Bolt bursts.
    /// </summary>
    public class ArcSwarmDroneEnemy : MonoBehaviour, IAstralDamageable
    {

        private static T FindOne<T>() where T : Object
        {
#if UNITY_2023_1_OR_NEWER
            return FindFirstObjectByType<T>();
#else
            return FindObjectOfType<T>();
#endif
        }

        private static T[] FindAll<T>() where T : Object
        {
#if UNITY_2023_1_OR_NEWER
            return FindObjectsByType<T>(FindObjectsSortMode.None);
#else
            return FindObjectsOfType<T>();
#endif
        }

        [Header("Stats")]
        public string enemyName = "Arc Skirmisher Drone";
        public float maxHealth = 65f;
        public float currentHealth = 65f;
        public bool isDead;

        [Header("Hover & Flight")]
        public float hoverMinHeight = 2.6f;
        public float hoverMaxHeight = 4.2f;
        public float moveSpeed = 4.6f;
        public float preferredOrbitRange = 11.5f;
        public float aggroRange = 36f;
        public float sweepRadius = 0.62f;

        [Header("Arc Burst Attack")]
        public float boltDamage = 6.5f;
        public float boltSpeed = 29f;
        public int burstCount = 3;
        public float burstInterval = 0.22f;
        public float chargeDuration = 0.55f;
        public float fireCooldown = 2.9f;

        public bool IsDead => isDead;
        public Transform DamageTransform => transform;
        public string DisplayName => enemyName;

        private SphereCollider _hitCollider;
        private Transform _visualRoot;
        private Transform _coreCrystal;
        private Transform _ringOuter;
        private Transform _ringInner;
        private Transform _leftEmitter;
        private Transform _rightEmitter;
        private Renderer _leftEmitterRenderer;
        private Renderer _rightEmitterRenderer;
        private Material _emitterMat;

        private Transform _hpBarRoot;
        private Transform _hpBarFill;
        private float _hpBarBaseWidth = 1.05f;

        private Vector3 _homePosition;
        private Transform _playerTransform;
        private PlayerController _player;
        private bool _forceAggro;

        private Vector3 _knockbackVelocity;
        private EnemyAnimationController _anim;

        private bool _isFiringBurst;
        private float _nextFireTime;
        private float _orbitDir = 1f;
        private float _nextOrbitFlipTime;
        private float _hoverPhase;
        private float _targetHoverHeight = 3.3f;

        private static readonly RaycastHit[] SweepHits = new RaycastHit[32];

        public static ArcSwarmDroneEnemy Spawn(Vector3 position, Transform parent = null)
        {
            Vector3 ground = CollisionUtility.FindSafeGroundPosition(position, 0.7f, 1.4f, null, 5.5f);
            Vector3 hoverPos = ground + Vector3.up * 3.3f;

            // Ensure there is no ceiling right at hoverPos
            if (Physics.Raycast(ground + Vector3.up * 0.5f, Vector3.up, out RaycastHit ceilHit, 3.4f, ~0, QueryTriggerInteraction.Ignore))
            {
                hoverPos = ground + Vector3.up * Mathf.Clamp(ceilHit.distance - 0.6f, 1.8f, 3.3f);
            }

            GameObject go = new GameObject("ArcSwarmDrone");
            if (parent != null) go.transform.SetParent(parent, true);
            go.transform.position = hoverPos;

            ArcSwarmDroneEnemy enemy = go.AddComponent<ArcSwarmDroneEnemy>();
            enemy.BuildVisuals();
            enemy.SetupPhysics();
            return enemy;
        }

        private void Awake()
        {
            currentHealth = maxHealth;
            _homePosition = transform.position;
            _hoverPhase = Random.Range(0f, Mathf.PI * 2f);
            _orbitDir = Random.value < 0.5f ? -1f : 1f;
            _nextOrbitFlipTime = Time.time + Random.Range(2.4f, 4.5f);
            _nextFireTime = Time.time + Random.Range(0.7f, 1.5f);
            _targetHoverHeight = Random.Range(hoverMinHeight + 0.3f, hoverMaxHeight - 0.3f);
        }

        private void Start()
        {
            if (_visualRoot == null) BuildVisuals();
            if (_hitCollider == null) SetupPhysics();
            EnsureAnimController();
            _homePosition = transform.position;
            FindPlayer();
        }

        private void EnsureAnimController()
        {
            if (_anim == null) _anim = GetComponent<EnemyAnimationController>();
            if (_anim == null) _anim = gameObject.AddComponent<EnemyAnimationController>();
            if (_visualRoot != null)
            {
                _anim.Init(_visualRoot, EnemyAnimArchetype.FallenMarauder, new Color(0.16f, 0.90f, 1.0f));
            }
        }

        private void SetupPhysics()
        {
            _hitCollider = GetComponent<SphereCollider>();
            if (_hitCollider == null) _hitCollider = gameObject.AddComponent<SphereCollider>();
            _hitCollider.radius = sweepRadius;
            _hitCollider.center = Vector3.zero;
            _hitCollider.isTrigger = false;
            // Bullet hitbox covering the whole visible drone model (model is centered on the root)
            CollisionUtility.EnsureEnemyHitbox(transform, new Vector3(-0.74f, -0.70f, -0.66f), new Vector3(0.74f, 0.70f, 0.66f));
        }

        private static Material s_voidlessFallenMat;

        private static Material GetVoidlessPatrolMaterial()
        {
            if (s_voidlessFallenMat != null) return s_voidlessFallenMat;
            Shader sh = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("AstralFrontier/AstralCelShader");
            // Never construct a Material from a null shader (throws ArgumentNullException and aborts visual setup).
            if (sh == null) return null;
            Material m = new Material(sh) { name = "Voidless_Fallen_RuntimeMat" };
            m.enableInstancing = true;
            Texture2D alb = Resources.Load<Texture2D>("AstralFrontierTextures/Enemy_Voidless_Fallen_Albedo");
            Texture2D em  = Resources.Load<Texture2D>("AstralFrontierTextures/Enemy_Voidless_Fallen_Emission");
            if (alb != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", alb);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", alb);
            }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Color"))     m.SetColor("_Color", Color.white);
            if (m.HasProperty("_Metallic"))   m.SetFloat("_Metallic", 0.42f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.56f);
            if (em != null)
            {
                m.EnableKeyword("_EMISSION");
                if (m.HasProperty("_EmissionMap"))   m.SetTexture("_EmissionMap", em);
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", new Color(2.4f, 2.4f, 2.4f, 1f));
            }
            s_voidlessFallenMat = m;
            return s_voidlessFallenMat;
        }

        private void BuildVisuals()
        {
            if (_visualRoot != null) return;

            GameObject rootObj = new GameObject("VisualRoot");
            rootObj.transform.SetParent(transform, false);
            _visualRoot = rootObj.transform;

            // Try sculpted Blender FBX model first, falling back cleanly to procedural visuals if not yet imported
            GameObject fbxPrefab = Resources.Load<GameObject>("AstralFrontierModels/Enemy_ArcDrone");
            if (fbxPrefab != null)
            {
                GameObject model = Instantiate(fbxPrefab, _visualRoot, false);
                model.name = "ArcDrone_Model";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;

                Collider[] cols = model.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++) Destroy(cols[i]);

                Renderer[] rends = model.GetComponentsInChildren<Renderer>(true);
                Material voidlessMat = GetVoidlessPatrolMaterial();
                if (voidlessMat != null)
                {
                    for (int rIdx = 0; rIdx < rends.Length; rIdx++)
                    {
                        if (rends[rIdx] == null) continue;
                        int slotCount = Mathf.Max(1, rends[rIdx].sharedMaterials.Length);
                        Material[] mats = new Material[slotCount];
                        for (int sIdx = 0; sIdx < slotCount; sIdx++) mats[sIdx] = voidlessMat;
                        rends[rIdx].sharedMaterials = mats;
                    }
                }
                if (rends.Length > 0)
                {
                    Bounds b = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++) if (rends[i] != null) b.Encapsulate(rends[i].bounds);
                    float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                    if (maxDim > 0.05f && (maxDim < 0.65f || maxDim > 1.85f))
                    {
                        float s = 1.15f / maxDim;
                        model.transform.localScale = Vector3.one * s;
                    }
                    Bounds b2 = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++) if (rends[i] != null) b2.Encapsulate(rends[i].bounds);
                    model.transform.position += (transform.position - b2.center);
                }

                GameObject fbxEmitL = new GameObject("EmitterL");
                fbxEmitL.transform.SetParent(_visualRoot, false);
                fbxEmitL.transform.localPosition = new Vector3(-0.56f, -0.02f, 0.28f);
                _leftEmitter = fbxEmitL.transform;

                GameObject fbxEmitR = new GameObject("EmitterR");
                fbxEmitR.transform.SetParent(_visualRoot, false);
                fbxEmitR.transform.localPosition = new Vector3(0.56f, -0.02f, 0.28f);
                _rightEmitter = fbxEmitR.transform;

                BuildHealthBar(new Color(0.14f, 0.94f, 1.0f), 0.92f);
                return;
            }

            Material titanium = CreateLitMat(new Color(0.14f, 0.17f, 0.23f), 0.78f, 0.68f, Color.black);
            Material silverRing = CreateLitMat(new Color(0.55f, 0.65f, 0.78f), 0.85f, 0.82f, new Color(0.05f, 0.18f, 0.28f));
            Material cyanCrystal = CreateLitMat(new Color(0.12f, 0.92f, 1.0f), 0.20f, 0.94f, new Color(0.35f, 2.40f, 2.90f));
            _emitterMat = CreateLitMat(new Color(0.28f, 0.96f, 1.0f), 0.15f, 0.92f, new Color(0.45f, 2.10f, 2.75f));

            // Electric-cyan octahedral crystal core (interlocked rotated cubes)
            GameObject coreObj = new GameObject("OctahedralCore");
            coreObj.transform.SetParent(_visualRoot, false);
            _coreCrystal = coreObj.transform;
            AddPart("CrystalA", PrimitiveType.Cube, _coreCrystal, Vector3.zero, new Vector3(0.42f, 0.42f, 0.42f), Quaternion.Euler(45f, 0f, 45f), cyanCrystal);
            AddPart("CrystalB", PrimitiveType.Cube, _coreCrystal, Vector3.zero, new Vector3(0.36f, 0.56f, 0.36f), Quaternion.Euler(0f, 45f, 0f), cyanCrystal);
            AddPart("EyeLens", PrimitiveType.Sphere, _visualRoot, new Vector3(0f, 0f, 0.32f), new Vector3(0.18f, 0.14f, 0.10f), Quaternion.identity, _emitterMat);

            // 2 spinning metallic orbital rings
            _ringOuter = BuildSegmentedRing("OrbitalRingOuter", 0.56f, 0.045f, 8, silverRing);
            _ringOuter.localRotation = Quaternion.Euler(26f, 0f, 18f);

            _ringInner = BuildSegmentedRing("OrbitalRingInner", 0.44f, 0.038f, 8, titanium);
            _ringInner.localRotation = Quaternion.Euler(-34f, 20f, -24f);

            // Twin angled arc-emitter wings
            AddPart("WingL", PrimitiveType.Cube, _visualRoot, new Vector3(-0.56f, 0.06f, -0.05f), new Vector3(0.46f, 0.08f, 0.34f), Quaternion.Euler(0f, 16f, -18f), titanium);
            AddPart("WingR", PrimitiveType.Cube, _visualRoot, new Vector3(0.56f, 0.06f, -0.05f), new Vector3(0.46f, 0.08f, 0.34f), Quaternion.Euler(0f, -16f, 18f), titanium);

            GameObject emitL = AddPart("EmitterL", PrimitiveType.Cylinder, _visualRoot, new Vector3(-0.62f, -0.02f, 0.24f), new Vector3(0.09f, 0.22f, 0.09f), Quaternion.Euler(90f, 0f, 0f), _emitterMat);
            GameObject emitR = AddPart("EmitterR", PrimitiveType.Cylinder, _visualRoot, new Vector3(0.62f, -0.02f, 0.24f), new Vector3(0.09f, 0.22f, 0.09f), Quaternion.Euler(90f, 0f, 0f), _emitterMat);
            _leftEmitter = emitL.transform;
            _rightEmitter = emitR.transform;
            _leftEmitterRenderer = emitL.GetComponent<Renderer>();
            _rightEmitterRenderer = emitR.GetComponent<Renderer>();

            // Bottom hover thruster glow
            AddPart("ThrusterNode", PrimitiveType.Sphere, _visualRoot, new Vector3(0f, -0.36f, 0f), new Vector3(0.18f, 0.10f, 0.18f), Quaternion.identity, cyanCrystal);

            BuildHealthBar(new Color(0.14f, 0.94f, 1.0f), 0.92f);
        }

        private Transform BuildSegmentedRing(string name, float radius, float thickness, int segments, Material mat)
        {
            GameObject ringObj = new GameObject(name);
            ringObj.transform.SetParent(_visualRoot, false);
            float segLen = (2f * Mathf.PI * radius / segments) * 0.92f;
            for (int i = 0; i < segments; i++)
            {
                float a = (i / (float)segments) * Mathf.PI * 2f;
                Vector3 pos = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                Quaternion rot = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                AddPart("Seg" + i, PrimitiveType.Cube, ringObj.transform, pos, new Vector3(thickness, thickness, segLen), rot, mat);
            }
            return ringObj.transform;
        }

        private void BuildHealthBar(Color fillColor, float yOffset)
        {
            GameObject root = new GameObject("OverheadHPBar");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = new Vector3(0f, yOffset, 0f);
            _hpBarRoot = root.transform;

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            Material bgMat = new Material(unlit);
            bgMat.color = new Color(0.04f, 0.05f, 0.10f, 0.85f);
            if (bgMat.HasProperty("_BaseColor")) bgMat.SetColor("_BaseColor", new Color(0.04f, 0.05f, 0.10f, 0.85f));

            Material fgMat = new Material(unlit);
            fgMat.color = fillColor;
            if (fgMat.HasProperty("_BaseColor")) fgMat.SetColor("_BaseColor", fillColor);

            GameObject bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(bg.GetComponent<Collider>());
            bg.transform.SetParent(_hpBarRoot, false);
            bg.transform.localScale = new Vector3(_hpBarBaseWidth + 0.08f, 0.13f, 1f);
            bg.GetComponent<Renderer>().sharedMaterial = bgMat;

            GameObject fg = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(fg.GetComponent<Collider>());
            fg.transform.SetParent(_hpBarRoot, false);
            fg.transform.localPosition = new Vector3(0f, 0f, -0.01f);
            fg.transform.localScale = new Vector3(_hpBarBaseWidth, 0.085f, 1f);
            fg.GetComponent<Renderer>().sharedMaterial = fgMat;
            _hpBarFill = fg.transform;

            _hpBarRoot.gameObject.SetActive(false);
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

        private void FindPlayer()
        {
            if (_player != null) return;
            _player = FindOne<PlayerController>();
            if (_player != null) _playerTransform = _player.transform;
        }

        private void Update()
        {
            if (isDead || !GameMenuManager.IsGameplayActive) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            _hoverPhase += dt;

            UpdateHealthBarBillboard();
            AnimateDroneParts(dt);
            ApplySweptKnockback(dt);

            if (transform.position.y < -20f)
            {
                transform.position = _homePosition;
                return;
            }

            // Agile combat gait, attack & flinch visuals are driven by EnemyAnimationController

            FindPlayer();
            if (_playerTransform == null || (_player != null && _player.isDead))
            {
                MaintainHoverHeight(dt);
                return;
            }

            Vector3 toPlayer = _playerTransform.position - transform.position;
            Vector3 toPlayerFlat = new Vector3(toPlayer.x, 0f, toPlayer.z);
            float flatDist = toPlayerFlat.magnitude;
            bool playerHidden = _player != null && _player.IsStealthed;

            bool aggro = (_forceAggro || flatDist <= aggroRange) && !playerHidden;
            if (!aggro)
            {
                MaintainHoverHeight(dt);
                return;
            }

            // Face player cleanly
            if (toPlayerFlat.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(toPlayerFlat.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt * 10f);
            }

            if (Time.time >= _nextOrbitFlipTime)
            {
                _orbitDir = -_orbitDir;
                _nextOrbitFlipTime = Time.time + Random.Range(2.5f, 4.8f);
                _targetHoverHeight = Random.Range(hoverMinHeight + 0.2f, hoverMaxHeight - 0.2f);
            }

            // Compute desired horizontal orbit/chase vector
            Vector3 dirToPlayer = flatDist > 0.01f ? toPlayerFlat / flatDist : transform.forward;
            Vector3 orbitTangent = new Vector3(-dirToPlayer.z, 0f, dirToPlayer.x) * _orbitDir;

            Vector3 desiredHoriz;
            if (flatDist > preferredOrbitRange + 3.5f)
            {
                desiredHoriz = (dirToPlayer * 0.80f + orbitTangent * 0.45f).normalized * moveSpeed;
            }
            else if (flatDist < preferredOrbitRange - 3.5f)
            {
                desiredHoriz = (-dirToPlayer * 0.65f + orbitTangent * 0.75f).normalized * moveSpeed;
            }
            else
            {
                desiredHoriz = orbitTangent * (moveSpeed * 0.88f);
            }

            // Separation from other entities
            Vector3 sep = CollisionUtility.ComputeEntitySeparation(transform, sweepRadius + 0.35f, 4.0f);
            Vector3 moveHoriz = desiredHoriz + sep;

            // Vertical hover control above solid ground
            float desiredYDelta = ComputeHoverVerticalVelocity(dt);
            Vector3 totalMove = new Vector3(moveHoriz.x, desiredYDelta, moveHoriz.z) * dt;

            // Avoid drifting completely off floating islands over endless void
            if (moveHoriz.sqrMagnitude > 0.1f && !HasGroundBelow(transform.position + moveHoriz.normalized * 2.2f))
            {
                Vector3 backToPlayer = (dirToPlayer * moveSpeed * 0.6f);
                totalMove = new Vector3(backToPlayer.x, desiredYDelta, backToPlayer.z) * dt;
            }

            MoveSwept3D(totalMove);

            // Trigger 3-round Arc Burst
            if (!_isFiringBurst && Time.time >= _nextFireTime && flatDist <= 28f && HasLineOfSightToPlayer())
            {
                StartCoroutine(ArcBurstFireRoutine());
            }
        }

        private void AnimateDroneParts(float dt)
        {
            if (_coreCrystal != null)
            {
                _coreCrystal.Rotate(24f * dt, 95f * dt, 18f * dt, Space.Self);
            }
            if (_ringOuter != null)
            {
                _ringOuter.Rotate(0f, 165f * dt, 35f * dt, Space.Self);
            }
            if (_ringInner != null)
            {
                _ringInner.Rotate(45f * dt, -210f * dt, 0f, Space.Self);
            }
        }

        private float ComputeHoverVerticalVelocity(float dt)
        {
            float bob = Mathf.Sin(_hoverPhase * 2.6f) * 0.32f;
            float desiredClearance = Mathf.Clamp(_targetHoverHeight + bob, hoverMinHeight, hoverMaxHeight);

            if (TryGetGroundY(transform.position, out float groundY))
            {
                float targetY = groundY + desiredClearance;
                float diff = targetY - transform.position.y;
                return Mathf.Clamp(diff * 3.8f, -5.5f, 5.5f);
            }

            // Fallback near player height if temporarily over a gap
            if (_playerTransform != null)
            {
                float targetY = _playerTransform.position.y + desiredClearance;
                return Mathf.Clamp((targetY - transform.position.y) * 2.5f, -4.0f, 4.0f);
            }
            return 0f;
        }

        private void MaintainHoverHeight(float dt)
        {
            float vy = ComputeHoverVerticalVelocity(dt);
            MoveSwept3D(new Vector3(0f, vy * dt, 0f));
        }

        private bool TryGetGroundY(Vector3 pos, out float groundY)
        {
            int count = Physics.RaycastNonAlloc(pos + Vector3.up * 0.4f, Vector3.down, SweepHits, 24f, ~0, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            groundY = pos.y - 3.2f;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                Collider c = SweepHits[i].collider;
                if (c == null || CollisionUtility.IsSelfCollider(c, transform)) continue;
                if (_playerTransform != null && (c.transform == _playerTransform || c.transform.IsChildOf(_playerTransform))) continue;
                if (SweepHits[i].distance < bestDist)
                {
                    bestDist = SweepHits[i].distance;
                    groundY = SweepHits[i].point.y;
                    found = true;
                }
            }
            return found;
        }

        private bool HasGroundBelow(Vector3 probePos)
        {
            return TryGetGroundY(probePos, out _);
        }

        /// <summary>Sweeps 3D flight via Physics.SphereCast and slides cleanly along hit normals so the drone never clips walls, ceilings, or floors.</summary>
        private void MoveSwept3D(Vector3 delta)
        {
            float dist = delta.magnitude;
            if (dist < 0.0005f) return;

            Vector3 remaining = delta;
            for (int iter = 0; iter < 2; iter++)
            {
                float stepDist = remaining.magnitude;
                if (stepDist < 0.0005f) break;
                Vector3 dir = remaining / stepDist;

                if (TrySphereCastSolid(transform.position, sweepRadius, dir, stepDist + 0.12f, out RaycastHit hit))
                {
                    float safeDist = Mathf.Max(0f, hit.distance - 0.12f);
                    transform.position += dir * safeDist;

                    // Slide remaining vector along obstacle normal
                    float leftover = stepDist - safeDist;
                    Vector3 slide = Vector3.ProjectOnPlane(dir * leftover, hit.normal);
                    remaining = slide;

                    // If we hit a side wall while orbiting, flip orbit direction so the drone stays agile
                    if (Mathf.Abs(hit.normal.y) < 0.45f)
                    {
                        _orbitDir = -_orbitDir;
                    }
                }
                else
                {
                    transform.position += remaining;
                    break;
                }
            }
        }

        private bool TrySphereCastSolid(Vector3 origin, float radius, Vector3 dir, float maxDist, out RaycastHit bestHit)
        {
            bestHit = default(RaycastHit);
            int count = Physics.SphereCastNonAlloc(origin, radius, dir, SweepHits, maxDist, ~0, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                Collider c = SweepHits[i].collider;
                if (c == null || CollisionUtility.IsSelfCollider(c, transform)) continue;
                if (SweepHits[i].distance < nearest)
                {
                    nearest = SweepHits[i].distance;
                    bestHit = SweepHits[i];
                    found = true;
                }
            }
            return found;
        }

        private bool HasLineOfSightToPlayer()
        {
            if (_playerTransform == null) return false;
            Vector3 target = _playerTransform.position + Vector3.up * 1.15f;
            Vector3 diff = target - transform.position;
            float dist = diff.magnitude;
            if (dist < 0.5f) return true;

            int count = Physics.RaycastNonAlloc(transform.position, diff / dist, SweepHits, dist, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider c = SweepHits[i].collider;
                if (c == null || CollisionUtility.IsSelfCollider(c, transform)) continue;
                if (c.transform == _playerTransform || c.transform.IsChildOf(_playerTransform)) continue;
                if (SweepHits[i].distance < dist - 0.7f) return false;
            }
            return true;
        }

        private IEnumerator ArcBurstFireRoutine()
        {
            _isFiringBurst = true;
            EnsureAnimController();
            if (_anim != null) _anim.TriggerRangedAttack(chargeDuration);

            // Brief charge glow on twin arc emitters
            SetEmitterEmission(new Color(1.4f, 3.8f, 4.5f));
            float charge = 0f;
            while (charge < chargeDuration && !isDead)
            {
                if (GameMenuManager.IsGameplayActive) charge += Time.deltaTime;
                yield return null;
            }

            for (int i = 0; i < burstCount && !isDead; i++)
            {
                while (!GameMenuManager.IsGameplayActive && !isDead) yield return null;
                if (isDead || _playerTransform == null) break;

                Transform emitter = (i % 2 == 0) ? _leftEmitter : _rightEmitter;
                Vector3 origin = emitter != null ? emitter.position : transform.position + transform.forward * 0.5f;
                Vector3 aimPos = _playerTransform.position + Vector3.up * 1.1f;
                Vector3 dir = (aimPos - origin).normalized;

                // Slight dodgeable spread
                dir = Quaternion.Euler(Random.Range(-1.8f, 1.8f), Random.Range(-2.2f, 2.2f), 0f) * dir;
                ArcBoltProjectile.Spawn(origin, dir, boltSpeed, boltDamage, transform);
                if (i > 0 && _anim != null) _anim.TriggerRangedRecoilOnly(0.75f);
                PersonaAudioDirector.NotifyCombatAction();

                float wait = 0f;
                while (wait < burstInterval && !isDead)
                {
                    if (GameMenuManager.IsGameplayActive) wait += Time.deltaTime;
                    yield return null;
                }
            }

            SetEmitterEmission(new Color(0.45f, 2.10f, 2.75f));
            _nextFireTime = Time.time + fireCooldown + Random.Range(-0.25f, 0.35f);
            _isFiringBurst = false;
        }

        private void SetEmitterEmission(Color emission)
        {
            if (_emitterMat != null && _emitterMat.HasProperty("_EmissionColor"))
            {
                _emitterMat.SetColor("_EmissionColor", emission);
            }
        }

        private void ApplySweptKnockback(float dt)
        {
            if (_knockbackVelocity.sqrMagnitude < 0.0025f)
            {
                _knockbackVelocity = Vector3.zero;
                return;
            }
            MoveSwept3D(_knockbackVelocity * dt);
            _knockbackVelocity = Vector3.MoveTowards(_knockbackVelocity, Vector3.zero, 28f * dt);
        }

        public void TakeDamage(float amount, bool isCrit = false)
        {
            if (isDead) return;

            Vector3 hitPoint;
            Vector3 hitDir;
            HitFeelKind kind;
            if (!HitFeelSystem.TryGetPendingHit(out hitPoint, out hitDir, out kind))
            {
                kind = isCrit ? HitFeelKind.RifleCrit : HitFeelKind.Rifle;
                hitDir = _playerTransform != null ? (transform.position - _playerTransform.position) : -transform.forward;
                hitPoint = transform.position;
            }
            hitDir = hitDir.sqrMagnitude > 0.001f ? hitDir.normalized : -transform.forward;

            bool melee = HitFeelSystem.IsMeleeKind(kind);
            bool crit = isCrit || kind == HitFeelKind.RifleCrit || kind == HitFeelKind.MeleeCrit;

            Color flash = crit ? new Color(1f, 0.94f, 0.55f) : Color.white;
            HitFeelSystem.FlashRenderers(gameObject, flash, crit ? 0.11f : 0.085f);
            HitFeelSystem.ReactMonsterHit(kind, crit, false, hitDir);
            AstralVFX.SpawnDirectionalImpactBurst(hitPoint, -hitDir, crit, melee);
            PrototypeHUD.SpawnDamageNumber(hitPoint, amount, crit);
            PersonaAudioDirector.NotifyCombatAction();

            // Agile knockback impulse (swept in 3D!)
            float kb = crit ? 6.8f : 4.4f;
            _knockbackVelocity = new Vector3(hitDir.x, hitDir.y * 0.35f, hitDir.z).normalized * kb;

            EnsureAnimController();
            if (_anim != null) _anim.TriggerHitFlinch(hitDir, crit ? 1.3f : 1.0f);

            _forceAggro = true;
            currentHealth = Mathf.Max(0f, currentHealth - amount);
            UpdateHealthBarVisual();

            if (currentHealth <= 0f)
            {
                Die();
            }
        }

        private void UpdateHealthBarVisual()
        {
            if (_hpBarRoot == null || _hpBarFill == null) return;
            if (currentHealth < maxHealth && !isDead)
            {
                _hpBarRoot.gameObject.SetActive(true);
                float pct = Mathf.Clamp01(currentHealth / Mathf.Max(1f, maxHealth));
                _hpBarFill.localScale = new Vector3(_hpBarBaseWidth * pct, 0.085f, 1f);
                _hpBarFill.localPosition = new Vector3(-_hpBarBaseWidth * (1f - pct) * 0.5f, 0f, -0.01f);
            }
        }

        private void UpdateHealthBarBillboard()
        {
            if (_hpBarRoot == null || !_hpBarRoot.gameObject.activeSelf) return;
            Camera cam = Camera.main;
            if (cam != null)
            {
                _hpBarRoot.rotation = Quaternion.LookRotation(_hpBarRoot.position - cam.transform.position);
            }
        }

        private void Die()
        {
            isDead = true;
            ExpeditionFlowManager.NotifyEnemyDefeated();
            if (_hpBarRoot != null) _hpBarRoot.gameObject.SetActive(false);

            Vector3 dropPos = transform.position;
            if (TryGetGroundY(transform.position, out float gy))
            {
                dropPos = new Vector3(transform.position.x, gy + 0.7f, transform.position.z);
            }

            var drops = LootTables.RollStalkerDrops();
            if (Random.value < 0.40f)
            {
                drops.Add(new InventoryItem(
                    "Arc Gyro Capacitor",
                    LootRarity.Uncommon,
                    ItemCategory.MonsterPart,
                    "Crafting Part • Arc Drone",
                    "Crackling magnetic stabilizer harvested from an Arc Skirmisher Drone.",
                    1,
                    0f
                ));
            }
            for (int i = 0; i < drops.Count; i++)
            {
                LootDropPickup.SpawnDrop(dropPos, drops[i]);
            }

            if (_player != null)
            {
                _player.ShowNotification(enemyName + " shattered!");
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

        private static GameObject AddPart(string name, PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Quaternion rot, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
            return go;
        }

        private static Material CreateLitMat(Color color, float metallic, float smoothness, Color emission)
        {
            Shader sh = Shader.Find("AstralFrontier/AstralCelShader")
                     ?? Shader.Find("Universal Render Pipeline/Lit")
                     ?? Shader.Find("Standard");
            Material mat = new Material(sh);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (emission.maxColorComponent > 0.01f && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission);
            }
            return mat;
        }
    }

    /// <summary>Swept crackling Arc Bolt fired in 3-round bursts by ArcSwarmDroneEnemy.</summary>
    public class ArcBoltProjectile : MonoBehaviour
    {
        private Vector3 _dir;
        private float _speed;
        private float _damage;
        private Transform _ownerRoot;
        private float _lifeRemaining = 2.2f;

        public static ArcBoltProjectile Spawn(Vector3 origin, Vector3 direction, float speed, float damage, Transform ownerRoot)
        {
            GameObject go = new GameObject("ArcBoltProjectile");
            go.transform.position = origin;
            go.transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            Material mat = new Material(unlit);
            mat.color = new Color(0.28f, 0.96f, 1.0f, 1f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.28f, 0.96f, 1.0f, 1f));

            GameObject boltMesh = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(boltMesh.GetComponent<Collider>());
            boltMesh.transform.SetParent(go.transform, false);
            boltMesh.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            boltMesh.transform.localScale = new Vector3(0.09f, 0.34f, 0.09f);
            boltMesh.GetComponent<Renderer>().sharedMaterial = mat;

            ArcBoltProjectile proj = go.AddComponent<ArcBoltProjectile>();
            proj._dir = direction.normalized;
            proj._speed = speed;
            proj._damage = damage;
            proj._ownerRoot = ownerRoot;
            return proj;
        }

        private void Update()
        {
            if (!GameMenuManager.IsGameplayActive) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            _lifeRemaining -= dt;
            if (_lifeRemaining <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            float step = _speed * dt;
            if (Physics.SphereCast(transform.position, 0.14f, _dir, out RaycastHit hit, step, ~0, QueryTriggerInteraction.Ignore))
            {
                if (_ownerRoot == null || !CollisionUtility.IsSelfCollider(hit.collider, _ownerRoot))
                {
                    PlayerController player = hit.collider.GetComponentInParent<PlayerController>();
                    if (player != null && !player.isDead)
                    {
                        player.TakeDamage(_damage, _dir);
                    }
                    AstralVFX.SpawnImpactSparks(hit.point, hit.normal, false, false);
                    Destroy(gameObject);
                    return;
                }
            }

            transform.position += _dir * step;
        }
    }
}
