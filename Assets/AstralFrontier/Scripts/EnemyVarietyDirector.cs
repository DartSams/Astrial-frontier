using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AstralFrontier
{
    /// <summary>
    /// Self-bootstrapping director that diversifies procedural world encounters and Extraction waves
    /// with Void Snipers, Solar Brutes, and Arc Swarm Drones alongside Crystal Stalkers.
    /// Zero scene setup required.
    /// </summary>
    public class EnemyVarietyDirector : MonoBehaviour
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

        public static EnemyVarietyDirector Instance { get; private set; }

        private readonly List<GameObject> _spawnedEnemies = new List<GameObject>();
        private readonly Dictionary<int, bool> _beaconExtractingState = new Dictionary<int, bool>();
        private readonly HashSet<int> _processedStalkerIds = new HashSet<int>();

        private int _lastGeneratorInstanceId = -1;
        private int _lastSeed = int.MinValue;
        private int _lastWorldChildCount = -1;
        private float _nextScanTime;
        private float _pendingDiversifyAt = -1f;

        // Cached scene references refreshed on a relaxed ~1.25s cadence (never a scene-wide search every scan)
        private const float RefRefreshInterval = 1.25f;
        private float _nextRefRefreshTime;
        private ProceduralWorldGenerator _cachedGenerator;
        private PlayerController _cachedPlayer;
        private readonly List<ExtractionBeacon> _cachedBeacons = new List<ExtractionBeacon>(4);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            EnsureInstance();
        }

        public static EnemyVarietyDirector EnsureInstance()
        {
            if (Instance != null) return Instance;
            EnemyVarietyDirector existing = FindOne<EnemyVarietyDirector>();
            if (existing != null)
            {
                Instance = existing;
                return Instance;
            }

            GameObject go = new GameObject("EnemyVarietyDirector");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<EnemyVarietyDirector>();
            return Instance;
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

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Instance == this) Instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ResetWorldTracking();
            _pendingDiversifyAt = Time.time + 0.35f;
        }

        private void ResetWorldTracking()
        {
            CleanupAllSpawnedEnemies();
            _beaconExtractingState.Clear();
            _processedStalkerIds.Clear();
            _lastSeed = int.MinValue;
            _lastWorldChildCount = -1;
            _cachedGenerator = null;
            _cachedPlayer = null;
            _cachedBeacons.Clear();
            _nextRefRefreshTime = 0f;
        }

        private void Update()
        {
            if (Time.time >= _nextScanTime)
            {
                _nextScanTime = Time.time + 0.30f;
                PruneDeadReferences();
                RefreshCachedRefs();
                CheckForWorldRegeneration();
                CheckExtractionBeacons();
            }

            if (_pendingDiversifyAt > 0f && Time.time >= _pendingDiversifyAt)
            {
                _pendingDiversifyAt = -1f;
                DiversifyWorldEncounters();
            }
        }

        private float _nextStaticProbeTime;

        private CrystalStalkerEnemy ProbeStaticStalker()
        {
            _nextStaticProbeTime = Time.time + RefRefreshInterval;
            return FindOne<CrystalStalkerEnemy>();
        }

        private void RefreshCachedRefs()
        {
            if (Time.time < _nextRefRefreshTime) return;
            _nextRefRefreshTime = Time.time + RefRefreshInterval;

            if (_cachedGenerator == null) _cachedGenerator = FindOne<ProceduralWorldGenerator>();
            if (_cachedPlayer == null) _cachedPlayer = FindOne<PlayerController>();

            _cachedBeacons.Clear();
            ExtractionBeacon[] beacons = FindAll<ExtractionBeacon>();
            for (int i = 0; i < beacons.Length; i++)
            {
                if (beacons[i] != null) _cachedBeacons.Add(beacons[i]);
            }
        }

        private void CheckForWorldRegeneration()
        {
            ProceduralWorldGenerator gen = ProceduralWorldGenerator.Instance;
            if (gen == null) gen = _cachedGenerator;

            if (gen != null)
            {
                int genId = gen.GetInstanceID();
                int seed = gen.currentSeed;
                int childCount = gen.transform.childCount;

                bool changed = genId != _lastGeneratorInstanceId
                            || seed != _lastSeed
                            || (childCount > 0 && childCount != _lastWorldChildCount && _lastWorldChildCount >= 0);

                if (changed)
                {
                    _lastGeneratorInstanceId = genId;
                    _lastSeed = seed;
                    _lastWorldChildCount = childCount;
                    CleanupAllSpawnedEnemies();
                    _processedStalkerIds.Clear();
                    _beaconExtractingState.Clear();
                    _pendingDiversifyAt = Time.time + 0.25f;
                }
                else if (_lastWorldChildCount < 0 && childCount > 0)
                {
                    _lastGeneratorInstanceId = genId;
                    _lastSeed = seed;
                    _lastWorldChildCount = childCount;
                    _pendingDiversifyAt = Time.time + 0.25f;
                }
            }
            else if (_processedStalkerIds.Count == 0 && _pendingDiversifyAt < 0f)
            {
                // Static scene without ProceduralWorldGenerator: diversify once if stalkers exist
                CrystalStalkerEnemy any = Time.time >= _nextStaticProbeTime ? ProbeStaticStalker() : null;
                if (any != null)
                {
                    _pendingDiversifyAt = Time.time + 0.25f;
                }
            }
        }

        /// <summary>
        /// Replaces ~45% of freshly spawned CrystalStalkerEnemy instances with a balanced mix of
        /// Void Snipers, Solar Brutes, and Arc Swarm Drones, plus spawns 1-2 extra flanking enemies.
        /// </summary>
        public void DiversifyWorldEncounters()
        {
            CrystalStalkerEnemy[] allStalkers = FindAll<CrystalStalkerEnemy>();
            List<CrystalStalkerEnemy> candidates = new List<CrystalStalkerEnemy>();

            Vector3 spawnPadPos = ProceduralWorldGenerator.Instance != null
                ? ProceduralWorldGenerator.Instance.SpawnPadPosition
                : Vector3.zero;

            for (int i = 0; i < allStalkers.Length; i++)
            {
                CrystalStalkerEnemy s = allStalkers[i];
                if (s == null || s.isDead || !s.gameObject.activeInHierarchy) continue;
                if (s.name.Contains("Template")) continue;
                if (_processedStalkerIds.Contains(s.GetInstanceID())) continue;

                _processedStalkerIds.Add(s.GetInstanceID());
                candidates.Add(s);
            }

            if (candidates.Count == 0) return;

            int seed = ProceduralWorldGenerator.Instance != null ? ProceduralWorldGenerator.Instance.currentSeed : 1337;
            System.Random rng = new System.Random(seed ^ 0x4F2A19);

            // Deterministic shuffle so distribution is varied across islands
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                CrystalStalkerEnemy tmp = candidates[i];
                candidates[i] = candidates[j];
                candidates[j] = tmp;
            }

            int replaceCount = candidates.Count >= 2 ? Mathf.Max(1, Mathf.RoundToInt(candidates.Count * 0.45f)) : 0;
            List<Vector3> encounterAnchors = new List<Vector3>();

            for (int i = 0; i < candidates.Count; i++)
            {
                CrystalStalkerEnemy stalker = candidates[i];
                if (stalker == null) continue;
                Vector3 pos = stalker.transform.position;
                Transform parent = stalker.transform.parent;

                if (Vector3.Distance(pos, spawnPadPos) > 16f)
                {
                    encounterAnchors.Add(pos);
                }

                if (i < replaceCount)
                {
                    int archetype = i % 3;
                    GameObject replacement = SpawnArchetype(archetype, pos, parent, null);
                    if (replacement != null)
                    {
                        Destroy(stalker.gameObject);
                    }
                }
            }

            // Spawn 1-2 extra flanking Arc Drones / Void Snipers at safe grounded positions near encounter clusters
            int flankersToSpawn = Mathf.Min(2, encounterAnchors.Count);
            for (int f = 0; f < flankersToSpawn; f++)
            {
                Vector3 anchor = encounterAnchors[f];
                float ang = (float)(rng.NextDouble() * System.Math.PI * 2.0);
                float dist = 5.5f + (float)(rng.NextDouble() * 4.0);
                Vector3 desired = anchor + new Vector3(Mathf.Cos(ang) * dist, 0.5f, Mathf.Sin(ang) * dist);

                if (Vector3.Distance(desired, spawnPadPos) < 16f) continue;

                // Alternate between Arc Swarm Drone (2) and Void Sniper (0) for tactical flanking
                int flankArchetype = (f % 2 == 0) ? 2 : 0;
                SpawnArchetype(flankArchetype, desired, null, null);
            }
        }

        private void CheckExtractionBeacons()
        {
            for (int i = 0; i < _cachedBeacons.Count; i++)
            {
                ExtractionBeacon beacon = _cachedBeacons[i];
                if (beacon == null || !beacon.gameObject.activeInHierarchy) continue;

                int id = beacon.GetInstanceID();
                bool wasExtracting = _beaconExtractingState.TryGetValue(id, out bool prev) && prev;
                bool isExtracting = beacon.IsExtracting;
                _beaconExtractingState[id] = isExtracting;

                if (!wasExtracting && isExtracting)
                {
                    SupplementExtractionWave(beacon);
                }
            }
        }

        private void SupplementExtractionWave(ExtractionBeacon beacon)
        {
            PlayerController player = _cachedPlayer != null ? _cachedPlayer : FindOne<PlayerController>();
            Transform target = player != null ? player.transform : null;

            // Balanced intense extraction reinforcement: 1 Solar Brute + 1 Void Sniper + 2 Arc Drones
            int[] waveArchetypes = { 1, 0, 2, 2 };
            Vector3 center = beacon.transform.position;

            for (int i = 0; i < waveArchetypes.Length; i++)
            {
                Vector3 spawnPos;
                if (beacon.waveSpawnPoints != null && beacon.waveSpawnPoints.Length > 0)
                {
                    Transform pt = beacon.waveSpawnPoints[i % beacon.waveSpawnPoints.Length];
                    float jitterAngle = (i * 95f) * Mathf.Deg2Rad;
                    spawnPos = (pt != null ? pt.position : center) + new Vector3(Mathf.Cos(jitterAngle) * 2.8f, 0.5f, Mathf.Sin(jitterAngle) * 2.8f);
                }
                else
                {
                    float ang = ((360f / waveArchetypes.Length) * i + 35f) * Mathf.Deg2Rad;
                    float rad = 15.5f + (i % 2) * 3.0f;
                    spawnPos = center + new Vector3(Mathf.Cos(ang) * rad, 0.6f, Mathf.Sin(ang) * rad);
                }

                SpawnArchetype(waveArchetypes[i], spawnPos, null, target);
            }
        }

        /// <summary>0 = Void Sniper, 1 = Solar Brute, 2 = Arc Swarm Drone.</summary>
        private GameObject SpawnArchetype(int archetype, Vector3 position, Transform parent, Transform forceAggroTarget)
        {
            GameObject created = null;
            switch (archetype)
            {
                case 0:
                    VoidSniperEnemy sniper = VoidSniperEnemy.Spawn(position, parent);
                    if (sniper != null)
                    {
                        if (forceAggroTarget != null) sniper.ForceAggro(forceAggroTarget);
                        created = sniper.gameObject;
                    }
                    break;
                case 1:
                    SolarBruteEnemy brute = SolarBruteEnemy.Spawn(position, parent);
                    if (brute != null)
                    {
                        if (forceAggroTarget != null) brute.ForceAggro(forceAggroTarget);
                        created = brute.gameObject;
                    }
                    break;
                default:
                    ArcSwarmDroneEnemy drone = ArcSwarmDroneEnemy.Spawn(position, parent);
                    if (drone != null)
                    {
                        if (forceAggroTarget != null) drone.ForceAggro(forceAggroTarget);
                        created = drone.gameObject;
                    }
                    break;
            }

            if (created != null)
            {
                _spawnedEnemies.Add(created);
            }
            return created;
        }

        private void PruneDeadReferences()
        {
            for (int i = _spawnedEnemies.Count - 1; i >= 0; i--)
            {
                if (_spawnedEnemies[i] == null)
                {
                    _spawnedEnemies.RemoveAt(i);
                }
            }
        }

        private void CleanupAllSpawnedEnemies()
        {
            for (int i = 0; i < _spawnedEnemies.Count; i++)
            {
                if (_spawnedEnemies[i] != null)
                {
                    Destroy(_spawnedEnemies[i]);
                }
            }
            _spawnedEnemies.Clear();
        }
    }
}
