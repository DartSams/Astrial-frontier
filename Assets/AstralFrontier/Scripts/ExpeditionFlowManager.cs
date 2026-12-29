using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    public enum ExpeditionPhase
    {
        DropIn,
        HuntApex,
        ExtractReady,
        Extracting,
        Victory
    }

    /// <summary>
    /// Self-bootstrapping mission director that gives every Astral Frontier run a clear
    /// start-to-finish expedition structure:
    /// Drop-In on the Outpost Pad -> Hunt the Apex Guardian -> Call Extraction & Hold -> Victory Modal.
    /// </summary>
    public class ExpeditionFlowManager : MonoBehaviour
    {
        public static ExpeditionFlowManager Instance { get; private set; }
        public static bool IsVictoryModalOpen => Instance != null && Instance._victoryModalOpen;

        public ExpeditionPhase CurrentPhase { get; private set; } = ExpeditionPhase.DropIn;
        public int EnemiesDefeated { get; private set; }
        public int BossPartsBroken { get; private set; }
        public float RunElapsedSeconds { get; private set; }
        public int LootCollectedCount { get; private set; }
        public int LastExtractedCount { get; private set; }
        public bool FreeRoamUnlocked { get; private set; }
        public int CurrentWorldSeed { get; private set; }

        public CrystalBeastBoss CurrentBoss => _boss;
        public ExtractionBeacon CurrentBeacon => _beacon;

        private PlayerController _player;
        private CrystalBeastBoss _boss;
        private ExtractionBeacon _beacon;

        private bool _victoryModalOpen;
        private bool _dropInBannerTriggered;
        private bool _bossDefeatHandled;
        private bool _wasExtracting;
        private float _lastExtractionProgress;
        private float _lastBeaconDist;
        private float _dropInElapsed;
        private float _nextSceneScanTime;
        private float _nextStalkerScanTime;

        private int _lastKnownCarried;
        private int _lastKnownStashed;

        // Track CrystalStalkerEnemy deaths without modifying CrystalStalkerEnemy.cs
        private readonly HashSet<int> _countedDeadStalkers = new HashSet<int>();

        // ---- Onboarding objective chain: 1) Clear Patrols -> 2) Ascendant Knight -> 3) Extraction ----
        public const int PatrolClearGoal = 6;
        private readonly Dictionary<int, Component> _patrolRoster = new Dictionary<int, Component>();
        private readonly HashSet<int> _defeatedPatrols = new HashSet<int>();
        private readonly List<int> _patrolScratch = new List<int>();
        private bool _patrolRosterLocked;
        private float _patrolLockAt;
        private int _patrolAliveCount;
        private bool _patrolsCleared;
        private int _lastObjectiveStep = -1;
        private Transform _nearestPatrol;
        private float _nextPatrolScanTime;

        // Tall objective sky-beams (visual 3D landmarks)
        private GameObject _beaconGuideBeam;
        private GameObject _bossGuideBeam;
        private Material _goldBeamMat;
        private Material _cyanBeamMat;

        // ---- Extraction spawn control: no ambush when extraction starts; gradual repopulation after free roam begins ----
        public const float RepopulateMinInterval = 12f;
        public const float RepopulateMaxInterval = 18f;
        public const float RepopulateMinDistance = 28f;
        public const float RepopulateMaxDistance = 45f;
        public const int RepopulateMaxAlive = 6;
        private readonly HashSet<int> _knownEnemyIds = new HashSet<int>();
        private readonly List<GameObject> _repopulatedEnemies = new List<GameObject>();
        private bool _suppressExtractionSpawns;
        private bool _repopulationActive;
        private float _nextRepopulateTime;
        private int _repopulateCounter;

        // Sleek mission banner state (Drop-In & Boss Defeated)
        private string _bannerSubtitle = string.Empty;
        private bool _bannerIsBriefing;
        private string _bannerKicker = string.Empty;
        private string _bannerHeadline = string.Empty;
        private Color _bannerAccent = Color.cyan;
        private float _bannerTimer;
        private float _bannerDuration = 3.8f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            EnsureInstance();
        }

        public static ExpeditionFlowManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            GameObject go = new GameObject("ExpeditionFlowManager");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<ExpeditionFlowManager>();
            return Instance;
        }

        public static void NotifyEnemyDefeated()
        {
            if (Instance != null)
            {
                Instance.EnemiesDefeated++;
            }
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
        }

        private void Start()
        {
            ResetPatrolTracking();
            RefreshSceneRefs();
            SyncWorldSeed();
            SnapshotInventoryBaseline();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                if (_victoryModalOpen)
                {
                    Time.timeScale = 1f;
                }
                Instance = null;
            }
        }

        public void NotifyWorldGenerated(int seed)
        {
            CurrentWorldSeed = seed;
            CurrentPhase = ExpeditionPhase.DropIn;
            EnemiesDefeated = 0;
            BossPartsBroken = 0;
            RunElapsedSeconds = 0f;
            LootCollectedCount = 0;
            LastExtractedCount = 0;
            FreeRoamUnlocked = false;

            _dropInBannerTriggered = false;
            _bossDefeatHandled = false;
            _wasExtracting = false;
            _lastExtractionProgress = 0f;
            _lastBeaconDist = 999f;
            _dropInElapsed = 0f;
            _countedDeadStalkers.Clear();
            ResetPatrolTracking();
            ResetExtractionSpawnControl();

            if (_victoryModalOpen)
            {
                _victoryModalOpen = false;
                Time.timeScale = 1f;
            }

            _bannerTimer = 0f;
            RefreshSceneRefs();
            SnapshotInventoryBaseline();
        }

        private void ResetPatrolTracking()
        {
            _patrolRoster.Clear();
            _defeatedPatrols.Clear();
            _patrolRosterLocked = false;
            _patrolLockAt = Time.time + 2.2f;
            _patrolAliveCount = 0;
            _patrolsCleared = false;
            _nearestPatrol = null;
            _lastObjectiveStep = -1;
            _nextPatrolScanTime = 0f;
        }

        /// <summary>0 = clear patrols, 1 = hunt the Ascendant Knight, 2 = extract, 3 = complete.</summary>
        public int ObjectiveStep
        {
            get
            {
                if (CurrentPhase == ExpeditionPhase.Victory || FreeRoamUnlocked) return 3;
                if (_bossDefeatHandled || CurrentPhase == ExpeditionPhase.ExtractReady || CurrentPhase == ExpeditionPhase.Extracting) return 2;
                if (!_patrolsCleared) return 0;
                return 1;
            }
        }

        public int PatrolsDefeated => Mathf.Min(_defeatedPatrols.Count, PatrolGoal);
        public int PatrolGoal
        {
            get
            {
                if (!_patrolRosterLocked) return PatrolClearGoal;
                return Mathf.Clamp(_patrolRoster.Count, 1, PatrolClearGoal);
            }
        }

        private static bool IsExtractionWaveEnemy(Component c)
        {
            return c != null && c.gameObject.name.StartsWith("ExtractionStalker_", System.StringComparison.Ordinal);
        }

        private void ConsiderPatrol(Component c, bool dead, Vector3 playerPos, ref float bestDist)
        {
            if (c == null || !c.gameObject.activeInHierarchy) return;
            if (IsExtractionWaveEnemy(c)) return;
            if (c.gameObject.name.IndexOf("Template", System.StringComparison.OrdinalIgnoreCase) >= 0) return;

            int id = c.GetInstanceID();
            if (!_patrolRosterLocked)
            {
                if (!dead) _patrolRoster[id] = c;
                return;
            }

            if (dead)
            {
                if (_patrolRoster.ContainsKey(id)) _defeatedPatrols.Add(id);
                return;
            }

            // Late arrivals (e.g. enemies spawned after the roster locked) join the roster while the patrol objective is live.
            if (!_patrolRoster.ContainsKey(id) && !_patrolsCleared) _patrolRoster[id] = c;
            if (_defeatedPatrols.Contains(id)) return;

            _patrolAliveCount++;
            float d = (c.transform.position - playerPos).sqrMagnitude;
            if (d < bestDist)
            {
                bestDist = d;
                _nearestPatrol = c.transform;
            }
        }

        private void ScanPatrols()
        {
            if (Time.time < _nextPatrolScanTime) return;
            _nextPatrolScanTime = Time.time + 0.3f;

            Vector3 playerPos = _player != null ? _player.transform.position : Vector3.zero;
            float bestDist = float.MaxValue;
            _nearestPatrol = null;
            _patrolAliveCount = 0;

            if (!_patrolRosterLocked && Time.time >= _patrolLockAt)
            {
                _patrolRosterLocked = true;
            }

            // Roster members that were destroyed (death dissolve finished) count as defeated.
            if (_patrolRosterLocked)
            {
                _patrolScratch.Clear();
                foreach (KeyValuePair<int, Component> kv in _patrolRoster)
                {
                    if (kv.Value == null) _patrolScratch.Add(kv.Key);
                }
                for (int i = 0; i < _patrolScratch.Count; i++) _defeatedPatrols.Add(_patrolScratch[i]);
            }

#if UNITY_2023_1_OR_NEWER
            CrystalStalkerEnemy[] stalkers = FindObjectsByType<CrystalStalkerEnemy>(FindObjectsSortMode.None);
            SolarBruteEnemy[] brutes = FindObjectsByType<SolarBruteEnemy>(FindObjectsSortMode.None);
            VoidSniperEnemy[] snipers = FindObjectsByType<VoidSniperEnemy>(FindObjectsSortMode.None);
            ArcSwarmDroneEnemy[] drones = FindObjectsByType<ArcSwarmDroneEnemy>(FindObjectsSortMode.None);
#else
            CrystalStalkerEnemy[] stalkers = FindObjectsOfType<CrystalStalkerEnemy>();
            SolarBruteEnemy[] brutes = FindObjectsOfType<SolarBruteEnemy>();
            VoidSniperEnemy[] snipers = FindObjectsOfType<VoidSniperEnemy>();
            ArcSwarmDroneEnemy[] drones = FindObjectsOfType<ArcSwarmDroneEnemy>();
#endif
            for (int i = 0; i < stalkers.Length; i++) if (stalkers[i] != null) ConsiderPatrol(stalkers[i], stalkers[i].isDead, playerPos, ref bestDist);
            for (int i = 0; i < brutes.Length; i++) if (brutes[i] != null) ConsiderPatrol(brutes[i], brutes[i].isDead, playerPos, ref bestDist);
            for (int i = 0; i < snipers.Length; i++) if (snipers[i] != null) ConsiderPatrol(snipers[i], snipers[i].isDead, playerPos, ref bestDist);
            for (int i = 0; i < drones.Length; i++) if (drones[i] != null) ConsiderPatrol(drones[i], drones[i].isDead, playerPos, ref bestDist);

            if (_patrolRosterLocked && !_patrolsCleared)
            {
                bool quotaMet = _defeatedPatrols.Count >= PatrolGoal;
                bool noneLeft = _patrolAliveCount == 0 && _patrolRoster.Count > 0;
                if (quotaMet || noneLeft)
                {
                    _patrolsCleared = true;
                }
            }
        }

        /// <summary>Structured tracker data for the HUD objective panel.</summary>
        public void GetObjectiveTrackerInfo(out string header, out string instruction, out string hint, out Color accent, out bool hasDistance, out float distanceMeters)
        {
            int step = ObjectiveStep;
            hasDistance = false;
            distanceMeters = 0f;
            Vector3 target;
            string label;
            Color c;
            if (TryGetObjectiveWorldPosition(out target, out label, out c) && _player != null)
            {
                hasDistance = true;
                Vector3 a = _player.transform.position;
                distanceMeters = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(target.x, target.z));
            }

            bool novaReady = _player != null && _player.NovaCooldownRemaining <= 0.05f;

            switch (step)
            {
                case 0:
                    header = "OBJECTIVE 1 / 3";
                    instruction = $"Eliminate Enemy Patrols ({PatrolsDefeated} / {PatrolGoal})";
                    hint = "Follow the diamond waypoint marker to the nearest patrol";
                    accent = AstralUITheme.Cyan;
                    break;
                case 1:
                    header = "OBJECTIVE 2 / 3";
                    instruction = "Hunt & Defeat the Ascendant Knight";
                    hint = novaReady
                        ? "Nova Bomb ready — press [F] to unleash it on the Knight"
                        : "Follow the cyan sky-beam and diamond marker to the Knight";
                    accent = AstralUITheme.Cyan;
                    break;
                case 2:
                    header = "OBJECTIVE 3 / 3";
                    accent = AstralUITheme.Gold;
                    if (CurrentPhase == ExpeditionPhase.Extracting && _beacon != null)
                    {
                        instruction = $"Hold Inside the Extraction Beacon ({Mathf.RoundToInt(Mathf.Clamp01(_beacon.ExtractionProgress) * 100f)}%)";
                        hint = "Stay inside the golden sky beam until extraction completes";
                    }
                    else if (_beacon != null && _beacon.PlayerInRange)
                    {
                        instruction = "Call Extraction at the Beacon";
                        hint = "Hold [X] to call extraction, then stand inside the golden sky beam";
                    }
                    else
                    {
                        instruction = "Reach the Extraction Beacon";
                        hint = "Follow the golden sky beam, then hold [X] at the beacon to extract";
                    }
                    break;
                default:
                    header = "EXPEDITION COMPLETE";
                    instruction = "Extraction Complete!";
                    hint = FreeRoamUnlocked ? "Free roam — press [ESC] to deploy a new expedition" : "All loot secured to your permanent stash";
                    accent = AstralUITheme.Gold;
                    hasDistance = false;
                    break;
            }
        }

        public bool TryGetObjectiveWorldPosition(out Vector3 worldPos, out string label, out Color accent)
        {
            worldPos = Vector3.zero;
            label = string.Empty;
            accent = AstralUITheme.Cyan;

            if (_boss == null || _beacon == null) RefreshSceneRefs();

            int step = ObjectiveStep;
            if (step == 0)
            {
                if (_nearestPatrol != null)
                {
                    worldPos = _nearestPatrol.position + Vector3.up * 2.6f;
                    label = "PATROL";
                    accent = AstralUITheme.Coral;
                    return true;
                }
                if (_boss != null && !_boss.isDead)
                {
                    worldPos = _boss.transform.position + Vector3.up * 4.6f;
                    label = "ASCENDANT KNIGHT";
                    accent = AstralUITheme.Cyan;
                    return true;
                }
            }

            switch (CurrentPhase)
            {
                case ExpeditionPhase.DropIn:
                case ExpeditionPhase.HuntApex:
                    if (_boss != null && !_boss.isDead)
                    {
                        worldPos = _boss.transform.position + Vector3.up * 4.6f;
                        label = "ASCENDANT KNIGHT";
                        accent = AstralUITheme.Cyan;
                        return true;
                    }
                    if (_beacon != null)
                    {
                        worldPos = _beacon.transform.position + Vector3.up * 3.6f;
                        label = "EXTRACT";
                        accent = AstralUITheme.Gold;
                        return true;
                    }
                    return false;

                case ExpeditionPhase.ExtractReady:
                    if (_beacon != null)
                    {
                        worldPos = _beacon.transform.position + Vector3.up * 3.6f;
                        label = "EXTRACT";
                        accent = AstralUITheme.Gold;
                        return true;
                    }
                    return false;

                case ExpeditionPhase.Extracting:
                    if (_beacon != null)
                    {
                        worldPos = _beacon.transform.position + Vector3.up * 3.6f;
                        label = "HOLD ZONE";
                        accent = AstralUITheme.Gold;
                        return true;
                    }
                    return false;

                default:
                    return false;
            }
        }

        public string GetObjectivePillText(out Color accent)
        {
            switch (CurrentPhase)
            {
                case ExpeditionPhase.DropIn:
                case ExpeditionPhase.HuntApex:
                    accent = AstralUITheme.Cyan;
                    return ObjectiveStep == 0 ? "OBJECTIVE: CLEAR ENEMY PATROLS" : "OBJECTIVE: HUNT THE ASCENDANT KNIGHT";
                case ExpeditionPhase.ExtractReady:
                    accent = AstralUITheme.Gold;
                    return "OBJECTIVE: CALL EXTRACTION";
                case ExpeditionPhase.Extracting:
                    accent = AstralUITheme.Gold;
                    return "OBJECTIVE: HOLD DROP ZONE";
                case ExpeditionPhase.Victory:
                    accent = AstralUITheme.Gold;
                    return "EXPEDITION COMPLETE  //  FREE ROAM";
                default:
                    accent = AstralUITheme.Cyan;
                    return "OBJECTIVE: HUNT THE ASCENDANT KNIGHT";
            }
        }

        private void Update()
        {
            if (_victoryModalOpen)
            {
                if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                return;
            }

            if (Time.unscaledTime >= _nextSceneScanTime)
            {
                _nextSceneScanTime = Time.unscaledTime + 1.0f;
                if (_player == null || _boss == null || _beacon == null)
                {
                    RefreshSceneRefs();
                }
                SyncWorldSeed();
            }

            bool inMainMenu = GameMenuManager.Instance != null && GameMenuManager.Instance.CurrentState == GameState.MainMenu;
            bool isPaused = GameMenuManager.Instance != null && GameMenuManager.Instance.CurrentState == GameState.Paused;
            SuppressExtractionStartSpawns();

            if (inMainMenu)
            {
                if (_bossGuideBeam != null) _bossGuideBeam.SetActive(false);
                if (_beaconGuideBeam != null) _beaconGuideBeam.SetActive(false);
                return;
            }
            if (isPaused) return;

            float dt = Mathf.Min(Time.deltaTime, 0.1f);

            // Trigger Drop-In banner as soon as the player enters active gameplay
            if (!_dropInBannerTriggered)
            {
                _dropInBannerTriggered = true;
                CurrentPhase = ExpeditionPhase.DropIn;
                _dropInElapsed = 0f;
                ShowMissionBanner(
                    "EXPEDITION: ASTRAL FRONTIER",
                    "DROP-IN  //  OUTPOST LANDING ZONE",
                    AstralUITheme.Cyan,
                    6.4f,
                    "Clear enemy patrols, defeat the Ascendant Knight, and reach the Extraction Beacon.");
                _lastObjectiveStep = ObjectiveStep;
            }

            if (_bannerTimer > 0f)
            {
                _bannerTimer = Mathf.Max(0f, _bannerTimer - Time.unscaledDeltaTime);
            }

            if (CurrentPhase != ExpeditionPhase.Victory)
            {
                RunElapsedSeconds += dt;
            }

            if (CurrentPhase == ExpeditionPhase.DropIn)
            {
                _dropInElapsed += dt;
                if (_dropInElapsed >= 3.8f)
                {
                    CurrentPhase = _bossDefeatHandled ? ExpeditionPhase.ExtractReady : ExpeditionPhase.HuntApex;
                }
            }

            ScanPatrols();
            TrackObjectiveTransitions();
            UpdateObjectiveSkyBeams();

            TrackLootProgress();
            TrackBossProgress();
            TrackStalkerKills();
            TrackExtractionProgress();
        }

        private void TrackLootProgress()
        {
            int curCarried = GetCurrentCarriedTotal();
            int curStashed = GetCurrentStashedTotal();

            if (curCarried > _lastKnownCarried)
            {
                LootCollectedCount += (curCarried - _lastKnownCarried);
            }
            else if (curStashed > _lastKnownStashed)
            {
                int gained = curStashed - _lastKnownStashed;
                LastExtractedCount = Mathf.Max(LastExtractedCount, gained);
            }

            _lastKnownCarried = curCarried;
            _lastKnownStashed = curStashed;
        }

        private void TrackBossProgress()
        {
            if (_boss == null) return;

            int broken = 0;
            if (_boss.breakableParts != null)
            {
                for (int i = 0; i < _boss.breakableParts.Count; i++)
                {
                    if (_boss.breakableParts[i] != null && _boss.breakableParts[i].isBroken)
                    {
                        broken++;
                    }
                }
            }
            if (broken > BossPartsBroken) BossPartsBroken = broken;

            if (_boss.isDead && !_bossDefeatHandled)
            {
                _bossDefeatHandled = true;
                EnemiesDefeated++;

                // Guarantee an extractable Apex Trophy so the Extraction Beacon can always be activated
                if (InventoryManager.Instance != null)
                {
                    InventoryManager.Instance.AddCarriedItem(new InventoryItem(
                        "Apex Guardian Core",
                        LootRarity.Exotic,
                        ItemCategory.MonsterPart,
                        "Expedition Trophy • Apex Guardian",
                        "Crystalline heart recovered from the defeated Apex Guardian. Extract at the Drop Zone to secure.",
                        1,
                        0f));
                }

                if (CurrentPhase != ExpeditionPhase.Extracting && CurrentPhase != ExpeditionPhase.Victory)
                {
                    CurrentPhase = ExpeditionPhase.ExtractReady;
                }

                ShowMissionBanner(
                    "OBJECTIVE COMPLETE",
                    "BOSS DEFEATED — PROCEED TO EXTRACTION BEACON",
                    AstralUITheme.Gold,
                    4.6f);
                _lastObjectiveStep = 2;
                PersonaAudioDirector.PlayUISkillUnlock();
            }
        }

        private void TrackStalkerKills()
        {
            if (Time.unscaledTime < _nextStalkerScanTime) return;
            _nextStalkerScanTime = Time.unscaledTime + 0.5f;

#if UNITY_2023_1_OR_NEWER
            CrystalStalkerEnemy[] stalkers = FindObjectsByType<CrystalStalkerEnemy>(FindObjectsSortMode.None);
#else
            CrystalStalkerEnemy[] stalkers = FindObjectsOfType<CrystalStalkerEnemy>();
#endif
            for (int i = 0; i < stalkers.Length; i++)
            {
                CrystalStalkerEnemy st = stalkers[i];
                if (st != null && st.isDead)
                {
                    int id = st.GetInstanceID();
                    if (_countedDeadStalkers.Add(id))
                    {
                        EnemiesDefeated++;
                    }
                }
            }
        }

        private void TrackExtractionProgress()
        {
            if (_beacon == null) return;

            if (_beacon.IsExtracting)
            {
                _wasExtracting = true;
                _lastExtractionProgress = Mathf.Max(_lastExtractionProgress, _beacon.ExtractionProgress);
                if (_player != null)
                {
                    _lastBeaconDist = Vector3.Distance(_player.transform.position, _beacon.transform.position);
                }
                if (CurrentPhase != ExpeditionPhase.Victory)
                {
                    CurrentPhase = ExpeditionPhase.Extracting;
                }
            }
            else if (_wasExtracting)
            {
                _wasExtracting = false;
                bool stayedInZone = _lastBeaconDist <= _beacon.extractionZoneRadius + 1.25f;
                bool finishedCountdown = _lastExtractionProgress >= 0.82f;
                _lastExtractionProgress = 0f;

                if (stayedInZone && finishedCountdown)
                {
                    TriggerVictory();
                }
                else if (CurrentPhase != ExpeditionPhase.Victory)
                {
                    CurrentPhase = _bossDefeatHandled ? ExpeditionPhase.ExtractReady : ExpeditionPhase.HuntApex;
                }
            }
        }

        public void TriggerVictory()
        {
            CurrentPhase = ExpeditionPhase.Victory;
            _victoryModalOpen = true;
            _bannerTimer = 0f;

            // Close any gameplay overlay that was open when extraction completed
            InventoryUI.Close(false);
            ControlsMenuUI.Close(false);
            PlayerController vp = _player != null ? _player : FindFirstObjectByType<PlayerController>();
            if (vp != null)
            {
                SkillTreeManager st = vp.GetComponent<SkillTreeManager>();
                if (st != null) st.isOpen = false;
                FateWheelGambling fw = vp.GetComponent<FateWheelGambling>();
                if (fw != null) fw.isOpen = false;
            }

            // Secure any remaining carried loot into permanent Stash
            int bankedParts = _player != null ? _player.BankCarriedParts() : 0;
            int bankedItems = InventoryManager.Instance != null ? InventoryManager.Instance.ExtractAllCarriedLoot() : 0;
            int securedTotal = bankedParts + bankedItems;
            LastExtractedCount = Mathf.Max(LastExtractedCount, securedTotal);
            if (LastExtractedCount == 0 && LootCollectedCount > 0)
            {
                LastExtractedCount = LootCollectedCount;
            }

            PersonaAudioDirector.PlayUIFateWheelWin();
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void LateUpdate()
        {
            // EnemyVarietyDirector adds its extraction reinforcements during Update; cull them at the end of the frame.
            SuppressExtractionStartSpawns();
            UpdatePostExtractionRepopulation();
        }

        /// <summary>
        /// True only during post-extraction Free Roam while no extraction is running and the victory modal is closed.
        /// The boss uses this (plus its own 120s cooldown) to decide when it may return.
        /// </summary>
        public static bool IsBossRespawnAllowed()
        {
            ExpeditionFlowManager m = Instance;
            if (m == null) return false;
            if (!m.FreeRoamUnlocked || m._victoryModalOpen) return false;
            if (m.CurrentPhase == ExpeditionPhase.Extracting) return false;
            if (m._beacon != null && m._beacon.IsExtracting) return false;
            if (!GameMenuManager.IsGameplayActive) return false;
            return true;
        }

        private void ResetExtractionSpawnControl()
        {
            _knownEnemyIds.Clear();
            _repopulatedEnemies.Clear();
            _suppressExtractionSpawns = false;
            _repopulationActive = false;
            _nextRepopulateTime = 0f;
            _repopulateCounter = 0;
        }

        private static void CollectEnemies(List<Component> outList)
        {
            outList.Clear();
#if UNITY_2023_1_OR_NEWER
            outList.AddRange(FindObjectsByType<CrystalStalkerEnemy>(FindObjectsInactive.Exclude, FindObjectsSortMode.None));
            outList.AddRange(FindObjectsByType<SolarBruteEnemy>(FindObjectsInactive.Exclude, FindObjectsSortMode.None));
            outList.AddRange(FindObjectsByType<VoidSniperEnemy>(FindObjectsInactive.Exclude, FindObjectsSortMode.None));
            outList.AddRange(FindObjectsByType<ArcSwarmDroneEnemy>(FindObjectsInactive.Exclude, FindObjectsSortMode.None));
#else
            outList.AddRange(FindObjectsOfType<CrystalStalkerEnemy>());
            outList.AddRange(FindObjectsOfType<SolarBruteEnemy>());
            outList.AddRange(FindObjectsOfType<VoidSniperEnemy>());
            outList.AddRange(FindObjectsOfType<ArcSwarmDroneEnemy>());
#endif
        }

        private readonly List<Component> _enemyScratch = new List<Component>();

        /// <summary>
        /// Activating the extraction beacon used to instantly spawn 3 Crystal Stalkers (ExtractionBeacon)
        /// plus 1 Solar Brute, 1 Void Sniper and 2 Arc Drones (EnemyVarietyDirector) on top of the player.
        /// Disable the beacon's own wave and remove any enemy that appears while extraction is running,
        /// without touching enemies that already existed before extraction started.
        /// </summary>
        private void SuppressExtractionStartSpawns()
        {
            if (_beacon == null) RefreshSceneRefs();
            if (_beacon != null && _beacon.extractionWaveCount != 0)
            {
                _beacon.extractionWaveCount = 0;
            }

            bool extracting = _beacon != null && _beacon.IsExtracting;
            CollectEnemies(_enemyScratch);

            if (!extracting && !_suppressExtractionSpawns)
            {
                _knownEnemyIds.Clear();
                for (int i = 0; i < _enemyScratch.Count; i++)
                {
                    if (_enemyScratch[i] != null) _knownEnemyIds.Add(_enemyScratch[i].gameObject.GetInstanceID());
                }
                return;
            }

            if (extracting) _suppressExtractionSpawns = true;

            for (int i = 0; i < _enemyScratch.Count; i++)
            {
                Component c = _enemyScratch[i];
                if (c == null) continue;
                GameObject go = c.gameObject;
                if (_knownEnemyIds.Contains(go.GetInstanceID())) continue;
                if (go.name.IndexOf("Template", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                Destroy(go);
            }

            if (!extracting)
            {
                // Extraction finished or was canceled: stop suppressing and re-baseline.
                _suppressExtractionSpawns = false;
            }
        }

        private void BeginPostExtractionRepopulation()
        {
            _repopulationActive = true;
            _nextRepopulateTime = Time.time + UnityEngine.Random.Range(RepopulateMinInterval, RepopulateMaxInterval);
        }

        private int CountAliveRepopulated()
        {
            int alive = 0;
            for (int i = _repopulatedEnemies.Count - 1; i >= 0; i--)
            {
                GameObject go = _repopulatedEnemies[i];
                if (go == null)
                {
                    _repopulatedEnemies.RemoveAt(i);
                    continue;
                }
                CrystalStalkerEnemy st = go.GetComponent<CrystalStalkerEnemy>();
                SolarBruteEnemy br = go.GetComponent<SolarBruteEnemy>();
                VoidSniperEnemy sn = go.GetComponent<VoidSniperEnemy>();
                ArcSwarmDroneEnemy dr = go.GetComponent<ArcSwarmDroneEnemy>();
                bool dead = (st != null && st.isDead) || (br != null && br.isDead) || (sn != null && sn.isDead) || (dr != null && dr.isDead);
                if (!dead) alive++;
            }
            return alive;
        }

        /// <summary>After extraction, during Free Roam, patrol enemies trickle back one at a time at a safe distance.</summary>
        private void UpdatePostExtractionRepopulation()
        {
            if (!_repopulationActive || !FreeRoamUnlocked || _victoryModalOpen) return;
            if (!GameMenuManager.IsGameplayActive) return;
            if (_beacon != null && _beacon.IsExtracting) return;
            if (_player == null) return;
            if (Time.time < _nextRepopulateTime) return;

            _nextRepopulateTime = Time.time + UnityEngine.Random.Range(RepopulateMinInterval, RepopulateMaxInterval);
            if (CountAliveRepopulated() >= RepopulateMaxAlive) return;

            Vector3 playerPos = _player.transform.position;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float dist = UnityEngine.Random.Range(RepopulateMinDistance, RepopulateMaxDistance);
                Vector3 desired = playerPos + new Vector3(Mathf.Cos(ang) * dist, 0.3f, Mathf.Sin(ang) * dist);
                Vector3 safe = CollisionUtility.FindSafeGroundPosition(desired, 0.6f, 1.4f, null, 5.0f);

                Vector3 flat = safe - playerPos;
                float dy = Mathf.Abs(flat.y);
                flat.y = 0f;
                float d = flat.magnitude;
                // Reject spots that snapped somewhere unsafe (off the island, too close, or on another level).
                if (d < RepopulateMinDistance - 4f || d > RepopulateMaxDistance + 6f || dy > 9f) continue;

                GameObject spawned = SpawnRepopulatedPatrol(safe);
                if (spawned != null)
                {
                    _repopulatedEnemies.Add(spawned);
                    _knownEnemyIds.Add(spawned.GetInstanceID());
                }
                return;
            }
        }

        private GameObject SpawnRepopulatedPatrol(Vector3 pos)
        {
            _repopulateCounter++;
            Quaternion rot = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
            int kind = _repopulateCounter % 4; // mostly Crystal Stalkers, with occasional variety
            GameObject go = null;

            GameObject template = _beacon != null ? _beacon.stalkerTemplate : null;
            if ((kind != 3 || template == null) && template != null)
            {
                go = Instantiate(template, pos, rot);
                go.name = "FreeRoamPatrol_Stalker_" + _repopulateCounter;
                go.SetActive(true);
            }
            else
            {
                switch (_repopulateCounter % 3)
                {
                    case 0:
                        ArcSwarmDroneEnemy drone = ArcSwarmDroneEnemy.Spawn(pos, null);
                        go = drone != null ? drone.gameObject : null;
                        break;
                    case 1:
                        VoidSniperEnemy sniper = VoidSniperEnemy.Spawn(pos, null);
                        go = sniper != null ? sniper.gameObject : null;
                        break;
                    default:
                        SolarBruteEnemy brute = SolarBruteEnemy.Spawn(pos, null);
                        go = brute != null ? brute.gameObject : null;
                        break;
                }
                if (go != null)
                {
                    go.transform.rotation = rot;
                    go.name = "FreeRoamPatrol_" + go.name + "_" + _repopulateCounter;
                }
            }
            return go;
        }

        private void DeployNewExpedition()
        {
            PersonaAudioDirector.PlayUIConfirm();
            _victoryModalOpen = false;
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            if (ProceduralWorldGenerator.Instance != null)
            {
                ProceduralWorldGenerator.Instance.GenerateNewRandomWorld();
            }
            else if (GameMenuManager.Instance != null)
            {
                GameMenuManager.Instance.RestartExpedition();
            }
            else
            {
                NotifyWorldGenerated(UnityEngine.Random.Range(100000, 999999));
            }
        }

        private void ContinueFreeRoam()
        {
            PersonaAudioDirector.PlayUIBack();
            _victoryModalOpen = false;
            FreeRoamUnlocked = true;
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            if (_player != null)
            {
                _player.ShowNotification("FREE ROAM ACTIVE — Explore the frontier or press [ESC] to deploy a new world.");
            }
            BeginPostExtractionRepopulation();
        }

        private void TrackObjectiveTransitions()
        {
            int step = ObjectiveStep;
            if (_lastObjectiveStep < 0)
            {
                _lastObjectiveStep = step;
                return;
            }
            if (step == _lastObjectiveStep) return;

            int prev = _lastObjectiveStep;
            _lastObjectiveStep = step;

            if (step == 1 && prev == 0)
            {
                ShowMissionBanner("OBJECTIVE 2 / 3", "OBJECTIVE COMPLETE — HUNT THE ASCENDANT KNIGHT", AstralUITheme.Cyan, 4.4f);
                PersonaAudioDirector.PlayUISkillUnlock();
            }
            else if (step == 2 && prev < 2 && !_bossDefeatHandled)
            {
                ShowMissionBanner("OBJECTIVE 3 / 3", "PROCEED TO EXTRACTION BEACON", AstralUITheme.Gold, 4.4f);
            }
        }

        // ------------------------------------------------------------------
        // Tall objective sky-beams: cyan over the Ascendant Knight arena during the boss hunt,
        // gold over the Extraction Beacon once extraction is the active objective (and during free roam).
        // ------------------------------------------------------------------
        private void UpdateObjectiveSkyBeams()
        {
            int step = ObjectiveStep;
            bool bossActive = step == 1 && _boss != null && !_boss.isDead && _boss.gameObject.activeInHierarchy;
            bool beaconActive = _beacon != null && (step == 2 || (step == 3 && FreeRoamUnlocked));

            if (bossActive)
            {
                if (_bossGuideBeam == null) _bossGuideBeam = CreateSkyBeam("BossArenaGuideSkyBeam", GetCyanBeamMaterial());
                PlaceSkyBeam(_bossGuideBeam, _boss.transform.position, 0.9f);
            }
            else if (_bossGuideBeam != null)
            {
                _bossGuideBeam.SetActive(false);
            }

            if (beaconActive)
            {
                if (_beaconGuideBeam == null) _beaconGuideBeam = CreateSkyBeam("ExtractionGuideSkyBeam", GetGoldBeamMaterial());
                PlaceSkyBeam(_beaconGuideBeam, _beacon.transform.position, CurrentPhase == ExpeditionPhase.Extracting ? 1.35f : 1f);
            }
            else if (_beaconGuideBeam != null)
            {
                _beaconGuideBeam.SetActive(false);
            }
        }

        private static void PlaceSkyBeam(GameObject beam, Vector3 basePos, float widthMul)
        {
            if (beam == null) return;
            if (!beam.activeSelf) beam.SetActive(true);
            const float height = 140f;
            float pulse = 1f + Mathf.Sin(Time.time * 2.4f) * 0.08f;
            beam.transform.position = basePos + Vector3.up * (height * 0.5f - 0.5f);
            beam.transform.rotation = Quaternion.identity;
            beam.transform.localScale = new Vector3(1.1f * widthMul * pulse, height * 0.5f, 1.1f * widthMul * pulse);
        }

        private GameObject CreateSkyBeam(string name, Material mat)
        {
            GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beam.name = name;
            Collider col = beam.GetComponent<Collider>();
            if (col != null) Destroy(col);
            Renderer r = beam.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return beam;
        }

        private Material GetGoldBeamMaterial()
        {
            if (_goldBeamMat == null) _goldBeamMat = CreateBeamMaterial(new Color(1f, 0.78f, 0.26f, 0.42f));
            return _goldBeamMat;
        }

        private Material GetCyanBeamMaterial()
        {
            if (_cyanBeamMat == null) _cyanBeamMat = CreateBeamMaterial(new Color(0.20f, 0.86f, 1f, 0.36f));
            return _cyanBeamMat;
        }

        private static Material CreateBeamMaterial(Color col)
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Unlit/Color")
                ?? Shader.Find("Standard");
            Material m = new Material(unlit);
            m.color = col;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 1f);
            if (m.HasProperty("_SrcBlend")) m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            if (m.HasProperty("_ZWrite")) m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 3000;
            return m;
        }

        private void ShowMissionBanner(string kicker, string headline, Color accent, float duration, string subtitle = null)
        {
            _bannerSubtitle = subtitle ?? string.Empty;
            _bannerIsBriefing = !string.IsNullOrEmpty(subtitle);
            _bannerKicker = kicker;
            _bannerHeadline = headline;
            _bannerAccent = accent;
            _bannerDuration = Mathf.Max(1.0f, duration);
            _bannerTimer = _bannerDuration;
        }

        private void RefreshSceneRefs()
        {
#if UNITY_2023_1_OR_NEWER
            _player = FindFirstObjectByType<PlayerController>();
            _boss = FindFirstObjectByType<CrystalBeastBoss>();
            _beacon = FindFirstObjectByType<ExtractionBeacon>();
#else
            _player = FindObjectOfType<PlayerController>();
            _boss = FindObjectOfType<CrystalBeastBoss>();
            _beacon = FindObjectOfType<ExtractionBeacon>();
#endif
        }

        private void SyncWorldSeed()
        {
            if (ProceduralWorldGenerator.Instance != null)
            {
                CurrentWorldSeed = ProceduralWorldGenerator.Instance.currentSeed;
            }
        }

        private void SnapshotInventoryBaseline()
        {
            _lastKnownCarried = GetCurrentCarriedTotal();
            _lastKnownStashed = GetCurrentStashedTotal();
        }

        private int GetCurrentCarriedTotal()
        {
            int inv = InventoryManager.Instance != null ? InventoryManager.Instance.GetTotalCarriedCount() : 0;
            int parts = _player != null && _player.carriedParts != null ? _player.carriedParts.Count : 0;
            return inv + parts;
        }

        private int GetCurrentStashedTotal()
        {
            int inv = InventoryManager.Instance != null ? InventoryManager.Instance.GetTotalStashedCount() : 0;
            int parts = _player != null && _player.stashedParts != null ? _player.stashedParts.Count : 0;
            return inv + parts;
        }

        private static string FormatTime(float seconds)
        {
            int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            int mins = total / 60;
            int secs = total % 60;
            return $"{mins:00}:{secs:00}";
        }

        // ------------------------------------------------------------------
        // GUI: Mission-Start Banner & Expedition Complete Victory Modal
        // ------------------------------------------------------------------
        private void OnGUI()
        {
            if (GameMenuManager.Instance != null && GameMenuManager.Instance.CurrentState == GameState.MainMenu)
            {
                return;
            }

            if (!_victoryModalOpen && _bannerTimer <= 0.01f) return;

            GUI.depth = -10;
            AstralUITheme.BeginScaledGUI(out float vw, out float vh);

            if (_victoryModalOpen)
            {
                DrawVictoryModal(vw, vh);
            }
            else if (_bannerTimer > 0.01f)
            {
                bool isPaused = GameMenuManager.Instance != null && GameMenuManager.Instance.CurrentState == GameState.Paused;
                if (!isPaused)
                {
                    DrawMissionBanner(vw, vh);
                }
            }

            AstralUITheme.EndScaledGUI();
        }

        private void DrawMissionBanner(float vw, float vh)
        {
            float elapsed = _bannerDuration - _bannerTimer;
            float fadeIn = Mathf.Clamp01(elapsed / 0.35f);
            float fadeOut = Mathf.Clamp01(_bannerTimer / 0.55f);
            float alpha = Mathf.Min(fadeIn, fadeOut);
            if (alpha <= 0.01f) return;

            float w = Mathf.Min(_bannerIsBriefing ? 760f : 680f, vw - AstralUITheme.SafeX(vw) * 2f);
            float h = _bannerIsBriefing ? 104f : 64f;
            float x = (vw - w) * 0.5f;
            float y = AstralUITheme.SafeY(vh) + 86f + (1f - fadeIn) * -10f;

            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);

            Rect box = new Rect(x, y, w, h);
            AstralUITheme.Fill(box, AstralUITheme.WithAlpha(AstralUITheme.Obsidian, 0.78f));
            AstralUITheme.Fill(new Rect(box.x, box.y, box.width, 2f), _bannerAccent);
            AstralUITheme.Fill(new Rect(box.x, box.yMax - 1f, box.width, 1f), AstralUITheme.WithAlpha(_bannerAccent, 0.32f));
            AstralUITheme.DrawCornerBrackets(box, AstralUITheme.WithAlpha(_bannerAccent, 0.85f), 10f, 1.5f);

            if (_bannerIsBriefing)
            {
                AstralUITheme.DrawTracked(
                    new Rect(box.x, box.y + 9f, box.width, 16f),
                    _bannerHeadline,
                    10,
                    AstralUITheme.WithAlpha(_bannerAccent, 0.92f),
                    3.2f,
                    TextAnchor.MiddleCenter,
                    true);

                AstralUITheme.DrawTracked(
                    new Rect(box.x + 14f, box.y + 27f, box.width - 28f, 36f),
                    _bannerKicker,
                    26,
                    AstralUITheme.HealthWhite,
                    3.4f,
                    TextAnchor.MiddleCenter,
                    true);

                AstralUITheme.Fill(new Rect(box.center.x - 90f, box.y + 66f, 180f, 1f), AstralUITheme.WithAlpha(_bannerAccent, 0.55f));

                AstralUITheme.DrawText(
                    new Rect(box.x + 14f, box.y + 70f, box.width - 28f, 26f),
                    _bannerSubtitle,
                    14,
                    AstralUITheme.HealthWhite,
                    TextAnchor.MiddleCenter,
                    false);
            }
            else
            {
                AstralUITheme.DrawTracked(
                    new Rect(box.x, box.y + 8f, box.width, 18f),
                    _bannerKicker,
                    11,
                    _bannerAccent,
                    3.2f,
                    TextAnchor.MiddleCenter,
                    true);

                AstralUITheme.DrawTracked(
                    new Rect(box.x + 14f, box.y + 28f, box.width - 28f, 26f),
                    _bannerHeadline,
                    16,
                    AstralUITheme.HealthWhite,
                    1.8f,
                    TextAnchor.MiddleCenter,
                    true);
            }

            GUI.color = prev;
        }

        private void DrawVictoryModal(float vw, float vh)
        {
            AstralUITheme.DrawScrim(0.74f);

            float pw = Mathf.Min(640f, vw - 64f);
            float ph = 436f;
            Rect panel = new Rect((vw - pw) * 0.5f, (vh - ph) * 0.5f, pw, ph);

            AstralUITheme.DrawGlassPanel(panel, AstralUITheme.Gold, true, 0.94f);

            float pad = 32f;
            float innerW = panel.width - pad * 2f;
            float y = panel.y + 26f;

            // Header kicker + seed pill
            AstralUITheme.DrawTracked(
                new Rect(panel.x + pad, y, innerW - 140f, 18f),
                "MISSION ACCOMPLISHED",
                11,
                AstralUITheme.Gold,
                3.4f,
                TextAnchor.MiddleLeft,
                true);

            string seedTag = CurrentWorldSeed > 0 ? $"SEED #{CurrentWorldSeed}" : "FRONTIER SECTOR";
            float seedW = AstralUITheme.PillWidth(seedTag, 22f);
            AstralUITheme.DrawPill(
                new Rect(panel.xMax - pad - seedW, y - 2f, seedW, 22f),
                seedTag,
                AstralUITheme.Cyan,
                false);

            y += 24f;
            AstralUITheme.DrawTracked(
                new Rect(panel.x + pad, y, innerW, 38f),
                "EXPEDITION COMPLETE",
                28,
                AstralUITheme.HealthWhite,
                2.8f,
                TextAnchor.MiddleLeft,
                true);

            y += 42f;
            AstralUITheme.DrawTex(new Rect(panel.x + pad, y, innerW, 2f), AstralUITheme.CyanGoldRule, Color.white);
            y += 18f;

            // 2x2 Stat Card Grid
            float gap = 14f;
            float cardW = (innerW - gap) * 0.5f;
            float cardH = 82f;

            DrawStatCard(
                new Rect(panel.x + pad, y, cardW, cardH),
                "TIME ELAPSED",
                FormatTime(RunElapsedSeconds),
                "ACTIVE EXPEDITION DURATION",
                AstralUITheme.Cyan);

            DrawStatCard(
                new Rect(panel.x + pad + cardW + gap, y, cardW, cardH),
                "BOSS PARTS BROKEN",
                $"{BossPartsBroken} / 4",
                BossPartsBroken >= 4 ? "FULL ARMOR SHATTER" : "CRYSTAL BEAST WEAKPOINTS",
                AstralUITheme.Violet);

            y += cardH + gap;

            int securedCount = Mathf.Max(LastExtractedCount, LootCollectedCount);
            DrawStatCard(
                new Rect(panel.x + pad, y, cardW, cardH),
                "LOOT EXTRACTED",
                $"{securedCount} SECURED",
                "BANKED TO PERMANENT STASH",
                AstralUITheme.Gold);

            string clearValue = _bossDefeatHandled ? "APEX SLAIN" : "EXTRACTED";
            string clearSub = $"{EnemiesDefeated} HOSTILE{(EnemiesDefeated == 1 ? "" : "S")} DEFEATED";
            DrawStatCard(
                new Rect(panel.x + pad + cardW + gap, y, cardW, cardH),
                "WORLD CLEARED",
                clearValue,
                clearSub,
                _bossDefeatHandled ? AstralUITheme.Gold : AstralUITheme.Cyan);

            // Action Buttons
            float btnY = panel.yMax - 74f;
            float btnH = 44f;
            float btnW = (innerW - gap) * 0.5f;

            if (AstralUITheme.DrawActionButton(
                new Rect(panel.x + pad, btnY, btnW, btnH),
                "DEPLOY NEW EXPEDITION",
                AstralUITheme.Gold,
                true,
                true))
            {
                DeployNewExpedition();
            }

            if (AstralUITheme.DrawActionButton(
                new Rect(panel.x + pad + btnW + gap, btnY, btnW, btnH),
                "CONTINUE FREE ROAM",
                AstralUITheme.Cyan,
                false,
                true))
            {
                ContinueFreeRoam();
            }
        }

        private static void DrawStatCard(Rect r, string label, string value, string sub, Color accent)
        {
            AstralUITheme.DrawCard(r, accent, false);
            AstralUITheme.DrawTracked(
                new Rect(r.x + 16f, r.y + 10f, r.width - 24f, 16f),
                label,
                10,
                AstralUITheme.Slate,
                2.0f,
                TextAnchor.MiddleLeft,
                true);

            AstralUITheme.DrawText(
                new Rect(r.x + 16f, r.y + 28f, r.width - 24f, 28f),
                value,
                22,
                AstralUITheme.HealthWhite,
                TextAnchor.MiddleLeft,
                true);

            AstralUITheme.DrawText(
                new Rect(r.x + 16f, r.y + 56f, r.width - 24f, 16f),
                sub,
                10,
                AstralUITheme.WithAlpha(accent, 0.88f),
                TextAnchor.MiddleLeft,
                false);
        }
    }
}
