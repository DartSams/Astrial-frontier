using UnityEngine;

namespace AstralFrontier
{
    /// <summary>
    /// Procedural animator for CrystalBeastBoss: idle breathing, heavy quadrupedal prowl bob/roll,
    /// slam rear-up telegraph, lunge crouch-and-stretch, stagger recoil shake, and dramatic death collapse.
    /// </summary>
    public class BossAnimator : MonoBehaviour
    {
        private Vector3 _baseScale;
        private Vector3 _lastPos;
        private float _prowlPhase;
        private float _slamTimer;
        private float _slamDuration = 0.85f;
        private float _lungeTimer;
        private float _lungeDuration = 0.95f;
        private float _staggerTimer;
        private float _hurtTimer;
        private const float HurtDuration = 0.32f;
        private Renderer[] _renderers;
        private Color[] _origEmission;
        private float[] _origStrength;
        private bool _flashActive;
        private float _deathTimer;
        private bool _isDying;
        private bool _initialized;

        private Transform _visualChild;
        private Vector3 _childBasePos;
        private Quaternion _childBaseRot;

        private void Start()
        {
            InitIfNeeded();
        }

        private void InitIfNeeded()
        {
            if (_initialized) return;
            _baseScale = transform.localScale;
            _lastPos = transform.position;
            if (transform.childCount > 0)
            {
                // Animate the root transform scale + subtle pitch/roll on the first body child or whole root
                _visualChild = transform.Find("Boss_Body") ?? transform.GetChild(0);
                if (_visualChild != null)
                {
                    _childBasePos = _visualChild.localPosition;
                    _childBaseRot = _visualChild.localRotation;
                }
            }
            _renderers = GetComponentsInChildren<Renderer>(true);
            _origEmission = new Color[_renderers.Length];
            _origStrength = new float[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                Material m = _renderers[i] != null ? _renderers[i].sharedMaterial : null;
                _origEmission[i] = (m != null && m.HasProperty("_EmissionColor")) ? m.GetColor("_EmissionColor") : Color.black;
                _origStrength[i] = (m != null && m.HasProperty("_EmissionStrength")) ? m.GetFloat("_EmissionStrength") : 0f;
            }
            _initialized = true;
        }

        /// <summary>Crisp hit-reaction jolt + emissive flash on every weapon/glaive hit.</summary>
        public void TriggerHurt()
        {
            InitIfNeeded();
            if (_isDying) return;
            _hurtTimer = HurtDuration;
        }

        public void TriggerSlamTelegraph(float duration = 0.85f)
        {
            InitIfNeeded();
            _slamDuration = Mathf.Max(0.2f, duration);
            _slamTimer = _slamDuration;
        }

        public void TriggerLunge(float duration = 1.0f)
        {
            InitIfNeeded();
            _lungeDuration = Mathf.Max(0.2f, duration);
            _lungeTimer = _lungeDuration;
        }

        public void TriggerStagger(float duration = 1.2f)
        {
            InitIfNeeded();
            _staggerTimer = Mathf.Max(_staggerTimer, duration);
        }

        public void TriggerDeath()
        {
            InitIfNeeded();
            _isDying = true;
            _deathTimer = 0f;
        }

        public void ResetVisuals()
        {
            InitIfNeeded();
            _isDying = false;
            _deathTimer = 0f;
            _slamTimer = 0f;
            _lungeTimer = 0f;
            _staggerTimer = 0f;
            _hurtTimer = 0f;
            transform.localScale = _baseScale;
            if (_visualChild != null)
            {
                _visualChild.localPosition = _childBasePos;
                _visualChild.localRotation = _childBaseRot;
            }
        }

        private void LateUpdate()
        {
            InitIfNeeded();
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_isDying)
            {
                _deathTimer += dt;
                float p = Mathf.Clamp01(_deathTimer / 1.1f);
                if (_visualChild != null)
                {
                    _visualChild.localRotation = _childBaseRot * Quaternion.Euler(p * 18f, 0f, p * 78f);
                    _visualChild.localPosition = _childBasePos + new Vector3(0f, -p * 0.85f, 0f);
                }
                return;
            }

            float speed = (transform.position - _lastPos).magnitude / Mathf.Max(0.0001f, dt);
            _lastPos = transform.position;

            float moveFactor = Mathf.Clamp01(speed / 5.5f);
            _prowlPhase += dt * (2.6f + moveFactor * 6.5f);

            // Base breathing pulse
            float breath = Mathf.Sin(Time.time * 2.2f);
            Vector3 scaleMod = new Vector3(1f + breath * 0.018f, 1f - breath * 0.014f, 1f + breath * 0.018f);

            float pitch = 0f;
            float roll = Mathf.Sin(_prowlPhase) * (1.2f + moveFactor * 5.2f);
            float yBob = Mathf.Abs(Mathf.Sin(_prowlPhase)) * (0.04f + moveFactor * 0.16f);

            // Slam rear-up telegraph & crash down
            if (_slamTimer > 0f)
            {
                _slamTimer = Mathf.Max(0f, _slamTimer - dt);
                float p = 1f - (_slamTimer / _slamDuration);
                if (p < 0.78f)
                {
                    float rear = Mathf.Sin((p / 0.78f) * Mathf.PI * 0.5f);
                    pitch = -26f * rear;
                    yBob += rear * 0.65f;
                    scaleMod = new Vector3(1.06f, 1.08f, 0.94f);
                }
                else
                {
                    float drop = (p - 0.78f) / 0.22f;
                    pitch = Mathf.Lerp(-26f, 14f, drop);
                    yBob += Mathf.Lerp(0.65f, -0.15f, drop);
                    scaleMod = new Vector3(1.12f, 0.88f, 1.10f);
                }
            }
            // Lunge crouch and forward stretch
            else if (_lungeTimer > 0f)
            {
                _lungeTimer = Mathf.Max(0f, _lungeTimer - dt);
                float p = 1f - (_lungeTimer / _lungeDuration);
                if (p < 0.52f)
                {
                    float crouch = Mathf.Sin((p / 0.52f) * Mathf.PI * 0.5f);
                    pitch = 10f * crouch;
                    yBob -= crouch * 0.25f;
                    scaleMod = new Vector3(1.08f, 0.84f, 0.90f);
                }
                else
                {
                    float stretch = Mathf.Sin(((p - 0.52f) / 0.48f) * Mathf.PI);
                    pitch = -8f * stretch;
                    yBob += stretch * 0.30f;
                    scaleMod = new Vector3(0.92f, 0.96f, 1.16f);
                }
            }

            // Hurt jolt: quick recoil snap with smooth settle + emissive flash
            float hurtEnv = 0f;
            if (_hurtTimer > 0f)
            {
                _hurtTimer = Mathf.Max(0f, _hurtTimer - dt);
                float hp = 1f - (_hurtTimer / HurtDuration);
                hurtEnv = hp < 0.2f ? 1f - Mathf.Pow(1f - hp / 0.2f, 3f) : 1f - Mathf.SmoothStep(0f, 1f, (hp - 0.2f) / 0.8f);
                pitch -= hurtEnv * 9f;
                roll += Mathf.Sin(hp * Mathf.PI * 2f) * hurtEnv * 5f;
                yBob -= hurtEnv * 0.10f;
                scaleMod = Vector3.Scale(scaleMod, new Vector3(1f + hurtEnv * 0.05f, 1f - hurtEnv * 0.07f, 1f - hurtEnv * 0.04f));
            }
            ApplyHurtFlash(hurtEnv);

            // Stagger violent recoil shake
            if (_staggerTimer > 0f)
            {
                _staggerTimer = Mathf.Max(0f, _staggerTimer - dt);
                float shake = Mathf.Sin(Time.time * 42f) * Mathf.Clamp01(_staggerTimer);
                roll += shake * 12f;
                pitch -= Mathf.Abs(shake) * 8f;
            }

            transform.localScale = Vector3.Scale(_baseScale, scaleMod);
            if (_visualChild != null)
            {
                _visualChild.localPosition = _childBasePos + new Vector3(0f, yBob, 0f);
                _visualChild.localRotation = _childBaseRot * Quaternion.Euler(pitch, 0f, roll);
            }
        }
        private void ApplyHurtFlash(float env)
        {
            if (_renderers == null) return;
            if (env <= 0.001f)
            {
                if (!_flashActive) return;
                _flashActive = false;
                env = 0f;
            }
            else
            {
                _flashActive = true;
            }
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer r = _renderers[i];
                if (r == null) continue;
                Material m = r.material;
                if (m == null || !m.HasProperty("_EmissionColor")) continue;
                m.SetColor("_EmissionColor", Color.Lerp(_origEmission[i], new Color(1f, 0.85f, 0.65f), env));
                if (m.HasProperty("_EmissionStrength")) m.SetFloat("_EmissionStrength", Mathf.Lerp(_origStrength[i], Mathf.Max(_origStrength[i], 1f) + 3.5f, env));
            }
        }
    }
}
