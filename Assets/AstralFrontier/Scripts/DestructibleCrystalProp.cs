using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    /// <summary>
    /// Attached dynamically to CrystalCluster world props by EnvironmentLifeSystem.
    /// Allows the player to shoot or slash crystal clusters for tactile hit feedback,
    /// dramatic shard explosions, expanding shockwaves, and 45 AoE splash damage to nearby enemies.
    /// </summary>
    public class DestructibleCrystalProp : MonoBehaviour
    {
        [Header("Durability & Combat")]
        public float maxHealth = 45f;
        public float currentHealth = 45f;
        public float aoeRadius = 8f;
        public float aoeDamage = 45f;
        public float respawnDelay = 35f;

        public bool IsShattered { get; private set; }

        private Renderer[] _renderers;
        private Collider[] _colliders;
        private Light[] _lights;
        private float[] _lightBaseIntensities;

        private Vector3 _baseLocalPos;
        private Quaternion _baseLocalRot;
        private Vector3 _baseLocalScale;
        private Color _glowColor = new Color(0.28f, 0.92f, 1.0f, 1f);

        private MaterialPropertyBlock _mpb;
        private float _flashTimer;
        private float _wobbleTimer;
        private float _respawnTimer;
        private float _regrowTimer;
        private bool _isRegrowing;
        private bool _initialized;

        private static Material _sharedShardMat;
        private static Material _sharedRingMat;
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void Awake()
        {
            InitializeIfNeeded();
        }

        public void InitializeIfNeeded()
        {
            if (_initialized) return;
            _initialized = true;

            _baseLocalPos = transform.localPosition;
            _baseLocalRot = transform.localRotation;
            _baseLocalScale = transform.localScale;
            currentHealth = maxHealth;

            _renderers = GetComponentsInChildren<Renderer>(true);
            _colliders = GetComponentsInChildren<Collider>(true);
            _lights = GetComponentsInChildren<Light>(true);

            // Safety: a crystal cluster that overlaps a bridge deck, bridge apron, or travel lane
            // must never stay solid there. Disable it instead of blocking the path.
            if (ProceduralWorldGenerator.ClearanceRegistryReady && IsOverlappingClearPath())
            {
                SetCrystalVisualsActive(false);
                for (int i = 0; i < _colliders.Length; i++)
                {
                    if (_colliders[i] != null) _colliders[i].enabled = false;
                }
                enabled = false;
                return;
            }

            // Ensure at least one collider exists so shots and melee can hit the crystal
            if (_colliders == null || _colliders.Length == 0)
            {
                BoxCollider fallback = gameObject.AddComponent<BoxCollider>();
                Bounds b = ComputeLocalBounds();
                fallback.center = b.center;
                fallback.size = new Vector3(
                    Mathf.Max(1.0f, b.size.x),
                    Mathf.Max(1.4f, b.size.y),
                    Mathf.Max(1.0f, b.size.z));
                _colliders = new Collider[] { fallback };
            }

            _lightBaseIntensities = new float[_lights.Length];
            for (int i = 0; i < _lights.Length; i++)
            {
                if (_lights[i] != null)
                {
                    _lightBaseIntensities[i] = _lights[i].intensity;
                    _glowColor = _lights[i].color;
                }
            }

            _mpb = new MaterialPropertyBlock();
        }

        private Bounds ComputeLocalBounds()
        {
            if (_renderers == null || _renderers.Length == 0)
                return new Bounds(new Vector3(0f, 1.1f, 0f), new Vector3(1.6f, 2.2f, 1.6f));

            Bounds worldBounds = _renderers[0].bounds;
            for (int i = 1; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null)
                    worldBounds.Encapsulate(_renderers[i].bounds);
            }

            Vector3 localCenter = transform.InverseTransformPoint(worldBounds.center);
            Vector3 lossy = transform.lossyScale;
            Vector3 localSize = new Vector3(
                worldBounds.size.x / Mathf.Max(0.01f, Mathf.Abs(lossy.x)),
                worldBounds.size.y / Mathf.Max(0.01f, Mathf.Abs(lossy.y)),
                worldBounds.size.z / Mathf.Max(0.01f, Mathf.Abs(lossy.z)));
            return new Bounds(localCenter, localSize);
        }

        private bool IsOverlappingClearPath()
        {
            Bounds b = new Bounds(transform.position, Vector3.zero);
            bool has = false;
            if (_colliders != null)
            {
                for (int i = 0; i < _colliders.Length; i++)
                {
                    Collider c = _colliders[i];
                    if (c == null || c.isTrigger) continue;
                    if (!has) { b = c.bounds; has = true; }
                    else b.Encapsulate(c.bounds);
                }
            }
            if (!has && _renderers != null)
            {
                for (int i = 0; i < _renderers.Length; i++)
                {
                    if (_renderers[i] == null) continue;
                    if (!has) { b = _renderers[i].bounds; has = true; }
                    else b.Encapsulate(_renderers[i].bounds);
                }
            }
            float radius = has ? Mathf.Max(b.extents.x, b.extents.z) : 1.5f;
            Vector3 center = has ? new Vector3(b.center.x, transform.position.y, b.center.z) : transform.position;
            return ProceduralWorldGenerator.IsOnClearCorridor(center, radius);
        }

        public void TakeDamage(float amount)
        {
            TakeDamage(amount, transform.position + Vector3.up * 1.1f);
        }

        public void TakeDamage(float amount, Vector3 hitPoint)
        {
            InitializeIfNeeded();
            if (IsShattered || amount <= 0f) return;

            currentHealth -= amount;
            _flashTimer = 0.16f;
            _wobbleTimer = 0.28f;

            // Hit sparks and crystalline ping
            AstralVFX.SpawnImpactSparks(hitPoint, Vector3.up, false, true);
            SpawnMiniCrystalPuff(hitPoint);
            EnvironmentLifeSystem.PlayCrystalPing(hitPoint);

            if (currentHealth <= 0f)
            {
                Shatter(hitPoint);
            }
        }

        private void Update()
        {
            if (!_initialized) return;

            if (IsShattered)
            {
                _respawnTimer -= Time.deltaTime;
                if (_respawnTimer <= 0f)
                {
                    BeginRegrow();
                }
                return;
            }

            if (_isRegrowing)
            {
                _regrowTimer += Time.deltaTime;
                float t = Mathf.Clamp01(_regrowTimer / 1.4f);
                // Smooth overshoot-ease regrowth
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                transform.localScale = Vector3.Lerp(_baseLocalScale * 0.05f, _baseLocalScale, eased);

                for (int i = 0; i < _lights.Length; i++)
                {
                    if (_lights[i] != null)
                        _lights[i].intensity = _lightBaseIntensities[i] * eased;
                }

                if (t >= 1f)
                {
                    transform.localScale = _baseLocalScale;
                    _isRegrowing = false;
                }
            }

            if (_wobbleTimer > 0f)
            {
                _wobbleTimer -= Time.deltaTime;
                float norm = Mathf.Clamp01(_wobbleTimer / 0.28f);
                float shake = Mathf.Sin(Time.time * 68f) * norm;
                float pitch = shake * 8.5f;
                float roll = Mathf.Cos(Time.time * 54f) * norm * 6.5f;
                transform.localRotation = _baseLocalRot * Quaternion.Euler(pitch, 0f, roll);
                transform.localPosition = _baseLocalPos + new Vector3(shake * 0.06f, 0f, -shake * 0.05f);

                if (_wobbleTimer <= 0f)
                {
                    transform.localRotation = _baseLocalRot;
                    transform.localPosition = _baseLocalPos;
                }
            }

            if (_flashTimer > 0f)
            {
                _flashTimer -= Time.deltaTime;
                float intensity = Mathf.Clamp01(_flashTimer / 0.16f);
                ApplyFlash(intensity);
            }
        }

        private void ApplyFlash(float intensity)
        {
            if (_renderers == null) return;

            Color flashEmission = Color.Lerp(Color.black, Color.white * 3.8f + _glowColor * 2.2f, intensity);
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer r = _renderers[i];
                if (r == null) continue;

                if (intensity <= 0.001f)
                {
                    r.SetPropertyBlock(null);
                }
                else
                {
                    r.GetPropertyBlock(_mpb);
                    _mpb.SetColor(EmissionColorId, flashEmission);
                    r.SetPropertyBlock(_mpb);
                }
            }
        }

        private void Shatter(Vector3 hitPoint)
        {
            IsShattered = true;
            _isRegrowing = false;
            _flashTimer = 0f;
            _wobbleTimer = 0f;
            _respawnTimer = respawnDelay;

            transform.localPosition = _baseLocalPos;
            transform.localRotation = _baseLocalRot;
            ApplyFlash(0f);

            Vector3 center = transform.position + Vector3.up * 1.15f;

            SetCrystalVisualsActive(false);

            // Spawn flying crystal shards + expanding shockwave ring + burst particles + shatter chime
            SpawnFlyingShards(center);
            SpawnShockwaveRing(center, aoeRadius, _glowColor);
            AstralVFX.SpawnPartBreakExplosion(center, _glowColor);
            EnvironmentLifeSystem.PlayCrystalShatter(center);

            // Deal 45 AoE splash damage to enemies within 8m
            DealAoEDamage(center);
        }

        private void DealAoEDamage(Vector3 center)
        {
            Collider[] hits = Physics.OverlapSphere(center, aoeRadius);
            HashSet<CrystalStalkerEnemy> hitStalkers = new HashSet<CrystalStalkerEnemy>();
            HashSet<CrystalBeastBoss> hitBosses = new HashSet<CrystalBeastBoss>();
            HashSet<IAstralDamageable> hitDamageables = new HashSet<IAstralDamageable>();
            bool hitAnyEnemy = false;

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i];
                if (col == null) continue;

                CrystalStalkerEnemy stalker = col.GetComponentInParent<CrystalStalkerEnemy>();
                if (stalker != null && !stalker.isDead && hitStalkers.Add(stalker))
                {
                    stalker.TakeDamage(aoeDamage, true);
                    hitAnyEnemy = true;
                    continue;
                }

                CrystalBeastBoss boss = col.GetComponentInParent<CrystalBeastBoss>();
                if (boss != null && !boss.isDead && hitBosses.Add(boss))
                {
                    boss.TakeBodyDamage(aoeDamage, false);
                    hitAnyEnemy = true;
                    continue;
                }

                // New enemy archetypes (Void Marksman, Solar Juggernaut, Arc Swarm Drone)
                IAstralDamageable damageable = col.GetComponentInParent<IAstralDamageable>();
                if (damageable != null && !damageable.IsDead && hitDamageables.Add(damageable))
                {
                    Vector3 dpos = damageable.DamageTransform != null ? damageable.DamageTransform.position : col.bounds.center;
                    Vector3 away = dpos - center;
                    HitFeelSystem.SetPendingHit(dpos + Vector3.up * 0.6f, away.sqrMagnitude > 0.001f ? away.normalized : Vector3.up, HitFeelKind.RifleCrit);
                    damageable.TakeDamage(aoeDamage, true);
                    HitFeelSystem.ClearPendingHit();
                    hitAnyEnemy = true;
                    continue;
                }

                // Chain-reaction damage to adjacent crystal clusters within 5.5m
                DestructibleCrystalProp otherCrystal = col.GetComponentInParent<DestructibleCrystalProp>();
                if (otherCrystal != null && otherCrystal != this && !otherCrystal.IsShattered)
                {
                    float dist = Vector3.Distance(center, otherCrystal.transform.position);
                    if (dist <= 5.5f)
                    {
                        otherCrystal.StartCoroutine(otherCrystal.DelayedChainDamage(30f, 0.14f));
                    }
                }
            }

            if (hitAnyEnemy)
            {
                AudioManager.PlayHitmarker(true);
            }
        }

        private IEnumerator DelayedChainDamage(float dmg, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (!IsShattered && gameObject != null && gameObject.activeInHierarchy)
            {
                TakeDamage(dmg, transform.position + Vector3.up * 1.1f);
            }
        }

        private void BeginRegrow()
        {
            IsShattered = false;
            currentHealth = maxHealth;
            _isRegrowing = true;
            _regrowTimer = 0f;
            transform.localScale = _baseLocalScale * 0.05f;
            SetCrystalVisualsActive(true);
            SpawnMiniCrystalPuff(transform.position + Vector3.up * 0.8f);
        }

        private void SetCrystalVisualsActive(bool active)
        {
            if (_renderers != null)
            {
                for (int i = 0; i < _renderers.Length; i++)
                {
                    if (_renderers[i] != null)
                        _renderers[i].enabled = active;
                }
            }

            if (_colliders != null)
            {
                for (int i = 0; i < _colliders.Length; i++)
                {
                    if (_colliders[i] != null)
                        _colliders[i].enabled = active;
                }
            }

            if (_lights != null)
            {
                for (int i = 0; i < _lights.Length; i++)
                {
                    if (_lights[i] != null)
                        _lights[i].enabled = active;
                }
            }
        }

        private void SpawnMiniCrystalPuff(Vector3 pos)
        {
            ParticleSystem ps = AstralVFX.CreateConfiguredSystem("CrystalHitPuff", null, pos);
            var main = ps.main;
            main.duration = 0.25f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.28f);
            main.startColor = new ParticleSystem.MinMaxGradient(Color.white, _glowColor);
            main.gravityModifier = 0.6f;
            main.maxParticles = 18;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 12) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.25f;

            ps.Play();
            Destroy(ps.gameObject, 1.0f);
        }

        private void SpawnFlyingShards(Vector3 origin)
        {
            GameObject burstRoot = new GameObject("CrystalShardBurst");
            burstRoot.transform.position = origin;
            CrystalShardBurstFX fx = burstRoot.AddComponent<CrystalShardBurstFX>();
            fx.Launch(GetShardMaterial(), _glowColor, 10);
        }

        private void SpawnShockwaveRing(Vector3 origin, float targetRadius, Color color)
        {
            GameObject ringObj = new GameObject("CrystalShockwaveRing");
            ringObj.transform.position = origin;
            ShockwaveRingFX ring = ringObj.AddComponent<ShockwaveRingFX>();
            ring.Launch(GetRingMaterial(), color, 0.7f, targetRadius, 0.45f, 0.32f, true);
        }

        private static Material GetShardMaterial()
        {
            if (_sharedShardMat != null) return _sharedShardMat;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Sprites/Default");
            _sharedShardMat = new Material(shader);
            _sharedShardMat.name = "DestructibleCrystalShardMat";
            if (_sharedShardMat.HasProperty(BaseColorId))
                _sharedShardMat.SetColor(BaseColorId, new Color(0.45f, 0.95f, 1f, 1f));
            if (_sharedShardMat.HasProperty(ColorId))
                _sharedShardMat.SetColor(ColorId, new Color(0.45f, 0.95f, 1f, 1f));
            if (_sharedShardMat.HasProperty("_Metallic"))
                _sharedShardMat.SetFloat("_Metallic", 0.2f);
            if (_sharedShardMat.HasProperty("_Smoothness"))
                _sharedShardMat.SetFloat("_Smoothness", 0.88f);
            _sharedShardMat.EnableKeyword("_EMISSION");
            if (_sharedShardMat.HasProperty(EmissionColorId))
                _sharedShardMat.SetColor(EmissionColorId, new Color(0.35f, 0.95f, 1.15f) * 2.2f);
            return _sharedShardMat;
        }

        public static void SpawnExpandingRing(
            Vector3 origin,
            Color color,
            float startRadius,
            float endRadius,
            float duration,
            float lineWidth,
            bool bright = false)
        {
            GameObject ringObj = new GameObject("AstralExpandingRing");
            ringObj.transform.position = origin;
            ShockwaveRingFX ring = ringObj.AddComponent<ShockwaveRingFX>();
            ring.Launch(GetRingMaterial(), color, startRadius, endRadius, duration, lineWidth, bright);
        }

        public static Material GetRingMaterial()
        {
            if (_sharedRingMat != null) return _sharedRingMat;
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Sprites/Default");
            _sharedRingMat = new Material(shader);
            _sharedRingMat.name = "AstralShockwaveRingMat";
            if (_sharedRingMat.HasProperty("_Surface"))
                _sharedRingMat.SetFloat("_Surface", 1f);
            if (_sharedRingMat.HasProperty("_Blend"))
                _sharedRingMat.SetFloat("_Blend", 2f);
            if (_sharedRingMat.HasProperty("_ZWrite"))
                _sharedRingMat.SetFloat("_ZWrite", 0f);
            if (_sharedRingMat.HasProperty("_SrcBlend"))
                _sharedRingMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (_sharedRingMat.HasProperty("_DstBlend"))
                _sharedRingMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            _sharedRingMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _sharedRingMat.renderQueue = 3050;
            return _sharedRingMat;
        }
    }

    /// <summary>
    /// Lightweight ballistic crystal shard burst (no Rigidbody overhead).
    /// </summary>
    public class CrystalShardBurstFX : MonoBehaviour
    {
        private struct Shard
        {
            public Transform tr;
            public Vector3 velocity;
            public Vector3 angularVel;
            public Vector3 baseScale;
            public float lifetime;
        }

        private Shard[] _shards;
        private float _elapsed;
        private float _maxLife = 1.6f;

        public void Launch(Material mat, Color tint, int count)
        {
            _shards = new Shard[count];
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            mpb.SetColor("_EmissionColor", tint * 2.4f);

            for (int i = 0; i < count; i++)
            {
                GameObject shardGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                shardGo.name = "CrystalShard";
                Collider col = shardGo.GetComponent<Collider>();
                if (col != null) Destroy(col);

                shardGo.transform.SetParent(transform, false);
                shardGo.transform.localPosition = Random.insideUnitSphere * 0.45f;
                shardGo.transform.localRotation = Random.rotation;

                Vector3 sc = new Vector3(
                    Random.Range(0.12f, 0.28f),
                    Random.Range(0.32f, 0.72f),
                    Random.Range(0.12f, 0.28f));
                shardGo.transform.localScale = sc;

                Renderer r = shardGo.GetComponent<Renderer>();
                if (r != null)
                {
                    r.sharedMaterial = mat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.SetPropertyBlock(mpb);
                }

                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.85f + 0.35f;
                dir.Normalize();

                _shards[i] = new Shard
                {
                    tr = shardGo.transform,
                    velocity = dir * Random.Range(5.5f, 12.5f),
                    angularVel = Random.insideUnitSphere * 420f,
                    baseScale = sc,
                    lifetime = Random.Range(1.05f, 1.55f)
                };
            }
        }

        private void Update()
        {
            if (_shards == null) return;
            float dt = Time.deltaTime;
            _elapsed += dt;

            for (int i = 0; i < _shards.Length; i++)
            {
                if (_shards[i].tr == null) continue;
                _shards[i].velocity.y -= 18.5f * dt;
                _shards[i].tr.position += _shards[i].velocity * dt;
                _shards[i].tr.Rotate(_shards[i].angularVel * dt, Space.Self);

                float t = Mathf.Clamp01(_elapsed / _shards[i].lifetime);
                float scaleFactor = 1f - t * t;
                _shards[i].tr.localScale = _shards[i].baseScale * Mathf.Max(0.001f, scaleFactor);
            }

            if (_elapsed >= _maxLife)
            {
                Destroy(gameObject);
            }
        }
    }

    /// <summary>
    /// Reusable expanding glowing horizontal shockwave ring + optional flash light.
    /// Used by both crystal shatter AoE blasts and player landing impacts.
    /// </summary>
    public class ShockwaveRingFX : MonoBehaviour
    {
        private LineRenderer _lr;
        private Light _flashLight;
        private Color _baseColor;
        private float _startRadius;
        private float _endRadius;
        private float _duration;
        private float _startWidth;
        private float _elapsed;
        private float _baseLightIntensity;
        private const int Segments = 36;

        public void Launch(Material mat, Color color, float startRadius, float endRadius, float duration, float startWidth, bool spawnLight)
        {
            _baseColor = color;
            _startRadius = startRadius;
            _endRadius = endRadius;
            _duration = Mathf.Max(0.08f, duration);
            _startWidth = startWidth;

            _lr = gameObject.AddComponent<LineRenderer>();
            _lr.useWorldSpace = false;
            _lr.loop = true;
            _lr.positionCount = Segments;
            _lr.sharedMaterial = mat;
            _lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _lr.receiveShadows = false;
            _lr.alignment = LineAlignment.View;

            if (spawnLight)
            {
                _flashLight = gameObject.AddComponent<Light>();
                _flashLight.type = LightType.Point;
                _flashLight.color = color;
                _flashLight.range = endRadius * 1.45f;
                _baseLightIntensity = 6.5f;
                _flashLight.intensity = _baseLightIntensity;
            }

            UpdateRing(0f);
        }

        private void Update()
        {
            if (_lr == null) return;
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / _duration);
            UpdateRing(t);

            if (t >= 1f)
            {
                Destroy(gameObject);
            }
        }

        private void UpdateRing(float t)
        {
            float eased = 1f - Mathf.Pow(1f - t, 2.6f);
            float radius = Mathf.Lerp(_startRadius, _endRadius, eased);
            float alpha = Mathf.Pow(1f - t, 1.5f);

            _lr.startWidth = _startWidth * (1f - t * 0.72f);
            _lr.endWidth = _lr.startWidth;

            Color c = new Color(_baseColor.r, _baseColor.g, _baseColor.b, alpha);
            _lr.startColor = c;
            _lr.endColor = c;

            for (int i = 0; i < Segments; i++)
            {
                float ang = (i / (float)Segments) * Mathf.PI * 2f;
                _lr.SetPosition(i, new Vector3(Mathf.Cos(ang) * radius, 0.08f, Mathf.Sin(ang) * radius));
            }

            if (_flashLight != null)
            {
                _flashLight.intensity = _baseLightIntensity * (1f - t) * (1f - t);
            }
        }
    }
}
