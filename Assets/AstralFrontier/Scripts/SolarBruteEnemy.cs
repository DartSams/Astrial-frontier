using System.Collections;
using UnityEngine;

namespace AstralFrontier
{
    /// <summary>
    /// Solar Juggernaut: massive 2.9m armored heavy with glowing molten furnace core and Solar War-Maul.
    /// Relentlessly marches with solid CharacterController physics, resists knockback,
    /// and unleashes a telegraphed 0.75s Molten Ground-Slam AoE shockwave (5.8m radius, 28 dmg + radial knockback).
    /// </summary>
    public class SolarBruteEnemy : MonoBehaviour, IAstralDamageable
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
        public string enemyName = "Solar Juggernaut";
        public float maxHealth = 260f;
        public float currentHealth = 260f;
        public bool isDead;

        [Header("Movement & AI")]
        public float chaseSpeed = 3.4f;
        public float aggroRange = 32f;
        public float slamTriggerRange = 5.5f;
        public float gravity = 22f;

        [Header("Molten Ground-Slam")]
        public float slamWindup = 0.9f;
        public float slamRadius = 5.8f;
        public float slamDamage = 20f;
        public float slamCooldown = 3.6f;
        public float slamKnockbackForce = 11.5f;

        public bool IsDead => isDead;
        public Transform DamageTransform => transform;
        public string DisplayName => enemyName;

        private CharacterController _cc;
        private Transform _visualRoot;
        private Transform _rightArmPivot;
        private Transform _leftArmPivot;
        private Renderer _furnaceRenderer;

        private GameObject _warningRoot;
        private LineRenderer _warningRing;
        private Transform _warningFillDisk;
        private Material _warningRingMat;
        private Material _warningFillMat;

        private Transform _hpBarRoot;
        private Transform _hpBarFill;
        private float _hpBarBaseWidth = 1.65f;

        private Vector3 _homePosition;
        private Transform _playerTransform;
        private PlayerController _player;
        private bool _forceAggro;

        private float _verticalVelocity;
        private Vector3 _knockbackVelocity;
        private EnemyAnimationController _anim;

        private bool _isSlamming;
        private float _nextSlamTime;
        private float _marchPhase;

        private const float WorldRadius = 0.88f;
        private const float WorldHeight = 2.90f;

        public static SolarBruteEnemy Spawn(Vector3 position, Transform parent = null)
        {
            Vector3 safePos = CollisionUtility.FindSafeGroundPosition(position, WorldRadius, WorldHeight, null, 6.0f);
            GameObject go = new GameObject("SolarJuggernaut");
            if (parent != null) go.transform.SetParent(parent, true);
            go.transform.position = safePos;

            SolarBruteEnemy enemy = go.AddComponent<SolarBruteEnemy>();
            enemy.BuildVisuals();
            enemy.SetupPhysics();
            return enemy;
        }

        private void Awake()
        {
            currentHealth = maxHealth;
            _homePosition = transform.position;
            _nextSlamTime = Time.time + 0.6f;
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
                _anim.Init(_visualRoot, EnemyAnimArchetype.CabalColossus, new Color(1.0f, 0.48f, 0.08f));
            }
        }

        private void SetupPhysics()
        {
            _cc = GetComponent<CharacterController>();
            if (_cc == null) _cc = gameObject.AddComponent<CharacterController>();
            _cc.radius = WorldRadius;
            _cc.height = WorldHeight;
            _cc.center = new Vector3(0f, WorldHeight * 0.5f, 0f);
            _cc.stepOffset = 0.55f;
            _cc.slopeLimit = 48f;
            _cc.skinWidth = 0.08f;
            _cc.minMoveDistance = 0f;
            CollisionUtility.IgnoreOwnHierarchyColliders(_cc);
            // Bullet hitbox sized to the visible Solar Juggernaut model (2.55m tall, ~2.0m wide, cannon reaching ~1.9m forward)
            CollisionUtility.EnsureEnemyHitbox(transform, new Vector3(-1.15f, -0.02f, -0.88f), new Vector3(1.15f, 2.72f, 2.08f));
        }

        private void BuildVisuals()
        {
            if (_visualRoot != null) return;

            GameObject rootObj = new GameObject("VisualRoot");
            rootObj.transform.SetParent(transform, false);
            _visualRoot = rootObj.transform;

            // Try sculpted Blender FBX model first, falling back cleanly to procedural visuals if not yet imported
            GameObject fbxPrefab = Resources.Load<GameObject>("AstralFrontierModels/Enemy_SolarJuggernaut");
            if (fbxPrefab != null)
            {
                GameObject model = Instantiate(fbxPrefab, _visualRoot, false);
                model.name = "SolarJuggernaut_Model";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;

                Collider[] cols = model.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++) Destroy(cols[i]);

                Renderer[] rends = model.GetComponentsInChildren<Renderer>(true);
                if (rends.Length > 0)
                {
                    Bounds b = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++) if (rends[i] != null) b.Encapsulate(rends[i].bounds);
                    float h = b.size.y;
                    if (h > 0.05f && (h < 1.8f || h > 3.8f))
                    {
                        float s = WorldHeight / h;
                        model.transform.localScale = Vector3.one * s;
                    }
                    Bounds b2 = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++) if (rends[i] != null) b2.Encapsulate(rends[i].bounds);
                    float bottomDelta = transform.position.y - b2.min.y;
                    model.transform.position += new Vector3(0f, bottomDelta, 0f);
                }

                BuildWarningRing();
                BuildHealthBar(new Color(1.0f, 0.56f, 0.14f), WorldHeight + 0.50f);
                return;
            }

            Material darkIron = CreateLitMat(new Color(0.11f, 0.10f, 0.12f), 0.72f, 0.45f, Color.black);
            Material bronzeGold = CreateLitMat(new Color(0.68f, 0.46f, 0.14f), 0.78f, 0.68f, new Color(0.16f, 0.08f, 0.01f));
            Material moltenCore = CreateLitMat(new Color(1.0f, 0.52f, 0.08f), 0.15f, 0.90f, new Color(2.8f, 0.95f, 0.12f));

            // Heavy armored legs
            AddPart("LegL", PrimitiveType.Cube, _visualRoot, new Vector3(-0.38f, 0.58f, 0f), new Vector3(0.42f, 1.16f, 0.46f), Quaternion.identity, darkIron);
            AddPart("LegR", PrimitiveType.Cube, _visualRoot, new Vector3(0.38f, 0.58f, 0f), new Vector3(0.42f, 1.16f, 0.46f), Quaternion.identity, darkIron);
            AddPart("KneeL", PrimitiveType.Cube, _visualRoot, new Vector3(-0.38f, 0.66f, 0.24f), new Vector3(0.30f, 0.26f, 0.14f), Quaternion.identity, bronzeGold);
            AddPart("KneeR", PrimitiveType.Cube, _visualRoot, new Vector3(0.38f, 0.66f, 0.24f), new Vector3(0.30f, 0.26f, 0.14f), Quaternion.identity, bronzeGold);

            // Massive wide-shouldered torso + glowing furnace core
            AddPart("Waist", PrimitiveType.Cube, _visualRoot, new Vector3(0f, 1.24f, 0f), new Vector3(0.96f, 0.34f, 0.62f), Quaternion.identity, darkIron);
            AddPart("Torso", PrimitiveType.Cube, _visualRoot, new Vector3(0f, 1.88f, 0f), new Vector3(1.36f, 1.02f, 0.82f), Quaternion.identity, darkIron);
            AddPart("ChestArmor", PrimitiveType.Cube, _visualRoot, new Vector3(0f, 1.92f, 0.24f), new Vector3(1.16f, 0.78f, 0.44f), Quaternion.identity, bronzeGold);

            GameObject furnace = AddPart("FurnaceCore", PrimitiveType.Sphere, _visualRoot, new Vector3(0f, 1.94f, 0.45f), new Vector3(0.44f, 0.44f, 0.20f), Quaternion.identity, moltenCore);
            _furnaceRenderer = furnace.GetComponent<Renderer>();
            AddPart("FurnaceGrate1", PrimitiveType.Cube, _visualRoot, new Vector3(0f, 2.02f, 0.54f), new Vector3(0.42f, 0.06f, 0.06f), Quaternion.identity, darkIron);
            AddPart("FurnaceGrate2", PrimitiveType.Cube, _visualRoot, new Vector3(0f, 1.86f, 0.54f), new Vector3(0.42f, 0.06f, 0.06f), Quaternion.identity, darkIron);

            // Back furnace vents
            AddPart("BackVentL", PrimitiveType.Cylinder, _visualRoot, new Vector3(-0.34f, 2.28f, -0.34f), new Vector3(0.22f, 0.32f, 0.22f), Quaternion.Euler(-16f, 0f, 10f), darkIron);
            AddPart("BackVentR", PrimitiveType.Cylinder, _visualRoot, new Vector3(0.34f, 2.28f, -0.34f), new Vector3(0.22f, 0.32f, 0.22f), Quaternion.Euler(-16f, 0f, -10f), darkIron);
            AddPart("BackGlowL", PrimitiveType.Sphere, _visualRoot, new Vector3(-0.39f, 2.54f, -0.42f), new Vector3(0.18f, 0.14f, 0.18f), Quaternion.identity, moltenCore);
            AddPart("BackGlowR", PrimitiveType.Sphere, _visualRoot, new Vector3(0.39f, 2.54f, -0.42f), new Vector3(0.18f, 0.14f, 0.18f), Quaternion.identity, moltenCore);

            // Oversized pauldrons
            AddPart("PauldronL", PrimitiveType.Cube, _visualRoot, new Vector3(-0.92f, 2.28f, 0f), new Vector3(0.62f, 0.54f, 0.72f), Quaternion.Euler(0f, 0f, 18f), bronzeGold);
            AddPart("PauldronR", PrimitiveType.Cube, _visualRoot, new Vector3(0.92f, 2.28f, 0f), new Vector3(0.62f, 0.54f, 0.72f), Quaternion.Euler(0f, 0f, -18f), bronzeGold);
            AddPart("PauldronGlowL", PrimitiveType.Cube, _visualRoot, new Vector3(-1.12f, 2.28f, 0f), new Vector3(0.12f, 0.28f, 0.54f), Quaternion.Euler(0f, 0f, 18f), moltenCore);
            AddPart("PauldronGlowR", PrimitiveType.Cube, _visualRoot, new Vector3(1.12f, 2.28f, 0f), new Vector3(0.12f, 0.28f, 0.54f), Quaternion.Euler(0f, 0f, -18f), moltenCore);

            // Compact heavy visor head
            AddPart("Head", PrimitiveType.Cube, _visualRoot, new Vector3(0f, 2.58f, 0.08f), new Vector3(0.46f, 0.44f, 0.48f), Quaternion.identity, darkIron);
            AddPart("HelmCrown", PrimitiveType.Cube, _visualRoot, new Vector3(0f, 2.82f, 0.04f), new Vector3(0.28f, 0.16f, 0.46f), Quaternion.identity, bronzeGold);
            AddPart("VisorSlit", PrimitiveType.Cube, _visualRoot, new Vector3(0f, 2.58f, 0.33f), new Vector3(0.32f, 0.08f, 0.06f), Quaternion.identity, moltenCore);

            // Left armored arm pivot
            GameObject leftPivot = new GameObject("LeftArmPivot");
            leftPivot.transform.SetParent(_visualRoot, false);
            leftPivot.transform.localPosition = new Vector3(-0.92f, 2.10f, 0f);
            _leftArmPivot = leftPivot.transform;
            AddPart("LeftArm", PrimitiveType.Cube, _leftArmPivot, new Vector3(0f, -0.46f, 0.08f), new Vector3(0.36f, 0.92f, 0.38f), Quaternion.identity, darkIron);
            AddPart("LeftGauntlet", PrimitiveType.Cube, _leftArmPivot, new Vector3(0f, -0.92f, 0.14f), new Vector3(0.44f, 0.42f, 0.46f), Quaternion.identity, bronzeGold);

            // Right arm pivot + blazing Solar War-Maul
            GameObject rightPivot = new GameObject("RightArmPivot");
            rightPivot.transform.SetParent(_visualRoot, false);
            rightPivot.transform.localPosition = new Vector3(0.92f, 2.10f, 0f);
            _rightArmPivot = rightPivot.transform;
            AddPart("RightArm", PrimitiveType.Cube, _rightArmPivot, new Vector3(0f, -0.46f, 0.12f), new Vector3(0.38f, 0.92f, 0.38f), Quaternion.identity, darkIron);
            AddPart("RightGauntlet", PrimitiveType.Cube, _rightArmPivot, new Vector3(0f, -0.88f, 0.22f), new Vector3(0.44f, 0.40f, 0.46f), Quaternion.identity, bronzeGold);

            // Solar War-Maul
            AddPart("MaulHaft", PrimitiveType.Cylinder, _rightArmPivot, new Vector3(0f, -0.92f, 0.72f), new Vector3(0.11f, 0.95f, 0.11f), Quaternion.Euler(78f, 0f, 0f), darkIron);
            AddPart("MaulHead", PrimitiveType.Cube, _rightArmPivot, new Vector3(0f, -0.76f, 1.56f), new Vector3(0.78f, 0.54f, 0.52f), Quaternion.identity, bronzeGold);
            AddPart("MaulCore", PrimitiveType.Cube, _rightArmPivot, new Vector3(0f, -0.76f, 1.56f), new Vector3(0.84f, 0.30f, 0.30f), Quaternion.identity, moltenCore);

            BuildWarningRing();
            BuildHealthBar(new Color(1.0f, 0.56f, 0.14f), WorldHeight + 0.50f);
        }

        private void BuildWarningRing()
        {
            _warningRoot = new GameObject("SlamWarningRing");
            _warningRoot.transform.SetParent(transform, false);
            _warningRoot.transform.localPosition = new Vector3(0f, 0.08f, 0f);

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _warningRingMat = new Material(unlit);
            _warningRingMat.color = new Color(1.0f, 0.42f, 0.06f, 0.95f);
            if (_warningRingMat.HasProperty("_BaseColor")) _warningRingMat.SetColor("_BaseColor", new Color(1.0f, 0.42f, 0.06f, 0.95f));

            _warningRing = _warningRoot.AddComponent<LineRenderer>();
            _warningRing.useWorldSpace = false;
            _warningRing.loop = true;
            _warningRing.positionCount = 40;
            _warningRing.startWidth = 0.22f;
            _warningRing.endWidth = 0.22f;
            _warningRing.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _warningRing.receiveShadows = false;
            _warningRing.material = _warningRingMat;

            for (int i = 0; i < 40; i++)
            {
                float a = (i / 40f) * Mathf.PI * 2f;
                _warningRing.SetPosition(i, new Vector3(Mathf.Cos(a) * slamRadius, 0f, Mathf.Sin(a) * slamRadius));
            }

            // Inner expanding timing ring
            GameObject disk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(disk.GetComponent<Collider>());
            disk.transform.SetParent(_warningRoot.transform, false);
            disk.transform.localPosition = new Vector3(0f, -0.02f, 0f);
            disk.transform.localScale = new Vector3(0.2f, 0.02f, 0.2f);
            _warningFillMat = new Material(unlit);
            _warningFillMat.color = new Color(1.0f, 0.35f, 0.05f, 0.35f);
            if (_warningFillMat.HasProperty("_BaseColor")) _warningFillMat.SetColor("_BaseColor", new Color(1.0f, 0.35f, 0.05f, 0.35f));
            disk.GetComponent<Renderer>().sharedMaterial = _warningFillMat;
            _warningFillDisk = disk.transform;

            _warningRoot.SetActive(false);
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
            bg.transform.localScale = new Vector3(_hpBarBaseWidth + 0.08f, 0.16f, 1f);
            bg.GetComponent<Renderer>().sharedMaterial = bgMat;

            GameObject fg = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(fg.GetComponent<Collider>());
            fg.transform.SetParent(_hpBarRoot, false);
            fg.transform.localPosition = new Vector3(0f, 0f, -0.01f);
            fg.transform.localScale = new Vector3(_hpBarBaseWidth, 0.11f, 1f);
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
            UpdateHealthBarBillboard();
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

            // Heavy stomp gait, slam & flinch visuals are driven by EnemyAnimationController

            FindPlayer();
            if (_playerTransform == null || (_player != null && _player.isDead))
            {
                ApplyGravityOnly(dt);
                return;
            }

            if (_isSlamming)
            {
                ApplyGravityOnly(dt);
                return;
            }

            Vector3 toPlayer = _playerTransform.position - transform.position;
            Vector3 toPlayerFlat = new Vector3(toPlayer.x, 0f, toPlayer.z);
            float dist = toPlayerFlat.magnitude;
            bool playerHidden = _player != null && _player.IsStealthed;

            bool aggro = (_forceAggro || dist <= aggroRange) && !playerHidden;
            if (!aggro)
            {
                ApplyGravityOnly(dt);
                return;
            }

            // Turn toward player
            if (toPlayerFlat.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(toPlayerFlat.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt * 6.5f);
            }

            // Trigger Molten Ground-Slam when within 5.5m
            if (dist <= slamTriggerRange && Time.time >= _nextSlamTime)
            {
                StartCoroutine(MoltenGroundSlamRoutine());
                return;
            }

            // Relentless heavy march
            Vector3 desiredDir = dist > 0.01f ? toPlayerFlat / dist : transform.forward;
            MoveGrounded(desiredDir, chaseSpeed, dt);

            _marchPhase += dt * 5.8f;
            if (_rightArmPivot != null)
            {
                _rightArmPivot.localRotation = Quaternion.Slerp(_rightArmPivot.localRotation, Quaternion.Euler(Mathf.Sin(_marchPhase) * 14f, 0f, 0f), dt * 10f);
            }
            if (_leftArmPivot != null)
            {
                _leftArmPivot.localRotation = Quaternion.Slerp(_leftArmPivot.localRotation, Quaternion.Euler(-Mathf.Sin(_marchPhase) * 16f, 0f, 0f), dt * 10f);
            }
        }

        private void MoveGrounded(Vector3 desiredDirXZ, float speed, float dt)
        {
            if (_cc == null || !_cc.enabled) return;

            UpdateGravity(dt);
            Vector3 horiz = Vector3.zero;

            if (desiredDirXZ.sqrMagnitude > 0.001f)
            {
                Vector3 steered = CollisionUtility.ComputeObstacleAvoidanceDirection(_cc, desiredDirXZ.normalized, _playerTransform, 2.5f);
                if (CollisionUtility.HasGroundAhead(_cc, steered, 1.6f, 3.8f))
                {
                    horiz = steered * speed;
                }
            }

            Vector3 sep = CollisionUtility.ComputeEntitySeparation(transform, WorldRadius + 0.18f, 2.4f);
            Vector3 delta = (horiz + sep) * dt;
            delta.y = _verticalVelocity * dt;
            CollisionUtility.MoveCharacterSwept(_cc, delta, 0.30f, false);
        }

        private void ApplyGravityOnly(float dt)
        {
            if (_cc == null || !_cc.enabled) return;
            UpdateGravity(dt);
            Vector3 delta = Vector3.up * (_verticalVelocity * dt);
            CollisionUtility.MoveCharacterSwept(_cc, delta, 0.30f, false);
        }

        private void UpdateGravity(float dt)
        {
            if (_cc.isGrounded && _verticalVelocity < 0f)
                _verticalVelocity = -2.4f;
            else
                _verticalVelocity = Mathf.Max(_verticalVelocity - gravity * dt, -34f);
        }

        private IEnumerator MoltenGroundSlamRoutine()
        {
            _isSlamming = true;
            if (_warningRoot != null) _warningRoot.SetActive(true);
            EnsureAnimController();
            if (_anim != null) _anim.TriggerMeleeAttack(slamWindup, 0.22f, 0.48f);

            // Wind-up: raise arms & maul high + expand warning disk on ground
            float elapsed = 0f;
            while (elapsed < slamWindup && !isDead)
            {
                if (!GameMenuManager.IsGameplayActive)
                {
                    yield return null;
                    continue;
                }

                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                elapsed += dt;
                float t = Mathf.Clamp01(elapsed / slamWindup);
                float ease = 1f - Mathf.Pow(1f - t, 2f);

                if (_rightArmPivot != null)
                    _rightArmPivot.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -135f, ease), 0f, 0f);
                if (_leftArmPivot != null)
                    _leftArmPivot.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -110f, ease), 0f, 0f);

                if (_warningFillDisk != null)
                {
                    float d = Mathf.Lerp(0.4f, slamRadius * 2f, t);
                    _warningFillDisk.localScale = new Vector3(d, 0.02f, d);
                }
                if (_warningRingMat != null)
                {
                    Color c = Color.Lerp(new Color(1.0f, 0.44f, 0.06f, 0.95f), new Color(1.0f, 0.94f, 0.45f, 1.0f), t);
                    _warningRingMat.color = c;
                    if (_warningRingMat.HasProperty("_BaseColor")) _warningRingMat.SetColor("_BaseColor", c);
                }

                yield return null;
            }

            if (_warningRoot != null) _warningRoot.SetActive(false);

            if (!isDead)
            {
                // Slam down!
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(52f, 0f, 0f);
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(36f, 0f, 0f);

                Vector3 slamOrigin = transform.position + transform.forward * 1.15f + Vector3.up * 0.15f;
                AstralVFX.SpawnBossSlamShockwave(slamOrigin, slamRadius);
                PersonaAudioDirector.NotifyCombatAction();

                if (_player != null && !_player.isDead)
                {
                    Vector3 diff = _player.transform.position - transform.position;
                    Vector3 flat = new Vector3(diff.x, 0f, diff.z);
                    float horizDist = flat.magnitude;
                    float vertDiff = Mathf.Abs(diff.y);

                    if (horizDist <= slamRadius * 1.6f)
                    {
                        HitFeelSystem.TriggerCameraShake(0.24f, 0.25f);
                    }

                    if (horizDist <= slamRadius && vertDiff <= 3.0f)
                    {
                        Vector3 away = horizDist > 0.01f ? flat / horizDist : transform.forward;
                        _player.TakeDamage(slamDamage, away);
                        _player.ApplyExternalImpulse(away * slamKnockbackForce + Vector3.up * 4.8f);
                    }
                }
            }

            // Recovery
            float rec = 0f;
            while (rec < 0.48f && !isDead)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                rec += dt;
                if (_rightArmPivot != null)
                    _rightArmPivot.localRotation = Quaternion.Slerp(_rightArmPivot.localRotation, Quaternion.identity, dt * 7f);
                if (_leftArmPivot != null)
                    _leftArmPivot.localRotation = Quaternion.Slerp(_leftArmPivot.localRotation, Quaternion.identity, dt * 7f);
                yield return null;
            }

            _nextSlamTime = Time.time + slamCooldown;
            _isSlamming = false;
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
                CollisionFlags flags = CollisionUtility.MoveCharacterSwept(_cc, _knockbackVelocity * dt, 0.20f, true);
                if ((flags & CollisionFlags.Sides) != 0)
                {
                    _knockbackVelocity = Vector3.zero;
                    return;
                }
            }
            _knockbackVelocity = Vector3.MoveTowards(_knockbackVelocity, Vector3.zero, 42f * dt);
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
                hitPoint = transform.position + Vector3.up * 1.9f;
            }
            hitDir.y = 0f;
            hitDir = hitDir.sqrMagnitude > 0.001f ? hitDir.normalized : -transform.forward;

            bool melee = HitFeelSystem.IsMeleeKind(kind);
            bool crit = isCrit || kind == HitFeelKind.RifleCrit || kind == HitFeelKind.MeleeCrit;

            Color flash = crit ? new Color(1f, 0.92f, 0.50f) : Color.white;
            HitFeelSystem.FlashRenderers(gameObject, flash, crit ? 0.11f : 0.085f);
            HitFeelSystem.ReactMonsterHit(kind, crit, false, hitDir);
            AstralVFX.SpawnDirectionalImpactBurst(hitPoint, -hitDir, crit, melee);
            PrototypeHUD.SpawnDamageNumber(hitPoint, amount, crit);
            PersonaAudioDirector.NotifyCombatAction();

            // Heavy knockback resistance (tanky mini-boss feel)
            float kb = (crit ? 1.8f : 0.9f);
            _knockbackVelocity = hitDir * kb;
            EnsureAnimController();
            if (_anim != null) _anim.TriggerHitFlinch(hitDir, crit ? 1.25f : 0.85f);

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
                _hpBarFill.localScale = new Vector3(_hpBarBaseWidth * pct, 0.11f, 1f);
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
            if (_warningRoot != null) _warningRoot.SetActive(false);
            if (_hpBarRoot != null) _hpBarRoot.gameObject.SetActive(false);

            var drops = LootTables.RollStalkerDrops();
            drops.Add(new InventoryItem(
                "Solar Furnace Core",
                LootRarity.Exotic,
                ItemCategory.MonsterPart,
                "Crafting Part • Solar Juggernaut",
                "Superheated molten core ripped from a Solar Juggernaut's chestplate.",
                1,
                0f
            ));
            for (int i = 0; i < drops.Count; i++)
            {
                LootDropPickup.SpawnDrop(transform.position + Vector3.up * 1.1f, drops[i]);
            }

            if (_player != null)
            {
                _player.ShowNotification(enemyName + " defeated! Heavy loot dropped.");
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
}
