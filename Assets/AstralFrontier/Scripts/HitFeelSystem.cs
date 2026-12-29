using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    /// <summary>What kind of strike connected, used to pick SFX, hit-stop and camera punch strength.</summary>
    public enum HitFeelKind
    {
        Rifle,
        RifleCrit,
        Overcharged,
        Melee,
        MeleeCrit,
        Nova,
        Explosion
    }

    /// <summary>
    /// Self-bootstrapping hit-feedback director: meaty impact SFX, micro hit-stop,
    /// camera micro-punch/shake and emissive hit-flashes so every monster strike feels visceral.
    /// Camera kicks are applied as additive offsets that are removed again before the next frame's
    /// camera update, so they stack cleanly on top of PlayerController's camera logic without drift.
    /// </summary>
    // Runs before every other script so last frame's camera kick is removed before PlayerController
    // (Update) or GameMenuManager lerp the camera from its current transform; otherwise the offset leaks in and drifts.
    [DefaultExecutionOrder(-32000)]
    public class HitFeelSystem : MonoBehaviour
    {
        public static HitFeelSystem Instance { get; private set; }

        [Header("Mix")]
        [Range(0f, 1f)] public float hitVolume = 0.95f;

        private AudioClip _hitClip;
        private AudioClip _critClip;
        private AudioClip _meleeClip;
        private AudioSource[] _pool;
        private int _poolIdx;
        private const int PoolSize = 8;

        // Hit-stop
        private bool _hitStopActive;
        private float _hitStopRemaining;
        private float _hitStopScale = 0.08f;
        private float _nextHitStopAllowedUnscaled;
        private float _lastHitStopRequestUnscaled = -10f;
        private float _lastHitStopRequestDuration;

        // Sound de-duplication (enemy reacts + weapon confirms the same hit)
        private float _lastSoundUnscaled = -10f;
        private int _lastSoundPriority = -1;
        private float _lastConfirmUnscaled = -10f;

        // Camera kick
        private Transform _kickedCam;
        private Vector3 _appliedPosOffset;
        private Quaternion _appliedRotOffset = Quaternion.identity;
        private bool _offsetApplied;
        private float _kickTimer;
        private float _kickDuration;
        private float _kickIntensity;
        private Vector3 _kickDir = Vector3.up;
        private float _kickSeed;
        private float _shakeTimer;
        private float _shakeDuration;
        private float _shakeIntensity;
        private float _shakeSeed;

        // Pending hit context (lets damage receivers know where/how they were struck without API changes)
        private struct PendingHit
        {
            public bool valid;
            public int frame;
            public Vector3 point;
            public Vector3 direction;
            public HitFeelKind kind;
        }
        private static PendingHit _pending;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            EnsureInstance();
        }

        public static HitFeelSystem EnsureInstance()
        {
            if (Instance != null) return Instance;
#if UNITY_2023_1_OR_NEWER
            Instance = FindFirstObjectByType<HitFeelSystem>();
#else
            Instance = FindObjectOfType<HitFeelSystem>();
#endif
            if (Instance != null) return Instance;
            GameObject go = new GameObject("HitFeelSystem");
            Instance = go.AddComponent<HitFeelSystem>();
            DontDestroyOnLoad(go);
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

            _hitClip = Resources.Load<AudioClip>("AstralFrontierAudio/SFX_HitImpact");
            _critClip = Resources.Load<AudioClip>("AstralFrontierAudio/SFX_CritImpact");
            _meleeClip = Resources.Load<AudioClip>("AstralFrontierAudio/SFX_MeleeHit");

            _pool = new AudioSource[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                AudioSource src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                src.ignoreListenerPause = true;
                _pool[i] = src;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                RemoveCameraOffset();
                RestoreTimeScaleIfOwned();
                Instance = null;
            }
        }

        // ------------------------------------------------------------------
        // Pause awareness
        // ------------------------------------------------------------------
        private static bool IsGamePaused()
        {
            return GameMenuManager.Instance != null && GameMenuManager.Instance.CurrentState == GameState.Paused;
        }

        private void RestoreTimeScaleIfOwned()
        {
            if (!_hitStopActive) return;
            _hitStopActive = false;
            _hitStopRemaining = 0f;
            // Never unpause a paused game.
            if (IsGamePaused()) return;
            if (Time.timeScale < 0.999f) Time.timeScale = 1f;
        }

        // ------------------------------------------------------------------
        // Pending hit context
        // ------------------------------------------------------------------
        /// <summary>Call right before dealing damage so the struck monster knows the hit point, direction and weapon kind.</summary>
        public static void SetPendingHit(Vector3 point, Vector3 direction, HitFeelKind kind)
        {
            _pending.valid = true;
            _pending.frame = Time.frameCount;
            _pending.point = point;
            _pending.direction = direction;
            _pending.kind = kind;
        }

        public static void ClearPendingHit()
        {
            _pending.valid = false;
        }

        /// <summary>Returns the pending hit if it was set this frame (does not consume it).</summary>
        public static bool TryGetPendingHit(out Vector3 point, out Vector3 direction, out HitFeelKind kind)
        {
            if (_pending.valid && _pending.frame == Time.frameCount)
            {
                point = _pending.point;
                direction = _pending.direction;
                kind = _pending.kind;
                return true;
            }
            point = Vector3.zero;
            direction = Vector3.zero;
            kind = HitFeelKind.Rifle;
            return false;
        }

        public static bool IsMeleeKind(HitFeelKind kind)
        {
            return kind == HitFeelKind.Melee || kind == HitFeelKind.MeleeCrit;
        }

        // ------------------------------------------------------------------
        // Sound
        // ------------------------------------------------------------------
        private static int PriorityOf(bool isCrit, bool isMelee)
        {
            if (isMelee) return 2;
            if (isCrit) return 1;
            return 0;
        }

        /// <summary>Plays the meaty impact sound (slightly random pitch so rapid shots never sound robotic).</summary>
        public static void PlayHitImpact(bool isCrit, bool isMelee)
        {
            EnsureInstance().PlayImpactInternal(isCrit, isMelee, 1f);
        }

        private void PlayImpactInternal(bool isCrit, bool isMelee, float volumeScale)
        {
            AudioClip clip = isMelee ? (_meleeClip != null ? _meleeClip : _hitClip)
                                     : (isCrit ? (_critClip != null ? _critClip : _hitClip) : _hitClip);
            if (clip == null || _pool == null) return;

            float now = Time.unscaledTime;
            int prio = PriorityOf(isCrit, isMelee);
            // Same strike reported twice (monster reaction + weapon confirm) -> play once, prefer the stronger variant.
            if (now - _lastSoundUnscaled < 0.03f)
            {
                if (prio <= _lastSoundPriority) return;
            }
            else if (now - _lastSoundUnscaled < 0.045f && prio == 0)
            {
                // Multi-target splash in the same instant: avoid a muddy stack of body hits.
                return;
            }
            _lastSoundUnscaled = now;
            _lastSoundPriority = prio;

            AudioSource src = _pool[_poolIdx];
            _poolIdx = (_poolIdx + 1) % _pool.Length;
            if (src == null) return;
            src.pitch = isMelee ? Random.Range(0.93f, 1.05f) : Random.Range(0.93f, 1.08f);
            float vol = hitVolume * volumeScale * (isMelee ? 1.0f : (isCrit ? 1.0f : 0.9f));
            if (AudioManager.Instance != null) vol *= AudioManager.Instance.sfxVolume;
            src.volume = Mathf.Clamp01(vol);
            src.PlayOneShot(clip);
        }

        // ------------------------------------------------------------------
        // Hit-stop
        // ------------------------------------------------------------------
        /// <summary>Pulses Time.timeScale down briefly (real-time duration) and always restores it, unless the game is paused.</summary>
        public static void TriggerHitStop(float duration, float scale = 0.08f)
        {
            EnsureInstance().HitStopInternal(duration, scale, 0f);
        }

        private void HitStopInternal(float duration, float scale, float cooldown)
        {
            if (duration <= 0.001f) return;
            if (IsGamePaused()) return;
            if (Time.timeScale <= 0.0001f) return; // something else froze time; don't interfere

            float now = Time.unscaledTime;
            if (now < _nextHitStopAllowedUnscaled && !_hitStopActive) return;

            // Merge duplicate requests for the same strike (keep the longest).
            if (now - _lastHitStopRequestUnscaled < 0.03f && duration <= _lastHitStopRequestDuration && _hitStopActive) return;
            _lastHitStopRequestUnscaled = now;
            _lastHitStopRequestDuration = duration;

            if (_hitStopActive)
            {
                _hitStopRemaining = Mathf.Max(_hitStopRemaining, duration);
                _hitStopScale = Mathf.Min(_hitStopScale, scale);
            }
            else
            {
                _hitStopActive = true;
                _hitStopRemaining = duration;
                _hitStopScale = Mathf.Clamp(scale, 0.02f, 0.5f);
            }
            Time.timeScale = _hitStopScale;
            _nextHitStopAllowedUnscaled = now + duration + cooldown;
        }

        // ------------------------------------------------------------------
        // Camera kick / shake
        // ------------------------------------------------------------------
        /// <summary>Short damped positional/rotational punch on the gameplay camera.</summary>
        public static void TriggerCameraKick(float intensity, float duration)
        {
            TriggerCameraKick(intensity, duration, Vector3.zero);
        }

        public static void TriggerCameraKick(float intensity, float duration, Vector3 worldDirection)
        {
            HitFeelSystem h = EnsureInstance();
            if (intensity <= 0f || duration <= 0f) return;
            if (intensity >= h._kickIntensity * h.KickEnvelope() || h._kickTimer <= 0f)
            {
                h._kickIntensity = intensity;
                h._kickDuration = duration;
                h._kickTimer = duration;
                h._kickSeed = Random.value * 100f;
                Vector3 d = worldDirection;
                d.y = 0f;
                h._kickDir = d.sqrMagnitude > 0.001f ? d.normalized : Vector3.zero;
            }
        }

        /// <summary>Heavier decaying shake (part breaks, big impacts).</summary>
        public static void TriggerCameraShake(float intensity, float duration)
        {
            HitFeelSystem h = EnsureInstance();
            if (intensity <= 0f || duration <= 0f) return;
            if (h._shakeTimer <= 0f || intensity >= h._shakeIntensity)
            {
                h._shakeIntensity = intensity;
                h._shakeDuration = duration;
                h._shakeTimer = duration;
                h._shakeSeed = Random.value * 100f;
            }
        }

        private float KickEnvelope()
        {
            if (_kickTimer <= 0f || _kickDuration <= 0f) return 0f;
            float p = Mathf.Clamp01(_kickTimer / _kickDuration);
            return p * p;
        }

        private static Camera FindGameplayCamera()
        {
            Camera cam = Camera.main;
            return cam;
        }

        private void RemoveCameraOffset()
        {
            if (!_offsetApplied) return;
            _offsetApplied = false;
            if (_kickedCam == null) return;
            _kickedCam.position -= _appliedPosOffset;
            _kickedCam.rotation = _kickedCam.rotation * Quaternion.Inverse(_appliedRotOffset);
            _appliedPosOffset = Vector3.zero;
            _appliedRotOffset = Quaternion.identity;
        }

        private void Update()
        {
            // Undo last frame's additive offset before any camera controller reads/lerps the camera transform.
            RemoveCameraOffset();
        }

        private void LateUpdate()
        {
            float udt = Time.unscaledDeltaTime;

            // ---- hit-stop timing (real time) ----
            if (_hitStopActive)
            {
                if (IsGamePaused())
                {
                    // Pause owns timeScale (0). Drop ownership without restoring.
                    _hitStopActive = false;
                    _hitStopRemaining = 0f;
                }
                else
                {
                    _hitStopRemaining -= udt;
                    if (_hitStopRemaining <= 0f)
                    {
                        RestoreTimeScaleIfOwned();
                    }
                    else if (Time.timeScale > _hitStopScale)
                    {
                        Time.timeScale = _hitStopScale;
                    }
                }
            }

            // ---- camera offsets ----
            Vector3 posOff = Vector3.zero;
            Vector3 rotOff = Vector3.zero;

            if (_kickTimer > 0f)
            {
                _kickTimer = Mathf.Max(0f, _kickTimer - udt);
                float p = Mathf.Clamp01(_kickTimer / Mathf.Max(0.0001f, _kickDuration));
                float env = p * p;
                float osc = Mathf.Cos((1f - p) * Mathf.PI * 2.2f); // punch out and spring back
                float k = _kickIntensity * env * osc;
                Camera cam = FindGameplayCamera();
                Vector3 dirLocal = new Vector3(0f, 0.35f, -1f);
                if (cam != null && _kickDir.sqrMagnitude > 0.001f)
                {
                    Vector3 l = cam.transform.InverseTransformDirection(_kickDir);
                    dirLocal = new Vector3(l.x * 0.6f, 0.35f + Mathf.Abs(l.z) * 0.1f, -1f).normalized * 1.05f;
                }
                posOff += dirLocal * (0.055f * k);
                rotOff += new Vector3(-1.3f * k, Mathf.Sin(_kickSeed + (1f - p) * 9f) * 0.45f * k, Mathf.Sin(_kickSeed * 1.7f + (1f - p) * 7f) * 0.6f * k);
            }

            if (_shakeTimer > 0f)
            {
                _shakeTimer = Mathf.Max(0f, _shakeTimer - udt);
                float p = Mathf.Clamp01(_shakeTimer / Mathf.Max(0.0001f, _shakeDuration));
                float env = p * p;
                float tt = Time.unscaledTime;
                float s = _shakeIntensity * env;
                posOff += new Vector3(Mathf.Sin(tt * 83f + _shakeSeed) * 0.07f, Mathf.Sin(tt * 97f + _shakeSeed * 2f) * 0.06f, 0f) * s;
                rotOff += new Vector3(Mathf.Sin(tt * 79f + _shakeSeed) * 1.4f, Mathf.Sin(tt * 67f + _shakeSeed) * 1.0f, Mathf.Sin(tt * 91f + _shakeSeed) * 1.8f) * s;
            }

            if (posOff.sqrMagnitude < 1e-10f && rotOff.sqrMagnitude < 1e-10f) return;
            if (IsGamePaused()) return;
            if (GameMenuManager.Instance != null && GameMenuManager.Instance.CurrentState == GameState.MainMenu) return;

            Camera c = FindGameplayCamera();
            if (c == null) return;
            _kickedCam = c.transform;
            _appliedPosOffset = _kickedCam.TransformDirection(posOff);
            _appliedRotOffset = Quaternion.Euler(rotOff);
            _kickedCam.position += _appliedPosOffset;
            _kickedCam.rotation = _kickedCam.rotation * _appliedRotOffset;
            _offsetApplied = true;
        }

        private void OnDisable()
        {
            RemoveCameraOffset();
            RestoreTimeScaleIfOwned();
        }

        // ------------------------------------------------------------------
        // Confirmed-hit feedback from the player's weapons
        // ------------------------------------------------------------------
        /// <summary>Weapon-side confirmation of a monster hit: impact sound + camera micro-kick (+ hit-stop for melee).</summary>
        public static void ConfirmMonsterHit(HitFeelKind kind, Vector3 hitDirection)
        {
            HitFeelSystem h = EnsureInstance();
            bool melee = IsMeleeKind(kind);
            bool crit = kind == HitFeelKind.RifleCrit || kind == HitFeelKind.MeleeCrit;
            h._lastConfirmUnscaled = Time.unscaledTime;
            h.PlayImpactInternal(crit || kind == HitFeelKind.Overcharged, melee, 1f);

            switch (kind)
            {
                case HitFeelKind.Melee:
                case HitFeelKind.MeleeCrit:
                    TriggerCameraKick(kind == HitFeelKind.MeleeCrit ? 1.25f : 1.05f, 0.16f, hitDirection);
                    h.HitStopInternal(0.045f, 0.06f, 0.05f);
                    break;
                case HitFeelKind.RifleCrit:
                    TriggerCameraKick(0.62f, 0.11f, hitDirection);
                    h.HitStopInternal(0.020f, 0.08f, 0.10f);
                    break;
                case HitFeelKind.Overcharged:
                    TriggerCameraKick(0.7f, 0.12f, hitDirection);
                    break;
                case HitFeelKind.Nova:
                    TriggerCameraKick(0.85f, 0.18f, hitDirection);
                    h.HitStopInternal(0.030f, 0.08f, 0.12f);
                    break;
                default:
                    // Rapid rifle body shots: tiny kick only, no hit-stop, keeps rapid fire silky smooth.
                    TriggerCameraKick(0.28f, 0.075f, hitDirection);
                    break;
            }
        }

        /// <summary>Monster-side reaction feedback: plays impact sound, and adds hit-stop/camera punch for crits, melee and part hits.</summary>
        public static void ReactMonsterHit(HitFeelKind kind, bool isCrit, bool isPart, Vector3 hitDirection)
        {
            HitFeelSystem h = EnsureInstance();
            bool melee = IsMeleeKind(kind);
            bool crit = isCrit || kind == HitFeelKind.RifleCrit || kind == HitFeelKind.MeleeCrit;
            h.PlayImpactInternal(crit || isPart, melee, 1f);

            if (melee)
            {
                h.HitStopInternal(0.045f, 0.06f, 0.05f);
                TriggerCameraKick(crit ? 1.25f : 1.05f, 0.16f, hitDirection);
            }
            else if (isPart || crit)
            {
                h.HitStopInternal(0.020f, 0.08f, 0.10f);
                TriggerCameraKick(isPart ? 0.7f : 0.6f, 0.11f, hitDirection);
            }
        }

        /// <summary>Big payoff when a boss part breaks off.</summary>
        public static void ReactPartBreak(Vector3 worldPos)
        {
            HitFeelSystem h = EnsureInstance();
            h.PlayImpactInternal(true, true, 1f);
            h.HitStopInternal(0.055f, 0.05f, 0.08f);
            TriggerCameraShake(1.0f, 0.32f);
            TriggerCameraKick(1.2f, 0.18f, Vector3.zero);
        }

        // ------------------------------------------------------------------
        // Emissive hit flash (MaterialPropertyBlock: no material instancing/leaks)
        // ------------------------------------------------------------------
        public static void FlashRenderers(GameObject target, Color flashColor, float duration)
        {
            if (target == null) return;
            HitFlashOverlay overlay = target.GetComponent<HitFlashOverlay>();
            if (overlay == null) overlay = target.AddComponent<HitFlashOverlay>();
            overlay.Flash(flashColor, duration, false);
        }

        /// <summary>Flash only the renderers on this object and its children, excluding renderers that belong to nested boss parts.</summary>
        public static void FlashRenderersExcludingParts(GameObject target, Color flashColor, float duration)
        {
            if (target == null) return;
            HitFlashOverlay overlay = target.GetComponent<HitFlashOverlay>();
            if (overlay == null) overlay = target.AddComponent<HitFlashOverlay>();
            overlay.Flash(flashColor, duration, true);
        }
    }

    /// <summary>Temporarily drives renderer colors/emission bright via MaterialPropertyBlock, then restores the previous blocks.</summary>
    public class HitFlashOverlay : MonoBehaviour
    {
        private struct Entry
        {
            public Renderer renderer;
            public MaterialPropertyBlock previous;
            public bool hadPrevious;
            public Color baseColor;
            public Color color;
            public Color emission;
            public bool hasBase;
            public bool hasColor;
            public bool hasEmission;
            public bool hasEmissionStrength;
            public float emissionStrength;
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private float _timer;
        private float _duration;
        private Color _flash = Color.white;
        private bool _active;

        public void Flash(Color flashColor, float duration, bool excludeParts)
        {
            if (!_active)
            {
                Capture(excludeParts);
            }
            _flash = flashColor;
            _duration = Mathf.Max(0.02f, duration);
            _timer = _duration;
            _active = true;
            Apply(1f);
        }

        private void Capture(bool excludeParts)
        {
            _entries.Clear();
            Renderer[] rends = GetComponentsInChildren<Renderer>(false);
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                if (excludeParts)
                {
                    BreakableBossPart part = r.GetComponentInParent<BreakableBossPart>();
                    if (part != null && part.transform != transform && part.transform.IsChildOf(transform)) continue;
                }
                Material m = r.sharedMaterial;
                if (m == null) continue;

                Entry e = new Entry();
                e.renderer = r;
                e.hadPrevious = r.HasPropertyBlock();
                e.previous = new MaterialPropertyBlock();
                if (e.hadPrevious) r.GetPropertyBlock(e.previous);
                e.hasBase = m.HasProperty("_BaseColor");
                e.hasColor = m.HasProperty("_Color");
                e.hasEmission = m.HasProperty("_EmissionColor");
                e.baseColor = e.hasBase ? m.GetColor("_BaseColor") : Color.white;
                e.color = e.hasColor ? m.GetColor("_Color") : Color.white;
                e.emission = e.hasEmission ? m.GetColor("_EmissionColor") : Color.black;
                e.hasEmissionStrength = m.HasProperty("_EmissionStrength");
                e.emissionStrength = e.hasEmissionStrength ? m.GetFloat("_EmissionStrength") : 0f;
                _entries.Add(e);
            }
        }

        private void Apply(float strength)
        {
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            for (int i = 0; i < _entries.Count; i++)
            {
                Entry e = _entries[i];
                if (e.renderer == null) continue;
                block.Clear();
                if (e.hadPrevious && e.previous != null)
                {
                    // Copy the stored block (never alias it) so the flash writes below cannot mutate the snapshot we restore later.
                    e.renderer.SetPropertyBlock(e.previous);
                    e.renderer.GetPropertyBlock(block);
                }

                if (e.hasBase) block.SetColor("_BaseColor", Color.Lerp(e.baseColor, _flash, strength));
                if (e.hasColor) block.SetColor("_Color", Color.Lerp(e.color, _flash, strength));
                if (e.hasEmission)
                {
                    Color glow = Color.Lerp(e.emission, _flash * 3.2f, strength);
                    block.SetColor("_EmissionColor", glow);
                }
                if (e.hasEmissionStrength)
                {
                    // Cel shader multiplies emission by _EmissionStrength (often 0), so raise it during the flash.
                    block.SetFloat("_EmissionStrength", Mathf.Lerp(e.emissionStrength, Mathf.Max(e.emissionStrength, 1f) + 2.5f, strength));
                }
                e.renderer.SetPropertyBlock(block);
            }
        }

        private void Restore()
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                Entry e = _entries[i];
                if (e.renderer == null) continue;
                e.renderer.SetPropertyBlock(e.hadPrevious ? e.previous : null);
            }
            _entries.Clear();
        }

        private void LateUpdate()
        {
            if (!_active) return;
            _timer -= Time.unscaledDeltaTime;
            if (_timer <= 0f)
            {
                _active = false;
                Restore();
                return;
            }
            // Hold bright for the first half, then fall off quickly.
            float p = Mathf.Clamp01(_timer / _duration);
            float strength = p > 0.5f ? 1f : Mathf.SmoothStep(0f, 1f, p / 0.5f);
            Apply(strength);
        }

        private void OnDisable()
        {
            if (_active)
            {
                _active = false;
                Restore();
            }
        }
    }
}
