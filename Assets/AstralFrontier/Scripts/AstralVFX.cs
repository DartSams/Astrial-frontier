using UnityEngine;

namespace AstralFrontier
{
    public enum AmbientVfxType
    {
        CosmicMotes,
        JumpPadStream,
        CrystalSparkles,
        FateTerminalAura,
        ExtractionEmbers
    }

    /// <summary>
    /// Unity 6 URP-compatible particle system helper with runtime radial soft-glow Texture2D
    /// so particles render as crisp glowing orbs/sparks without missing or pink shaders.
    /// </summary>
    public static class AstralVFX
    {
        private static Texture2D _softGlowTex;
        private static Material _additiveParticleMat;

        public static Texture2D GetSoftGlowTexture()
        {
            if (_softGlowTex != null) return _softGlowTex;

            const int size = 64;
            _softGlowTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            _softGlowTex.wrapMode = TextureWrapMode.Clamp;
            _softGlowTex.filterMode = FilterMode.Bilinear;

            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(1f - dist);
                    alpha = alpha * alpha * (3f - 2f * alpha);
                    float core = Mathf.Clamp01(1f - dist * 1.8f);
                    float brightness = Mathf.Clamp01(alpha * 0.48f + core * core * 0.35f);
                    _softGlowTex.SetPixel(x, y, new Color(brightness, brightness, brightness, alpha));
                }
            }

            _softGlowTex.Apply(false, true);
            return _softGlowTex;
        }

        public static Material GetAdditiveParticleMaterial()
        {
            if (_additiveParticleMat != null) return _additiveParticleMat;

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Particles/Standard Unlit")
                ?? Shader.Find("Legacy Shaders/Particles/Additive")
                ?? Shader.Find("Sprites/Default");

            _additiveParticleMat = new Material(shader);
            _additiveParticleMat.name = "AstralVFX_AdditiveGlow";

            Texture2D tex = GetSoftGlowTexture();
            if (_additiveParticleMat.HasProperty("_BaseMap"))
                _additiveParticleMat.SetTexture("_BaseMap", tex);
            if (_additiveParticleMat.HasProperty("_MainTex"))
                _additiveParticleMat.SetTexture("_MainTex", tex);
            if (_additiveParticleMat.HasProperty("_BaseColor"))
                _additiveParticleMat.SetColor("_BaseColor", Color.white);
            if (_additiveParticleMat.HasProperty("_Color"))
                _additiveParticleMat.SetColor("_Color", Color.white);

            // Configure URP Particles/Unlit for Transparent Additive blending
            if (_additiveParticleMat.HasProperty("_Surface"))
                _additiveParticleMat.SetFloat("_Surface", 1f); // Transparent
            if (_additiveParticleMat.HasProperty("_Blend"))
                _additiveParticleMat.SetFloat("_Blend", 2f); // Additive
            if (_additiveParticleMat.HasProperty("_ZWrite"))
                _additiveParticleMat.SetFloat("_ZWrite", 0f);
            if (_additiveParticleMat.HasProperty("_SrcBlend"))
                _additiveParticleMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (_additiveParticleMat.HasProperty("_DstBlend"))
                _additiveParticleMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);

            _additiveParticleMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _additiveParticleMat.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            _additiveParticleMat.renderQueue = 3000;
            return _additiveParticleMat;
        }

        public static ParticleSystem CreateConfiguredSystem(string name, Transform parent, Vector3 localPos)
        {
            GameObject go = new GameObject(name);
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
                go.transform.localPosition = localPos;
            }
            else
            {
                go.transform.position = localPos;
            }

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = GetAdditiveParticleMaterial();
                psr.renderMode = ParticleSystemRenderMode.Billboard;
                psr.minParticleSize = 0.002f;
                psr.maxParticleSize = 0.03f; // Prevent any near-camera particle from blowing up into a blinding white orb
                psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }

            return ps;
        }

        private static void ApplyFadeOutOverLifetime(ParticleSystem ps, Color startColor, Color endColor)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(startColor, 0f),
                    new GradientColorKey(endColor, 0.75f),
                    new GradientColorKey(endColor, 1f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0.95f, 0f),
                    new GradientAlphaKey(0.85f, 0.5f),
                    new GradientAlphaKey(0f, 1f)
                }
            );
            col.color = g;
        }

        private static void ApplyShrinkOverLifetime(ParticleSystem ps, float startMult = 1f, float endMult = 0.05f)
        {
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            AnimationCurve curve = new AnimationCurve(
                new Keyframe(0f, startMult),
                new Keyframe(0.35f, startMult * 0.9f),
                new Keyframe(1f, endMult)
            );
            sol.size = new ParticleSystem.MinMaxCurve(1f, curve);
        }

        private static ParticleSystem SpawnOneShotBurst(
            string name, Vector3 pos, Quaternion rot, int count,
            Color primaryColor, Color secondaryColor,
            float minSpeed, float maxSpeed,
            float minSize, float maxSize,
            float minLife, float maxLife,
            float gravityMod,
            ParticleSystemShapeType shapeType, float shapeRadius, float shapeAngle = 35f)
        {
            ParticleSystem ps = CreateConfiguredSystem(name, null, pos);
            ps.transform.rotation = rot;

            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = maxLife;
            main.startLifetime = new ParticleSystem.MinMaxCurve(minLife, maxLife);
            main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.startColor = new ParticleSystem.MinMaxGradient(primaryColor, secondaryColor);
            main.gravityModifier = gravityMod;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.Max(64, count * 2);

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, (short)count) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = shapeType;
            shape.radius = shapeRadius;
            if (shapeType == ParticleSystemShapeType.Cone)
            {
                shape.angle = shapeAngle;
            }

            ApplyFadeOutOverLifetime(ps, Color.white, secondaryColor);
            ApplyShrinkOverLifetime(ps, 1f, 0.08f);

            ps.Play();
            Object.Destroy(ps.gameObject, maxLife + 0.5f);
            return ps;
        }

        public static void SpawnMuzzleFlash(Vector3 pos, Vector3 forward, bool overcharged)
        {
            Color c1 = overcharged ? new Color(0.92f, 0.35f, 1.0f) : new Color(0.18f, 0.96f, 1.0f);
            Color c2 = overcharged ? new Color(1.0f, 0.85f, 0.30f) : new Color(0.75f, 0.98f, 1.0f);
            Quaternion rot = forward.sqrMagnitude > 0.001f ? Quaternion.LookRotation(forward) : Quaternion.identity;
            SpawnOneShotBurst(
                "VFX_MuzzleFlash", pos, rot,
                overcharged ? 14 : 8, c1, c2,
                2.5f, overcharged ? 7.5f : 5.2f,
                overcharged ? 0.14f : 0.09f, overcharged ? 0.30f : 0.20f,
                0.08f, 0.16f, 0f,
                ParticleSystemShapeType.Cone, 0.04f, 24f
            );
        }

        public static void SpawnImpactSparks(Vector3 pos, Vector3 normal, bool isCrit, bool overcharged)
        {
            Color c1 = overcharged
                ? new Color(0.88f, 0.24f, 1.0f)
                : (isCrit ? new Color(1.0f, 0.82f, 0.22f) : new Color(0.12f, 0.94f, 1.0f));
            Color c2 = overcharged
                ? new Color(0.25f, 0.95f, 1.0f)
                : new Color(0.85f, 0.98f, 1.0f);
            Quaternion rot = normal.sqrMagnitude > 0.001f ? Quaternion.LookRotation(normal) : Quaternion.identity;
            int count = overcharged ? 26 : (isCrit ? 18 : 12);
            SpawnOneShotBurst(
                "VFX_ImpactSparks", pos, rot, count, c1, c2,
                2.5f, overcharged ? 9.0f : 6.2f,
                0.08f, overcharged ? 0.28f : 0.18f,
                0.18f, 0.42f, 0.45f,
                ParticleSystemShapeType.Hemisphere, 0.12f
            );
        }

        public static void SpawnGlaiveVaultBurst(Vector3 pos)
        {
            SpawnOneShotBurst(
                "VFX_GlaiveVault", pos + Vector3.up * 0.2f, Quaternion.Euler(-90f, 0f, 0f),
                28, new Color(0.10f, 0.96f, 1.0f), new Color(0.55f, 0.85f, 1.0f),
                3.5f, 8.5f, 0.14f, 0.36f, 0.28f, 0.62f, -0.15f,
                ParticleSystemShapeType.Cone, 0.45f, 48f
            );
        }

        public static void SpawnGlaiveSlashSparks(Vector3 pos, Vector3 forward, int comboIndex)
        {
            Color c1 = comboIndex == 2 ? new Color(1.0f, 0.80f, 0.24f) : new Color(0.12f, 0.96f, 1.0f);
            Color c2 = new Color(0.70f, 0.32f, 1.0f);
            Quaternion rot = forward.sqrMagnitude > 0.001f ? Quaternion.LookRotation(forward) : Quaternion.identity;
            SpawnOneShotBurst(
                "VFX_GlaiveSlash", pos, rot,
                comboIndex == 2 ? 24 : 16, c1, c2,
                3.2f, 8.0f, 0.10f, 0.26f, 0.16f, 0.38f, 0.15f,
                ParticleSystemShapeType.Cone, 0.55f, 55f
            );
        }

        public static void SpawnStealthBlinkBurst(Vector3 pos)
        {
            SpawnOneShotBurst(
                "VFX_StealthBlink", pos + Vector3.up * 0.95f, Quaternion.identity,
                30, new Color(0.66f, 0.22f, 1.0f), new Color(0.14f, 0.92f, 1.0f),
                1.8f, 6.0f, 0.16f, 0.42f, 0.25f, 0.58f, -0.1f,
                ParticleSystemShapeType.Sphere, 0.55f
            );
        }

        public static void SpawnMagicNovaBurst(Vector3 pos, float radius)
        {
            // Expanding cosmic ring particles
            ParticleSystem ringPs = CreateConfiguredSystem("VFX_NovaRing", null, pos + Vector3.up * 0.65f);
            var main = ringPs.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 0.7f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(radius * 1.15f, radius * 1.55f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.52f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.76f, 0.20f, 1.0f),
                new Color(0.12f, 0.94f, 1.0f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 96;

            var em = ringPs.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 48) });

            var sh = ringPs.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = 0.45f;
            sh.rotation = new Vector3(90f, 0f, 0f);

            ApplyFadeOutOverLifetime(ringPs, Color.white, new Color(0.65f, 0.22f, 1.0f));
            ApplyShrinkOverLifetime(ringPs, 1.1f, 0.05f);
            ringPs.Play();
            Object.Destroy(ringPs.gameObject, 1.25f);

            // Rising violet/cyan sparks
            SpawnOneShotBurst(
                "VFX_NovaSparks", pos + Vector3.up * 0.4f, Quaternion.Euler(-90f, 0f, 0f),
                36, new Color(0.82f, 0.30f, 1.0f), new Color(0.18f, 0.95f, 1.0f),
                2.5f, 8.5f, 0.14f, 0.36f, 0.45f, 0.95f, -0.35f,
                ParticleSystemShapeType.Cone, radius * 0.45f, 22f
            );
        }

        /// <summary>Cyan/violet shield-shatter burst when the Hunter's suit fails (player death).</summary>
        public static void SpawnShieldShatterBurst(Vector3 pos)
        {
            SpawnOneShotBurst(
                "VFX_ShieldShatter", pos + Vector3.up * 1.0f, Quaternion.identity,
                54, new Color(0.16f, 0.94f, 1.0f), new Color(0.74f, 0.24f, 1.0f),
                2.8f, 8.5f, 0.16f, 0.46f, 0.55f, 1.25f, 0.65f,
                ParticleSystemShapeType.Sphere, 0.6f
            );
            SpawnOneShotBurst(
                "VFX_ShieldShatterRing", pos + Vector3.up * 0.3f, Quaternion.Euler(-90f, 0f, 0f),
                30, new Color(0.70f, 0.30f, 1.0f), new Color(0.20f, 0.92f, 1.0f),
                3.5f, 6.5f, 0.14f, 0.32f, 0.40f, 0.85f, 0.1f,
                ParticleSystemShapeType.Cone, 0.4f, 85f
            );
        }

        /// <summary>Small crimson hit spark when the Hunter takes damage.</summary>
        public static void SpawnPlayerHurtSparks(Vector3 pos)
        {
            SpawnOneShotBurst(
                "VFX_PlayerHurt", pos + Vector3.up * 1.15f, Quaternion.identity,
                16, new Color(1.0f, 0.28f, 0.12f), new Color(1.0f, 0.62f, 0.20f),
                1.8f, 5.0f, 0.10f, 0.24f, 0.18f, 0.40f, 0.4f,
                ParticleSystemShapeType.Sphere, 0.35f
            );
        }

        /// <summary>
        /// Crisp directional impact burst for monster hits: stretched spark streaks plus chunky crystal shards
        /// that spray back along 'sprayDirection' (toward the attacker), with a short white-hot core flash.
        /// </summary>
        public static void SpawnDirectionalImpactBurst(Vector3 pos, Vector3 sprayDirection, bool isCrit, bool isMelee, bool isPartBreak = false)
        {
            Vector3 dir = sprayDirection.sqrMagnitude > 0.001f ? sprayDirection.normalized : Vector3.up;
            // Bias slightly upward so shards arc off the monster instead of into the floor.
            Vector3 spray = (dir + Vector3.up * 0.35f).normalized;
            Quaternion rot = Quaternion.LookRotation(spray, Mathf.Abs(Vector3.Dot(spray, Vector3.up)) > 0.98f ? Vector3.forward : Vector3.up);

            Color hot = isPartBreak ? new Color(1.0f, 0.95f, 0.75f) : (isCrit ? new Color(1.0f, 0.90f, 0.45f) : new Color(0.92f, 0.99f, 1.0f));
            Color accent = isPartBreak ? new Color(1.0f, 0.55f, 0.95f) : (isCrit ? new Color(1.0f, 0.72f, 0.18f) : (isMelee ? new Color(0.35f, 0.95f, 1.0f) : new Color(0.20f, 0.85f, 1.0f)));

            int sparks = isPartBreak ? 40 : (isMelee ? 26 : (isCrit ? 22 : 14));
            ParticleSystem sp = SpawnOneShotBurst(
                "VFX_HitSparks", pos, rot, sparks, hot, accent,
                isMelee ? 6.5f : 5.0f, isPartBreak ? 16f : (isCrit ? 12f : 9f),
                0.05f, isCrit || isMelee ? 0.13f : 0.10f,
                0.10f, isPartBreak ? 0.42f : 0.28f, 0.9f,
                ParticleSystemShapeType.Cone, 0.05f, isMelee ? 42f : 30f);
            if (sp != null)
            {
                ParticleSystemRenderer r = sp.GetComponent<ParticleSystemRenderer>();
                if (r != null)
                {
                    r.renderMode = ParticleSystemRenderMode.Stretch;
                    r.velocityScale = 0.045f;
                    r.lengthScale = 2.2f;
                }
            }

            int shards = isPartBreak ? 22 : (isMelee ? 12 : (isCrit ? 9 : 5));
            SpawnOneShotBurst(
                "VFX_HitShards", pos, rot, shards, accent, hot,
                2.2f, isPartBreak ? 8.5f : 5.5f,
                isMelee ? 0.10f : 0.07f, isPartBreak ? 0.30f : 0.18f,
                0.28f, 0.55f, 1.6f,
                ParticleSystemShapeType.Cone, 0.08f, 38f);

            // White-hot core flash: a few large, very short-lived billboards right at the contact point.
            SpawnOneShotBurst(
                "VFX_HitCoreFlash", pos, rot, isPartBreak ? 5 : 3, Color.white, hot,
                0.05f, 0.2f,
                isPartBreak ? 0.9f : (isMelee || isCrit ? 0.55f : 0.38f), isPartBreak ? 1.4f : (isMelee || isCrit ? 0.85f : 0.6f),
                0.045f, 0.075f, 0f,
                ParticleSystemShapeType.Sphere, 0.02f);
        }

        public static void SpawnPartBreakExplosion(Vector3 pos, Color partColor)
        {
            Color secondary = new Color(1.0f, 0.80f, 0.24f);
            SpawnOneShotBurst(
                "VFX_PartBreakExplosion", pos, Quaternion.identity,
                46, partColor, secondary,
                3.5f, 11.0f, 0.18f, 0.52f, 0.45f, 1.05f, 0.55f,
                ParticleSystemShapeType.Sphere, 0.55f
            );
        }

        public static void SpawnBossSlamShockwave(Vector3 pos, float radius)
        {
            ParticleSystem ps = CreateConfiguredSystem("VFX_BossSlamShockwave", null, pos + Vector3.up * 0.22f);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 0.75f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.72f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(radius * 1.1f, radius * 1.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.62f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.90f, 0.18f, 1.0f),
                new Color(1.0f, 0.68f, 0.18f));
            main.gravityModifier = 0.25f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 96;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 52) });

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = 0.6f;
            sh.rotation = new Vector3(90f, 0f, 0f);

            ApplyFadeOutOverLifetime(ps, Color.white, new Color(0.85f, 0.22f, 1.0f));
            ApplyShrinkOverLifetime(ps, 1.0f, 0.08f);
            ps.Play();
            Object.Destroy(ps.gameObject, 1.3f);
        }
    }

    /// <summary>
    /// Persistent scene-safe ambient particle spawner (creates its URP particle system cleanly at runtime).
    /// </summary>
    public class AstralAmbientVFX : MonoBehaviour
    {
        public AmbientVfxType vfxType = AmbientVfxType.CosmicMotes;
        public Color primaryColor = new Color(0.14f, 0.94f, 1.0f);
        public Color secondaryColor = new Color(0.72f, 0.24f, 1.0f);
        public float areaRadius = 18f;
        public float emissionMultiplier = 1f;

        private ParticleSystem _ps;
        private float _baseRate = 12f;
        private float _baseSpeedMax = 1.2f;

        private void Start()
        {
            BuildAmbientSystem();
        }

        private void BuildAmbientSystem()
        {
            _ps = AstralVFX.CreateConfiguredSystem("AmbientPS_" + vfxType, transform, Vector3.zero);
            var main = _ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new ParticleSystem.MinMaxGradient(primaryColor, secondaryColor);

            var emission = _ps.emission;
            emission.enabled = true;

            var shape = _ps.shape;
            shape.enabled = true;

            switch (vfxType)
            {
                case AmbientVfxType.CosmicMotes:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 8.0f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 0.65f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
                    main.gravityModifier = -0.02f;
                    main.maxParticles = 65;
                    _baseRate = 10f;
                    _baseSpeedMax = 0.65f;
                    shape.shapeType = ParticleSystemShapeType.Box;
                    shape.scale = new Vector3(areaRadius * 2f, 10f, areaRadius * 2f);
                    break;

                case AmbientVfxType.JumpPadStream:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.5f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.2f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.28f);
                    main.gravityModifier = -0.15f;
                    main.maxParticles = 64;
                    _baseRate = 22f;
                    _baseSpeedMax = 4.2f;
                    shape.shapeType = ParticleSystemShapeType.Circle;
                    shape.radius = Mathf.Max(0.8f, areaRadius);
                    shape.rotation = new Vector3(-90f, 0f, 0f);
                    break;

                case AmbientVfxType.CrystalSparkles:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 3.0f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.9f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.26f);
                    main.gravityModifier = -0.06f;
                    main.maxParticles = 40;
                    _baseRate = 8f;
                    _baseSpeedMax = 0.9f;
                    shape.shapeType = ParticleSystemShapeType.Sphere;
                    shape.radius = Mathf.Max(1.0f, areaRadius);
                    break;

                case AmbientVfxType.FateTerminalAura:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.8f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 1.25f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.28f);
                    main.gravityModifier = -0.10f;
                    main.maxParticles = 64;
                    _baseRate = 16f;
                    _baseSpeedMax = 1.25f;
                    shape.shapeType = ParticleSystemShapeType.Circle;
                    shape.radius = Mathf.Max(1.1f, areaRadius);
                    shape.rotation = new Vector3(-90f, 0f, 0f);
                    break;

                case AmbientVfxType.ExtractionEmbers:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 3.2f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.8f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.34f);
                    main.gravityModifier = -0.18f;
                    main.maxParticles = 140;
                    _baseRate = 16f;
                    _baseSpeedMax = 2.8f;
                    shape.shapeType = ParticleSystemShapeType.Circle;
                    shape.radius = Mathf.Max(1.6f, areaRadius);
                    shape.rotation = new Vector3(-90f, 0f, 0f);
                    break;
            }

            emission.rateOverTime = _baseRate * Mathf.Max(0.2f, emissionMultiplier);

            var col = _ps.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(primaryColor, 0.5f),
                    new GradientColorKey(secondaryColor, 1f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.45f, 0.22f),
                    new GradientAlphaKey(0.35f, 0.72f),
                    new GradientAlphaKey(0f, 1f)
                }
            );
            col.color = g;

            _ps.Play();
        }

        public void SetIntensified(bool intensified)
        {
            if (_ps == null) return;
            var emission = _ps.emission;
            emission.rateOverTime = _baseRate * emissionMultiplier * (intensified ? 3.2f : 1.0f);
            var main = _ps.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(
                intensified ? _baseSpeedMax * 1.1f : _baseSpeedMax * 0.45f,
                intensified ? _baseSpeedMax * 2.4f : _baseSpeedMax
            );
        }
    }
}
