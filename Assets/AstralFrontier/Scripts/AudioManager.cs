using UnityEngine;

namespace AstralFrontier
{
    /// <summary>
    /// Centralized sci-fi audio manager with pitch randomization and 2D/3D SFX playback.
    /// Clips are auto-assigned by AstralFrontierLevelBuilder from Assets/AstralFrontier/Audio/.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        [Header("Weapon & Combat SFX")]
        public AudioClip pulseBurst;
        public AudioClip reload;
        public AudioClip glaiveSlash;
        public AudioClip hitmarker;
        public AudioClip critHit;

        [Header("Player SFX")]
        public AudioClip playerHurt;
        public AudioClip shieldBreak;
        public AudioClip footstep;
        public AudioClip jumpJet;
        public AudioClip death;

        [Header("World & Boss SFX")]
        public AudioClip lootPickup;
        public AudioClip bossRoar;

        [Header("Master Volumes")]
        [Range(0f, 1f)] public float sfxVolume = 0.85f;

        private AudioSource[] _pool;
        private int _poolIdx;
        private const int PoolSize = 12;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            _pool = new AudioSource[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                AudioSource src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                _pool[i] = src;
            }
        }

        private void Play2D(AudioClip clip, float volume = 1f, float pitchMin = 0.96f, float pitchMax = 1.04f)
        {
            if (clip == null || _pool == null || _pool.Length == 0) return;
            AudioSource src = _pool[_poolIdx];
            _poolIdx = (_poolIdx + 1) % _pool.Length;
            src.pitch = Random.Range(pitchMin, pitchMax);
            src.volume = Mathf.Clamp01(volume * sfxVolume);
            src.PlayOneShot(clip);
        }

        private void Play3D(AudioClip clip, Vector3 pos, float volume = 1f, float pitchMin = 0.94f, float pitchMax = 1.06f)
        {
            if (clip == null) return;
            GameObject go = new GameObject("SFX_" + clip.name);
            go.transform.position = pos;
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.spatialBlend = 0.65f;
            src.minDistance = 8f;
            src.maxDistance = 85f;
            src.pitch = Random.Range(pitchMin, pitchMax);
            src.volume = Mathf.Clamp01(volume * sfxVolume);
            src.Play();
            Destroy(go, clip.length / Mathf.Max(0.2f, src.pitch) + 0.1f);
        }

        public static void PlayPulseBurst(bool overcharged = false)
        {
            if (Instance == null) return;
            float pMin = overcharged ? 1.06f : 0.94f;
            float pMax = overcharged ? 1.15f : 1.05f;
            Instance.Play2D(Instance.pulseBurst, overcharged ? 0.85f : 0.68f, pMin, pMax);
        }

        public static void PlayReload()
        {
            if (Instance != null) Instance.Play2D(Instance.reload, 0.72f, 0.98f, 1.02f);
        }

        public static void PlayGlaiveSlash()
        {
            if (Instance != null) Instance.Play2D(Instance.glaiveSlash, 0.78f, 0.90f, 1.12f);
        }

        public static void PlayHitmarker(bool isCrit)
        {
            if (Instance == null) return;
            if (isCrit)
                Instance.Play2D(Instance.critHit, 0.82f, 0.96f, 1.06f);
            else
                Instance.Play2D(Instance.hitmarker, 0.62f, 0.95f, 1.08f);
        }

        public static void PlayPlayerHurt()
        {
            if (Instance != null) Instance.Play2D(Instance.playerHurt, 0.80f, 0.92f, 1.06f);
        }

        public static void PlayShieldBreak()
        {
            if (Instance != null) Instance.Play2D(Instance.shieldBreak, 0.90f, 0.96f, 1.04f);
        }

        public static void PlayFootstep(bool sprinting = false)
        {
            if (Instance != null) Instance.Play2D(Instance.footstep, sprinting ? 0.42f : 0.28f, 0.86f, 1.16f);
        }

        public static void PlayJumpJet()
        {
            if (Instance != null) Instance.Play2D(Instance.jumpJet, 0.65f, 0.94f, 1.08f);
        }

        public static void PlayLootPickup()
        {
            if (Instance != null) Instance.Play2D(Instance.lootPickup, 0.82f, 0.98f, 1.05f);
        }

        public static void PlayBossRoar(Vector3 worldPos)
        {
            if (Instance != null) Instance.Play3D(Instance.bossRoar, worldPos, 0.95f, 0.92f, 1.04f);
        }

        public static void PlayDeath()
        {
            if (Instance != null) Instance.Play2D(Instance.death, 0.92f, 0.98f, 1.02f);
        }
    }
}
