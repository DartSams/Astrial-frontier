using UnityEngine;

namespace AstralFrontier
{
    /// <summary>
    /// Drives the rigged Exo-Hunter skeletal Animator (Idle, Idle_Aim, Walk, Run, Run_Shoot,
    /// Shoot, Reload, Melee_Slash, Hurt, Death, Roll) and mounts weapons cleanly to the right hand bone.
    /// Includes damage emission flash, stealth transparency fade, and safe fallback if no Animator is found.
    /// </summary>
    public class HunterAnimator : MonoBehaviour
    {
        [Header("Rig & Animator References (Auto-Found)")]
        public Transform visualRoot;
        public Animator animator;
        public Transform rightHandBone;

        [Header("Weapon Bone Attachment Offsets")]
        public Vector3 rifleBoneLocalPos = new Vector3(0.02f, 0.14f, 0.06f);
        public Vector3 rifleBoneLocalEuler = new Vector3(85f, 0f, -90f);
        public Vector3 glaiveBoneLocalPos = new Vector3(0.0f, 0.12f, 0.04f);
        public Vector3 glaiveBoneLocalEuler = new Vector3(80f, 0f, -90f);

        private PlayerController _player;
        private CharacterController _cc;
        private Renderer[] _renderers;
        private Color[] _origBaseColors;
        private Color[] _origEmissionColors;
        private bool _tintModified;

        // Cached Animator parameter hashes
        private static readonly int HashSpeed = Animator.StringToHash("Speed");
        private static readonly int HashMoveX = Animator.StringToHash("MoveX");
        private static readonly int HashMoveZ = Animator.StringToHash("MoveZ");
        private static readonly int HashIsSprinting = Animator.StringToHash("IsSprinting");
        private static readonly int HashIsGrounded = Animator.StringToHash("IsGrounded");
        private static readonly int HashIsAiming = Animator.StringToHash("IsAiming");
        private static readonly int HashShoot = Animator.StringToHash("Shoot");
        private static readonly int HashReload = Animator.StringToHash("Reload");
        private static readonly int HashMelee = Animator.StringToHash("Melee");
        private static readonly int HashHurt = Animator.StringToHash("Hurt");
        private static readonly int HashDeath = Animator.StringToHash("Death");
        private static readonly int HashRespawn = Animator.StringToHash("Respawn");
        private static readonly int HashRoll = Animator.StringToHash("Roll");

        private float _smoothSpeed;
        private float _smoothMoveX;
        private float _smoothMoveZ;
        private float _fireHoldTimer;
        private float _hurtFlash;
        private float _vaultSpinTimer;
        private bool _weaponsAttached;
        private bool _hasValidAnimator;

        private void Awake()
        {
            _player = GetComponent<PlayerController>();
            _cc = GetComponent<CharacterController>();
        }

        private void Start()
        {
            AutoFindRig();
            AttachWeaponsToHandBone();
        }

        public void AutoFindRig()
        {
            if (visualRoot == null)
            {
                visualRoot = transform.Find("HunterVisual") ?? FindChildRecursive(transform, "HunterCharacterRigged");
            }

            if (animator == null)
            {
                animator = visualRoot != null
                    ? visualRoot.GetComponentInChildren<Animator>(true)
                    : GetComponentInChildren<Animator>(true);
            }

            if (animator != null)
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            _hasValidAnimator = animator != null && animator.runtimeAnimatorController != null;

            if (rightHandBone == null && visualRoot != null)
            {
                string[] candidates = { "Weapon", "Hand.R", "RightHand", "mixamorig:RightHand", "hand_r", "R_Hand" };
                for (int i = 0; i < candidates.Length; i++)
                {
                    rightHandBone = FindChildRecursive(visualRoot, candidates[i]);
                    if (rightHandBone != null) break;
                }
            }

            if (visualRoot != null)
            {
                _renderers = visualRoot.GetComponentsInChildren<Renderer>(true);
                _origBaseColors = new Color[_renderers.Length];
                _origEmissionColors = new Color[_renderers.Length];
                for (int i = 0; i < _renderers.Length; i++)
                {
                    Material m = _renderers[i] != null ? _renderers[i].sharedMaterial : null;
                    if (m != null)
                    {
                        _origBaseColors[i] = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor")
                            : (m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white);
                        _origEmissionColors[i] = m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor") : Color.black;
                    }
                }
            }
        }

        private void AttachWeaponsToHandBone()
        {
            if (_weaponsAttached || _player == null || rightHandBone == null) return;

            if (_player.pulseRifleObject != null)
            {
                _player.pulseRifleObject.transform.SetParent(rightHandBone, false);
                _player.pulseRifleObject.transform.localPosition = rifleBoneLocalPos;
                _player.pulseRifleObject.transform.localRotation = Quaternion.Euler(rifleBoneLocalEuler);
                // Compensate for armature scale (Quaternius rig has 100x armature scale so bone space is ~0.01x)
                Vector3 lossy = rightHandBone.lossyScale;
                float inv = lossy.x > 0.001f ? (1f / lossy.x) : 1f;
                _player.pulseRifleObject.transform.localScale = Vector3.one * inv;
                _player.pulseRifleObject.transform.localPosition = rifleBoneLocalPos * inv;
            }

            if (_player.energyGlaiveObject != null)
            {
                _player.energyGlaiveObject.transform.SetParent(rightHandBone, false);
                Vector3 lossy = rightHandBone.lossyScale;
                float inv = lossy.x > 0.001f ? (1f / lossy.x) : 1f;
                _player.energyGlaiveObject.transform.localScale = Vector3.one * inv;
                _player.energyGlaiveObject.transform.localPosition = glaiveBoneLocalPos * inv;
                _player.energyGlaiveObject.transform.localRotation = Quaternion.Euler(glaiveBoneLocalEuler);
            }

            _weaponsAttached = true;
        }

        // ------------------------------------------------------------------
        // Public Animation Triggers
        // ------------------------------------------------------------------

        public void TriggerWeaponRecoil(bool overcharged = false) { TriggerFireRecoil(overcharged ? 1.4f : 1f); }

        public void TriggerFireRecoil(float intensity = 1f)
        {
            _fireHoldTimer = 0.45f;
            if (_hasValidAnimator)
            {
                animator.ResetTrigger(HashShoot);
                animator.SetTrigger(HashShoot);
            }
        }

        public void TriggerReload(float duration = 1.45f)
        {
            if (_hasValidAnimator)
            {
                animator.ResetTrigger(HashReload);
                animator.SetTrigger(HashReload);
            }
        }

        public void TriggerHurt(Vector3 hitDirectionWorld = default)
        {
            _hurtFlash = 1f;
            if (_hasValidAnimator)
            {
                animator.ResetTrigger(HashHurt);
                animator.SetTrigger(HashHurt);
            }
        }

        public void TriggerDeath()
        {
            _hurtFlash = 1f;
            if (_hasValidAnimator)
            {
                animator.ResetTrigger(HashRespawn);
                animator.SetTrigger(HashDeath);
            }
        }

        public void ResetDeathPose() { TriggerRespawn(); }

        public void TriggerRespawn()
        {
            _hurtFlash = 0f;
            RestoreMaterialTint();
            if (_hasValidAnimator)
            {
                animator.ResetTrigger(HashDeath);
                animator.SetTrigger(HashRespawn);
            }
        }

        public void TriggerGlaiveVault()
        {
            _vaultSpinTimer = 0.50f;
            if (_hasValidAnimator) animator.SetTrigger(HashRoll);
        }

        public void TriggerGlaiveSlash(int comboIndex)
        {
            if (_hasValidAnimator)
            {
                animator.ResetTrigger(HashMelee);
                animator.SetTrigger(HashMelee);
            }
        }

        public void TriggerStealthBlink()
        {
            if (_hasValidAnimator) animator.SetTrigger(HashRoll);
        }

        public void TriggerMagicNova()
        {
            if (_hasValidAnimator) animator.SetTrigger(HashMelee);
        }

        // ------------------------------------------------------------------
        // Frame Update
        // ------------------------------------------------------------------

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_fireHoldTimer > 0f) _fireHoldTimer = Mathf.Max(0f, _fireHoldTimer - dt);
            if (_hurtFlash > 0f) _hurtFlash = Mathf.MoveTowards(_hurtFlash, 0f, dt / 0.35f);

            // Vault spin flair on visualRoot
            if (visualRoot != null)
            {
                if (_vaultSpinTimer > 0f)
                {
                    _vaultSpinTimer = Mathf.Max(0f, _vaultSpinTimer - dt);
                    float p = 1f - (_vaultSpinTimer / 0.50f);
                    visualRoot.localRotation = Quaternion.Euler(0f, p * 360f, 0f);
                }
                else if (visualRoot.localRotation != Quaternion.identity)
                {
                    visualRoot.localRotation = Quaternion.Slerp(visualRoot.localRotation, Quaternion.identity, 1f - Mathf.Exp(-14f * dt));
                }
            }

            UpdateAnimatorParameters(dt);
            UpdateMaterialTint();
        }

        private void UpdateAnimatorParameters(float dt)
        {
            if (!_hasValidAnimator)
            {
                if (animator != null && animator.runtimeAnimatorController != null)
                    _hasValidAnimator = true;
                else
                    return;
            }

            bool gameplayActive = GameMenuManager.IsGameplayActive && _player != null && !_player.isDead;
            Vector3 horizVel = gameplayActive ? _player.CurrentHorizontalVelocity : Vector3.zero;
            float walkSpeed = _player != null ? Mathf.Max(0.1f, _player.walkSpeed) : 7.2f;
            float sprintSpeed = _player != null ? Mathf.Max(walkSpeed + 0.1f, _player.sprintSpeed) : 10.5f;

            Vector3 localVel = transform.InverseTransformDirection(horizVel);
            float planarSpeed = horizVel.magnitude;

            bool grounded = _cc == null || _cc.isGrounded;
            bool isSprinting = gameplayActive && _player.IsSprinting && planarSpeed > walkSpeed * 0.75f;
            bool isAiming = gameplayActive && (_player.IsADS || _fireHoldTimer > 0f);

            // Speed parameter calibrated to HunterAnimatorController thresholds:
            // 0 = Idle (<= 0.15), 0.25..5.5 = Walk (0.15..6.5), 7.2..10.5 = Run (> 6.5)
            float targetSpeed = 0f;
            if (planarSpeed > 0.12f)
            {
                if (isSprinting)
                {
                    float t = Mathf.Clamp01((planarSpeed - walkSpeed * 0.7f) / Mathf.Max(0.5f, sprintSpeed - walkSpeed * 0.7f));
                    targetSpeed = Mathf.Lerp(7.2f, 10.5f, t);
                }
                else
                {
                    targetSpeed = Mathf.Lerp(0.35f, 5.5f, Mathf.Clamp01(planarSpeed / walkSpeed));
                }
            }

            float targetMoveX = planarSpeed > 0.12f ? Mathf.Clamp(localVel.x / planarSpeed, -1f, 1f) : 0f;
            float targetMoveZ = planarSpeed > 0.12f ? Mathf.Clamp(localVel.z / planarSpeed, -1f, 1f) : 0f;

            float damp = 1f - Mathf.Exp(-14f * dt);
            _smoothSpeed = Mathf.Lerp(_smoothSpeed, targetSpeed, damp);
            _smoothMoveX = Mathf.Lerp(_smoothMoveX, targetMoveX, damp);
            _smoothMoveZ = Mathf.Lerp(_smoothMoveZ, targetMoveZ, damp);

            animator.SetFloat(HashSpeed, _smoothSpeed);
            animator.SetFloat(HashMoveX, _smoothMoveX);
            animator.SetFloat(HashMoveZ, _smoothMoveZ);
            animator.SetBool(HashIsSprinting, isSprinting);
            animator.SetBool(HashIsGrounded, grounded);
            animator.SetBool(HashIsAiming, isAiming);
        }

        private void UpdateMaterialTint()
        {
            if (_renderers == null || _renderers.Length == 0) return;

            bool stealthed = _player != null && _player.IsStealthed;
            bool needTint = _hurtFlash > 0.01f || stealthed;

            if (!needTint)
            {
                if (_tintModified) RestoreMaterialTint();
                return;
            }

            _tintModified = true;
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] == null) continue;
                Material m = _renderers[i].material;
                if (m == null) continue;

                Color em = _origEmissionColors[i];
                if (_hurtFlash > 0.01f)
                    em = Color.Lerp(em, new Color(2.4f, 0.22f, 0.18f), _hurtFlash * 0.85f);
                else if (stealthed)
                    em = Color.Lerp(em, new Color(0.15f, 0.95f, 1.3f), 0.55f);

                if (m.HasProperty("_EmissionColor"))
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", em);
                }
            }
        }

        private void RestoreMaterialTint()
        {
            if (_renderers == null) return;
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] == null) continue;
                Material m = _renderers[i].material;
                if (m != null && m.HasProperty("_EmissionColor"))
                {
                    m.SetColor("_EmissionColor", _origEmissionColors[i]);
                }
            }
            _tintModified = false;
        }

        private static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (root == null) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform c = root.GetChild(i);
                if (c.name == targetName) return c;
                Transform found = FindChildRecursive(c, targetName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
