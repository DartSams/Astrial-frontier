using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AstralFrontier
{
    /// <summary>
    /// Self-bootstrapping Persona-inspired adaptive music & tactile UI sound director.
    /// Loads all clips automatically from Resources/AstralFrontierAudio/ on Play with zero scene wiring.
    /// </summary>
    public class PersonaAudioDirector : MonoBehaviour
    {
        public enum MusicMood
        {
            None,
            MenuLounge,
            ExploreGroove,
            CombatBoss,
            Boss
        }

        private const string ResourcePrefix = "AstralFrontierAudio/";
        private const float PollInterval = 0.20f;
        private const float CombatCrossfadeInDuration = 0.90f;
        private const float CombatCrossfadeOutDuration = 2.40f;
        private const float DefaultCrossfadeDuration = 1.40f;
        private const float BossCrossfadeDuration = 1.20f;
        private const float CombatCooldownSeconds = 12.0f;
        private const float StalkerCombatRange = 38.0f;
        private const float BossCombatRange = 65.0f;
        private const float PauseDuckMultiplier = 0.45f;
        private const float PauseLowPassCutoff = 1200f;
        private const float NormalLowPassCutoff = 22000f;
        private const int SfxPoolSize = 8;

        public static PersonaAudioDirector Instance { get; private set; }

        [Header("Volumes (scaled by AudioListener.volume)")]
        [Range(0f, 1f)] public float musicVolume = 0.32f;
        [Range(0f, 1f)] public float combatMusicVolume = 0.36f;
        [Range(0f, 1f)] public float bossMusicVolume = 0.38f;
        [Range(0f, 1f)] public float uiSfxVolume = 0.78f;

        // Loaded clips
        private AudioClip _bgmMenuLounge;
        private AudioClip _bgmExploreGroove;
        private AudioClip _bgmCombatBoss;
        private AudioClip _bgmBossTheme;

        private AudioClip _uiHover;
        private AudioClip _uiConfirm;
        private AudioClip _uiBack;
        private AudioClip _uiTabSwitch;
        private AudioClip _uiPauseOpen;
        private AudioClip _uiSkillUnlock;
        private AudioClip _uiFateWheelTick;
        private AudioClip _uiFateWheelWin;
        private AudioClip _sfxLootPickup;
        private AudioClip _sfxPartBreakStinger;

        // Dual-deck crossfade music players
        private AudioSource _deckA;
        private AudioSource _deckB;
        private AudioLowPassFilter _lpfA;
        private AudioLowPassFilter _lpfB;
        private bool _usingDeckA = true;
        private float _fadeT = 1f;
        private float _activeFadeDuration = DefaultCrossfadeDuration;
        private float _currentMusicLevel = 0.34f;
        private MusicMood _currentMood = MusicMood.None;

        // Pause ducking & filter smoothing
        private float _currentDuck = 1f;
        private float _currentCutoff = NormalLowPassCutoff;

        // State polling & combat hysteresis
        private float _nextPollTime;
        private float _lastCombatTime = -100f;
        private float _lastHoverSfxTime = -10f;

        // Cached scene references (re-resolved lazily if null or on scene load)
        private const float RefRefreshInterval = 1.25f;

        private PlayerController _player;
        private ExoticWeaponController _weapon;
        private CrystalBeastBoss _boss;
        private ExtractionBeacon _beacon;
        private float _nextRefRefreshTime;

        // Cached enemy lists, refreshed on a relaxed ~1.25s cadence into reusable lists (no per-poll allocations)
        private readonly List<CrystalStalkerEnemy> _stalkers = new List<CrystalStalkerEnemy>(32);
        private readonly List<VoidSniperEnemy> _snipers = new List<VoidSniperEnemy>(16);
        private readonly List<SolarBruteEnemy> _brutes = new List<SolarBruteEnemy>(8);
        private readonly List<ArcSwarmDroneEnemy> _drones = new List<ArcSwarmDroneEnemy>(16);
        private readonly Dictionary<BreakableBossPart, bool> _knownBrokenParts = new Dictionary<BreakableBossPart, bool>();

        // 2D pooled SFX sources
        private AudioSource[] _sfxPool;
        private int _sfxPoolIdx;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            EnsureInstance();
        }

        public static PersonaAudioDirector EnsureInstance()
        {
            if (Instance != null) return Instance;
            GameObject go = new GameObject("PersonaAudioDirector");
            Instance = go.AddComponent<PersonaAudioDirector>();
            DontDestroyOnLoad(go);
            return Instance;
        }

        /// <summary>Notifies the director that active combat occurred (shot hit, damage dealt/taken).</summary>
        public static void NotifyCombatAction()
        {
            if (Instance == null) return;
            Instance._lastCombatTime = Time.unscaledTime;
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

            _currentMusicLevel = musicVolume;
            LoadClips();
            SetupMusicDecks();
            SetupSfxPool();

            SceneManager.sceneLoaded += OnSceneLoaded;
            RefreshSceneRefs(true);
            EvaluateMusicState(true);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Instance == this) Instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _player = null;
            _weapon = null;
            _boss = null;
            _beacon = null;
            _knownBrokenParts.Clear();
            _stalkers.Clear();
            _snipers.Clear();
            _brutes.Clear();
            _drones.Clear();
            _lastCombatTime = -100f;
            RefreshSceneRefs(true);
            EvaluateMusicState(true);
        }

        private void LoadClips()
        {
            _bgmMenuLounge = Resources.Load<AudioClip>(ResourcePrefix + "BGM_MenuLounge");
            _bgmExploreGroove = Resources.Load<AudioClip>(ResourcePrefix + "BGM_ExploreGroove");
            _bgmCombatBoss = Resources.Load<AudioClip>(ResourcePrefix + "BGM_CombatBoss");
            _bgmBossTheme = Resources.Load<AudioClip>(ResourcePrefix + "BGM_BossTheme");

            _uiHover = Resources.Load<AudioClip>(ResourcePrefix + "UI_Hover");
            _uiConfirm = Resources.Load<AudioClip>(ResourcePrefix + "UI_Confirm");
            _uiBack = Resources.Load<AudioClip>(ResourcePrefix + "UI_Back");
            _uiTabSwitch = Resources.Load<AudioClip>(ResourcePrefix + "UI_TabSwitch");
            _uiPauseOpen = Resources.Load<AudioClip>(ResourcePrefix + "UI_PauseOpen");
            _uiSkillUnlock = Resources.Load<AudioClip>(ResourcePrefix + "UI_SkillUnlock");
            _uiFateWheelTick = Resources.Load<AudioClip>(ResourcePrefix + "UI_FateWheelTick");
            _uiFateWheelWin = Resources.Load<AudioClip>(ResourcePrefix + "UI_FateWheelWin");
            _sfxLootPickup = Resources.Load<AudioClip>(ResourcePrefix + "SFX_LootPickup");
            _sfxPartBreakStinger = Resources.Load<AudioClip>(ResourcePrefix + "SFX_PartBreakStinger");
        }

        private void SetupMusicDecks()
        {
            GameObject goA = new GameObject("MusicDeckA");
            goA.transform.SetParent(transform, false);
            _deckA = goA.AddComponent<AudioSource>();
            ConfigureMusicSource(_deckA);
            _lpfA = goA.AddComponent<AudioLowPassFilter>();
            _lpfA.cutoffFrequency = NormalLowPassCutoff;
            _lpfA.lowpassResonanceQ = 1.0f;

            GameObject goB = new GameObject("MusicDeckB");
            goB.transform.SetParent(transform, false);
            _deckB = goB.AddComponent<AudioSource>();
            ConfigureMusicSource(_deckB);
            _lpfB = goB.AddComponent<AudioLowPassFilter>();
            _lpfB.cutoffFrequency = NormalLowPassCutoff;
            _lpfB.lowpassResonanceQ = 1.0f;
        }

        private static void ConfigureMusicSource(AudioSource src)
        {
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;
            src.volume = 0f;
            src.priority = 64;
            src.ignoreListenerPause = true;
        }

        private void SetupSfxPool()
        {
            _sfxPool = new AudioSource[SfxPoolSize];
            for (int i = 0; i < SfxPoolSize; i++)
            {
                AudioSource src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0f;
                src.priority = 110;
                src.ignoreListenerPause = true;
                _sfxPool[i] = src;
            }
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);

            // 1. Poll game state every ~0.20s for responsive adaptive battle transitions
            if (Time.unscaledTime >= _nextPollTime)
            {
                _nextPollTime = Time.unscaledTime + PollInterval;
                EvaluateMusicState(false);
            }

            // 2. Watch boss breakable parts for automatic part-break stinger & HUD banner
            PollBossPartBreaks();

            // 3. Smooth pause ducking, combat volume boost & Persona muffled low-pass filter
            bool isPaused = GameMenuManager.Instance != null && GameMenuManager.Instance.CurrentState == GameState.Paused;
            float targetDuck = isPaused ? PauseDuckMultiplier : 1.0f;
            float targetCutoff = isPaused ? PauseLowPassCutoff : NormalLowPassCutoff;
            float targetLevel = LevelForMood(_currentMood);
            float smooth = 1f - Mathf.Exp(-dt * 9.0f);
            _currentDuck = Mathf.Lerp(_currentDuck, targetDuck, smooth);
            _currentCutoff = Mathf.Lerp(_currentCutoff, targetCutoff, smooth);
            _currentMusicLevel = Mathf.Lerp(_currentMusicLevel, targetLevel, smooth);

            if (_lpfA != null) _lpfA.cutoffFrequency = _currentCutoff;
            if (_lpfB != null) _lpfB.cutoffFrequency = _currentCutoff;

            // 4. Advance dual-deck crossfade
            if (_fadeT < 1f)
            {
                _fadeT = Mathf.MoveTowards(_fadeT, 1f, dt / Mathf.Max(0.05f, _activeFadeDuration));
            }

            AudioSource active = _usingDeckA ? _deckA : _deckB;
            AudioSource outgoing = _usingDeckA ? _deckB : _deckA;

            // Equal-power crossfade curve for punchy energy
            float inGain = Mathf.Sin(_fadeT * Mathf.PI * 0.5f);
            float outGain = Mathf.Cos(_fadeT * Mathf.PI * 0.5f);
            float baseVol = _currentMusicLevel * _currentDuck;

            if (active != null)
            {
                active.volume = baseVol * inGain;
            }
            if (outgoing != null)
            {
                outgoing.volume = baseVol * outGain;
                if (_fadeT >= 1f && outgoing.isPlaying)
                {
                    outgoing.Stop();
                }
            }
        }

        private static void FindAllInto<T>(List<T> results) where T : UnityEngine.Object
        {
            results.Clear();
#if UNITY_2023_1_OR_NEWER
            results.AddRange(FindObjectsByType<T>(FindObjectsSortMode.None));
#else
            results.AddRange(FindObjectsOfType<T>());
#endif
        }

        /// <summary>
        /// Re-resolves scene references at most every ~1.25s (or immediately when forced, e.g. on scene load),
        /// so missing objects never trigger scene-wide searches on every music poll.
        /// </summary>
        private void RefreshSceneRefs(bool force = false)
        {
            float now = Time.unscaledTime;
            if (!force && now < _nextRefRefreshTime) return;
            _nextRefRefreshTime = now + RefRefreshInterval;

#if UNITY_2023_1_OR_NEWER
            if (_player == null) _player = FindFirstObjectByType<PlayerController>();
            if (_weapon == null) _weapon = FindFirstObjectByType<ExoticWeaponController>();
            if (_boss == null) _boss = FindFirstObjectByType<CrystalBeastBoss>();
            if (_beacon == null) _beacon = FindFirstObjectByType<ExtractionBeacon>();
#else
            if (_player == null) _player = FindObjectOfType<PlayerController>();
            if (_weapon == null) _weapon = FindObjectOfType<ExoticWeaponController>();
            if (_boss == null) _boss = FindObjectOfType<CrystalBeastBoss>();
            if (_beacon == null) _beacon = FindObjectOfType<ExtractionBeacon>();
#endif
            FindAllInto(_stalkers);
            FindAllInto(_snipers);
            FindAllInto(_brutes);
            FindAllInto(_drones);
        }

        private void EvaluateMusicState(bool immediate)
        {
            RefreshSceneRefs();

            MusicMood desired = DetermineDesiredMood();
            if (desired == _currentMood) return;

            AudioClip nextClip = GetClipForMood(desired);
            if (nextClip == null) return;

            MusicMood prevMood = _currentMood;
            _currentMood = desired;
            _usingDeckA = !_usingDeckA;
            AudioSource nextDeck = _usingDeckA ? _deckA : _deckB;
            AudioSource prevDeck = _usingDeckA ? _deckB : _deckA;

            // Smooth crossfades: rise into battle, long fade back to exploration
            if (desired == MusicMood.Boss)
            {
                _activeFadeDuration = BossCrossfadeDuration;
            }
            else if (desired == MusicMood.CombatBoss)
            {
                _activeFadeDuration = CombatCrossfadeInDuration;
            }
            else if (prevMood == MusicMood.CombatBoss || prevMood == MusicMood.Boss)
            {
                _activeFadeDuration = CombatCrossfadeOutDuration;
            }
            else
            {
                _activeFadeDuration = DefaultCrossfadeDuration;
            }

            nextDeck.clip = nextClip;
            nextDeck.time = 0f;
            nextDeck.Play();

            float targetLevel = LevelForMood(desired);
            if (immediate || prevDeck == null || !prevDeck.isPlaying)
            {
                _fadeT = 1f;
                _currentMusicLevel = targetLevel;
                if (prevDeck != null) prevDeck.Stop();
                nextDeck.volume = targetLevel * _currentDuck;
            }
            else
            {
                _fadeT = 0f;
                nextDeck.volume = 0f;
            }
        }

        private float LevelForMood(MusicMood mood)
        {
            if (mood == MusicMood.Boss) return bossMusicVolume;
            if (mood == MusicMood.CombatBoss) return combatMusicVolume;
            return musicVolume;
        }

        private bool IsBossEngaged()
        {
            if (_boss == null || _boss.isDead || !_boss.gameObject.activeInHierarchy) return false;
            bool bossDamaged = _boss.currentHealth < _boss.maxHealth * 0.999f;
            float engageDist = Mathf.Max(BossCombatRange, _boss.detectionRange);
            bool playerInBossRange = _player != null &&
                Vector3.Distance(_boss.transform.position, _player.transform.position) <= engageDist;
            return bossDamaged || playerInBossRange;
        }

        private MusicMood DetermineDesiredMood()
        {
            if (GameMenuManager.Instance != null && GameMenuManager.Instance.CurrentState == GameState.MainMenu)
            {
                return MusicMood.MenuLounge;
            }

            bool inCombat = false;

            // 0. Boss fight: dedicated raid-boss theme while the boss is engaged
            if (IsBossEngaged())
            {
                _lastCombatTime = Time.unscaledTime;
                return _bgmBossTheme != null ? MusicMood.Boss : MusicMood.CombatBoss;
            }

            // 1. Extraction wave active
            if (_beacon != null && _beacon.IsExtracting)
            {
                inCombat = true;
            }

            // 2. Player fired, landed a hit, or took damage recently
            if (!inCombat && _weapon != null)
            {
                if ((_weapon.LastHitMarkerTime > 0f && Time.time - _weapon.LastHitMarkerTime <= 6.0f) || _weapon.RecoilBloom > 0.08f)
                {
                    inCombat = true;
                }
            }
            if (!inCombat && _player != null && _player.hurtFlashAlpha > 0.05f)
            {
                inCombat = true;
            }

            // 3. Boss alive within ~65m or damaged
            if (!inCombat && _boss != null && !_boss.isDead && _boss.gameObject.activeInHierarchy)
            {
                bool bossDamaged = _boss.currentHealth < _boss.maxHealth * 0.999f;
                float engageDist = Mathf.Max(BossCombatRange, _boss.detectionRange);
                bool playerInBossRange = _player != null &&
                    Vector3.Distance(_boss.transform.position, _player.transform.position) <= engageDist;
                if (bossDamaged || playerInBossRange)
                {
                    inCombat = true;
                }
            }

            // 4. Any enemy within combat range or damaged (uses cached lists refreshed every ~1.25s)
            if (!inCombat && _player != null)
            {
                Vector3 pPos = _player.transform.position;
                inCombat = AnyStalkerEngaged(pPos) || AnySniperEngaged(pPos) || AnyBruteEngaged(pPos) || AnyDroneEngaged(pPos);
            }

            if (inCombat)
            {
                _lastCombatTime = Time.unscaledTime;
                return MusicMood.CombatBoss;
            }

            // 12-second combat hold timer so battles stay hyped
            if ((Time.unscaledTime - _lastCombatTime) < CombatCooldownSeconds)
            {
                // Keep the boss theme through the post-fight hold if the boss music was playing
                if (_currentMood == MusicMood.Boss && _bgmBossTheme != null) return MusicMood.Boss;
                return MusicMood.CombatBoss;
            }

            return MusicMood.ExploreGroove;
        }

        private bool AnyStalkerEngaged(Vector3 pPos)
        {
            for (int i = 0; i < _stalkers.Count; i++)
            {
                CrystalStalkerEnemy st = _stalkers[i];
                if (st == null || st.isDead || !st.gameObject.activeInHierarchy) continue;
                if (st.currentHealth < st.maxHealth * 0.999f) return true;
                if (Vector3.Distance(st.transform.position, pPos) <= Mathf.Max(StalkerCombatRange, st.aggroRange)) return true;
            }
            return false;
        }

        private bool AnySniperEngaged(Vector3 pPos)
        {
            for (int i = 0; i < _snipers.Count; i++)
            {
                VoidSniperEnemy e = _snipers[i];
                if (e == null || e.isDead || !e.gameObject.activeInHierarchy) continue;
                if (e.currentHealth < e.maxHealth * 0.999f) return true;
                if (Vector3.Distance(e.transform.position, pPos) <= Mathf.Max(StalkerCombatRange, e.aggroRange)) return true;
            }
            return false;
        }

        private bool AnyBruteEngaged(Vector3 pPos)
        {
            for (int i = 0; i < _brutes.Count; i++)
            {
                SolarBruteEnemy e = _brutes[i];
                if (e == null || e.isDead || !e.gameObject.activeInHierarchy) continue;
                if (e.currentHealth < e.maxHealth * 0.999f) return true;
                if (Vector3.Distance(e.transform.position, pPos) <= Mathf.Max(StalkerCombatRange, e.aggroRange)) return true;
            }
            return false;
        }

        private bool AnyDroneEngaged(Vector3 pPos)
        {
            for (int i = 0; i < _drones.Count; i++)
            {
                ArcSwarmDroneEnemy e = _drones[i];
                if (e == null || e.isDead || !e.gameObject.activeInHierarchy) continue;
                if (e.currentHealth < e.maxHealth * 0.999f) return true;
                if (Vector3.Distance(e.transform.position, pPos) <= Mathf.Max(StalkerCombatRange, e.aggroRange)) return true;
            }
            return false;
        }

        private void PollBossPartBreaks()
        {
            if (_boss == null || _boss.breakableParts == null) return;
            for (int i = 0; i < _boss.breakableParts.Count; i++)
            {
                BreakableBossPart part = _boss.breakableParts[i];
                if (part == null) continue;
                bool wasBroken;
                if (!_knownBrokenParts.TryGetValue(part, out wasBroken))
                {
                    _knownBrokenParts[part] = part.isBroken;
                }
                else if (!wasBroken && part.isBroken)
                {
                    _knownBrokenParts[part] = true;
                    _lastCombatTime = Time.unscaledTime;
                    PlaySfx(_sfxPartBreakStinger, 0.98f, 0.98f, 1.03f);
                    PrototypeHUD.TriggerPartBreakBanner(part.partDisplayName);
                }
                else if (wasBroken && !part.isBroken)
                {
                    _knownBrokenParts[part] = false;
                }
            }
        }

        private AudioClip GetClipForMood(MusicMood mood)
        {
            switch (mood)
            {
                case MusicMood.MenuLounge: return _bgmMenuLounge;
                case MusicMood.ExploreGroove: return _bgmExploreGroove;
                case MusicMood.CombatBoss: return _bgmCombatBoss;
                case MusicMood.Boss: return _bgmBossTheme != null ? _bgmBossTheme : _bgmCombatBoss;
                default: return null;
            }
        }

        private void PlaySfx(AudioClip clip, float volumeScale = 1f, float pitchMin = 0.98f, float pitchMax = 1.02f)
        {
            if (clip == null || _sfxPool == null || _sfxPool.Length == 0) return;
            AudioSource src = _sfxPool[_sfxPoolIdx];
            _sfxPoolIdx = (_sfxPoolIdx + 1) % _sfxPool.Length;
            src.pitch = Random.Range(pitchMin, pitchMax);
            src.volume = Mathf.Clamp01(uiSfxVolume * volumeScale);
            src.PlayOneShot(clip);
        }

        // ------------------------------------------------------------------
        // Public Static Persona SFX API
        // ------------------------------------------------------------------
        public static void PlayUIHover()
        {
            PersonaAudioDirector dir = EnsureInstance();
            if (Time.unscaledTime - dir._lastHoverSfxTime < 0.035f) return;
            dir._lastHoverSfxTime = Time.unscaledTime;
            dir.PlaySfx(dir._uiHover, 0.55f, 0.97f, 1.05f);
        }

        public static void PlayUIConfirm()
        {
            PersonaAudioDirector dir = EnsureInstance();
            dir.PlaySfx(dir._uiConfirm, 0.85f, 0.99f, 1.02f);
        }

        public static void PlayUIBack()
        {
            PersonaAudioDirector dir = EnsureInstance();
            dir.PlaySfx(dir._uiBack, 0.80f, 0.98f, 1.02f);
        }

        public static void PlayUITabSwitch()
        {
            PersonaAudioDirector dir = EnsureInstance();
            dir.PlaySfx(dir._uiTabSwitch, 0.82f, 0.97f, 1.04f);
        }

        public static void PlayUIPauseOpen()
        {
            PersonaAudioDirector dir = EnsureInstance();
            dir.PlaySfx(dir._uiPauseOpen, 0.88f, 0.99f, 1.01f);
        }

        public static void PlayUISkillUnlock()
        {
            PersonaAudioDirector dir = EnsureInstance();
            dir.PlaySfx(dir._uiSkillUnlock, 0.95f, 1.0f, 1.0f);
        }

        public static void PlayUIFateWheelTick()
        {
            PersonaAudioDirector dir = EnsureInstance();
            dir.PlaySfx(dir._uiFateWheelTick, 0.72f, 0.96f, 1.06f);
        }

        public static void PlayUIFateWheelWin()
        {
            PersonaAudioDirector dir = EnsureInstance();
            dir.PlaySfx(dir._uiFateWheelWin, 1.0f, 1.0f, 1.0f);
        }

        public static void PlayLootPickup()
        {
            PersonaAudioDirector dir = EnsureInstance();
            dir.PlaySfx(dir._sfxLootPickup, 0.90f, 0.97f, 1.04f);
        }

        public static void PlayPartBreakStinger()
        {
            PersonaAudioDirector dir = EnsureInstance();
            dir.PlaySfx(dir._sfxPartBreakStinger, 0.95f, 0.98f, 1.03f);
        }
    }
}
