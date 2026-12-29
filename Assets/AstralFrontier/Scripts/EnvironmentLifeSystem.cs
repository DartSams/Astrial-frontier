using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    /// <summary>
    /// Auto-bootstrapping Living Environment manager for Astral Frontier.
    /// Watches ProceduralWorldGenerator.Instance.currentSeed and GeneratedWorld,
    /// automatically populating every generated archipelago with:
    /// - Destructible, shootable/slashable crystal clusters with AoE splash damage
    /// - Orbiting island rim debris shards
    /// - Swaying bioluminescent alien flora tufts
    /// - Rising astral spores / floating motes
    /// - Pulsing energy conduit rings on spires & bridges
    /// - Gliding Alien Sky-Manta flocks
    /// - Drifting under-island cloud wisps, shooting stars, bullet impact sparks & landing shockwaves
    /// - Procedurally synthesized looping ambient space-wind + crystalline shatter audio
    /// </summary>
    public class EnvironmentLifeSystem : MonoBehaviour
    {
        public static EnvironmentLifeSystem Instance { get; private set; }

        private int _lastSeed = int.MinValue;
        private int _lastWorldRootId = 0;
        private GameObject _livingWorldFX;
        private AstralAtmosphereFX _atmosphereFX;

        // Procedural built-in audio (100% zero missing asset references)
        private AudioSource _ambientSource;
        private AudioClip _ambientWindClip;
        private AudioClip _crystalPingClip;
        private AudioClip _crystalShatterClip;
        private AudioClip _landingThumpClip;
        private AudioClip _surfaceSparkClip;

        // Shared procedural materials
        private Material _debrisMat;
        private Material _floraCyanMat;
        private Material _floraVioletMat;
        private Material _floraGoldMat;
        
        private bool _pendingRebuild;
        private int _pendingRebuildFrames;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance != null) return;
            GameObject root = new GameObject("EnvironmentLifeRoot");
            DontDestroyOnLoad(root);
            root.AddComponent<EnvironmentLifeSystem>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            _atmosphereFX = gameObject.AddComponent<AstralAtmosphereFX>();
            BuildProceduralAudio();
            BuildSharedMaterials();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_debrisMat != null) Destroy(_debrisMat);
            if (_floraCyanMat != null) Destroy(_floraCyanMat);
            if (_floraVioletMat != null) Destroy(_floraVioletMat);
            if (_floraGoldMat != null) Destroy(_floraGoldMat);
                    }

        private void Update()
        {
            ProceduralWorldGenerator pwg = ProceduralWorldGenerator.Instance;
            GameObject worldRoot = GameObject.Find("GeneratedWorld");

            int currentSeed = pwg != null ? pwg.currentSeed : 0;
            int rootId = worldRoot != null ? worldRoot.GetInstanceID() : 0;

            bool worldChanged = (rootId != 0 && rootId != _lastWorldRootId)
                || (pwg != null && currentSeed != _lastSeed && rootId != 0);

            if (worldChanged)
            {
                _lastSeed = currentSeed;
                _lastWorldRootId = rootId;
                _pendingRebuild = true;
                _pendingRebuildFrames = 1; // Wait 1 frame so GenerateWorld finishes all children
            }

            if (_pendingRebuild)
            {
                if (_pendingRebuildFrames > 0)
                {
                    _pendingRebuildFrames--;
                }
                else
                {
                    _pendingRebuild = false;
                    RebuildLivingWorld(worldRoot, currentSeed);
                }
            }
        }

        private void RebuildLivingWorld(GameObject worldRoot, int seed)
        {
            if (_livingWorldFX != null)
            {
                Destroy(_livingWorldFX);
                _livingWorldFX = null;
            }

            _livingWorldFX = new GameObject("LivingWorldFX");
            if (worldRoot != null)
            {
                _livingWorldFX.transform.SetParent(worldRoot.transform, false);
            }

            System.Random rng = new System.Random(seed ^ 0x5A3C91);

            int crystalCount = AttachDestructibleCrystals(worldRoot);
            List<IslandInfo> islands = DiscoverPlayableIslands(worldRoot);

            Vector3 archipelagoCenter = Vector3.zero;
            float maxDistFromCenter = 55f;
            float lowestY = 0f;

            if (islands.Count > 0)
            {
                for (int i = 0; i < islands.Count; i++)
                {
                    archipelagoCenter += islands[i].center;
                    if (i == 0 || islands[i].surfaceY < lowestY)
                        lowestY = islands[i].surfaceY;
                }
                archipelagoCenter /= islands.Count;

                for (int i = 0; i < islands.Count; i++)
                {
                    float d = Vector3.Distance(archipelagoCenter, islands[i].center) + islands[i].radius;
                    if (d > maxDistFromCenter) maxDistFromCenter = d;
                }
            }

            // Populate each floating island with orbiting debris, swaying flora & rising spores
            Transform islandsFxRoot = new GameObject("IslandLifeFX").transform;
            islandsFxRoot.SetParent(_livingWorldFX.transform, false);

            for (int i = 0; i < islands.Count; i++)
            {
                PopulateIslandLife(islands[i], islandsFxRoot, rng);
            }

            // Add pulsing energy conduit rings on SpireTowers and EnergyBridges
            int conduitCount = 0; // Removed harsh emissive conduit rings to keep lighting clean and natural

            // Spawn 2-3 gliding Alien Sky-Manta flocks between & above the islands
            SpawnSkyMantaFlocks(_livingWorldFX.transform, archipelagoCenter, maxDistFromCenter, lowestY, rng);

            // Configure atmosphere (under-island clouds, comets, living sky, landing/bullet impacts)
            if (_atmosphereFX != null)
            {
                _atmosphereFX.ConfigureForWorld(_livingWorldFX.transform, archipelagoCenter, maxDistFromCenter, lowestY);
            }

            // Safety sweep after secondary environment population: relocate/remove anything solid
            // that ended up on a bridge deck, bridge apron, travel lane, or reserved clear circle.
            ProceduralWorldGenerator.SweepPropsBlockingPaths(worldRoot);
            Physics.SyncTransforms();

            Debug.Log($"[Astral Frontier] Living Environment active (Seed #{seed}): {crystalCount} destructible crystals, {islands.Count} islands enriched, {conduitCount} energy conduits, Sky-Manta flocks aloft.");
        }

        private struct IslandInfo
        {
            public Transform root;
            public Vector3 center;
            public float surfaceY;
            public float radius;
            public Color accentColor;
        }

        private int AttachDestructibleCrystals(GameObject worldRoot)
        {
            int count = 0;
            Transform searchRoot = worldRoot != null ? worldRoot.transform : null;
            Transform[] allTransforms = searchRoot != null
                ? searchRoot.GetComponentsInChildren<Transform>(true)
                : FindObjectsByType<Transform>(FindObjectsSortMode.None);

            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform tr = allTransforms[i];
                if (tr == null) continue;
                if (tr.name.IndexOf("CrystalCluster", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (IsInsideVista(tr)) continue;

                // Never keep a solid crystal cluster sitting on a bridge, bridge apron, or walkway.
                if (ProceduralWorldGenerator.ClearanceRegistryReady && CrystalBlocksPath(tr))
                {
                    tr.gameObject.SetActive(false);
                    Destroy(tr.gameObject);
                    continue;
                }

                DestructibleCrystalProp prop = tr.GetComponent<DestructibleCrystalProp>();
                if (prop == null)
                {
                    prop = tr.gameObject.AddComponent<DestructibleCrystalProp>();
                }
                prop.InitializeIfNeeded();
                count++;
            }
            return count;
        }

        private static bool CrystalBlocksPath(Transform tr)
        {
            Bounds b = new Bounds(tr.position, Vector3.zero);
            bool has = false;
            Collider[] cols = tr.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] == null || cols[i].isTrigger) continue;
                if (!has) { b = cols[i].bounds; has = true; }
                else b.Encapsulate(cols[i].bounds);
            }
            if (!has)
            {
                Renderer[] rends = tr.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rends.Length; i++)
                {
                    if (rends[i] == null) continue;
                    if (!has) { b = rends[i].bounds; has = true; }
                    else b.Encapsulate(rends[i].bounds);
                }
            }
            float radius = has ? Mathf.Max(b.extents.x, b.extents.z) : 1.5f;
            Vector3 c = has ? new Vector3(b.center.x, tr.position.y, b.center.z) : tr.position;
            return ProceduralWorldGenerator.IsOnClearCorridor(c, radius);
        }

        private List<IslandInfo> DiscoverPlayableIslands(GameObject worldRoot)
        {
            List<IslandInfo> result = new List<IslandInfo>();
            if (worldRoot == null) return result;

            Transform islandsContainer = worldRoot.transform.Find("Islands");
            if (islandsContainer != null)
            {
                for (int i = 0; i < islandsContainer.childCount; i++)
                {
                    Transform isl = islandsContainer.GetChild(i);
                    if (isl == null) continue;

                    IslandInfo info = MeasureIsland(isl, i);
                    result.Add(info);
                }
                return result;
            }

            // Fallback scan if scene wasn't built via GeneratedWorld/Islands
            Transform[] all = worldRoot.GetComponentsInChildren<Transform>(true);
            int idx = 0;
            for (int i = 0; i < all.Length; i++)
            {
                Transform tr = all[i];
                if (tr == null || IsInsideVista(tr)) continue;
                if (tr.name.IndexOf("FloatingIsland", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    tr.name.Equals("IslandMesh", System.StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(MeasureIsland(tr, idx++));
                }
            }
            return result;
        }

        private IslandInfo MeasureIsland(Transform isl, int index)
        {
            Transform meshTr = isl.Find("IslandMesh");
            Transform target = meshTr != null ? meshTr : isl;

            Vector3 center = target.position;
            float radius = 18f;
            float surfaceY = target.position.y;

            Renderer[] rends = target.GetComponentsInChildren<Renderer>(false);
            if (rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int r = 1; r < rends.Length; r++)
                {
                    if (rends[r] != null) b.Encapsulate(rends[r].bounds);
                }
                center = new Vector3(b.center.x, target.position.y, b.center.z);
                radius = Mathf.Clamp(Mathf.Max(b.extents.x, b.extents.z) * 0.92f, 10f, 34f);
                surfaceY = target.position.y;
            }
            else if (meshTr != null)
            {
                radius = Mathf.Clamp(meshTr.localScale.x * 20.5f, 10f, 34f);
            }

            Color[] biomePalette =
            {
                new Color(0.24f, 0.92f, 1.0f, 1f),
                new Color(0.68f, 0.42f, 1.0f, 1f),
                new Color(1.0f, 0.78f, 0.34f, 1f),
                new Color(0.32f, 1.0f, 0.82f, 1f)
            };

            return new IslandInfo
            {
                root = isl,
                center = center,
                surfaceY = surfaceY,
                radius = radius,
                accentColor = biomePalette[index % biomePalette.Length]
            };
        }

        private void PopulateIslandLife(IslandInfo isl, Transform parent, System.Random rng)
        {
            GameObject islandFx = new GameObject($"FX_{isl.root.name}");
            islandFx.transform.SetParent(parent, false);
            islandFx.transform.position = new Vector3(isl.center.x, isl.surfaceY, isl.center.z);

            // 1. Orbiting Rim Debris (4-6 basalt shards gently orbiting just outside the island rim)
            int debrisCount = rng.Next(4, 7);
            OrbitingDebrisRing debrisRing = islandFx.AddComponent<OrbitingDebrisRing>();
            debrisRing.Build(isl.radius, debrisCount, _debrisMat, rng);

            // 2. Glowing Swaying Astral Flora / Crystal Tufts around the island rim
            int floraClusters = rng.Next(6, 10);
            Material floraMat = (rng.Next(3)) switch
            {
                0 => _floraCyanMat,
                1 => _floraVioletMat,
                _ => _floraGoldMat
            };
            SwayingFloraCluster flora = islandFx.AddComponent<SwayingFloraCluster>();
            flora.Build(isl.radius, floraClusters, floraMat, rng);

            // 3. Rising Astral Spores / Floating Motes
            ParticleSystem spores = AstralVFX.CreateConfiguredSystem("RisingAstralSpores", islandFx.transform, new Vector3(0f, 0.5f, 0f));
            var main = spores.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 8.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 0.95f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.24f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(isl.accentColor.r, isl.accentColor.g, isl.accentColor.b, 0.72f),
                new Color(1f, 1f, 1f, 0.45f));
            main.maxParticles = 36;

            var emission = spores.emission;
            emission.enabled = true;
            emission.rateOverTime = 4.5f;

            var shape = spores.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = isl.radius * 0.92f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var vel = spores.velocityOverLifetime;
            vel.enabled = true;
            vel.y = new ParticleSystem.MinMaxCurve(0.45f, 1.15f);
            vel.x = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);

            var col = spores.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] {
                    new GradientColorKey(isl.accentColor, 0f),
                    new GradientColorKey(Color.white, 0.5f),
                    new GradientColorKey(isl.accentColor, 1f)
                },
                new[] {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.75f, 0.22f),
                    new GradientAlphaKey(0.55f, 0.78f),
                    new GradientAlphaKey(0f, 1f)
                });
            col.color = new ParticleSystem.MinMaxGradient(g);

            spores.Play();
        }

        private void SpawnSkyMantaFlocks(Transform parent, Vector3 center, float worldRadius, float lowestY, System.Random rng)
        {
            Transform flockContainer = new GameObject("SkyMantaFlocks").transform;
            flockContainer.SetParent(parent, false);

            int flockCount = 3;
            Color[] flockColors =
            {
                new Color(0.22f, 0.94f, 1.0f, 1f),
                new Color(0.72f, 0.42f, 1.0f, 1f),
                new Color(0.32f, 1.0f, 0.78f, 1f)
            };

            for (int i = 0; i < flockCount; i++)
            {
                GameObject flockGo = new GameObject($"SkyMantaFlock_{i + 1}");
                flockGo.transform.SetParent(flockContainer, false);

                SkyMantaFlock flock = flockGo.AddComponent<SkyMantaFlock>();
                float rx = Mathf.Clamp(worldRadius * (0.62f + i * 0.22f), 32f, 115f);
                float rz = Mathf.Clamp(worldRadius * (0.52f + i * 0.18f), 28f, 95f);
                float altitude = lowestY + 18f + i * 11.5f;
                float speed = (i % 2 == 0 ? 1f : -1f) * (0.11f + (float)rng.NextDouble() * 0.05f);
                float fig8 = i == 1 ? 0.68f : 0.32f;
                int size = rng.Next(3, 6);
                float phase = (float)(rng.NextDouble() * Mathf.PI * 2.0);

                flock.InitializeFlock(
                    center + new Vector3((i - 1) * 14f, 0f, (1 - i) * 10f),
                    rx, rz, altitude, speed, fig8, size, flockColors[i % flockColors.Length], phase);
            }
        }

        private static bool IsInsideVista(Transform tr)
        {
            Transform cur = tr;
            while (cur != null)
            {
                if (cur.name.IndexOf("Vista", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
                cur = cur.parent;
            }
            return false;
        }

        private void BuildSharedMaterials()
        {
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Sprites/Default");

            _debrisMat = new Material(litShader);
            _debrisMat.name = "OrbitingDebrisBasaltMat";
            SetColorProp(_debrisMat, new Color(0.18f, 0.21f, 0.27f, 1f));
            if (_debrisMat.HasProperty("_Metallic")) _debrisMat.SetFloat("_Metallic", 0.25f);
            if (_debrisMat.HasProperty("_Smoothness")) _debrisMat.SetFloat("_Smoothness", 0.42f);

            _floraCyanMat = CreateEmissiveFloraMaterial(litShader, "AstralFloraCyan", new Color(0.18f, 0.85f, 0.95f, 1f));
            _floraVioletMat = CreateEmissiveFloraMaterial(litShader, "AstralFloraViolet", new Color(0.68f, 0.38f, 1.0f, 1f));
            _floraGoldMat = CreateEmissiveFloraMaterial(litShader, "AstralFloraGold", new Color(1.0f, 0.78f, 0.30f, 1f));

                    }

        private static Material CreateEmissiveFloraMaterial(Shader shader, string matName, Color color)
        {
            Material m = new Material(shader);
            m.name = matName;
            SetColorProp(m, color * 0.75f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.75f);
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", color * 0.42f);
            return m;
        }

        private static void SetColorProp(Material m, Color c)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        // ==================== PROCEDURAL AUDIO SYNTHESIS ====================

        private void BuildProceduralAudio()
        {
            _ambientWindClip = CreateAmbientWindClip();
            _crystalPingClip = CreateCrystalPingClip();
            _crystalShatterClip = CreateCrystalShatterClip();
            _landingThumpClip = CreateLandingThumpClip();
            _surfaceSparkClip = CreateSurfaceSparkClip();

            _ambientSource = gameObject.AddComponent<AudioSource>();
            _ambientSource.clip = _ambientWindClip;
            _ambientSource.loop = true;
            _ambientSource.playOnAwake = false;
            _ambientSource.spatialBlend = 0f;
            _ambientSource.volume = 0.16f;
            _ambientSource.Play();
        }

        private static float GetSfxScale()
        {
            return AudioManager.Instance != null ? AudioManager.Instance.sfxVolume : 0.85f;
        }

        public static void PlayCrystalPing(Vector3 worldPos)
        {
            if (Instance == null || Instance._crystalPingClip == null) return;
            AudioSource.PlayClipAtPoint(Instance._crystalPingClip, worldPos, 0.55f * GetSfxScale());
        }

        public static void PlayCrystalShatter(Vector3 worldPos)
        {
            if (Instance == null || Instance._crystalShatterClip == null) return;
            AudioSource.PlayClipAtPoint(Instance._crystalShatterClip, worldPos, 0.88f * GetSfxScale());
        }

        public static void PlayLandingThump(Vector3 worldPos, float intensity)
        {
            if (Instance == null || Instance._landingThumpClip == null) return;
            AudioSource.PlayClipAtPoint(Instance._landingThumpClip, worldPos, Mathf.Lerp(0.28f, 0.72f, intensity) * GetSfxScale());
        }

        public static void PlaySurfaceSpark(Vector3 worldPos)
        {
            if (Instance == null || Instance._surfaceSparkClip == null) return;
            AudioSource.PlayClipAtPoint(Instance._surfaceSparkClip, worldPos, 0.34f * GetSfxScale());
        }

        private static AudioClip CreateAmbientWindClip()
        {
            const int sampleRate = 22050;
            const float duration = 8.0f;
            int samples = Mathf.RoundToInt(sampleRate * duration);
            float[] data = new float[samples];

            System.Random rng = new System.Random(133742);
            float lp1 = 0f;
            float lp2 = 0f;

            // Phase-locked frequencies (integer cycles over 8s) for 100% seamless loop
            float baseF1 = 55.0f;    // A1 deep cosmic hum
            float baseF2 = 82.5f;    // E2 fifth resonance
            float baseF3 = 165.0f;   // E3 airy harmonic
            float shimmerF = 330.0f; // E4 distant crystalline shimmer

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sampleRate;
                float norm = i / (float)samples;

                // Soft brown/pink space wind via 2-pole low-pass filtered noise
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp1 += 0.035f * (white - lp1);
                lp2 += 0.025f * (lp1 - lp2);

                float windBreath = 0.65f + 0.35f * Mathf.Sin(norm * Mathf.PI * 2f * 1f);
                float wind = lp2 * 2.6f * windBreath;

                // Gentle distant alien harmonic resonance
                float droneEnv = 0.6f + 0.4f * Mathf.Sin(norm * Mathf.PI * 2f * 2f + 0.7f);
                float drone = (
                    Mathf.Sin(t * baseF1 * Mathf.PI * 2f) * 0.14f +
                    Mathf.Sin(t * baseF2 * Mathf.PI * 2f) * 0.09f +
                    Mathf.Sin(t * baseF3 * Mathf.PI * 2f) * 0.04f +
                    Mathf.Sin(t * shimmerF * Mathf.PI * 2f) * 0.018f * (0.5f + 0.5f * Mathf.Sin(norm * Mathf.PI * 2f * 3f))
                ) * droneEnv;

                data[i] = Mathf.Clamp(wind + drone, -0.9f, 0.9f);
            }

            // Crossfade last 0.15s into first 0.15s for guaranteed zero-click loop
            int fadeSamples = Mathf.RoundToInt(sampleRate * 0.15f);
            for (int i = 0; i < fadeSamples; i++)
            {
                float f = i / (float)fadeSamples;
                int tailIdx = samples - fadeSamples + i;
                data[i] = Mathf.Lerp(data[tailIdx], data[i], f);
            }

            AudioClip clip = AudioClip.Create("sfx_ambient_wind_proc", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateCrystalPingClip()
        {
            const int sampleRate = 22050;
            const float duration = 0.28f;
            int samples = Mathf.RoundToInt(sampleRate * duration);
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sampleRate;
                float env = Mathf.Exp(-t * 14f);
                float s = Mathf.Sin(t * 1380f * Mathf.PI * 2f) * 0.45f
                        + Mathf.Sin(t * 2210f * Mathf.PI * 2f) * 0.30f
                        + Mathf.Sin(t * 3490f * Mathf.PI * 2f) * 0.18f;
                data[i] = Mathf.Clamp(s * env, -0.95f, 0.95f);
            }

            AudioClip clip = AudioClip.Create("sfx_crystal_ping_proc", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateCrystalShatterClip()
        {
            const int sampleRate = 22050;
            const float duration = 0.78f;
            int samples = Mathf.RoundToInt(sampleRate * duration);
            float[] data = new float[samples];
            System.Random rng = new System.Random(908172);

            // Pre-generate 9 cascading crystal tinkle chimes
            float[] chimeStart = new float[9];
            float[] chimeFreq = new float[9];
            for (int c = 0; c < 9; c++)
            {
                chimeStart[c] = 0.03f + c * 0.055f + (float)rng.NextDouble() * 0.025f;
                chimeFreq[c] = 1500f + (float)rng.NextDouble() * 2600f;
            }

            float prevWhite = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sampleRate;

                // Initial energy pop + sub punch
                float popFreq = Mathf.Lerp(170f, 44f, Mathf.Clamp01(t / 0.16f));
                float pop = Mathf.Sin(t * popFreq * Mathf.PI * 2f) * Mathf.Exp(-t * 11f) * 0.65f;

                // High-passed shatter burst noise
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hp = white - prevWhite * 0.85f;
                prevWhite = white;
                float burst = hp * Mathf.Exp(-t * 8.5f) * 0.42f;

                // Cascading crystal shards
                float shards = 0f;
                for (int c = 0; c < 9; c++)
                {
                    float ct = t - chimeStart[c];
                    if (ct > 0f && ct < 0.25f)
                    {
                        shards += Mathf.Sin(ct * chimeFreq[c] * Mathf.PI * 2f) * Mathf.Exp(-ct * 18f) * 0.14f;
                    }
                }

                data[i] = Mathf.Clamp(pop + burst + shards, -0.95f, 0.95f);
            }

            AudioClip clip = AudioClip.Create("sfx_crystal_shatter_proc", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateLandingThumpClip()
        {
            const int sampleRate = 22050;
            const float duration = 0.24f;
            int samples = Mathf.RoundToInt(sampleRate * duration);
            float[] data = new float[samples];
            System.Random rng = new System.Random(445566);

            float lp = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sampleRate;
                float freq = Mathf.Lerp(118f, 42f, Mathf.Clamp01(t / 0.14f));
                float thud = Mathf.Sin(t * freq * Mathf.PI * 2f) * Mathf.Exp(-t * 16f) * 0.75f;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.15f * (white - lp);
                float dust = lp * Mathf.Exp(-t * 18f) * 0.35f;
                data[i] = Mathf.Clamp(thud + dust, -0.95f, 0.95f);
            }

            AudioClip clip = AudioClip.Create("sfx_landing_thump_proc", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateSurfaceSparkClip()
        {
            const int sampleRate = 22050;
            const float duration = 0.13f;
            int samples = Mathf.RoundToInt(sampleRate * duration);
            float[] data = new float[samples];
            System.Random rng = new System.Random(778899);

            float prev = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hp = white - prev * 0.75f;
                prev = white;
                float sizzle = hp * Mathf.Exp(-t * 28f) * 0.45f;
                float ping = Mathf.Sin(t * 1850f * Mathf.PI * 2f) * Mathf.Exp(-t * 36f) * 0.25f;
                data[i] = Mathf.Clamp(sizzle + ping, -0.95f, 0.95f);
            }

            AudioClip clip = AudioClip.Create("sfx_surface_spark_proc", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }

    /// <summary>
    /// Animates 4-6 basalt debris shards gently orbiting and bobbing outside an island's rim.
    /// </summary>
    public class OrbitingDebrisRing : MonoBehaviour
    {
        private struct Rock
        {
            public Transform tr;
            public float angle;
            public float orbitSpeed;
            public float radius;
            public float baseY;
            public float bobAmp;
            public float bobFreq;
            public float phase;
            public Vector3 tumble;
        }

        private Rock[] _rocks;

        public void Build(float islandRadius, int count, Material basaltMat, System.Random rng)
        {
            _rocks = new Rock[count];
            for (int i = 0; i < count; i++)
            {
                GameObject rockGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rockGo.name = $"RimDebris_{i + 1}";
                Collider col = rockGo.GetComponent<Collider>();
                if (col != null) Destroy(col);

                rockGo.transform.SetParent(transform, false);
                rockGo.transform.localScale = new Vector3(
                    0.55f + (float)rng.NextDouble() * 0.95f,
                    0.40f + (float)rng.NextDouble() * 0.70f,
                    0.50f + (float)rng.NextDouble() * 0.85f);
                rockGo.transform.localRotation = Quaternion.Euler(
                    (float)rng.NextDouble() * 360f,
                    (float)rng.NextDouble() * 360f,
                    (float)rng.NextDouble() * 360f);

                Renderer r = rockGo.GetComponent<Renderer>();
                if (r != null)
                {
                    r.sharedMaterial = basaltMat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }

                float ang = (i / (float)count) * Mathf.PI * 2f + (float)rng.NextDouble() * 0.7f;
                float rad = islandRadius + 1.8f + (float)rng.NextDouble() * 3.8f;
                float y = -3.4f + (float)rng.NextDouble() * 5.2f;

                _rocks[i] = new Rock
                {
                    tr = rockGo.transform,
                    angle = ang,
                    orbitSpeed = (rng.Next(2) == 0 ? 1f : -1f) * (0.08f + (float)rng.NextDouble() * 0.11f),
                    radius = rad,
                    baseY = y,
                    bobAmp = 0.35f + (float)rng.NextDouble() * 0.55f,
                    bobFreq = 0.55f + (float)rng.NextDouble() * 0.65f,
                    phase = (float)(rng.NextDouble() * Mathf.PI * 2.0),
                    tumble = new Vector3(
                        -12f + (float)rng.NextDouble() * 24f,
                        -14f + (float)rng.NextDouble() * 28f,
                        -12f + (float)rng.NextDouble() * 24f)
                };
            }
        }

        private void Update()
        {
            if (_rocks == null) return;
            float dt = Time.deltaTime;
            float t = Time.time;

            for (int i = 0; i < _rocks.Length; i++)
            {
                if (_rocks[i].tr == null) continue;
                _rocks[i].angle += _rocks[i].orbitSpeed * dt;
                float x = Mathf.Cos(_rocks[i].angle) * _rocks[i].radius;
                float z = Mathf.Sin(_rocks[i].angle) * _rocks[i].radius;
                float y = _rocks[i].baseY + Mathf.Sin(t * _rocks[i].bobFreq + _rocks[i].phase) * _rocks[i].bobAmp;
                _rocks[i].tr.localPosition = new Vector3(x, y, z);
                _rocks[i].tr.Rotate(_rocks[i].tumble * dt, Space.Self);
            }
        }
    }

    /// <summary>
    /// Stylized luminescent alien reeds / crystal flora tufts around island edges swaying in the breeze.
    /// </summary>
    public class SwayingFloraCluster : MonoBehaviour
    {
        private struct Reed
        {
            public Transform pivot;
            public Quaternion baseRot;
            public float phase;
            public float speed;
            public float amp;
        }

        private readonly List<Reed> _reeds = new List<Reed>();

        public void Build(float islandRadius, int clusterCount, Material floraMat, System.Random rng)
        {
            for (int c = 0; c < clusterCount; c++)
            {
                float ang = (c / (float)clusterCount) * Mathf.PI * 2f + (float)rng.NextDouble() * 0.45f;
                float rad = islandRadius * (0.76f + (float)rng.NextDouble() * 0.16f);
                Vector3 clusterPos = new Vector3(Mathf.Cos(ang) * rad, 0.02f, Mathf.Sin(ang) * rad);

                // Keep decorative flora tufts out of bridge entrances / landing pads (visual clutter on paths).
                Vector3 floraWorld = transform.position + clusterPos;
                if (ProceduralWorldGenerator.IsOnClearCorridor(floraWorld, 1.2f))
                {
                    bool found = false;
                    for (int k = 1; k <= 6 && !found; k++)
                    {
                        float tryAng = ang + k * 0.22f * ((k % 2 == 0) ? 1f : -1f);
                        Vector3 tryPos = new Vector3(Mathf.Cos(tryAng) * rad, 0.02f, Mathf.Sin(tryAng) * rad);
                        if (!ProceduralWorldGenerator.IsOnClearCorridor(transform.position + tryPos, 1.2f))
                        {
                            clusterPos = tryPos;
                            found = true;
                        }
                    }
                    if (!found) continue;
                }

                int reedCount = rng.Next(3, 6);
                for (int r = 0; r < reedCount; r++)
                {
                    GameObject pivotGo = new GameObject($"FloraReed_{c}_{r}");
                    pivotGo.transform.SetParent(transform, false);
                    pivotGo.transform.localPosition = clusterPos + new Vector3(
                        (-0.45f + (float)rng.NextDouble() * 0.9f),
                        0f,
                        (-0.45f + (float)rng.NextDouble() * 0.9f));

                    Quaternion baseRot = Quaternion.Euler(
                        -12f + (float)rng.NextDouble() * 24f,
                        (float)rng.NextDouble() * 360f,
                        -12f + (float)rng.NextDouble() * 24f);
                    pivotGo.transform.localRotation = baseRot;

                    GameObject blade = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    Collider col = blade.GetComponent<Collider>();
                    if (col != null) Destroy(col);

                    float height = 0.55f + (float)rng.NextDouble() * 0.85f;
                    float width = 0.055f + (float)rng.NextDouble() * 0.045f;
                    blade.transform.SetParent(pivotGo.transform, false);
                    blade.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
                    blade.transform.localScale = new Vector3(width, height * 0.5f, width);

                    Renderer rend = blade.GetComponent<Renderer>();
                    if (rend != null)
                    {
                        rend.sharedMaterial = floraMat;
                        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        rend.receiveShadows = false;
                    }

                    _reeds.Add(new Reed
                    {
                        pivot = pivotGo.transform,
                        baseRot = baseRot,
                        phase = (float)(rng.NextDouble() * Mathf.PI * 2.0),
                        speed = 1.4f + (float)rng.NextDouble() * 0.9f,
                        amp = 6.5f + (float)rng.NextDouble() * 5.5f
                    });
                }
            }
        }

        private void Update()
        {
            float t = Time.time;
            for (int i = 0; i < _reeds.Count; i++)
            {
                Reed reed = _reeds[i];
                if (reed.pivot == null) continue;
                float swayX = Mathf.Sin(t * reed.speed + reed.phase) * reed.amp;
                float swayZ = Mathf.Cos(t * reed.speed * 0.78f + reed.phase) * (reed.amp * 0.65f);
                reed.pivot.localRotation = reed.baseRot * Quaternion.Euler(swayX, 0f, swayZ);
            }
        }
    }

}
