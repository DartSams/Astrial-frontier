using System.Collections;
using UnityEngine;

namespace AstralFrontier
{
    /// <summary>
    /// Void Marksman: tall 2.3m obsidian-and-violet ranged sentinel.
    /// Keeps 14m-32m range using solid CharacterController physics, telegraphs shots
    /// with a visible targeting laser (0.85s), and fires fast dodgeable Void Plasma Bolts.
    /// </summary>
    public class VoidSniperEnemy : MonoBehaviour, IAstralDamageable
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
        public string enemyName = "Void Marksman";
        public float maxHealth = 95f;
        public float currentHealth = 95f;
        public bool isDead;

        [Header("Movement & AI")]
        public float moveSpeed = 4.0f;
        public float retreatSpeed = 4.4f;
        public float preferredMinRange = 14f;
        public float preferredMaxRange = 32f;
        public float aggroRange = 42f;
        public float gravity = 22f;

        [Header("Void Sniper Attack")]
        public float boltDamage = 15f;
        public float boltSpeed = 36f;
        public float telegraphDuration = 1.15f;
        public float fireCooldown = 3.0f;

        public bool IsDead => isDead;
        public Transform DamageTransform => transform;
        public string DisplayName => enemyName;

        private CharacterController _cc;
        private Transform _visualRoot;
        private Transform _muzzlePoint;
        private Transform _leftPylon;
        private Transform _rightPylon;
        private Transform _rifleTransform;
        private LineRenderer _laser;
        private Material _laserMat;

        private Transform _hpBarRoot;
        private Transform _hpBarFill;
        private float _hpBarBaseWidth = 1.25f;

        private Vector3 _homePosition;
        private Transform _playerTransform;
        private PlayerController _player;
        private bool _forceAggro;

        private float _verticalVelocity;
        private Vector3 _knockbackVelocity;
        private EnemyAnimationController _anim;

        private bool _isTelegraphing;
        private float _nextFireTime;
        private float _strafeDir = 1f;
        private float _nextStrafeFlipTime;
        private float _animPhase;

        private const float WorldRadius = 0.48f;
        private const float WorldHeight = 2.30f;

        public static VoidSniperEnemy Spawn(Vector3 position, Transform parent = null)
        {
            Vector3 safePos = CollisionUtility.FindSafeGroundPosition(position, WorldRadius, WorldHeight, null, 5.5f);
            GameObject go = new GameObject("VoidMarksman");
            if (parent != null) go.transform.SetParent(parent, true);
            go.transform.position = safePos;

            VoidSniperEnemy enemy = go.AddComponent<VoidSniperEnemy>();
            enemy.BuildVisuals();
            enemy.SetupPhysics();
            return enemy;
        }

        private void Awake()
        {
            currentHealth = maxHealth;
            _homePosition = transform.position;
            _strafeDir = Random.value < 0.5f ? -1f : 1f;
            _nextStrafeFlipTime = Time.time + Random.Range(2.2f, 4.0f);
            _nextFireTime = Time.time + Random.Range(0.8f, 1.6f);
        }

        private void Start()
        {
            if (_visualRoot == null) BuildVisuals();
            if (_cc == null) SetupPhysics();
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
                _anim.Init(_visualRoot, EnemyAnimArchetype.VexMarksman, new Color(1.0f, 0.28f, 0.16f));
            }
        }

        private void SetupPhysics()
        {
            _cc = GetComponent<CharacterController>();
            if (_cc == null) _cc = gameObject.AddComponent<CharacterController>();
            _cc.radius = WorldRadius;
            _cc.height = WorldHeight;
            _cc.center = new Vector3(0f, WorldHeight * 0.5f, 0f);
            _cc.stepOffset = 0.45f;
            _cc.slopeLimit = 48f;
            _cc.skinWidth = 0.06f;
            _cc.minMoveDistance = 0f;
            CollisionUtility.IgnoreOwnHierarchyColliders(_cc);
            // Bullet hitbox sized to the visible Void Marksman model (2.10m tall, rifle reaching ~0.94m forward)
            CollisionUtility.EnsureEnemyHitbox(transform, new Vector3(-0.56f, -0.02f, -0.36f), new Vector3(0.56f, 2.26f, 1.08f));
        }

        private static Material s_voidlessVexMat;

        private static Material GetVoidlessPatrolMaterial()
        {
            if (s_voidlessVexMat != null) return s_voidlessVexMat;
            Shader sh = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("AstralFrontier/AstralCelShader");
            // Never construct a Material from a null shader (throws ArgumentNullException and aborts visual setup).
            if (sh == null) return null;
            Material m = new Material(sh) { name = "Voidless_Vex_RuntimeMat" };
            m.enableInstancing = true;
            Texture2D alb = Resources.Load<Texture2D>("AstralFrontierTextures/Enemy_Voidless_Vex_Albedo");
            Texture2D em  = Resources.Load<Texture2D>("AstralFrontierTextures/Enemy_Voidless_Vex_Emission");
            if (alb != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", alb);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", alb);
            }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Color"))     m.SetColor("_Color", Color.white);
            if (m.HasProperty("_Metallic"))   m.SetFloat("_Metallic", 0.52f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.58f);
            if (em != null)
            {
                m.EnableKeyword("_EMISSION");
                if (m.HasProperty("_EmissionMap"))   m.SetTexture("_EmissionMap", em);
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", new Color(2.6f, 2.6f, 2.6f, 1f));
            }
            s_voidlessVexMat = m;
            return s_voidlessVexMat;
        }

        private void BuildVisuals()
        {
            if (_visualRoot != null) return;

            GameObject rootObj = new GameObject("VisualRoot");
            rootObj.transform.SetParent(transform, false);
            _visualRoot = rootObj.transform;

            // Try sculpted Blender FBX model first, falling back cleanly to procedural visuals if not yet imported
            GameObject fbxPrefab = Resources.Load<GameObject>("AstralFrontierModels/Enemy_VoidMarksman");
            if (fbxPrefab != null)
            {
                GameObject model = Instantiate(fbxPrefab, _visualRoot, false);
                model.name = "VoidMarksman_Model";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;

                Collider[] cols = model.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++) Destroy(cols[i]);

                // Normalize height & ground alignment to match CharacterController hitbox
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
                    float h = b.size.y;
                    if (h > 0.05f && (h < 1.3f || h > 3.0f))
                    {
                        float s = WorldHeight / h;
                        model.transform.localScale = Vector3.one * s;
                    }
                    // Recalculate bottom offset so feet rest cleanly on y = 0
                    Bounds b2 = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++) if (rends[i] != null) b2.Encapsulate(rends[i].bounds);
                    float bottomDelta = transform.position.y - b2.min.y;
                    model.transform.position += new Vector3(0f, bottomDelta, 0f);
                }

                GameObject fbxMuzzle = new GameObject("MuzzlePoint");
                fbxMuzzle.transform.SetParent(_visualRoot, false);
                fbxMuzzle.transform.localPosition = new Vector3(0.28f, 1.50f, 1.38f);
                _muzzlePoint = fbxMuzzle.transform;

                BuildTargetingLaser();
                BuildHealthBar(new Color(0.84f, 0.25f, 1.0f), WorldHeight + 0.42f);
                return;
            }

            Material obsidian = CreateLitMat(new Color(0.08f, 0.07f, 0.13f), 0.55f, 0.65f, new Color(0.06f, 0.02f, 0.14f));
            Material violetArmor = CreateLitMat(new Color(0.24f, 0.12f, 0.42f), 0.45f, 0.72f, new Color(0.28f, 0.08f, 0.58f));
            Material visorGlow = CreateLitMat(new Color(1.0f, 0.18f, 0.56f), 0.15f, 0.9f, new Color(2.4f, 0.25f, 1.05f));
            Material voidCore = CreateLitMat(new Color(0.68f, 0.22f, 1.0f), 0.2f, 0.9f, new Color(1.6f, 0.35f, 2.6f));

            // Slender legs
            AddPart("LegL", PrimitiveType.Capsule, _visualRoot, new Vector3(-0.16f, 0.56f, 0f), new Vector3(0.18f, 0.56f, 0.18f), Quaternion.identity, obsidian);
            AddPart("LegR", PrimitiveType.Capsule, _visualRoot, new Vector3(0.16f, 0.56f, 0f), new Vector3(0.18f, 0.56f, 0.18f), Quaternion.identity, obsidian);
            AddPart("ShinTrimL", PrimitiveType.Cube, _visualRoot, new Vector3(-0.16f, 0.42f, 0.08f), new Vector3(0.12f, 0.42f, 0.08f), Quaternion.identity, violetArmor);
            AddPart("ShinTrimR", PrimitiveType.Cube, _visualRoot, new Vector3(0.16f, 0.42f, 0.08f), new Vector3(0.12f, 0.42f, 0.08f), Quaternion.identity, violetArmor);

            // Tall slender torso + armored chest core
            AddPart("Pelvis", PrimitiveType.Cube, _visualRoot, new Vector3(0f, 1.05f, 0f), new Vector3(0.42f, 0.22f, 0.26f), Quaternion.identity, obsidian);
            AddPart("Torso", PrimitiveType.Cube, _visualRoot, new Vector3(0f, 1.46f, 0f), new Vector3(0.50f, 0.62f, 0.30f), Quaternion.identity, obsidian);
            AddPart("ChestPlate", PrimitiveType.Cube, _visualRoot, new Vector3(0f, 1.54f, 0.10f), new Vector3(0.38f, 0.42f, 0.16f), Quaternion.identity, violetArmor);
            AddPart("ChestCore", PrimitiveType.Cube, _visualRoot, new Vector3(0f, 1.56f, 0.19f), new Vector3(0.10f, 0.26f, 0.05f), Quaternion.identity, voidCore);
            AddPart("CloakTail", PrimitiveType.Cube, _visualRoot, new Vector3(0f, 0.85f, -0.17f), new Vector3(0.36f, 0.92f, 0.05f), Quaternion.Euler(7f, 0f, 0f), violetArmor);

            // Tall angular sentinel helm + glowing crimson-violet visor eye
            AddPart("Head", PrimitiveType.Cube, _visualRoot, new Vector3(0f, 2.04f, 0.02f), new Vector3(0.28f, 0.40f, 0.32f), Quaternion.identity, obsidian);
            AddPart("HelmCrest", PrimitiveType.Cube, _visualRoot, new Vector3(0f, 2.24f, -0.02f), new Vector3(0.10f, 0.22f, 0.34f), Quaternion.Euler(-12f, 0f, 0f), violetArmor);
            AddPart("VisorEye", PrimitiveType.Sphere, _visualRoot, new Vector3(0f, 2.04f, 0.18f), new Vector3(0.16f, 0.09f, 0.08f), Quaternion.identity, visorGlow);

            // Floating shoulder pylons
            _leftPylon = BuildPylon("PylonL", new Vector3(-0.56f, 1.88f, -0.04f), obsidian, voidCore);
            _rightPylon = BuildPylon("PylonR", new Vector3(0.56f, 1.88f, -0.04f), obsidian, voidCore);

            // Arms
            AddPart("ArmL", PrimitiveType.Capsule, _visualRoot, new Vector3(-0.30f, 1.44f, 0.18f), new Vector3(0.13f, 0.34f, 0.13f), Quaternion.Euler(55f, 18f, 0f), obsidian);
            AddPart("ArmR", PrimitiveType.Capsule, _visualRoot, new Vector3(0.30f, 1.46f, 0.18f), new Vector3(0.13f, 0.34f, 0.13f), Quaternion.Euler(72f, -8f, 0f), obsidian);

            // Long Void Sniper Rifle held forward
            GameObject rifleObj = new GameObject("VoidSniperRifle");
            rifleObj.transform.SetParent(_visualRoot, false);
            rifleObj.transform.localPosition = new Vector3(0.28f, 1.48f, 0.48f);
            _rifleTransform = rifleObj.transform;

            AddPart("Receiver", PrimitiveType.Cube, _rifleTransform, new Vector3(0f, 0f, 0.05f), new Vector3(0.11f, 0.15f, 0.65f), Quaternion.identity, obsidian);
            AddPart("Barrel", PrimitiveType.Cylinder, _rifleTransform, new Vector3(0f, 0.02f, 0.88f), new Vector3(0.055f, 0.68f, 0.055f), Quaternion.Euler(90f, 0f, 0f), violetArmor);
            AddPart("EnergyRail", PrimitiveType.Cube, _rifleTransform, new Vector3(0f, 0.08f, 0.68f), new Vector3(0.04f, 0.04f, 1.05f), Quaternion.identity, voidCore);
            AddPart("MuzzleRing", PrimitiveType.Cube, _rifleTransform, new Vector3(0f, 0.02f, 1.54f), new Vector3(0.10f, 0.10f, 0.10f), Quaternion.identity, visorGlow);

            GameObject muzzle = new GameObject("MuzzlePoint");
            muzzle.transform.SetParent(_rifleTransform, false);
            muzzle.transform.localPosition = new Vector3(0f, 0.02f, 1.62f);
            _muzzlePoint = muzzle.transform;

            BuildTargetingLaser();
            BuildHealthBar(new Color(0.84f, 0.25f, 1.0f), WorldHeight + 0.42f);
        }

        private void BuildTargetingLaser()
        {
            GameObject laserObj = new GameObject("TargetingLaser");
            laserObj.transform.SetParent(transform, false);
            _laser = laserObj.AddComponent<LineRenderer>();
            _laser.positionCount = 2;
            _laser.useWorldSpace = true;
            _laser.startWidth = 0.045f;
            _laser.endWidth = 0.025f;
            _laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _laser.receiveShadows = false;
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _laserMat = new Material(unlit);
            _laserMat.color = new Color(1.0f, 0.16f, 0.65f, 0.92f);
            if (_laserMat.HasProperty("_BaseColor")) _laserMat.SetColor("_BaseColor", new Color(1.0f, 0.16f, 0.65f, 0.92f));
            _laser.material = _laserMat;
            _laser.enabled = false;
        }

        private Transform BuildPylon(string name, Vector3 localPos, Material bodyMat, Material coreMat)
        {
            GameObject p = new GameObject(name);
            p.transform.SetParent(_visualRoot, false);
            p.transform.localPosition = localPos;
            AddPart("Shell", PrimitiveType.Cube, p.transform, Vector3.zero, new Vector3(0.14f, 0.46f, 0.14f), Quaternion.Euler(0f, 45f, 10f), bodyMat);
            AddPart("Core", PrimitiveType.Cube, p.transform, Vector3.zero, new Vector3(0.08f, 0.52f, 0.08f), Quaternion.Euler(0f, 45f, 10f), coreMat);
            return p.transform;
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
            bg.transform.localScale = new Vector3(_hpBarBaseWidth + 0.08f, 0.14f, 1f);
            bg.GetComponent<Renderer>().sharedMaterial = bgMat;

            GameObject fg = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(fg.GetComponent<Collider>());
            fg.transform.SetParent(_hpBarRoot, false);
            fg.transform.localPosition = new Vector3(0f, 0f, -0.01f);
            fg.transform.localScale = new Vector3(_hpBarBaseWidth, 0.09f, 1f);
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
            _animPhase += dt;

            UpdateHealthBarBillboard();
            AnimateFloatingPylons();
            ApplyKnockback(dt);

            if (transform.position.y < -25f)
            {
                Vector3 safe = CollisionUtility.FindSafeGroundPosition(_homePosition, WorldRadius, WorldHeight, transform, 6f);
                if (_cc != null) _cc.enabled = false;
                transform.position = safe;
                if (_cc != null) _cc.enabled = true;
                _verticalVelocity = 0f;
                return;
            }

            // Walk, idle, attack & flinch visuals are driven by EnemyAnimationController

            if (_rifleTransform != null)
            {
                _rifleTransform.localPosition = Vector3.Lerp(_rifleTransform.localPosition, new Vector3(0.28f, 1.48f, 0.48f), dt * 10f);
            }

            FindPlayer();
            if (_playerTransform == null || (_player != null && _player.isDead))
            {
                ApplyGravityOnly(dt);
                return;
            }

            Vector3 toPlayer = _playerTransform.position - transform.position;
            Vector3 toPlayerFlat = new Vector3(toPlayer.x, 0f, toPlayer.z);
            float dist = toPlayerFlat.magnitude;
            bool playerHidden = _player != null && _player.IsStealthed;

            if (_isTelegraphing)
            {
                ApplyGravityOnly(dt);
                return;
            }

            bool aggro = (_forceAggro || dist <= aggroRange) && !playerHidden;
            if (!aggro)
            {
                ApplyGravityOnly(dt);
                return;
            }

            // Face player smoothly
            if (toPlayerFlat.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(toPlayerFlat.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt * 9f);
            }

            if (Time.time >= _nextStrafeFlipTime)
            {
                _strafeDir = -_strafeDir;
                _nextStrafeFlipTime = Time.time + Random.Range(2.2f, 4.2f);
            }

            // Positioning: backpedal if too close, advance if too far, strafe in preferred band
            Vector3 desiredDir = Vector3.zero;
            float speed = moveSpeed;
            Vector3 dirToPlayer = dist > 0.01f ? toPlayerFlat / dist : transform.forward;
            Vector3 strafeVec = new Vector3(-dirToPlayer.z, 0f, dirToPlayer.x) * _strafeDir;

            if (dist < preferredMinRange)
            {
                desiredDir = (-dirToPlayer * 0.85f + strafeVec * 0.45f).normalized;
                speed = retreatSpeed;
            }
            else if (dist > preferredMaxRange)
            {
                desiredDir = (dirToPlayer * 0.85f + strafeVec * 0.30f).normalized;
                speed = moveSpeed;
            }
            else
            {
                desiredDir = strafeVec;
                speed = moveSpeed * 0.55f;
            }

            MoveGrounded(desiredDir, speed, dt);

            // Check attack trigger
            if (Time.time >= _nextFireTime && dist <= preferredMaxRange + 6f && HasLineOfSightToPlayer())
            {
                StartCoroutine(TelegraphAndFireRoutine());
            }
        }

        private void MoveGrounded(Vector3 desiredDirXZ, float speed, float dt)
        {
            if (_cc == null || !_cc.enabled) return;

            UpdateGravity(dt);
            Vector3 horiz = Vector3.zero;

            if (desiredDirXZ.sqrMagnitude > 0.001f)
            {
                Vector3 steered = CollisionUtility.ComputeObstacleAvoidanceDirection(_cc, desiredDirXZ.normalized, _playerTransform, 2.2f);
                if (CollisionUtility.HasGroundAhead(_cc, steered, 1.4f, 3.5f))
                {
                    horiz = steered * speed;
                }
            }

            Vector3 sep = CollisionUtility.ComputeEntitySeparation(transform, WorldRadius + 0.12f, 3.2f);
            Vector3 delta = (horiz + sep) * dt;
            delta.y = _verticalVelocity * dt;
            CollisionUtility.MoveCharacterSwept(_cc, delta, 0.30f, false);
        }

        private void ApplyGravityOnly(float dt)
        {
            if (_cc == null || !_cc.enabled) return;
            UpdateGravity(dt);
            Vector3 sep = CollisionUtility.ComputeEntitySeparation(transform, WorldRadius + 0.12f, 2.5f);
            Vector3 delta = sep * dt;
            delta.y = _verticalVelocity * dt;
            CollisionUtility.MoveCharacterSwept(_cc, delta, 0.30f, false);
        }

        private void UpdateGravity(float dt)
        {
            if (_cc.isGrounded && _verticalVelocity < 0f)
                _verticalVelocity = -2.2f;
            else
                _verticalVelocity = Mathf.Max(_verticalVelocity - gravity * dt, -34f);
        }

        private bool HasLineOfSightToPlayer()
        {
            if (_playerTransform == null || _muzzlePoint == null) return false;
            Vector3 origin = _muzzlePoint.position;
            Vector3 target = _playerTransform.position + Vector3.up * 1.15f;
            Vector3 diff = target - origin;
            float dist = diff.magnitude;
            if (dist < 0.5f) return true;

            RaycastHit[] hits = Physics.RaycastAll(origin, diff / dist, dist, ~0, QueryTriggerInteraction.Ignore);
            float nearestSolid = dist;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null || CollisionUtility.IsSelfCollider(c, transform)) continue;
                if (c.transform.IsChildOf(_playerTransform) || c.transform == _playerTransform) continue;
                if (hits[i].distance < nearestSolid) nearestSolid = hits[i].distance;
            }
            return nearestSolid >= dist - 0.8f;
        }

        private IEnumerator TelegraphAndFireRoutine()
        {
            _isTelegraphing = true;
            if (_laser != null) _laser.enabled = true;
            EnsureAnimController();
            if (_anim != null) _anim.TriggerRangedAttack(telegraphDuration);

            float elapsed = 0f;
            Vector3 lockedTargetPos = _playerTransform != null
                ? _playerTransform.position + Vector3.up * 1.15f
                : transform.position + transform.forward * 15f;

            while (elapsed < telegraphDuration && !isDead)
            {
                if (!GameMenuManager.IsGameplayActive)
                {
                    yield return null;
                    continue;
                }

                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                elapsed += dt;
                float t = Mathf.Clamp01(elapsed / telegraphDuration);

                // Track smoothly for first 70% of telegraph, then lock for final 30% so player can dodge
                if (t < 0.70f && _playerTransform != null)
                {
                    Vector3 aim = _playerTransform.position + Vector3.up * 1.15f;
                    lockedTargetPos = Vector3.Lerp(lockedTargetPos, aim, dt * 11f);
                }

                Vector3 flat = lockedTargetPos - transform.position;
                flat.y = 0f;
                if (flat.sqrMagnitude > 0.01f)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flat.normalized), dt * 14f);
                }

                if (_laser != null && _muzzlePoint != null)
                {
                    Vector3 start = _muzzlePoint.position;
                    Vector3 dir = (lockedTargetPos - start).normalized;
                    float maxDist = Vector3.Distance(start, lockedTargetPos) + 4f;
                    Vector3 end = start + dir * maxDist;

                    if (Physics.Raycast(start, dir, out RaycastHit hit, maxDist, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (!CollisionUtility.IsSelfCollider(hit.collider, transform))
                        {
                            end = hit.point;
                        }
                    }

                    _laser.SetPosition(0, start);
                    _laser.SetPosition(1, end);

                    // Turn bright white-pink right before firing!
                    bool locking = t >= 0.70f;
                    Color beamCol = locking
                        ? Color.Lerp(new Color(1.0f, 0.30f, 0.78f, 1f), new Color(1.0f, 0.92f, 0.98f, 1f), (t - 0.70f) / 0.30f)
                        : new Color(0.88f, 0.14f, 0.62f, 0.85f);
                    float width = locking ? Mathf.Lerp(0.055f, 0.11f, (t - 0.70f) / 0.30f) : 0.04f;
                    _laser.startWidth = width;
                    _laser.endWidth = width * 0.6f;
                    if (_laserMat != null)
                    {
                        _laserMat.color = beamCol;
                        if (_laserMat.HasProperty("_BaseColor")) _laserMat.SetColor("_BaseColor", beamCol);
                    }
                }

                yield return null;
            }

            if (_laser != null) _laser.enabled = false;

            if (!isDead && _muzzlePoint != null)
            {
                Vector3 origin = _muzzlePoint.position;
                Vector3 fireDir = (lockedTargetPos - origin).normalized;
                if (fireDir.sqrMagnitude < 0.001f) fireDir = transform.forward;

                AstralVFX.SpawnMuzzleFlash(origin, fireDir, true);
                VoidPlasmaBolt.Spawn(origin, fireDir, boltSpeed, boltDamage, transform);
                PersonaAudioDirector.NotifyCombatAction();

                // Rifle kickback
                if (_rifleTransform != null)
                {
                    _rifleTransform.localPosition = new Vector3(0.28f, 1.48f, 0.28f);
                }
            }

            _nextFireTime = Time.time + fireCooldown + Random.Range(-0.25f, 0.35f);
            _isTelegraphing = false;
        }

        private void AnimateFloatingPylons()
        {
            if (_leftPylon != null)
            {
                _leftPylon.localPosition = new Vector3(-0.56f, 1.88f + Mathf.Sin(_animPhase * 3.1f) * 0.08f, -0.04f);
                _leftPylon.Rotate(0f, 75f * Time.deltaTime, 0f, Space.Self);
            }
            if (_rightPylon != null)
            {
                _rightPylon.localPosition = new Vector3(0.56f, 1.88f + Mathf.Cos(_animPhase * 3.1f) * 0.08f, -0.04f);
                _rightPylon.Rotate(0f, -75f * Time.deltaTime, 0f, Space.Self);
            }
        }

        private void ApplyKnockback(float dt)
        {
            if (_knockbackVelocity.sqrMagnitude < 0.0025f)
            {
                _knockbackVelocity = Vector3.zero;
                return;
            }
            if (_cc != null && _cc.enabled)
            {
                CollisionFlags flags = CollisionUtility.MoveCharacterSwept(_cc, _knockbackVelocity * dt, 0.22f, true);
                if ((flags & CollisionFlags.Sides) != 0)
                {
                    _knockbackVelocity = Vector3.zero;
                    return;
                }
            }
            _knockbackVelocity = Vector3.MoveTowards(_knockbackVelocity, Vector3.zero, 30f * dt);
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
                hitPoint = transform.position + Vector3.up * 1.45f;
            }
            hitDir.y = 0f;
            hitDir = hitDir.sqrMagnitude > 0.001f ? hitDir.normalized : -transform.forward;

            bool melee = HitFeelSystem.IsMeleeKind(kind);
            bool crit = isCrit || kind == HitFeelKind.RifleCrit || kind == HitFeelKind.MeleeCrit;

            Color flash = crit ? new Color(1f, 0.92f, 0.52f) : Color.white;
            HitFeelSystem.FlashRenderers(gameObject, flash, crit ? 0.11f : 0.085f);
            HitFeelSystem.ReactMonsterHit(kind, crit, false, hitDir);
            AstralVFX.SpawnDirectionalImpactBurst(hitPoint, -hitDir, crit, melee);
            PrototypeHUD.SpawnDamageNumber(hitPoint, amount, crit);
            PersonaAudioDirector.NotifyCombatAction();

            // Knockback & flinch
            float kb = crit ? 5.6f : 3.6f;
            _knockbackVelocity = hitDir * kb;
            EnsureAnimController();
            if (_anim != null) _anim.TriggerHitFlinch(hitDir, crit ? 1.35f : 1.0f);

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
                _hpBarFill.localScale = new Vector3(_hpBarBaseWidth * pct, 0.09f, 1f);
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
            if (_laser != null) _laser.enabled = false;
            if (_hpBarRoot != null) _hpBarRoot.gameObject.SetActive(false);

            var drops = LootTables.RollStalkerDrops();
            if (Random.value < 0.45f)
            {
                drops.Add(new InventoryItem(
                    "Void Optic Lens",
                    LootRarity.Rare,
                    ItemCategory.MonsterPart,
                    "Crafting Part • Void Marksman",
                    "Precision void-glass targeting lens salvaged from a Void Marksman's visor.",
                    1,
                    0f
                ));
            }
            for (int i = 0; i < drops.Count; i++)
            {
                LootDropPickup.SpawnDrop(transform.position + Vector3.up * 0.9f, drops[i]);
            }

            if (_player != null)
            {
                _player.ShowNotification(enemyName + " eliminated!");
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

    /// <summary>Swept Void Plasma Bolt fired by VoidSniperEnemy; stops cleanly on walls and deals damage on player impact.</summary>
    public class VoidPlasmaBolt : MonoBehaviour
    {
        private Vector3 _dir;
        private float _speed;
        private float _damage;
        private Transform _ownerRoot;
        private float _lifeRemaining = 2.5f;

        public static VoidPlasmaBolt Spawn(Vector3 origin, Vector3 direction, float speed, float damage, Transform ownerRoot)
        {
            GameObject go = new GameObject("VoidPlasmaBolt");
            go.transform.position = origin;
            go.transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            Material coreMat = new Material(unlit);
            coreMat.color = new Color(1.0f, 0.78f, 0.98f, 1f);
            if (coreMat.HasProperty("_BaseColor")) coreMat.SetColor("_BaseColor", new Color(1.0f, 0.78f, 0.98f, 1f));

            Material haloMat = new Material(unlit);
            haloMat.color = new Color(0.84f, 0.14f, 1.0f, 0.85f);
            if (haloMat.HasProperty("_BaseColor")) haloMat.SetColor("_BaseColor", new Color(0.84f, 0.14f, 1.0f, 0.85f));

            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(core.GetComponent<Collider>());
            core.transform.SetParent(go.transform, false);
            core.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            core.transform.localScale = new Vector3(0.11f, 0.55f, 0.11f);
            core.GetComponent<Renderer>().sharedMaterial = coreMat;

            GameObject halo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(halo.GetComponent<Collider>());
            halo.transform.SetParent(go.transform, false);
            halo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            halo.transform.localScale = new Vector3(0.22f, 0.65f, 0.22f);
            halo.GetComponent<Renderer>().sharedMaterial = haloMat;

            VoidPlasmaBolt bolt = go.AddComponent<VoidPlasmaBolt>();
            bolt._dir = direction.normalized;
            bolt._speed = speed;
            bolt._damage = damage;
            bolt._ownerRoot = ownerRoot;
            return bolt;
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
            if (Physics.SphereCast(transform.position, 0.16f, _dir, out RaycastHit hit, step, ~0, QueryTriggerInteraction.Ignore))
            {
                if (_ownerRoot == null || !CollisionUtility.IsSelfCollider(hit.collider, _ownerRoot))
                {
                    PlayerController player = hit.collider.GetComponentInParent<PlayerController>();
                    if (player != null && !player.isDead)
                    {
                        player.TakeDamage(_damage, _dir);
                    }
                    AstralVFX.SpawnImpactSparks(hit.point, hit.normal, true, false);
                    Destroy(gameObject);
                    return;
                }
            }

            transform.position += _dir * step;
        }
    }
}
