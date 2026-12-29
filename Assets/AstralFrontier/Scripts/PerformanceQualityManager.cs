using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace AstralFrontier
{
    public enum GraphicsQualityPreset
    {
        Low = 0,
        Medium = 1,
        High = 2,
        Ultra = 3
    }

    /// <summary>
    /// Self-bootstrapping render distance / graphics quality / performance manager.
    /// - Graphics presets (Low / Medium / High / Ultra) drive render distance, shadow distance,
    ///   LOD bias, particle density and small-prop shadow casting.
    /// - Smooth render distance (60m - 350m): camera far clip + linear atmospheric distance fog
    ///   (warm Elden Ring golden-slate mist) so distant geometry dissolves instead of popping.
    /// - Staggered distance culler (every 0.25s, allocation-free in steady state) hides small
    ///   decorative props, distant point lights and ambient particles beyond the render distance,
    ///   while island floors, bridges, the boss and enemies always stay visible.
    /// - Target FPS (60 / 120 / uncapped) and a 0.5s-smoothed FPS counter for the Settings panel.
    /// Settings persist in PlayerPrefs: AF_QualityPreset, AF_RenderDistance, AF_TargetFps.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class PerformanceQualityManager : MonoBehaviour
    {
        public const string PrefPreset = "AF_QualityPreset";
        public const string PrefRenderDistance = "AF_RenderDistance";
        public const string PrefTargetFps = "AF_TargetFps";

        public const float MinRenderDistance = 60f;
        public const float MaxRenderDistance = 350f;
        public const int DefaultTargetFps = 60;

        private const float CullInterval = 0.25f;
        private const float SignatureInterval = 1.0f;
        private const float SafetyReindexInterval = 6.0f;
        private const float SaveDebounce = 0.75f;
        private const float FpsSampleWindow = 0.5f;
        private const float Hysteresis = 0.94f;

        // Warm, moody Elden Ring golden-slate mist (Lands Between haze).
        private static readonly Color DistanceFogColor = new Color(0.64f, 0.68f, 0.72f, 1f);

        public static PerformanceQualityManager Instance { get; private set; }

        public GraphicsQualityPreset Preset { get; private set; } = GraphicsQualityPreset.Medium;
        public float RenderDistance { get; private set; } = 130f;
        public int TargetFps { get; private set; } = DefaultTargetFps;
        public float ParticleDensity { get; private set; } = 0.75f;
        public float CurrentFps { get; private set; }

        /// <summary>True when the render distance was moved manually away from the preset default.</summary>
        public bool RenderDistanceCustomized { get; private set; }

        // ------------------------------------------------------------------
        // Cached cull lists (rebuilt only when the scene/world changes)
        // ------------------------------------------------------------------
        private sealed class PropEntry
        {
            public Renderer renderer;
            public Transform tr;
            public bool originalEnabled;
            public ShadowCastingMode originalShadow;
            public bool culled;
            public bool shadowStripped;
        }

        private sealed class LightEntry
        {
            public Light light;
            public Transform tr;
            public bool originalEnabled;
            public bool culled;
        }

        private sealed class ParticleEntry
        {
            public ParticleSystem ps;
            public Transform tr;
            public float originalRateMultiplier;
            public float originalDistanceMultiplier;
            public bool pausedByUs;
        }

        private readonly List<PropEntry> _props = new List<PropEntry>(512);
        private readonly List<LightEntry> _lights = new List<LightEntry>(128);
        private readonly List<ParticleEntry> _particles = new List<ParticleEntry>(64);

        // Scratch buffers reused across re-index slices (filled incrementally, no steady-state GC)
        private readonly List<PropEntry> _nextProps = new List<PropEntry>(512);
        private readonly List<LightEntry> _nextLights = new List<LightEntry>(128);
        private readonly List<ParticleEntry> _nextParticles = new List<ParticleEntry>(64);
        private readonly List<Renderer> _scratchRenderers = new List<Renderer>(1024);
        private readonly List<Light> _scratchLights = new List<Light>(128);
        private readonly List<ParticleSystem> _scratchParticles = new List<ParticleSystem>(64);
        private readonly Dictionary<Renderer, PropEntry> _prevProps = new Dictionary<Renderer, PropEntry>(512);
        private readonly Dictionary<Light, LightEntry> _prevLights = new Dictionary<Light, LightEntry>(128);
        private readonly Dictionary<ParticleSystem, ParticleEntry> _prevParticles = new Dictionary<ParticleSystem, ParticleEntry>(64);

        private int _reindexStage; // 0 idle, 1 renderers, 2 lights, 3 particles, 4 commit
        private bool _reindexRequested = true;

        private Camera _cam;
        private float _nextCullTime;
        private float _nextSignatureTime;
        private float _lastReindexTime = -100f;
        private int _cullPhase;

        // World/scene change signature
        private int _sigSceneHandle = int.MinValue;
        private int _sigGeneratorId;
        private int _sigSeed = int.MinValue;
        private int _sigWorldChildren = -1;
        private int _sigLifeChildren = -1;
        private Transform _worldRoot;
        private Transform _lifeRoot;

        private bool _savePending;
        private float _saveAt;

        private float _fpsAccum;
        private int _fpsFrames;

        private bool _stripSmallShadows;
        private ShadowQuality _initialShadows = ShadowQuality.All;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            EnsureInstance();
        }

        public static PerformanceQualityManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            GameObject go = new GameObject("PerformanceQualityManager");
            Instance = go.AddComponent<PerformanceQualityManager>();
            DontDestroyOnLoad(go);
            return Instance;
        }

        // ------------------------------------------------------------------
        // Preset data
        // ------------------------------------------------------------------
        public static float PresetRenderDistance(GraphicsQualityPreset p)
        {
            switch (p)
            {
                case GraphicsQualityPreset.Low: return 85f;
                case GraphicsQualityPreset.High: return 200f;
                case GraphicsQualityPreset.Ultra: return 300f;
                default: return 130f;
            }
        }

        private static float PresetShadowDistance(GraphicsQualityPreset p)
        {
            switch (p)
            {
                case GraphicsQualityPreset.Low: return 25f;
                case GraphicsQualityPreset.High: return 75f;
                case GraphicsQualityPreset.Ultra: return 110f;
                default: return 45f;
            }
        }

        private static float PresetLodBias(GraphicsQualityPreset p)
        {
            switch (p)
            {
                case GraphicsQualityPreset.Low: return 0.65f;
                case GraphicsQualityPreset.High: return 1.25f;
                case GraphicsQualityPreset.Ultra: return 1.6f;
                default: return 0.9f;
            }
        }

        private static float PresetParticleDensity(GraphicsQualityPreset p)
        {
            switch (p)
            {
                case GraphicsQualityPreset.Low: return 0.45f;
                case GraphicsQualityPreset.High: return 1.0f;
                case GraphicsQualityPreset.Ultra: return 1.25f;
                default: return 0.75f;
            }
        }

        // ------------------------------------------------------------------
        // Lifecycle
        // ------------------------------------------------------------------
        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            _initialShadows = QualitySettings.shadows;
            LoadSettings();
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Start()
        {
            ApplyAll(true);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Instance == this)
            {
                RestoreAllCulled();
                Instance = null;
            }
        }

        private void OnApplicationQuit()
        {
            if (_savePending) SaveSettings();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _cam = null;
            _worldRoot = null;
            _lifeRoot = null;
            _sigSceneHandle = int.MinValue;
            _reindexRequested = true;
            ApplyCameraAndFog();
        }

        private void LoadSettings()
        {
            int preset = PlayerPrefs.GetInt(PrefPreset, (int)GraphicsQualityPreset.Medium);
            Preset = (GraphicsQualityPreset)Mathf.Clamp(preset, 0, 3);
            float rd = PlayerPrefs.GetFloat(PrefRenderDistance, PresetRenderDistance(Preset));
            RenderDistance = Mathf.Clamp(rd, MinRenderDistance, MaxRenderDistance);
            RenderDistanceCustomized = Mathf.Abs(RenderDistance - PresetRenderDistance(Preset)) > 0.5f;
            int fps = PlayerPrefs.GetInt(PrefTargetFps, DefaultTargetFps);
            TargetFps = (fps == 120 || fps < 0) ? fps : 60;
            ParticleDensity = PresetParticleDensity(Preset);
        }

        private void SaveSettings()
        {
            PlayerPrefs.SetInt(PrefPreset, (int)Preset);
            PlayerPrefs.SetFloat(PrefRenderDistance, RenderDistance);
            PlayerPrefs.SetInt(PrefTargetFps, TargetFps);
            PlayerPrefs.Save();
            _savePending = false;
        }

        private void RequestSave()
        {
            _savePending = true;
            _saveAt = Time.unscaledTime + SaveDebounce;
        }

        // ------------------------------------------------------------------
        // Public settings API (used by GameMenuManager Settings)
        // ------------------------------------------------------------------
        public void SetPreset(GraphicsQualityPreset preset)
        {
            Preset = (GraphicsQualityPreset)Mathf.Clamp((int)preset, 0, 3);
            RenderDistance = PresetRenderDistance(Preset);
            RenderDistanceCustomized = false;
            ParticleDensity = PresetParticleDensity(Preset);
            ApplyAll(true);
            RequestSave();
        }

        public void SetRenderDistance(float distance)
        {
            float d = Mathf.Clamp(distance, MinRenderDistance, MaxRenderDistance);
            if (Mathf.Abs(d - RenderDistance) < 0.01f) return;
            RenderDistance = d;
            RenderDistanceCustomized = Mathf.Abs(RenderDistance - PresetRenderDistance(Preset)) > 0.5f;
            ApplyCameraAndFog();
            _nextCullTime = 0f; // re-evaluate culling promptly while dragging the slider
            RequestSave();
        }

        public void SetTargetFps(int fps)
        {
            TargetFps = fps < 0 ? -1 : (fps >= 120 ? 120 : 60);
            ApplyFrameRate();
            RequestSave();
        }

        public void ResetToDefaults()
        {
            TargetFps = DefaultTargetFps;
            SetPreset(GraphicsQualityPreset.Medium);
        }

        // ------------------------------------------------------------------
        // Applying settings
        // ------------------------------------------------------------------
        private void ApplyAll(bool forceCull)
        {
            QualitySettings.shadowDistance = PresetShadowDistance(Preset);
            QualitySettings.lodBias = PresetLodBias(Preset);
            switch (Preset)
            {
                case GraphicsQualityPreset.Low:
                    QualitySettings.shadows = ShadowQuality.HardOnly;
                    QualitySettings.shadowResolution = ShadowResolution.Low;
                    break;
                case GraphicsQualityPreset.Medium:
                    QualitySettings.shadows = _initialShadows;
                    QualitySettings.shadowResolution = ShadowResolution.Medium;
                    break;
                case GraphicsQualityPreset.High:
                    QualitySettings.shadows = _initialShadows;
                    QualitySettings.shadowResolution = ShadowResolution.High;
                    break;
                default:
                    QualitySettings.shadows = _initialShadows;
                    QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
                    break;
            }
            QualitySettings.vSyncCount = 0;

            _stripSmallShadows = Preset == GraphicsQualityPreset.Low || Preset == GraphicsQualityPreset.Medium;

            ApplyFrameRate();
            ApplyCameraAndFog();
            ApplyShadowPolicy();
            ApplyParticleDensity();
            if (forceCull) _nextCullTime = 0f;
        }

        private void ApplyFrameRate()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = TargetFps < 0 ? -1 : TargetFps;
        }

        private void ApplyCameraAndFog()
        {
            if (_cam == null) _cam = Camera.main;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = RenderDistance * 0.52f;
            RenderSettings.fogEndDistance = RenderDistance * 0.98f;
            RenderSettings.fogColor = DistanceFogColor;

            if (_cam != null)
            {
                _cam.farClipPlane = RenderDistance + 30f;
            }
        }

        // ------------------------------------------------------------------
        // Update
        // ------------------------------------------------------------------
        private void Update()
        {
            // Smoothed FPS over 0.5s (unscaled so the Settings readout works while paused)
            float udt = Time.unscaledDeltaTime;
            if (udt > 0f)
            {
                _fpsAccum += udt;
                _fpsFrames++;
                if (_fpsAccum >= FpsSampleWindow)
                {
                    CurrentFps = _fpsFrames / _fpsAccum;
                    _fpsAccum = 0f;
                    _fpsFrames = 0;
                }
            }

            if (_savePending && Time.unscaledTime >= _saveAt) SaveSettings();

            float now = Time.unscaledTime;

            // Keep camera far clip / fog in sync if the camera is recreated or another system overrides them
            if (_cam == null)
            {
                _cam = Camera.main;
                if (_cam != null) ApplyCameraAndFog();
            }
            else if (Mathf.Abs(_cam.farClipPlane - (RenderDistance + 30f)) > 0.5f || !RenderSettings.fog)
            {
                ApplyCameraAndFog();
            }

            if (now >= _nextSignatureTime)
            {
                _nextSignatureTime = now + SignatureInterval;
                CheckWorldSignature();
            }

            // Spread re-indexing over several frames so a world rebuild never causes a hitch spike
            if (_reindexStage == 0 && _reindexRequested)
            {
                _reindexRequested = false;
                _reindexStage = 1;
            }
            if (_reindexStage != 0)
            {
                StepReindex();
            }

            if (now >= _nextCullTime && _reindexStage == 0)
            {
                _nextCullTime = now + CullInterval;
                RunCullPass();
            }
        }

        private void CheckWorldSignature()
        {
            int sceneHandle = SceneManager.GetActiveScene().handle;
            ProceduralWorldGenerator gen = ProceduralWorldGenerator.Instance;
            int genId = gen != null ? gen.GetInstanceID() : 0;
            int seed = gen != null ? gen.currentSeed : int.MinValue;

            if (_worldRoot == null)
            {
                GameObject wr = GameObject.Find("GeneratedWorld");
                _worldRoot = wr != null ? wr.transform : null;
            }
            if (_lifeRoot == null)
            {
                GameObject lr = GameObject.Find("EnvironmentLifeRoot");
                _lifeRoot = lr != null ? lr.transform : null;
            }
            int worldChildren = _worldRoot != null ? CountDescendantsShallow(_worldRoot) : -1;
            int lifeChildren = _lifeRoot != null ? CountDescendantsShallow(_lifeRoot) : -1;

            bool changed = sceneHandle != _sigSceneHandle
                        || genId != _sigGeneratorId
                        || seed != _sigSeed
                        || worldChildren != _sigWorldChildren
                        || lifeChildren != _sigLifeChildren;

            _sigSceneHandle = sceneHandle;
            _sigGeneratorId = genId;
            _sigSeed = seed;
            _sigWorldChildren = worldChildren;
            _sigLifeChildren = lifeChildren;

            if (changed)
            {
                _reindexRequested = true;
            }
            else if (Time.unscaledTime - _lastReindexTime > SafetyReindexInterval)
            {
                // Relaxed safety refresh for runtime-spawned props/lights (extraction waves, loot, FX)
                _reindexRequested = true;
            }
        }

        private static int CountDescendantsShallow(Transform root)
        {
            // Cheap structural signature: direct children + grandchildren count.
            int count = root.childCount;
            for (int i = 0; i < root.childCount; i++)
            {
                count += root.GetChild(i).childCount;
            }
            return count;
        }

        // ------------------------------------------------------------------
        // Re-indexing (sliced across frames)
        // ------------------------------------------------------------------
        private static T[] FindAll<T>() where T : UnityEngine.Object
        {
#if UNITY_2023_1_OR_NEWER
            return FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
#else
            return FindObjectsOfType<T>();
#endif
        }

        private void StepReindex()
        {
            switch (_reindexStage)
            {
                case 1:
                {
                    _scratchRenderers.Clear();
                    _scratchRenderers.AddRange(FindAll<Renderer>());
                    _nextProps.Clear();
                    _prevProps.Clear();
                    for (int i = 0; i < _props.Count; i++)
                    {
                        if (_props[i].renderer != null) _prevProps[_props[i].renderer] = _props[i];
                    }
                    _reindexStage = 2;
                    break;
                }
                case 2:
                {
                    for (int i = 0; i < _scratchRenderers.Count; i++)
                    {
                        Renderer r = _scratchRenderers[i];
                        if (r == null) continue;
                        if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                        if (!IsCullableProp(r)) continue;

                        PropEntry e;
                        if (!_prevProps.TryGetValue(r, out e))
                        {
                            e = new PropEntry
                            {
                                renderer = r,
                                tr = r.transform,
                                originalEnabled = r.enabled,
                                originalShadow = r.shadowCastingMode
                            };
                        }
                        _nextProps.Add(e);
                    }
                    _scratchRenderers.Clear();

                    _scratchLights.Clear();
                    _scratchLights.AddRange(FindAll<Light>());
                    _nextLights.Clear();
                    _prevLights.Clear();
                    for (int i = 0; i < _lights.Count; i++)
                    {
                        if (_lights[i].light != null) _prevLights[_lights[i].light] = _lights[i];
                    }
                    for (int i = 0; i < _scratchLights.Count; i++)
                    {
                        Light l = _scratchLights[i];
                        if (l == null || l.type == LightType.Directional) continue;
                        LightEntry e;
                        if (!_prevLights.TryGetValue(l, out e))
                        {
                            e = new LightEntry { light = l, tr = l.transform, originalEnabled = l.enabled };
                        }
                        _nextLights.Add(e);
                    }
                    _scratchLights.Clear();
                    _reindexStage = 3;
                    break;
                }
                case 3:
                {
                    _scratchParticles.Clear();
                    _scratchParticles.AddRange(FindAll<ParticleSystem>());
                    _nextParticles.Clear();
                    _prevParticles.Clear();
                    for (int i = 0; i < _particles.Count; i++)
                    {
                        if (_particles[i].ps != null) _prevParticles[_particles[i].ps] = _particles[i];
                    }
                    for (int i = 0; i < _scratchParticles.Count; i++)
                    {
                        ParticleSystem ps = _scratchParticles[i];
                        if (ps == null || !IsAmbientParticle(ps)) continue;
                        ParticleEntry e;
                        if (!_prevParticles.TryGetValue(ps, out e))
                        {
                            ParticleSystem.EmissionModule em = ps.emission;
                            e = new ParticleEntry
                            {
                                ps = ps,
                                tr = ps.transform,
                                originalRateMultiplier = em.rateOverTimeMultiplier,
                                originalDistanceMultiplier = em.rateOverDistanceMultiplier
                            };
                        }
                        _nextParticles.Add(e);
                    }
                    _scratchParticles.Clear();
                    _reindexStage = 4;
                    break;
                }
                case 4:
                {
                    // Restore entries that disappeared from the new lists (e.g. reclassified) before swapping
                    _props.Clear();
                    _props.AddRange(_nextProps);
                    _lights.Clear();
                    _lights.AddRange(_nextLights);
                    _particles.Clear();
                    _particles.AddRange(_nextParticles);
                    _nextProps.Clear();
                    _nextLights.Clear();
                    _nextParticles.Clear();
                    _prevProps.Clear();
                    _prevLights.Clear();
                    _prevParticles.Clear();

                    _lastReindexTime = Time.unscaledTime;
                    _reindexStage = 0;
                    ApplyShadowPolicy();
                    ApplyParticleDensity();
                    _nextCullTime = 0f;
                    break;
                }
            }
        }

        // ------------------------------------------------------------------
        // Classification
        // ------------------------------------------------------------------
        private static bool ContainsCI(string s, string key)
        {
            return s != null && s.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsProtectedName(string n)
        {
            return ContainsCI(n, "LandmarkLight") || ContainsCI(n, "IslandMesh") || ContainsCI(n, "Bridge") || ContainsCI(n, "JumpPad")
                || ContainsCI(n, "Beacon") || ContainsCI(n, "Player") || ContainsCI(n, "Hunter")
                || ContainsCI(n, "Stalker") || ContainsCI(n, "Boss") || ContainsCI(n, "Sniper")
                || ContainsCI(n, "Brute") || ContainsCI(n, "Drone") || ContainsCI(n, "Enemy")
                || ContainsCI(n, "Loot") || ContainsCI(n, "Pickup") || ContainsCI(n, "Chest")
                || ContainsCI(n, "Vista") || ContainsCI(n, "RingedPlanet") || ContainsCI(n, "DropPod")
                || ContainsCI(n, "Landing") || ContainsCI(n, "Floor") || ContainsCI(n, "Ground")
                || ContainsCI(n, "Terrain") || ContainsCI(n, "Platform");
        }

        private static bool IsDecorativeName(string n)
        {
            return ContainsCI(n, "Crystal") || ContainsCI(n, "Flora") || ContainsCI(n, "Reed")
                || ContainsCI(n, "Debris") || ContainsCI(n, "Rock") || ContainsCI(n, "Crate")
                || ContainsCI(n, "Barrel") || ContainsCI(n, "Canister") || ContainsCI(n, "Pillar")
                || ContainsCI(n, "Spire") || ContainsCI(n, "Arch") || ContainsCI(n, "Plant")
                || ContainsCI(n, "Grass") || ContainsCI(n, "Bush") || ContainsCI(n, "Fern")
                || ContainsCI(n, "Rubble") || ContainsCI(n, "Pebble") || ContainsCI(n, "Shard")
                || ContainsCI(n, "Mushroom") || ContainsCI(n, "Foliage") || ContainsCI(n, "Pine") || ContainsCI(n, "Tree") || ContainsCI(n, "Boulder") || ContainsCI(n, "Vehicle") || ContainsCI(n, "Pole");
        }

        private static bool HasGameplayComponent(Transform t)
        {
            return t.GetComponent<PlayerController>() != null
                || t.GetComponent<CrystalStalkerEnemy>() != null
                || t.GetComponent<CrystalBeastBoss>() != null
                || t.GetComponent<VoidSniperEnemy>() != null
                || t.GetComponent<SolarBruteEnemy>() != null
                || t.GetComponent<ArcSwarmDroneEnemy>() != null
                || t.GetComponent<BreakableBossPart>() != null
                || t.GetComponent<LootDropPickup>() != null
                || t.GetComponent<HarvestedPartPickup>() != null
                || t.GetComponent<ExtractionBeacon>() != null
                || t.GetComponent<JumpPad>() != null
                || t.GetComponent<CharacterController>() != null;
        }

        private static bool IsCullableProp(Renderer r)
        {
            // Never touch anything attached to the player, enemies, boss, loot or traversal objects.
            Transform t = r.transform;
            bool decorative = false;
            int depth = 0;
            while (t != null && depth < 10)
            {
                if (HasGameplayComponent(t)) return false;
                string n = t.name;
                if (IsProtectedName(n)) return false;
                if (!decorative && IsDecorativeName(n)) decorative = true;
                t = t.parent;
                depth++;
            }
            if (!decorative) return false;

            // Only small decorative props: large structures stay visible.
            Vector3 ext = r.bounds.extents;
            float size = Mathf.Max(ext.x, Mathf.Max(ext.y, ext.z));
            return size <= 9f;
        }

        private static bool IsAmbientParticle(ParticleSystem ps)
        {
            Transform t = ps.transform;
            int depth = 0;
            bool ambient = false;
            while (t != null && depth < 8)
            {
                string n = t.name;
                if (ContainsCI(n, "Player") || ContainsCI(n, "Hunter") || ContainsCI(n, "Weapon") || ContainsCI(n, "Muzzle")) return false;
                if (ContainsCI(n, "Motes") || ContainsCI(n, "Spores") || ContainsCI(n, "Cloud") || ContainsCI(n, "Wisp")
                    || ContainsCI(n, "Ember") || ContainsCI(n, "VFX") || ContainsCI(n, "LifeFX") || ContainsCI(n, "Ambient")
                    || ContainsCI(n, "Dust") || ContainsCI(n, "Firefl"))
                {
                    ambient = true;
                }
                if (ContainsCI(n, "Burst") || ContainsCI(n, "Explosion") || ContainsCI(n, "Impact") || ContainsCI(n, "Shockwave")) return false;
                t = t.parent;
                depth++;
            }
            return ambient && ps.main.loop;
        }

        // ------------------------------------------------------------------
        // Shadow policy for small props
        // ------------------------------------------------------------------
        private void ApplyShadowPolicy()
        {
            for (int i = 0; i < _props.Count; i++)
            {
                PropEntry e = _props[i];
                if (e.renderer == null) continue;
                if (_stripSmallShadows)
                {
                    if (!e.shadowStripped && e.originalShadow != ShadowCastingMode.Off)
                    {
                        bool strip = Preset == GraphicsQualityPreset.Low;
                        if (!strip)
                        {
                            Vector3 sz = e.renderer.bounds.size;
                            float maxDim = Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z));
                            strip = maxDim <= 8f;
                        }
                        if (strip)
                        {
                            e.renderer.shadowCastingMode = ShadowCastingMode.Off;
                            e.shadowStripped = true;
                        }
                    }
                }
                else if (e.shadowStripped)
                {
                    e.renderer.shadowCastingMode = e.originalShadow;
                    e.shadowStripped = false;
                }
            }
        }

        private void ApplyParticleDensity()
        {
            for (int i = 0; i < _particles.Count; i++)
            {
                ParticleEntry e = _particles[i];
                if (e.ps == null) continue;
                ParticleSystem.EmissionModule em = e.ps.emission;
                em.rateOverTimeMultiplier = e.originalRateMultiplier * ParticleDensity;
                em.rateOverDistanceMultiplier = e.originalDistanceMultiplier * ParticleDensity;
            }
        }

        // ------------------------------------------------------------------
        // Distance culling (staggered: props / lights / particles on alternating ticks)
        // ------------------------------------------------------------------
        private void RunCullPass()
        {
            if (_cam == null) return;
            Vector3 camPos = _cam.transform.position;

            float propDist = RenderDistance * 0.85f;
            float lightDist = RenderDistance * 0.55f;
            float particleDist = RenderDistance * 0.65f;

            // Props every tick (visual), lights & particles alternate ticks.
            CullProps(camPos, propDist);
            if ((_cullPhase & 1) == 0) CullLights(camPos, lightDist);
            else CullParticles(camPos, particleDist);
            _cullPhase++;
        }

        private void CullProps(Vector3 camPos, float dist)
        {
            float distSq = dist * dist;
            float restoreSq = dist * Hysteresis * (dist * Hysteresis);
            for (int i = _props.Count - 1; i >= 0; i--)
            {
                PropEntry e = _props[i];
                if (e.renderer == null)
                {
                    _props.RemoveAt(i);
                    continue;
                }
                float dSq = e.renderer.bounds.SqrDistance(camPos);
                if (!e.culled)
                {
                    if (dSq > distSq)
                    {
                        e.originalEnabled = e.renderer.enabled || e.originalEnabled;
                        e.renderer.enabled = false;
                        e.culled = true;
                    }
                }
                else if (dSq < restoreSq)
                {
                    e.renderer.enabled = e.originalEnabled;
                    e.culled = false;
                }
            }
        }

        private void CullLights(Vector3 camPos, float dist)
        {
            float distSq = dist * dist;
            float restoreSq = dist * Hysteresis * (dist * Hysteresis);
            for (int i = _lights.Count - 1; i >= 0; i--)
            {
                LightEntry e = _lights[i];
                if (e.light == null)
                {
                    _lights.RemoveAt(i);
                    continue;
                }
                float dSq = (e.tr.position - camPos).sqrMagnitude;
                if (!e.culled)
                {
                    if (dSq > distSq && e.light.enabled)
                    {
                        e.originalEnabled = true;
                        e.light.enabled = false;
                        e.culled = true;
                    }
                }
                else if (dSq < restoreSq)
                {
                    e.light.enabled = e.originalEnabled;
                    e.culled = false;
                }
            }
        }

        private void CullParticles(Vector3 camPos, float dist)
        {
            float distSq = dist * dist;
            float restoreSq = dist * Hysteresis * (dist * Hysteresis);
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                ParticleEntry e = _particles[i];
                if (e.ps == null)
                {
                    _particles.RemoveAt(i);
                    continue;
                }
                float dSq = (e.tr.position - camPos).sqrMagnitude;
                if (!e.pausedByUs)
                {
                    if (dSq > distSq && e.ps.isPlaying)
                    {
                        e.ps.Pause(false);
                        e.pausedByUs = true;
                    }
                }
                else if (dSq < restoreSq)
                {
                    e.ps.Play(false);
                    e.pausedByUs = false;
                }
            }
        }

        private void RestoreAllCulled()
        {
            for (int i = 0; i < _props.Count; i++)
            {
                PropEntry e = _props[i];
                if (e.renderer == null) continue;
                if (e.culled) e.renderer.enabled = e.originalEnabled;
                if (e.shadowStripped) e.renderer.shadowCastingMode = e.originalShadow;
            }
            for (int i = 0; i < _lights.Count; i++)
            {
                LightEntry e = _lights[i];
                if (e.light != null && e.culled) e.light.enabled = e.originalEnabled;
            }
            for (int i = 0; i < _particles.Count; i++)
            {
                ParticleEntry e = _particles[i];
                if (e.ps != null && e.pausedByUs) e.ps.Play(false);
            }
        }
    }
}
