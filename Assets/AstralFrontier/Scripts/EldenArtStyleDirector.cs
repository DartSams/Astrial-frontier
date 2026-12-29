using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace AstralFrontier
{
    /// <summary>
    /// Self-bootstrapping Destiny Cosmodrome / EDZ Golden-Hour Daylight Art Style Director.
    /// Configures bright, clear sunlit golden-hour directional lighting, soft sky-blue fill,
    /// bright trilight hemisphere ambient, clear sunlit skybox, hazy sky-mist horizon fog,
    /// warm landmark point lights (Start Pad, Extraction Pad, Boss Arena),
    /// clean URP daylight color grading, and luminance-preserving world material tuning.
    /// </summary>
    public class EldenArtStyleDirector : MonoBehaviour
    {
        public static EldenArtStyleDirector Instance { get; private set; }

        // Bright Sunlit Destiny Cosmodrome / EDZ Golden-Hour Daylight Palette
        private static readonly Color DaylightSunColor = new Color(1.0f, 0.95f, 0.86f, 1f);        // #FFF3DB
        private static readonly Color SkyFillColor = new Color(0.722f, 0.831f, 0.949f, 1f);        // #B8D4F2
        private static readonly Color AmbientSkyColor = new Color(0.60f, 0.72f, 0.86f, 1f);        // Bright sky dome bounce
        private static readonly Color AmbientEquatorColor = new Color(0.76f, 0.70f, 0.60f, 1f);    // Warm sunlit golden bounce
        private static readonly Color AmbientGroundColor = new Color(0.36f, 0.34f, 0.30f, 1f);     // Readable warm ground fill
        private static readonly Color AtmosphericFogColor = new Color(0.64f, 0.68f, 0.72f, 1f);    // Bright hazy Destiny sky-mist
        private static readonly Color DaylightShadowTint = new Color(0.38f, 0.40f, 0.44f, 1f);     // Readable sunlit shadow tint
        private static readonly Color SunlitRimColor = new Color(1.0f, 0.92f, 0.76f, 1f);          // Warm golden-hour rim
        private static readonly Color LandmarkAmberColor = new Color(1.0f, 0.80f, 0.50f, 1f);      // #FFCC80

        private static readonly Quaternion DaylightSunRotation = Quaternion.Euler(44f, 38f, 0f);
        private static readonly Quaternion SkyFillRotation = Quaternion.Euler(-30f, 215f, 0f);

        private Light _fillLight;
        private ParticleSystem _graceMotes;
        private Transform _graceMotesTransform;
        private Texture2D _moteTexture;
        private Material _moteMaterial;
        private Material _runtimeSkyboxMat;

        private readonly List<GameObject> _landmarkLights = new List<GameObject>(4);
        private readonly HashSet<int> _gradedMaterialIds = new HashSet<int>();
        private int _lastGradedSeed = int.MinValue;
        private float _nextSeedCheckTime;
        private float _pendingInitialGradeTime = -1f;
        private bool _pendingInitialGrade;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance != null) return;

            GameObject go = new GameObject("EldenArtStyleDirector");
            Instance = go.AddComponent<EldenArtStyleDirector>();
            DontDestroyOnLoad(go);
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Start()
        {
            ApplyFullArtStylePass();
            ScheduleDelayedWorldGrade(0.45f);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;

            ClearLandmarkLights();
            if (_moteTexture != null) Destroy(_moteTexture);
            if (_moteMaterial != null) Destroy(_moteMaterial);
            if (_runtimeSkyboxMat != null) Destroy(_runtimeSkyboxMat);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _gradedMaterialIds.Clear();
            _lastGradedSeed = int.MinValue;
            ClearLandmarkLights();
            ApplyFullArtStylePass();
            ScheduleDelayedWorldGrade(0.45f);
        }

        private void ScheduleDelayedWorldGrade(float delay)
        {
            _pendingInitialGrade = true;
            _pendingInitialGradeTime = Time.unscaledTime + delay;
        }

        private void LateUpdate()
        {
            // Keep sunlit dust motes drifting softly around the active camera (zero allocations)
            if (_graceMotesTransform != null)
            {
                Camera cam = Camera.main;
                if (cam != null)
                {
                    Vector3 targetPos = cam.transform.position + Vector3.up * 2.5f;
                    _graceMotesTransform.position = targetPos;
                }
            }

            float now = Time.unscaledTime;

            // Delayed initial pass after ProceduralWorldGenerator finishes Start()
            if (_pendingInitialGrade && now >= _pendingInitialGradeTime)
            {
                _pendingInitialGrade = false;
                ApplyGoldenHourLighting();
                ApplySafePostProcessGrading();
                GradeWorldMaterials();
                EnsureLandmarkLights();
                RecordCurrentSeed();
            }

            // Lightweight O(1) seed-change watcher (runs once every 1.0s, zero per-frame grading cost)
            if (now >= _nextSeedCheckTime)
            {
                _nextSeedCheckTime = now + 1.0f;
                ProceduralWorldGenerator pwg = ProceduralWorldGenerator.Instance;
                if (pwg != null && pwg.currentSeed != _lastGradedSeed)
                {
                    _lastGradedSeed = pwg.currentSeed;
                    _gradedMaterialIds.Clear();
                    ApplyGoldenHourLighting();
                    ApplySafePostProcessGrading();
                    GradeWorldMaterials();
                    EnsureLandmarkLights();
                }
            }
        }

        private void RecordCurrentSeed()
        {
            ProceduralWorldGenerator pwg = ProceduralWorldGenerator.Instance;
            if (pwg != null) _lastGradedSeed = pwg.currentSeed;
        }

        public void ApplyFullArtStylePass()
        {
            ApplyGoldenHourLighting();
            ApplyEldenSkybox();
            ApplyAtmosphericFog();
            ApplySafePostProcessGrading();
            EnsureGoldenGraceMotes();
        }

        // ---------------------------------------------------------------------
        // 1. Bright Destiny Golden-Hour Daylight & Trilight Ambient
        // ---------------------------------------------------------------------
        private void ApplyGoldenHourLighting()
        {
            Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            Light keyLight = null;
            Light existingFill = null;

            for (int i = 0; i < lights.Length; i++)
            {
                Light l = lights[i];
                if (l == null || l.type != LightType.Directional) continue;

                if (l == _fillLight || l.gameObject.name == "EldenTwilightFill" || l.gameObject.name == "DestinySkyFill")
                {
                    existingFill = l;
                    continue;
                }

                if (keyLight == null)
                {
                    keyLight = l;
                }
                else if (existingFill == null)
                {
                    existingFill = l;
                }
            }

            if (keyLight == null)
            {
                GameObject sunGo = new GameObject("DestinyGoldenHourSun");
                keyLight = sunGo.AddComponent<Light>();
                keyLight.type = LightType.Directional;
            }

            keyLight.color = DaylightSunColor;
            keyLight.intensity = 2.6f;
            keyLight.transform.rotation = DaylightSunRotation;
            keyLight.shadows = LightShadows.Soft;
            keyLight.shadowStrength = 0.62f;
            keyLight.shadowBias = 0.04f;
            keyLight.shadowNormalBias = 0.35f;
            RenderSettings.sun = keyLight;

            if (existingFill == null)
            {
                GameObject fillGo = new GameObject("DestinySkyFill");
                fillGo.transform.SetParent(transform, false);
                existingFill = fillGo.AddComponent<Light>();
                existingFill.type = LightType.Directional;
            }

            _fillLight = existingFill;
            _fillLight.color = SkyFillColor;
            _fillLight.intensity = 0.85f;
            _fillLight.shadows = LightShadows.None;
            _fillLight.transform.rotation = SkyFillRotation;

            // Bright Destiny Trilight Ambient (Sky Blue / Warm Sunlit Equator / Readable Warm Ground)
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = AmbientSkyColor;
            RenderSettings.ambientEquatorColor = AmbientEquatorColor;
            RenderSettings.ambientGroundColor = AmbientGroundColor;
            RenderSettings.ambientIntensity = 1.15f;
            RenderSettings.reflectionIntensity = 0.65f;
        }

        // ---------------------------------------------------------------------
        // 2. Warm Landmark Point Lights (Start Pad, Extraction Pad, Boss Arena)
        // ---------------------------------------------------------------------
        private void ClearLandmarkLights()
        {
            for (int i = 0; i < _landmarkLights.Count; i++)
            {
                if (_landmarkLights[i] != null) Destroy(_landmarkLights[i]);
            }
            _landmarkLights.Clear();
        }

        private void EnsureLandmarkLights()
        {
            ClearLandmarkLights();

            GameObject startPad = GameObject.Find("Outpost_DropPodLandingPad");
            if (startPad != null)
            {
                SpawnLandmarkLight("LandmarkLight_StartPad", startPad.transform.position + Vector3.up * 4.5f);
            }

            GameObject extractPad = GameObject.Find("Extraction_DropshipLandingPad");
            if (extractPad == null)
            {
                ExtractionBeacon beacon = FindFirstObjectByType<ExtractionBeacon>();
                if (beacon != null) extractPad = beacon.gameObject;
            }
            if (extractPad != null)
            {
                SpawnLandmarkLight("LandmarkLight_ExtractionPad", extractPad.transform.position + Vector3.up * 4.5f);
            }

            Vector3? bossPos = null;
            CrystalBeastBoss boss = FindFirstObjectByType<CrystalBeastBoss>();
            if (boss != null)
            {
                bossPos = boss.transform.position + Vector3.up * 5.0f;
            }
            else
            {
                GameObject spire = GameObject.Find("BossArenaSpire_1");
                if (spire != null) bossPos = spire.transform.position + Vector3.up * 4.5f;
            }
            if (bossPos.HasValue)
            {
                SpawnLandmarkLight("LandmarkLight_BossArena", bossPos.Value);
            }
        }

        private void SpawnLandmarkLight(string lightName, Vector3 worldPos)
        {
            GameObject go = new GameObject(lightName);
            go.transform.position = worldPos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = LandmarkAmberColor;
            l.intensity = 3.5f;
            l.range = 18f;
            l.shadows = LightShadows.None;
            _landmarkLights.Add(go);
        }

        // ---------------------------------------------------------------------
        // 3. Clear Sunlit Destiny Cosmodrome / EDZ Golden-Hour Skybox
        // ---------------------------------------------------------------------
        private void ApplyEldenSkybox()
        {
            Shader skyShader = Shader.Find("AstralFrontier/AstralSkybox");
            if (skyShader == null) return;

            Material skyMat = RenderSettings.skybox;
            if (skyMat == null || skyMat.shader != skyShader)
            {
                if (_runtimeSkyboxMat == null || _runtimeSkyboxMat.shader != skyShader)
                {
                    if (_runtimeSkyboxMat != null) Destroy(_runtimeSkyboxMat);
                    _runtimeSkyboxMat = new Material(skyShader) { name = "DestinyDaylightSkybox_Runtime" };
                }
                skyMat = _runtimeSkyboxMat;
                RenderSettings.skybox = skyMat;
            }

            // Apply bright Destiny Cosmodrome / EDZ golden-hour sky palette
            if (skyMat.HasProperty("_ZenithColor")) skyMat.SetColor("_ZenithColor", new Color(0.231f, 0.357f, 0.510f, 1f));   // #3B5B82
            if (skyMat.HasProperty("_MidColor")) skyMat.SetColor("_MidColor", new Color(0.408f, 0.537f, 0.659f, 1f));         // #6889A8
            if (skyMat.HasProperty("_HorizonColor")) skyMat.SetColor("_HorizonColor", new Color(0.851f, 0.773f, 0.639f, 1f)); // #D9C5A3
            if (skyMat.HasProperty("_NebulaColorA")) skyMat.SetColor("_NebulaColorA", new Color(0.945f, 0.906f, 0.827f, 1f)); // Sunlit cream cloud
            if (skyMat.HasProperty("_NebulaColorB")) skyMat.SetColor("_NebulaColorB", new Color(1.0f, 0.918f, 0.745f, 1f));   // Sunlit gold cloud rim
            if (skyMat.HasProperty("_SunColor")) skyMat.SetColor("_SunColor", new Color(1.0f, 0.933f, 0.796f, 1f));           // Warm golden scatter
            if (skyMat.HasProperty("_StarDensity")) skyMat.SetFloat("_StarDensity", 0.0f);
            if (skyMat.HasProperty("_NebulaIntensity")) skyMat.SetFloat("_NebulaIntensity", 0.85f);

            if (skyMat.HasProperty("_SunDir"))
            {
                Vector3 toSun = -(DaylightSunRotation * Vector3.forward);
                skyMat.SetVector("_SunDir", new Vector4(toSun.x, toSun.y, toSun.z, 0f));
            }
        }

        // ---------------------------------------------------------------------
        // 4. Bright Destiny Sky-Mist Fog & Clean Daylight URP Volume Grading
        // ---------------------------------------------------------------------
        private void ApplyAtmosphericFog()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = AtmosphericFogColor;

            if (RenderSettings.fogEndDistance < 10f)
            {
                RenderSettings.fogStartDistance = 68f;
                RenderSettings.fogEndDistance = 128f;
            }
        }

        /// <summary>
        /// Safely tunes any active URP Volume's ColorAdjustments, SplitToning, and Bloom
        /// via reflection for bright, crisp Destiny golden-hour daylight.
        /// </summary>
        private void ApplySafePostProcessGrading()
        {
            try
            {
                Type volumeType = FindTypeAcrossAssemblies("UnityEngine.Rendering.Volume");
                if (volumeType == null) return;

                UnityEngine.Object[] volumes = FindObjectsByType(volumeType, FindObjectsSortMode.None);
                if (volumes == null || volumes.Length == 0) return;

                PropertyInfo profileProp = volumeType.GetProperty("profile", BindingFlags.Public | BindingFlags.Instance);
                PropertyInfo sharedProfileProp = volumeType.GetProperty("sharedProfile", BindingFlags.Public | BindingFlags.Instance);
                if (profileProp == null && sharedProfileProp == null) return;

                for (int i = 0; i < volumes.Length; i++)
                {
                    object vol = volumes[i];
                    if (vol == null) continue;

                    object profile = profileProp != null ? profileProp.GetValue(vol, null) : null;
                    if (profile == null && sharedProfileProp != null)
                        profile = sharedProfileProp.GetValue(vol, null);
                    if (profile == null) continue;

                    FieldInfo componentsField = profile.GetType().GetField("components", BindingFlags.Public | BindingFlags.Instance);
                    if (componentsField == null) continue;

                    var comps = componentsField.GetValue(profile) as System.Collections.IList;
                    if (comps == null) continue;

                    for (int c = 0; c < comps.Count; c++)
                    {
                        object comp = comps[c];
                        if (comp == null) continue;
                        string typeName = comp.GetType().Name;

                        if (typeName == "ColorAdjustments")
                        {
                            SetVolumeParamFloat(comp, "postExposure", 0.35f);
                            SetVolumeParamFloat(comp, "contrast", 6f);
                            SetVolumeParamFloat(comp, "saturation", -4f);
                            SetVolumeParamColor(comp, "colorFilter", Color.white);
                        }
                        else if (typeName == "SplitToning")
                        {
                            SetVolumeParamColor(comp, "shadows", new Color(0.58f, 0.66f, 0.78f, 1f));
                            SetVolumeParamColor(comp, "highlights", new Color(1.0f, 0.94f, 0.82f, 1f));
                            SetVolumeParamFloat(comp, "balance", 5f);
                        }
                        else if (typeName == "Bloom")
                        {
                            SetVolumeParamFloat(comp, "threshold", 1.25f);
                            SetVolumeParamFloat(comp, "intensity", 0.16f);
                            SetVolumeParamFloat(comp, "scatter", 0.50f);
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Safely ignore if URP Volume package is absent or uses a different version
            }
        }

        private static Type FindTypeAcrossAssemblies(string fullName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type t = assemblies[i].GetType(fullName, false);
                if (t != null) return t;
            }
            return null;
        }

        private static void SetVolumeParamFloat(object volumeComponent, string fieldName, float value)
        {
            FieldInfo f = volumeComponent.GetType().GetField(fieldName, BindingFlags.Public | BindingFlags.Instance);
            if (f == null) return;
            object param = f.GetValue(volumeComponent);
            if (param == null) return;

            PropertyInfo overrideProp = param.GetType().GetProperty("overrideState", BindingFlags.Public | BindingFlags.Instance);
            if (overrideProp != null && overrideProp.CanWrite) overrideProp.SetValue(param, true, null);

            PropertyInfo valProp = param.GetType().GetProperty("value", BindingFlags.Public | BindingFlags.Instance);
            if (valProp != null && valProp.CanWrite) valProp.SetValue(param, value, null);
        }

        private static void SetVolumeParamColor(object volumeComponent, string fieldName, Color value)
        {
            FieldInfo f = volumeComponent.GetType().GetField(fieldName, BindingFlags.Public | BindingFlags.Instance);
            if (f == null) return;
            object param = f.GetValue(volumeComponent);
            if (param == null) return;

            PropertyInfo overrideProp = param.GetType().GetProperty("overrideState", BindingFlags.Public | BindingFlags.Instance);
            if (overrideProp != null && overrideProp.CanWrite) overrideProp.SetValue(param, true, null);

            PropertyInfo valProp = param.GetType().GetProperty("value", BindingFlags.Public | BindingFlags.Instance);
            if (valProp != null && valProp.CanWrite) valProp.SetValue(param, value, null);
        }

        // ---------------------------------------------------------------------
        // 5. Drifting Sunlit Motes (Lightweight, Player-Following)
        // ---------------------------------------------------------------------
        private void EnsureGoldenGraceMotes()
        {
            if (_graceMotes != null) return;

            GameObject moteGo = new GameObject("EldenGraceMotes");
            moteGo.transform.SetParent(transform, false);
            _graceMotesTransform = moteGo.transform;

            _graceMotes = moteGo.AddComponent<ParticleSystem>();
            var main = _graceMotes.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5.5f, 9.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 0.50f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.90f, 0.65f, 0.55f),
                new Color(1.0f, 0.95f, 0.80f, 0.42f));
            main.gravityModifier = -0.024f;
            main.maxParticles = 45;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = _graceMotes.emission;
            emission.enabled = true;
            emission.rateOverTime = 8f;

            var shape = _graceMotes.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(30f, 12f, 30f);

            var colOverLife = _graceMotes.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.0f, 0.92f, 0.70f), 0f),
                    new GradientColorKey(new Color(1.0f, 0.96f, 0.82f), 0.5f),
                    new GradientColorKey(new Color(0.95f, 0.85f, 0.62f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.60f, 0.22f),
                    new GradientAlphaKey(0.50f, 0.75f),
                    new GradientAlphaKey(0f, 1f)
                });
            colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            var noise = _graceMotes.noise;
            noise.enabled = true;
            noise.strength = 0.30f;
            noise.frequency = 0.28f;
            noise.scrollSpeed = 0.16f;
            noise.damping = true;

            ParticleSystemRenderer psr = moteGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.renderMode = ParticleSystemRenderMode.Billboard;
                psr.maxParticleSize = 0.010f;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
                psr.sharedMaterial = GetOrCreateMoteMaterial();
            }

            _graceMotes.Play();
        }

        private Material GetOrCreateMoteMaterial()
        {
            if (_moteMaterial != null) return _moteMaterial;

            if (_moteTexture == null)
            {
                const int size = 32;
                _moteTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
                _moteTexture.wrapMode = TextureWrapMode.Clamp;
                float half = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x - half) / half;
                        float dy = (y - half) / half;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = Mathf.Clamp01(1f - d);
                        a = a * a * a;
                        _moteTexture.SetPixel(x, y, new Color(1f, 0.96f, 0.85f, a));
                    }
                }
                _moteTexture.Apply(false, true);
            }

            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Particles/Standard Unlit")
                ?? Shader.Find("Legacy Shaders/Particles/Alpha Blended")
                ?? Shader.Find("Sprites/Default");

            _moteMaterial = new Material(sh) { name = "EldenGraceMote_Mat" };
            if (_moteMaterial.HasProperty("_BaseMap")) _moteMaterial.SetTexture("_BaseMap", _moteTexture);
            if (_moteMaterial.HasProperty("_MainTex")) _moteMaterial.SetTexture("_MainTex", _moteTexture);
            if (_moteMaterial.HasProperty("_BaseColor")) _moteMaterial.SetColor("_BaseColor", Color.white);
            if (_moteMaterial.HasProperty("_Color")) _moteMaterial.SetColor("_Color", Color.white);
            if (_moteMaterial.HasProperty("_Surface")) _moteMaterial.SetFloat("_Surface", 1f);
            if (_moteMaterial.HasProperty("_Blend")) _moteMaterial.SetFloat("_Blend", 0f);
            if (_moteMaterial.HasProperty("_SrcBlend")) _moteMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (_moteMaterial.HasProperty("_DstBlend")) _moteMaterial.SetInt("_DstBlend", (int)BlendMode.One);
            if (_moteMaterial.HasProperty("_ZWrite")) _moteMaterial.SetInt("_ZWrite", 0);
            _moteMaterial.renderQueue = 3000;
            return _moteMaterial;
        }

        // ---------------------------------------------------------------------
        // 6. Brightness-Preserving World Material Tuning (Runs Once per Scene / Seed)
        //    NEVER darkens textured or untextured world surfaces!
        // ---------------------------------------------------------------------
        private void GradeWorldMaterials()
        {
            MeshRenderer[] renderers = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer r = renderers[i];
                if (r == null || !r.enabled) continue;
                if (ShouldSkipRendererForWorldGrading(r)) continue;

                Material[] mats = r.sharedMaterials;
                if (mats == null) continue;

                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null) continue;

                    int id = mat.GetInstanceID();
                    if (_gradedMaterialIds.Contains(id)) continue;
                    _gradedMaterialIds.Add(id);

                    TuneWorldMaterialForDaylight(mat);
                }
            }
        }

        private static bool ShouldSkipRendererForWorldGrading(Renderer r)
        {
            Transform t = r.transform;
            if (t.GetComponentInParent<PlayerController>() != null) return true;
            if (t.GetComponentInParent<LootDropPickup>() != null) return true;
            if (t.GetComponentInParent<CrystalStalkerEnemy>() != null) return true;
            if (t.GetComponentInParent<CrystalBeastBoss>() != null) return true;
            if (t.GetComponentInParent<VoidSniperEnemy>() != null) return true;
            if (t.GetComponentInParent<SolarBruteEnemy>() != null) return true;
            if (t.GetComponentInParent<ArcSwarmDroneEnemy>() != null) return true;
            if (t.GetComponentInParent<BreakableBossPart>() != null) return true;

            string n = r.gameObject.name;
            if (n.IndexOf("Beam", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (n.IndexOf("Laser", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (n.IndexOf("Projectile", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (n.IndexOf("Tracer", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (n.IndexOf("Muzzle", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (n.IndexOf("Telegraph", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (n.IndexOf("Reticle", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (n.IndexOf("Ring", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (n.IndexOf("HealthBar", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (n.IndexOf("Waypoint", StringComparison.OrdinalIgnoreCase) >= 0) return true;

            return false;
        }

        private static void TuneWorldMaterialForDaylight(Material mat)
        {
            // Check whether this material already carries an albedo texture so we NEVER double-darken it
            bool hasAlbedoTex = (mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") != null)
                || (mat.HasProperty("_MainTex") && mat.GetTexture("_MainTex") != null);

            string colorProp = mat.HasProperty("_Color") ? "_Color"
                : (mat.HasProperty("_BaseColor") ? "_BaseColor" : null);

            if (colorProp != null)
            {
                Color orig = mat.GetColor(colorProp);
                Color clean = LiftLuminanceForDaylight(orig, hasAlbedoTex);
                mat.SetColor(colorProp, clean);
                if (colorProp == "_Color" && mat.HasProperty("_BaseColor"))
                    mat.SetColor("_BaseColor", clean);
            }

            // Ensure AstralCelShader world materials use bright, readable daylight shadow & rim tints
            if (mat.HasProperty("_ShadowColor"))
                mat.SetColor("_ShadowColor", DaylightShadowTint);
            if (mat.HasProperty("_RimColor"))
                mat.SetColor("_RimColor", SunlitRimColor);
            if (mat.HasProperty("_RimIntensity"))
                mat.SetFloat("_RimIntensity", Mathf.Min(mat.GetFloat("_RimIntensity"), 0.28f));
        }

        private static Color LiftLuminanceForDaylight(Color orig, bool hasAlbedoTex)
        {
            float lum = 0.2126f * orig.r + 0.7152f * orig.g + 0.0722f * orig.b;
            float minLum = hasAlbedoTex ? 0.84f : 0.45f;

            if (lum >= minLum) return orig;

            Color.RGBToHSV(orig, out float h, out float s, out float v);
            if (hasAlbedoTex)
            {
                // Keep textured surfaces clean and bright so albedo maps display at true daylight brightness
                v = Mathf.Max(v, 0.90f);
                s = Mathf.Min(s, 0.22f);
            }
            else
            {
                // Lift untextured stone/terrain/bridges so nothing crushes into near-black
                v = Mathf.Max(v, 0.50f);
            }

            Color res = Color.HSVToRGB(h, s, v);
            res.a = orig.a;
            return res;
        }
    }
}
