using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    /// <summary>
    /// Drives atmospheric & tactile world impact systems:
    /// - Environmental bullet impact sparks + brief plasma scorch light + crystal hit bridge
    /// - Player landing dust puffs, expanding ground shockwave rings & landing thump
    /// - Drifting under-island cloud/nebula wisps
    /// - Periodic shooting stars / orbital comets streaking across the sky dome
    /// - Subtle living sunlight & ambient color warmth pulse
    /// </summary>
    public class AstralAtmosphereFX : MonoBehaviour
    {
        private Vector3 _worldCenter = Vector3.zero;
        private float _worldRadius = 85f;
        private float _lowestIslandY = 0f;

        // Player & weapon tracking (zero edits to PlayerController / ExoticWeaponController)
        private PlayerController _player;
        private CharacterController _playerCC;
        private ExoticWeaponController _weapon;
        private float _nextPlayerLookupTime;

        // Gunfire & glaive tracking
        private int _lastAmmo = -1;
        private float _lastGlaiveCheckTime = -10f;
        private float _lastSurfaceSparkAudioTime = -10f;

        // Landing tracking
        private bool _wasGrounded = true;
        private float _airTime;
        private float _peakFallSpeed;
        private float _lastPlayerY;
        private float _landingFovPunch;

        // Shooting stars / orbital comets
        private float _nextCometTime;
        private Transform _fxParent;

        // Living sky / sunlight modulation
        private Light _sunLight;
        private Color _sunBaseColor = Color.white;
        private float _sunBaseIntensity = 1.2f;
        private Color _ambientBaseColor = new Color(0.22f, 0.28f, 0.38f, 1f);
        private bool _skyCached;

        private readonly List<ScorchLight> _activeScorchLights = new List<ScorchLight>();
        private readonly List<OrbitalComet> _activeComets = new List<OrbitalComet>();

        private class ScorchLight
        {
            public GameObject go;
            public Light light;
            public float startIntensity;
            public float age;
            public float duration;
        }

        private class OrbitalComet
        {
            public GameObject go;
            public Vector3 velocity;
            public float age;
            public float duration;
        }

        public void ConfigureForWorld(Transform livingWorldParent, Vector3 center, float radius, float lowestIslandY)
        {
            _fxParent = livingWorldParent != null ? livingWorldParent : transform;
            _worldCenter = center;
            _worldRadius = Mathf.Clamp(radius, 45f, 220f);
            _lowestIslandY = lowestIslandY;

                        // Additive cloud layer disabled to avoid bright fog glare
            _nextCometTime = Time.time + Random.Range(3.5f, 7.5f);
        }

        private void CacheSkyLighting()
        {
            if (_skyCached && _sunLight != null) return;

            Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].type == LightType.Directional)
                {
                    _sunLight = lights[i];
                    _sunBaseColor = _sunLight.color;
                    _sunBaseIntensity = _sunLight.intensity;
                    break;
                }
            }

            _ambientBaseColor = RenderSettings.ambientLight;
            _skyCached = true;
        }

        private void BuildUnderIslandCloudLayer()
        {
            if (_fxParent == null) return;

            GameObject cloudRoot = new GameObject("UnderIslandCloudWisps");
            cloudRoot.transform.SetParent(_fxParent, false);
            cloudRoot.transform.position = new Vector3(_worldCenter.x, _lowestIslandY - 19f, _worldCenter.z);

            ParticleSystem ps = AstralVFX.CreateConfiguredSystem("CloudWispParticles", cloudRoot.transform, Vector3.zero);
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(18f, 30f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(16f, 34f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.16f, 0.34f, 0.56f, 0.13f),
                new Color(0.32f, 0.22f, 0.54f, 0.11f));
            main.maxParticles = 48;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 2.0f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            float span = _worldRadius * 2.1f;
            shape.scale = new Vector3(span, 14f, span);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(1.4f, 2.8f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.15f, 0.25f);
            vel.z = new ParticleSystem.MinMaxCurve(0.5f, 1.4f);

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] {
                    new GradientColorKey(new Color(0.25f, 0.52f, 0.78f), 0f),
                    new GradientColorKey(new Color(0.42f, 0.35f, 0.75f), 0.5f),
                    new GradientColorKey(new Color(0.18f, 0.42f, 0.68f), 1f)
                },
                new[] {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.16f, 0.25f),
                    new GradientAlphaKey(0.14f, 0.75f),
                    new GradientAlphaKey(0f, 1f)
                });
            colOverLife.color = new ParticleSystem.MinMaxGradient(g);

            ps.Play();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            EnsurePlayerRefs();
                        UpdateComets(dt);
            
            if (GameMenuManager.IsGameplayActive && _player != null && !_player.isDead)
            {
                UpdateWeaponImpactDetection();
                UpdatePlayerLandingImpact(dt);
            }
            else if (_weapon != null)
            {
                _lastAmmo = _weapon.currentAmmo;
            }
        }

        private void EnsurePlayerRefs()
        {
            if (_player != null && _playerCC != null && _weapon != null) return;
            if (Time.time < _nextPlayerLookupTime) return;
            _nextPlayerLookupTime = Time.time + 0.6f;

            _player = FindFirstObjectByType<PlayerController>();
            if (_player != null)
            {
                _playerCC = _player.GetComponent<CharacterController>();
                _weapon = _player.GetComponent<ExoticWeaponController>();
                _lastPlayerY = _player.transform.position.y;
                if (_weapon != null) _lastAmmo = _weapon.currentAmmo;
            }
        }

        private void UpdateWeaponImpactDetection()
        {
            Camera cam = (_player.playerCamera != null) ? _player.playerCamera : Camera.main;
            if (cam == null) return;

            // 1. Detect pulse rifle round fired via exact ammo decrement
            if (_weapon != null)
            {
                int curAmmo = _weapon.currentAmmo;
                if (_lastAmmo >= 0 && curAmmo < _lastAmmo)
                {
                    PerformEnvironmentalShotRaycast(cam, _weapon.maxRange, 18f, _weapon.isOvercharged);
                }
                _lastAmmo = curAmmo;
            }

            // 2. Detect Glaive melee slash in front of player to shatter nearby crystals
            if (_player.IsInGlaiveMode && Input.GetMouseButtonDown(0) && Time.time >= _lastGlaiveCheckTime + 0.35f)
            {
                _lastGlaiveCheckTime = Time.time;
                Vector3 slashOrigin = _player.transform.position + Vector3.up * 1.2f + _player.transform.forward * 1.4f;
                Collider[] cols = Physics.OverlapSphere(slashOrigin, Mathf.Max(2.8f, _player.glaiveRange * 0.85f));
                HashSet<DestructibleCrystalProp> slashed = new HashSet<DestructibleCrystalProp>();
                for (int i = 0; i < cols.Length; i++)
                {
                    DestructibleCrystalProp prop = cols[i].GetComponentInParent<DestructibleCrystalProp>();
                    if (prop != null && !prop.IsShattered && slashed.Add(prop))
                    {
                        prop.TakeDamage(28f, prop.transform.position + Vector3.up * 1.0f);
                    }
                }
            }
        }

        private void PerformEnvironmentalShotRaycast(Camera cam, float maxRange, float crystalDamage, bool overcharged)
        {
            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            RaycastHit[] hits = Physics.RaycastAll(ray, Mathf.Max(30f, maxRange));
            if (hits == null || hits.Length == 0) return;

            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null || hit.collider.isTrigger) continue;
                if (_player != null && hit.transform.IsChildOf(_player.transform)) continue;

                // ExplosiveBarrel is damaged directly by ExoticWeaponController
                if (hit.collider.GetComponentInParent<ExplosiveBarrel>() != null)
                {
                    return;
                }

                // Hit a destructible crystal cluster?
                DestructibleCrystalProp crystal = hit.collider.GetComponentInParent<DestructibleCrystalProp>();
                if (crystal != null && !crystal.IsShattered)
                {
                    crystal.TakeDamage(crystalDamage, hit.point);
                    return;
                }

                // If shot hit an enemy, let ExoticWeaponController handle enemy hit VFX
                if (hit.collider.GetComponentInParent<CrystalStalkerEnemy>() != null ||
                    hit.collider.GetComponentInParent<CrystalBeastBoss>() != null ||
                    hit.collider.GetComponentInParent<BreakableBossPart>() != null ||
                    hit.collider.GetComponentInParent<IAstralDamageable>() != null)
                {
                    return;
                }

                // World surface hit (island terrain, cover barrier, spire, bridge): crunchy sparks + scorch flash!
                AstralVFX.SpawnImpactSparks(hit.point, hit.normal, false, overcharged);
                
                if (Time.time >= _lastSurfaceSparkAudioTime + 0.08f)
                {
                    _lastSurfaceSparkAudioTime = Time.time;
                    EnvironmentLifeSystem.PlaySurfaceSpark(hit.point);
                }
                return;
            }
        }

        private void SpawnScorchFlash(Vector3 pos, bool overcharged)
        {
            if (_activeScorchLights.Count >= 6) return;

            GameObject go = new GameObject("ImpactScorchFlash");
            go.transform.position = pos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = overcharged ? new Color(1.0f, 0.72f, 0.25f) : new Color(0.35f, 0.92f, 1.0f);
            l.range = 4.2f;
            l.intensity = 3.2f;

            _activeScorchLights.Add(new ScorchLight
            {
                go = go,
                light = l,
                startIntensity = 3.2f,
                age = 0f,
                duration = 0.17f
            });
        }

        private void UpdateScorchLights(float dt)
        {
            for (int i = _activeScorchLights.Count - 1; i >= 0; i--)
            {
                ScorchLight sl = _activeScorchLights[i];
                sl.age += dt;
                float t = Mathf.Clamp01(sl.age / sl.duration);
                if (sl.light != null)
                    sl.light.intensity = sl.startIntensity * (1f - t) * (1f - t);

                if (t >= 1f)
                {
                    if (sl.go != null) Destroy(sl.go);
                    _activeScorchLights.RemoveAt(i);
                }
            }
        }

        private void UpdatePlayerLandingImpact(float dt)
        {
            if (_playerCC == null) return;

            float curY = _player.transform.position.y;
            float verticalVel = (curY - _lastPlayerY) / Mathf.Max(0.0001f, dt);
            _lastPlayerY = curY;

            bool grounded = _playerCC.isGrounded;
            if (!grounded)
            {
                _airTime += dt;
                if (-verticalVel > _peakFallSpeed)
                    _peakFallSpeed = -verticalVel;
            }
            else if (!_wasGrounded)
            {
                // Transitioned from airborne -> grounded!
                if (_airTime >= 0.22f || _peakFallSpeed >= 6.5f)
                {
                    float intensity = Mathf.Clamp01((_airTime - 0.15f) / 1.15f + (_peakFallSpeed - 5f) / 22f);
                    intensity = Mathf.Clamp(intensity, 0.25f, 1.0f);
                    Vector3 footPos = _player.transform.position + Vector3.up * 0.06f;
                    SpawnLandingImpact(footPos, intensity);
                }

                _airTime = 0f;
                _peakFallSpeed = 0f;
            }

            _wasGrounded = grounded;

            // Smooth micro FOV thump recovery on hard landings
            if (_landingFovPunch > 0.01f && _player.playerCamera != null)
            {
                _landingFovPunch = Mathf.Lerp(_landingFovPunch, 0f, Mathf.Clamp01(dt * 12f));
            }
        }

        private void SpawnLandingImpact(Vector3 footPos, float intensity)
        {
            // Expanding ground energy/dust ring
            GameObject ringGo = new GameObject("LandingShockwaveRing");
            ringGo.transform.position = footPos;
            ShockwaveRingFX ring = ringGo.AddComponent<ShockwaveRingFX>();
            Color ringColor = Color.Lerp(
                new Color(0.68f, 0.86f, 0.98f, 0.7f),
                new Color(0.28f, 0.95f, 1.0f, 0.95f),
                intensity);
            float endRadius = Mathf.Lerp(1.8f, 4.6f, intensity);
            ring.Launch(
                DestructibleCrystalProp.GetRingMaterial(),
                ringColor,
                0.35f,
                endRadius,
                Mathf.Lerp(0.26f, 0.42f, intensity),
                Mathf.Lerp(0.10f, 0.22f, intensity),
                intensity > 0.65f);

            // Radial dust/spore puff at feet
            ParticleSystem ps = AstralVFX.CreateConfiguredSystem("LandingDustPuff", null, footPos + Vector3.up * 0.1f);
            var main = ps.main;
            main.duration = 0.35f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.65f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.0f, 4.5f + intensity * 3.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.45f + intensity * 0.35f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.75f, 0.88f, 1.0f, 0.55f),
                new Color(0.35f, 0.85f, 1.0f, 0.35f));
            main.gravityModifier = 0.2f;
            main.maxParticles = 24;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.RoundToInt(10 + intensity * 14)) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.45f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            ps.Play();
            Destroy(ps.gameObject, 1.1f);

            // Landing thump audio + subtle camera kick
            EnvironmentLifeSystem.PlayLandingThump(footPos, intensity);

            if (_player != null && _player.playerCamera != null && intensity > 0.45f)
            {
                _landingFovPunch = intensity * 1.6f;
                _player.playerCamera.fieldOfView = Mathf.Clamp(_player.playerCamera.fieldOfView + _landingFovPunch, 40f, 82f);
            }
        }

        private void UpdateComets(float dt)
        {
            if (Time.time >= _nextCometTime)
            {
                SpawnOrbitalComet();
                _nextCometTime = Time.time + Random.Range(6.0f, 12.0f);
            }

            for (int i = _activeComets.Count - 1; i >= 0; i--)
            {
                OrbitalComet c = _activeComets[i];
                c.age += dt;
                if (c.go != null)
                    c.go.transform.position += c.velocity * dt;

                if (c.age >= c.duration)
                {
                    if (c.go != null) Destroy(c.go);
                    _activeComets.RemoveAt(i);
                }
            }
        }

        private void SpawnOrbitalComet()
        {
            if (_activeComets.Count >= 3) return;

            float angle = Random.Range(0f, Mathf.PI * 2f);
            float dist = Random.Range(125f, 195f);
            float startY = Random.Range(55f, 115f);
            Vector3 startPos = _worldCenter + new Vector3(Mathf.Cos(angle) * dist, startY, Mathf.Sin(angle) * dist);

            // Tangent-ish downward streak across the sky dome
            Vector3 tangent = new Vector3(-Mathf.Sin(angle), -Random.Range(0.18f, 0.36f), Mathf.Cos(angle)).normalized;
            if (Random.value < 0.5f) tangent = new Vector3(-tangent.x, tangent.y, -tangent.z);
            float speed = Random.Range(85f, 135f);

            GameObject cometGo = new GameObject("OrbitalComet");
            if (_fxParent != null) cometGo.transform.SetParent(_fxParent, true);
            cometGo.transform.position = startPos;

            Color[] palette =
            {
                new Color(0.45f, 0.95f, 1.0f, 1f),
                new Color(1.0f, 0.86f, 0.48f, 1f),
                new Color(0.76f, 0.55f, 1.0f, 1f)
            };
            Color cometColor = palette[Random.Range(0, palette.Length)];

            TrailRenderer tr = cometGo.AddComponent<TrailRenderer>();
            tr.time = 0.65f;
            tr.startWidth = 1.15f;
            tr.endWidth = 0.04f;
            tr.minVertexDistance = 0.6f;
            tr.sharedMaterial = AstralVFX.GetAdditiveParticleMaterial();
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;

            Gradient g = new Gradient();
            g.SetKeys(
                new[] {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(cometColor, 0.25f),
                    new GradientColorKey(cometColor * 0.5f, 1f)
                },
                new[] {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(0.65f, 0.35f),
                    new GradientAlphaKey(0f, 1f)
                });
            tr.colorGradient = g;

            _activeComets.Add(new OrbitalComet
            {
                go = cometGo,
                velocity = tangent * speed,
                age = 0f,
                duration = Random.Range(1.5f, 2.3f)
            });
        }

        private void UpdateLivingSkyPulse()
        {
            if (!_skyCached) return;

            float wave = Mathf.Sin(Time.time * (Mathf.PI * 2f / 42f)); // slow 42-second breathing cycle
            float warmBlend = (wave * 0.5f + 0.5f) * 0.14f;

            if (_sunLight != null)
            {
                Color warmTint = new Color(1.0f, 0.90f, 0.78f, 1f);
                Color coolTint = new Color(0.84f, 0.94f, 1.0f, 1f);
                Color shift = Color.Lerp(coolTint, warmTint, warmBlend * 5f);
                _sunLight.color = Color.Lerp(_sunBaseColor, _sunBaseColor * shift, 0.35f);
                _sunLight.intensity = _sunBaseIntensity * (1f + wave * 0.055f);
            }

            Color auroraTint = Color.Lerp(
                new Color(0.92f, 0.98f, 1.06f, 1f),
                new Color(1.04f, 0.95f, 1.08f, 1f),
                wave * 0.5f + 0.5f);
            RenderSettings.ambientLight = _ambientBaseColor * auroraTint;
        }
    }
}
