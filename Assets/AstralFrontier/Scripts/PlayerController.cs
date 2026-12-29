using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        [Header("Health & Respawn")]
        public float maxHealth = 100f;
        public float currentHealth = 100f;
        public Vector3 respawnPosition = new Vector3(0f, 1.5f, 16f);

        [Header("Movement")]
        public float walkSpeed = 7.2f;
        public float sprintSpeed = 10.5f;

        // Temporary Astral Buff Shrine timers
        private float _voidHasteEndTime;
        private float _overchargeEndTime;
        private float _aegisWardEndTime;
        public float jumpForce = 7.8f;
        public float gravity = 21f;

        [Header("Camera (3rd-Person & 1st-Person Toggle [V])")]
        public Camera playerCamera;
        public float mouseSensitivity = 2.6f;
        public float baseFov = 65f;
        public float adsFov = 45f;
        public bool invertY = false;
        public Vector3 hipCameraOffset = new Vector3(0.85f, 2.05f, -4.4f);
        public Vector3 adsCameraOffset = new Vector3(0.68f, 1.72f, -2.15f);
        public float firstPersonEyeHeight = 1.58f;

        [Header("Guardian Abilities")]
        public float grenadeCooldown = 6.0f;
        public float grenadeDamage = 85f;
        public float grenadeRadius = 5.5f;
        public float overclockCooldown = 10.0f;
        public float overclockDuration = 5.0f;
        public float stealthBlinkDistance = 7.5f;
        public float stealthDuration = 4.0f;
        public float stealthBaseCooldown = 5.0f;
        public float novaBaseDamage = 260f;
        public float novaSplashDamage = 160f;
        public float novaBaseRadius = 9.5f;
        public float novaBaseCooldown = 18.0f;

        // Legacy fields kept as harmless stubs for external script compatibility
        [HideInInspector] public float vaultForce = 13.5f;
        [HideInInspector] public float vaultCooldown = 6.0f;
        [HideInInspector] public float glaiveDamage = 48f;
        [HideInInspector] public float glaiveRange = 3.8f;

        [Header("Weapon Visuals")]
        public GameObject pulseRifleObject;
        public GameObject energyGlaiveObject;

        [Header("Loot Inventory")]
        public List<HarvestedPart> carriedParts = new List<HarvestedPart>();
        public List<HarvestedPart> stashedParts = new List<HarvestedPart>();

        public bool isDead;
        public float DeathDuration = 2.2f;
        public float DeathElapsed { get; private set; }
        public float hurtFlashAlpha { get; private set; }

        public bool IsFirstPerson { get; private set; }
        public bool IsADS { get; private set; }
        public bool IsSprinting { get; private set; }
        public Vector3 CurrentHorizontalVelocity { get; private set; }
        public bool IsInGlaiveMode => false;
        public bool IsStealthed => Time.time < _stealthUntil;
        public bool HasStealthCritArmed { get; private set; }
        public bool IsOverclockActive => Time.time < _overclockEndTime;
        public float OverclockTimeRemaining => Mathf.Max(0f, _overclockEndTime - Time.time);

        public float GrenadeCooldownRemaining => Mathf.Max(0f, _nextGrenadeTime - Time.time);
        public float OverclockCooldownRemaining => Mathf.Max(0f, _nextOverclockTime - Time.time);
        public float VaultCooldownRemaining => GrenadeCooldownRemaining;
        public float StealthCooldownRemaining => Mathf.Max(0f, _nextStealthTime - Time.time);
        public float NovaCooldownRemaining => Mathf.Max(0f, _nextNovaTime - Time.time);
        public float NovaEffectiveCooldown => Mathf.Max(0.1f, novaBaseCooldown * (_skillTree != null ? _skillTree.GetNovaCooldownMultiplier() : 1f));

        public string ActiveNotification { get; private set; } = string.Empty;
        public float NotificationExpireTime { get; private set; }

        private CharacterController _cc;
        private ExoticWeaponController _weapon;
        private SkillTreeManager _skillTree;
        private FateWheelGambling _fateWheel;
        private HunterAnimator _hunterAnim;
        private MagicAbilityVFX _magicVfx;

        private Vector3 _velocity;
        private Vector3 _externalVelocity;
        private float _yaw;
        private float _pitch = 10f;
        private int _jumpsRemaining = 2;

        private float _nextGrenadeTime;
        private float _nextOverclockTime;
        private float _overclockEndTime;
        private float _nextStealthTime;
        private float _stealthUntil;
        private float _nextNovaTime;
        private float _hitShakeTimer;
        private float _deathOrbit;
        private float _recoilPitch;
        private float _recoilYaw;
        private float _footstepTimer;

        // Smooth 1st/3rd person camera transition state
        private float _fpBlend;
        private bool _thirdPersonBodyVisible = true;
        private Renderer[] _cachedBodyRenderers;

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            if (_cc != null)
            {
                _cc.radius = Mathf.Clamp(_cc.radius, 0.36f, 0.50f);
                _cc.height = Mathf.Clamp(_cc.height, 1.75f, 2.05f);
                _cc.center = new Vector3(0f, _cc.height * 0.5f, 0f);
                _cc.slopeLimit = 48f;
                _cc.stepOffset = Mathf.Min(0.45f, _cc.height * 0.32f);
                _cc.skinWidth = 0.06f;
                _cc.minMoveDistance = 0f;
                CollisionUtility.IgnoreOwnHierarchyColliders(_cc);
            }
            _weapon = GetComponent<ExoticWeaponController>();
            _skillTree = GetComponent<SkillTreeManager>();
            _fateWheel = GetComponent<FateWheelGambling>();
            _hunterAnim = GetComponent<HunterAnimator>();
            _magicVfx = MagicAbilityVFX.GetOrCreate(this);
            currentHealth = maxHealth;
            respawnPosition = transform.position;

            RemoveEnergyGlaiveVisual();
        }

        private void Start()
        {
            if (playerCamera == null) playerCamera = Camera.main;
            _yaw = transform.eulerAngles.y;
            RemoveEnergyGlaiveVisual();
            PolishPlayerVisualMaterials();
            RefreshThirdPersonBodyVisibility(true);

            if (GameMenuManager.IsGameplayActive)
            {
                LockCursor(true);
                ShowNotification("Welcome to Astral Frontier! Press [1]-[4] to swap guns & [V] for 1st/3rd Person!");
            }
        }

        private void PolishPlayerVisualMaterials()
        {
            Transform fpRoot = _weapon != null ? _weapon.FirstPersonViewmodelRoot : null;
            Renderer[] rends = GetComponentsInChildren<Renderer>(true);
            Color cyanGlow = new Color(0.16f, 0.90f, 1.0f) * 1.8f;

            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null || r is ParticleSystemRenderer) continue;
                if (fpRoot != null && r.transform.IsChildOf(fpRoot)) continue;
                if (_weapon != null && _weapon.ShouldKeepRendererHiddenInThirdPerson(r)) continue;

                string objName = r.gameObject.name.ToLowerInvariant();
                Material[] mats = r.materials;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null) continue;
                    string mn = mat.name.ToLowerInvariant();
                    bool isGlowAccent = objName.Contains("visor") || objName.Contains("eye") || objName.Contains("thruster") ||
                                        objName.Contains("glow") || objName.Contains("core") ||
                                        mn.Contains("visor") || mn.Contains("glow") || mn.Contains("emiss") ||
                                        mn.Contains("thruster") || mn.Contains("accent") || mn.Contains("cyan");

                    if (isGlowAccent)
                    {
                        mat.EnableKeyword("_EMISSION");
                        if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", cyanGlow);
                        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.88f);
                        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.88f);
                    }
                    else
                    {
                        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", Mathf.Clamp(mat.GetFloat("_Metallic") + 0.18f, 0.48f, 0.78f));
                        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", Mathf.Clamp(mat.GetFloat("_Smoothness") + 0.14f, 0.56f, 0.80f));
                        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", Mathf.Clamp(mat.GetFloat("_Glossiness") + 0.14f, 0.56f, 0.80f));
                    }
                }
            }
        }

        private void RemoveEnergyGlaiveVisual()
        {
            if (energyGlaiveObject != null)
            {
                energyGlaiveObject.SetActive(false);
                Destroy(energyGlaiveObject);
                energyGlaiveObject = null;
            }
        }

        private void Update()
        {
            if (!GameMenuManager.IsGameplayActive)
            {
                IsADS = false;
                return;
            }

            if (hurtFlashAlpha > 0f)
            {
                hurtFlashAlpha = Mathf.MoveTowards(hurtFlashAlpha, 0f, Time.deltaTime / 0.45f);
            }
            if (_hitShakeTimer > 0f) _hitShakeTimer = Mathf.Max(0f, _hitShakeTimer - Time.deltaTime);

            if (isDead)
            {
                IsADS = false;
                // Show character during death orbit
                if (!_thirdPersonBodyVisible) RefreshThirdPersonBodyVisibility(true);
                if (_weapon != null) _weapon.SetFirstPersonViewmodelVisible(false);
                UpdateDeathSequence();
                UpdateCameraTransform();
                return;
            }

            HandleOverlayToggles();
            bool uiOpen = IsAnyOverlayOpen();

            if (!uiOpen)
            {
                if (Input.GetKeyDown(KeyCode.V))
                {
                    SetFirstPerson(!IsFirstPerson);
                }

                HandleCameraLook();
                HandleMovement();
                HandleAbilities();
                if (_weapon != null) _weapon.HandleWeaponInput(false);
            }
            else
            {
                IsADS = false;
            }

            UpdateCameraTransform();

            // Safety check if player falls off the floating island
            if (transform.position.y < -25f)
            {
                DieAndRespawn("You fell into the Astral Abyss! Carried parts lost.");
            }
        }

        public void SetFirstPerson(bool firstPerson)
        {
            if (IsFirstPerson == firstPerson) return;
            IsFirstPerson = firstPerson;
            PersonaAudioDirector.PlayUITabSwitch();
            ShowNotification(IsFirstPerson ? "Camera: First-Person View [V]" : "Camera: Third-Person View [V]");
            SyncPerspectiveVisuals();
        }

        public void SyncPerspectiveVisuals()
        {
            bool showFP = IsFirstPerson && !isDead && _fpBlend >= 0.45f;
            if (IsFirstPerson && !isDead && _fpBlend < 0.45f)
            {
                // Will flip cleanly once blend crosses threshold in UpdateCameraTransform
                showFP = false;
            }
            RefreshThirdPersonBodyVisibility(!showFP);
            if (_weapon != null)
            {
                _weapon.SetFirstPersonViewmodelVisible(showFP);
            }
        }

        public void RefreshThirdPersonBodyVisibility(bool visible)
        {
            _thirdPersonBodyVisible = visible;
            Transform fpRoot = _weapon != null ? _weapon.FirstPersonViewmodelRoot : null;
            _cachedBodyRenderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < _cachedBodyRenderers.Length; i++)
            {
                Renderer r = _cachedBodyRenderers[i];
                if (r == null) continue;
                if (r is ParticleSystemRenderer) continue;
                if (fpRoot != null && r.transform.IsChildOf(fpRoot)) continue;
                // Keep original hidden pulse rifle mesh hidden when procedural models are active
                if (_weapon != null && _weapon.ShouldKeepRendererHiddenInThirdPerson(r))
                {
                    r.enabled = false;
                    continue;
                }
                r.enabled = visible;
            }
        }

        private void HandleOverlayToggles()
        {
            // Expedition Complete modal is showing: keep Fate Wheel / Skill Tree closed underneath it
            if (ExpeditionFlowManager.IsVictoryModalOpen) return;

            if (Input.GetKeyDown(KeyCode.G) && _fateWheel != null)
            {
                _fateWheel.isOpen = !_fateWheel.isOpen;
                if (_fateWheel.isOpen && _skillTree != null) _skillTree.isOpen = false;
                LockCursor(!IsAnyOverlayOpen());
            }

            if (Input.GetKeyDown(KeyCode.K) && _skillTree != null)
            {
                _skillTree.isOpen = !_skillTree.isOpen;
                if (_skillTree.isOpen && _fateWheel != null) _fateWheel.isOpen = false;
                LockCursor(!IsAnyOverlayOpen());
            }

            if (GameMenuManager.Instance == null && Input.GetKeyDown(KeyCode.Escape) && IsAnyOverlayOpen())
            {
                if (_fateWheel != null) _fateWheel.isOpen = false;
                if (_skillTree != null) _skillTree.isOpen = false;
                LockCursor(true);
            }
        }

        public bool IsAnyOverlayOpen()
        {
            return (_fateWheel != null && _fateWheel.isOpen)
                || (_skillTree != null && _skillTree.isOpen)
                || InventoryUI.IsOpen
                || ControlsMenuUI.IsOpen
                || ExpeditionFlowManager.IsVictoryModalOpen;
        }

        private void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        public void AddRecoilKick(float pitchKick, float yawKick)
        {
            _recoilPitch = Mathf.Clamp(_recoilPitch + pitchKick, -14f, 14f);
            _recoilYaw = Mathf.Clamp(_recoilYaw + yawKick, -6f, 6f);
        }

        private void HandleCameraLook()
        {
            _yaw += Input.GetAxis("Mouse X") * mouseSensitivity;
            float ySign = invertY ? 1f : -1f;
            _pitch += Input.GetAxis("Mouse Y") * mouseSensitivity * ySign;
            float minPitch = IsFirstPerson ? -78f : -42f;
            float maxPitch = IsFirstPerson ? 78f : 65f;
            _pitch = Mathf.Clamp(_pitch, minPitch, maxPitch);

            IsADS = Input.GetMouseButton(1);
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
        }

        private void UpdateCameraTransform()
        {
            if (playerCamera == null) return;

            _recoilPitch = Mathf.Lerp(_recoilPitch, 0f, Time.deltaTime * 10f);
            _recoilYaw = Mathf.Lerp(_recoilYaw, 0f, Time.deltaTime * 10f);

            float targetFpBlend = (IsFirstPerson && !isDead) ? 1f : 0f;
            _fpBlend = Mathf.MoveTowards(_fpBlend, targetFpBlend, Time.deltaTime * 7.5f);

            bool shouldShowFP = !isDead && _fpBlend >= 0.55f;
            if (shouldShowFP == _thirdPersonBodyVisible)
            {
                RefreshThirdPersonBodyVisibility(!shouldShowFP);
                if (_weapon != null) _weapon.SetFirstPersonViewmodelVisible(shouldShowFP);
            }

            float minClamp = IsFirstPerson ? -82f : -48f;
            float maxClamp = IsFirstPerson ? 82f : 68f;
            Quaternion camRot = Quaternion.Euler(Mathf.Clamp(_pitch - _recoilPitch, minClamp, maxClamp), _yaw + _recoilYaw, 0f);

            Vector3 desiredOffset = IsADS ? adsCameraOffset : hipCameraOffset;
            Vector3 pivot = transform.position + Vector3.up * 0.2f;
            Vector3 thirdPersonPos = pivot + camRot * desiredOffset;
            Vector3 firstPersonPos = transform.position + Vector3.up * firstPersonEyeHeight;

            float smoothT = Mathf.SmoothStep(0f, 1f, _fpBlend);
            Vector3 desiredPos = Vector3.Lerp(thirdPersonPos, firstPersonPos, smoothT);

            if (isDead)
            {
                _deathOrbit += Time.deltaTime * 9f;
                float pull = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(DeathElapsed / DeathDuration));
                Vector3 deathOffset = Quaternion.Euler(0f, _deathOrbit, 0f) * hipCameraOffset;
                desiredPos = transform.position + Vector3.up * 0.2f + deathOffset * Mathf.Lerp(1f, 1.55f, pull) + Vector3.up * (0.9f * pull);
                camRot = Quaternion.LookRotation((transform.position + Vector3.up * 0.9f - desiredPos).normalized, Vector3.up);
            }

            if (_fpBlend >= 0.99f && !isDead)
            {
                // Locked tightly to eye height in full 1st-person for crisp zero-lag FPS feel
                playerCamera.transform.position = firstPersonPos;
            }
            else
            {
                float followRate = Mathf.Lerp(14f, 28f, smoothT);
                playerCamera.transform.position = Vector3.Lerp(playerCamera.transform.position, desiredPos, Time.deltaTime * followRate);
            }
            playerCamera.transform.rotation = camRot;

            if (_hitShakeTimer > 0f)
            {
                float s = _hitShakeTimer / 0.28f;
                float shakeAmp = (IsFirstPerson ? 0.045f : 0.09f) * s * s;
                playerCamera.transform.position += playerCamera.transform.right * (Mathf.Sin(Time.time * 71f) * shakeAmp)
                    + playerCamera.transform.up * (Mathf.Sin(Time.time * 93f + 1.3f) * shakeAmp);
                playerCamera.transform.rotation *= Quaternion.Euler(Mathf.Sin(Time.time * 83f) * 1.6f * s, 0f, Mathf.Sin(Time.time * 67f) * 1.2f * s);
            }

            float fpBaseFov = baseFov + 5f;
            float magicFovOffset = _magicVfx != null ? _magicVfx.CameraFovOffset : 0f;
            float targetFov = (IsADS
                ? (IsFirstPerson ? adsFov + 4f : adsFov)
                : Mathf.Lerp(baseFov, fpBaseFov, smoothT)) + magicFovOffset;
            playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, targetFov, Time.deltaTime * 12f);
        }

        private void HandleMovement()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            bool grounded = _cc.isGrounded;
            if (grounded && _velocity.y < 0f)
            {
                _velocity.y = -2f;
                _jumpsRemaining = 2;
            }

            float h = Input.GetAxisRaw("Horizontal");
            float v = Input.GetAxisRaw("Vertical");
            Vector3 moveDir = (transform.forward * v + transform.right * h).normalized;
            bool sprintHeld = (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.LeftControl)) && !IsADS && v > 0.1f;
            IsSprinting = sprintHeld && moveDir.sqrMagnitude > 0.01f;
            float speed = (IsSprinting ? sprintSpeed : walkSpeed) * GetShrineSpeedMultiplier();
            if (IsADS) speed *= 0.68f;

            Vector3 horizMove = moveDir * speed;
            CurrentHorizontalVelocity = horizMove + new Vector3(_externalVelocity.x, 0f, _externalVelocity.z);

            if (Input.GetKeyDown(KeyCode.Space) && _jumpsRemaining > 0)
            {
                _velocity.y = jumpForce;
                _jumpsRemaining--;
                AudioManager.PlayJumpJet();
            }

            _velocity.y = Mathf.Clamp(_velocity.y - gravity * dt, -32f, 36f);

            // Swept CharacterController.Move so high-speed falls, JumpPads, or hitches can never tunnel through floors/walls
            Vector3 totalMove = new Vector3(
                horizMove.x + _externalVelocity.x,
                _velocity.y + _externalVelocity.y,
                horizMove.z + _externalVelocity.z
            );
            CollisionUtility.MoveCharacterSwept(_cc, totalMove * dt, 0.42f, false);

            // Tactical footstep cadence while moving on ground
            if (grounded && moveDir.sqrMagnitude > 0.05f)
            {
                _footstepTimer -= dt;
                if (_footstepTimer <= 0f)
                {
                    AudioManager.PlayFootstep(IsSprinting);
                    _footstepTimer = IsSprinting ? 0.30f : 0.44f;
                }
            }
            else
            {
                _footstepTimer = 0.08f;
            }

            float drag = grounded ? 8.5f : 0.85f;
            _externalVelocity = Vector3.Lerp(_externalVelocity, Vector3.zero, dt * drag);
            if (_externalVelocity.sqrMagnitude < 0.01f) _externalVelocity = Vector3.zero;
        }

        public void ApplyExternalImpulse(Vector3 velocity)
        {
            _velocity.y = velocity.y;
            _externalVelocity = new Vector3(velocity.x, 0f, velocity.z);
            _jumpsRemaining = 1;
        }

        private void HandleAbilities()
        {
            // Q: Solar Grenade (Molten-gold parabolic energy grenade, 5.5m AoE)
            if (Input.GetKeyDown(KeyCode.Q) && Time.time >= _nextGrenadeTime)
            {
                PerformSolarGrenade();
            }

            // E: Overclock Surge (when not interacting with loot/interactables)
            bool canUseOverclock = !LootDropPickup.HasHighlightedLoot && !WorldInteractableBase.HasHighlightedInteractable;
            if (canUseOverclock && Input.GetKeyDown(KeyCode.E) && Time.time >= _nextOverclockTime)
            {
                PerformOverclockSurge();
            }

            // C: Assassin Stealth Blink + 4s Cloak + 2.5x Next-Hit Crit
            if (Input.GetKeyDown(KeyCode.C) && Time.time >= _nextStealthTime)
            {
                PerformStealthBlink();
            }

            // F: Wizard Space-Magic AoE Nova
            if (Input.GetKeyDown(KeyCode.F) && Time.time >= _nextNovaTime)
            {
                PerformSpaceMagicNova();
            }
        }

        private void PerformSolarGrenade()
        {
            _nextGrenadeTime = Time.time + grenadeCooldown;
            if (_magicVfx == null) _magicVfx = MagicAbilityVFX.GetOrCreate(this);
            ShowNotification("SOLAR GRENADE!");

            if (_weapon != null)
            {
                _weapon.TriggerSolarGrenadeCast(grenadeDamage, grenadeRadius, DetonateSolarGrenade);
            }
            else if (_magicVfx != null)
            {
                _magicVfx.CastSolarGrenade(grenadeDamage, grenadeRadius, DetonateSolarGrenade);
            }
        }

        private void DetonateSolarGrenade(Vector3 center)
        {
            float dmgMult = GetShrineDamageMultiplier() * GetOverclockDamageMultiplier();
            float stealthMult = ConsumeStealthCritMultiplier();
            float damage = grenadeDamage * dmgMult * stealthMult;
            bool isCrit = stealthMult > 1.01f;

            AudioManager.PlayPulseBurst(true);
            AstralVFX.SpawnImpactSparks(center, Vector3.up, true, true);
            StartCoroutine(SpawnBurstRing(center, new Color(1.0f, 0.56f, 0.10f), grenadeRadius * 2.0f));
            StartCoroutine(SpawnFlashLight(center, new Color(1.0f, 0.65f, 0.16f), 14f, 9f, 0.22f));

            Collider[] hits = Physics.OverlapSphere(center, grenadeRadius);
            HashSet<CrystalBeastBoss> bossesHit = new HashSet<CrystalBeastBoss>();
            HashSet<CrystalStalkerEnemy> stalkersHit = new HashSet<CrystalStalkerEnemy>();
            HashSet<BreakableBossPart> partsHit = new HashSet<BreakableBossPart>();
            HashSet<IAstralDamageable> damageablesHit = new HashSet<IAstralDamageable>();
            HashSet<DestructibleCrystalProp> crystalsHit = new HashSet<DestructibleCrystalProp>();
            HashSet<ExplosiveBarrel> barrelsHit = new HashSet<ExplosiveBarrel>();
            bool hitMonster = false;

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i];
                if (col == null) continue;

                ExplosiveBarrel barrel = col.GetComponentInParent<ExplosiveBarrel>();
                if (barrel != null && !barrel.IsDetonated && barrelsHit.Add(barrel))
                {
                    barrel.TakeDamage(damage, center);
                    continue;
                }

                DestructibleCrystalProp crystal = col.GetComponentInParent<DestructibleCrystalProp>();
                if (crystal != null && !crystal.IsShattered && crystalsHit.Add(crystal))
                {
                    crystal.TakeDamage(damage, center);
                    continue;
                }

                BreakableBossPart part = col.GetComponentInParent<BreakableBossPart>();
                if (part != null && !part.isBroken && partsHit.Add(part))
                {
                    Vector3 pd = part.transform.position - center;
                    HitFeelSystem.SetPendingHit(part.transform.position, pd.sqrMagnitude > 0.001f ? pd.normalized : Vector3.up, HitFeelKind.Nova);
                    part.TakePartDamage(damage * 0.85f, false);
                    HitFeelSystem.ClearPendingHit();
                    PrototypeHUD.SpawnDamageNumber(part.transform.position, damage * 0.85f, true);
                    hitMonster = true;
                }

                CrystalStalkerEnemy stalker = col.GetComponentInParent<CrystalStalkerEnemy>();
                if (stalker != null && !stalker.isDead && stalkersHit.Add(stalker))
                {
                    Vector3 sd = stalker.transform.position - center;
                    sd.y = 0f;
                    Vector3 dir = sd.sqrMagnitude > 0.001f ? sd.normalized : transform.forward;
                    HitFeelSystem.SetPendingHit(stalker.transform.position + Vector3.up * 0.6f, dir, HitFeelKind.Nova);
                    stalker.TakeDamage(damage, isCrit);
                    HitFeelSystem.ClearPendingHit();
                    PrototypeHUD.SpawnDamageNumber(stalker.transform.position + Vector3.up * 1.1f, damage, isCrit);
                    IAstralDamageable asDmg = stalker.GetComponent<IAstralDamageable>();
                    if (asDmg != null) damageablesHit.Add(asDmg);
                    hitMonster = true;
                    continue;
                }

                CrystalBeastBoss boss = col.GetComponentInParent<CrystalBeastBoss>();
                if (boss != null && !boss.isDead && bossesHit.Add(boss))
                {
                    Vector3 bd = boss.transform.position - center;
                    bd.y = 0f;
                    Vector3 dir = bd.sqrMagnitude > 0.001f ? bd.normalized : transform.forward;
                    HitFeelSystem.SetPendingHit(boss.transform.position + Vector3.up * 1.3f - dir * 1.2f, dir, HitFeelKind.Nova);
                    boss.TakeBodyDamage(damage, false);
                    HitFeelSystem.ClearPendingHit();
                    PrototypeHUD.SpawnDamageNumber(boss.transform.position + Vector3.up * 2.0f, damage, isCrit);
                    IAstralDamageable asDmg = boss.GetComponent<IAstralDamageable>();
                    if (asDmg != null) damageablesHit.Add(asDmg);
                    hitMonster = true;
                    continue;
                }

                IAstralDamageable dmgTarget = col.GetComponentInParent<IAstralDamageable>();
                if (dmgTarget != null && !dmgTarget.IsDead && damageablesHit.Add(dmgTarget))
                {
                    Vector3 targetPos = dmgTarget.DamageTransform != null ? dmgTarget.DamageTransform.position : col.bounds.center;
                    Vector3 td = targetPos - center;
                    td.y = 0f;
                    Vector3 dir = td.sqrMagnitude > 0.001f ? td.normalized : transform.forward;
                    HitFeelSystem.SetPendingHit(targetPos + Vector3.up * 0.6f, dir, HitFeelKind.Nova);
                    dmgTarget.TakeDamage(damage, isCrit);
                    HitFeelSystem.ClearPendingHit();
                    PrototypeHUD.SpawnDamageNumber(targetPos + Vector3.up * 1.2f, damage, isCrit);
                    hitMonster = true;
                }
            }

            if (hitMonster)
            {
                AudioManager.PlayHitmarker(true);
                PrototypeHUD.NotifyHit(true);
                HitFeelSystem.ConfirmMonsterHit(HitFeelKind.Nova, transform.forward);
            }
        }

        private void PerformOverclockSurge()
        {
            _nextOverclockTime = Time.time + overclockCooldown;
            _overclockEndTime = Time.time + overclockDuration;
            if (_magicVfx == null) _magicVfx = MagicAbilityVFX.GetOrCreate(this);

            if (_weapon != null)
            {
                _weapon.TriggerOverclockSurgeCast(overclockDuration);
            }
            else if (_magicVfx != null)
            {
                _magicVfx.CastOverclockSurge(overclockDuration, null, null);
            }

            PersonaAudioDirector.PlayUISkillUnlock();
            ShowNotification("OVERCLOCK SURGE! Arc Shockwave + Full Mag + Supercharged Weapon (5s)!");
        }

        private void PerformStealthBlink()
        {
            float cdMult = _skillTree != null ? _skillTree.GetStealthCooldownMultiplier() : 1f;
            _nextStealthTime = Time.time + (stealthBaseCooldown * cdMult);
            _stealthUntil = Time.time + stealthDuration;
            HasStealthCritArmed = true;

            Vector3 departurePos = transform.position;
            AstralVFX.SpawnStealthBlinkBurst(departurePos);
            Vector3 blinkDir = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
            if (blinkDir.sqrMagnitude < 0.01f) blinkDir = transform.forward;
            float safeBlinkDist = CollisionUtility.ComputeSweptMoveDistance(_cc, blinkDir, stealthBlinkDistance, 0.10f);
            if (safeBlinkDist > 0.05f)
            {
                CollisionUtility.MoveCharacterSwept(_cc, blinkDir * safeBlinkDist, 0.38f, true);
            }
            if (_hunterAnim != null) _hunterAnim.TriggerStealthBlink();
            AstralVFX.SpawnStealthBlinkBurst(transform.position);
            if (_magicVfx == null) _magicVfx = MagicAbilityVFX.GetOrCreate(this);
            if (_magicVfx != null) _magicVfx.CastVoidBlink(departurePos, transform.position);

            ShowNotification("VOID BLINK! 4s Cloak + 2.5x Next-Hit Weakpoint Crit!");
        }

        public float ConsumeStealthCritMultiplier()
        {
            if (!HasStealthCritArmed) return 1.0f;
            HasStealthCritArmed = false;
            _stealthUntil = 0f;
            float bonus = _skillTree != null ? _skillTree.GetStealthCritBonus() : 0f;
            return 2.5f + bonus;
        }

        private void PerformSpaceMagicNova()
        {
            float dmgMult = _skillTree != null ? _skillTree.GetNovaDamageMultiplier() : 1f;
            float radMult = _skillTree != null ? _skillTree.GetNovaRadiusMultiplier() : 1f;
            float cdMult = _skillTree != null ? _skillTree.GetNovaCooldownMultiplier() : 1f;

            _nextNovaTime = Time.time + (novaBaseCooldown * cdMult);
            float radius = novaBaseRadius * radMult;
            float directDmg = novaBaseDamage * dmgMult;
            float splashDmg = novaSplashDamage * dmgMult;

            if (_hunterAnim != null) _hunterAnim.TriggerMagicNova();
            if (_weapon != null) _weapon.TriggerCastDip(0.55f);
            if (_magicVfx == null) _magicVfx = MagicAbilityVFX.GetOrCreate(this);
            if (_magicVfx != null)
            {
                _magicVfx.CastNovaBomb(directDmg, splashDmg, radius);
            }
            ShowNotification("NOVA BOMB! BLACK HOLE SINGULARITY LAUNCHED!");
        }

        // Legacy stub retained for compatibility — Glaive removed
        public void SetWeaponMode(bool glaiveMode)
        {
            if (energyGlaiveObject != null) energyGlaiveObject.SetActive(false);
            if (pulseRifleObject != null) pulseRifleObject.SetActive(true);
        }

        public void TakeDamage(float amount)
        {
            TakeDamage(amount, -transform.forward);
        }

        /// <summary>hitDirection = direction the blow travels (from attacker toward the Hunter).</summary>
        public void TakeDamage(float amount, Vector3 hitDirection)
        {
            if (isDead) return;
            float incomingMult = (_skillTree != null ? _skillTree.GetIncomingDamageMultiplier() : 1f) * GetShrineIncomingDamageMultiplier();
            currentHealth = Mathf.Max(0f, currentHealth - amount * incomingMult);

            if (_hunterAnim == null) _hunterAnim = GetComponent<HunterAnimator>();
            if (_hunterAnim != null) _hunterAnim.TriggerHurt(hitDirection);
            hurtFlashAlpha = 1f;
            _hitShakeTimer = 0.28f;
            AudioManager.PlayPlayerHurt();
            AstralVFX.SpawnPlayerHurtSparks(transform.position);

            if (currentHealth <= 0f)
            {
                BeginDeath("YOU DIED BEFORE EXTRACTION! All carried parts were lost!");
            }
        }

        private void BeginDeath(string reason)
        {
            if (isDead) return;
            isDead = true;
            DeathElapsed = 0f;
            _deathOrbit = 0f;
            carriedParts.Clear();
            InventoryManager.Instance?.LoseCarriedLoot();
            _velocity = Vector3.zero;
            _externalVelocity = Vector3.zero;
            IsADS = false;
            if (_fateWheel != null) _fateWheel.isOpen = false;
            if (_skillTree != null) _skillTree.isOpen = false;
            if (_hunterAnim == null) _hunterAnim = GetComponent<HunterAnimator>();
            if (_hunterAnim != null) _hunterAnim.TriggerDeath();
            RefreshThirdPersonBodyVisibility(true);
            if (_weapon != null) _weapon.SetFirstPersonViewmodelVisible(false);
            AudioManager.PlayShieldBreak();
            AudioManager.PlayDeath();
            AstralVFX.SpawnShieldShatterBurst(transform.position);
            ShowNotification(reason);
        }

        private void UpdateDeathSequence()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            DeathElapsed += dt;
            if (_cc.enabled && !_cc.isGrounded)
            {
                _velocity.y = Mathf.Max(-32f, _velocity.y - gravity * dt);
                CollisionUtility.MoveCharacterSwept(_cc, Vector3.up * (_velocity.y * dt), 0.42f, false);
            }
            if (DeathElapsed >= DeathDuration)
            {
                FinishDeathRespawn();
            }
        }

        private void FinishDeathRespawn()
        {
            isDead = false;
            DeathElapsed = 0f;
            currentHealth = maxHealth;
            hurtFlashAlpha = 0f;
            _velocity = Vector3.zero;
            _externalVelocity = Vector3.zero;
            Physics.SyncTransforms();
            Vector3 safePos = CollisionUtility.FindSafeGroundPosition(respawnPosition, _cc != null ? _cc.radius : 0.42f, _cc != null ? _cc.height : 1.9f, transform, 5.0f);
            if (_cc != null) _cc.enabled = false;
            transform.position = safePos;
            if (_cc != null) _cc.enabled = true;
            if (_hunterAnim != null) _hunterAnim.ResetDeathPose();
            SyncPerspectiveVisuals();
            ShowNotification("Respawned at the Landing Outpost. Carried parts were lost.");
        }

        public void Heal(float amount)
        {
            if (isDead || amount <= 0f) return;
            currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
        }

        public void ApplyShrineBuff(ShrineBuffType type, float duration)
        {
            float end = Time.time + Mathf.Max(1f, duration);
            switch (type)
            {
                case ShrineBuffType.VoidHaste:
                    _voidHasteEndTime = Mathf.Max(_voidHasteEndTime, end);
                    ShowNotification($"Shrine of Void Haste active! +30% Speed ({Mathf.RoundToInt(duration)}s)");
                    break;
                case ShrineBuffType.Overcharge:
                    _overchargeEndTime = Mathf.Max(_overchargeEndTime, end);
                    ShowNotification($"Shrine of Overcharge active! +25% Weapon Damage & Fire Rate ({Mathf.RoundToInt(duration)}s)");
                    break;
                case ShrineBuffType.AegisWard:
                    _aegisWardEndTime = Mathf.Max(_aegisWardEndTime, end);
                    Heal(maxHealth);
                    ShowNotification($"Shrine of Aegis Ward active! Full Heal & +35% Armor ({Mathf.RoundToInt(duration)}s)");
                    break;
            }
        }

        public float GetShrineSpeedMultiplier() => Time.time < _voidHasteEndTime ? 1.30f : 1.0f;
        public float GetShrineDamageMultiplier() => Time.time < _overchargeEndTime ? 1.25f : 1.0f;
        public float GetShrineFireRateMultiplier() => Time.time < _overchargeEndTime ? 1.25f : 1.0f;
        public float GetShrineIncomingDamageMultiplier() => Time.time < _aegisWardEndTime ? 0.65f : 1.0f;
        public float GetOverclockDamageMultiplier() => IsOverclockActive ? 1.25f : 1.0f;
        public float GetOverclockFireRateMultiplier() => IsOverclockActive ? 1.35f : 1.0f;

        private void DieAndRespawn(string reason)
        {
            carriedParts.Clear();
            InventoryManager.Instance?.LoseCarriedLoot();
            currentHealth = maxHealth;
            _velocity = Vector3.zero;
            _externalVelocity = Vector3.zero;
            Physics.SyncTransforms();
            Vector3 safePos = CollisionUtility.FindSafeGroundPosition(respawnPosition, _cc != null ? _cc.radius : 0.42f, _cc != null ? _cc.height : 1.9f, transform, 5.0f);
            if (_cc != null) _cc.enabled = false;
            transform.position = safePos;
            if (_cc != null) _cc.enabled = true;
            ShowNotification(reason);
        }

        public void AddCarriedPart(HarvestedPart part)
        {
            carriedParts.Add(part);
            ShowNotification($"Harvested {part.displayName}! Extract at the Golden Beacon ([X]) to secure it.");
        }

        public int BankCarriedParts()
        {
            int count = carriedParts.Count;
            if (count == 0) return 0;
            stashedParts.AddRange(carriedParts);
            carriedParts.Clear();
            ShowNotification($"EXTRACTION COMPLETE! Secured {count} part(s) in your permanent Stash!");
            return count;
        }

        public void RemovePart(HarvestedPart part)
        {
            carriedParts.Remove(part);
            stashedParts.Remove(part);
        }

        public void TeleportToSpawn(Vector3 spawnPos, Quaternion spawnRot, bool resetHealth = true)
        {
            respawnPosition = spawnPos;
            _velocity = Vector3.zero;
            _externalVelocity = Vector3.zero;
            _jumpsRemaining = 2;
            _yaw = spawnRot.eulerAngles.y;
            _pitch = 10f;

            if (isDead)
            {
                isDead = false;
                DeathElapsed = 0f;
                hurtFlashAlpha = 0f;
                if (_hunterAnim != null) _hunterAnim.ResetDeathPose();
            }

            if (resetHealth)
            {
                currentHealth = maxHealth;
            }

            Physics.SyncTransforms();
            Vector3 safeSpawn = CollisionUtility.FindSafeGroundPosition(spawnPos, _cc != null ? _cc.radius : 0.42f, _cc != null ? _cc.height : 1.9f, transform, 5.0f);
            respawnPosition = safeSpawn;
            if (_cc != null) _cc.enabled = false;
            transform.position = safeSpawn;
            transform.rotation = spawnRot;
            if (_cc != null) _cc.enabled = true;
            Physics.SyncTransforms();
        }

        public void ShowNotification(string msg)
        {
            ActiveNotification = msg;
            NotificationExpireTime = Time.time + 4.2f;
        }

        private IEnumerator SpawnFlashLight(Vector3 pos, Color color, float range, float intensity, float duration)
        {
            GameObject go = new GameObject("AbilityFlashLight");
            go.transform.position = pos;
            Light pt = go.AddComponent<Light>();
            pt.type = LightType.Point;
            pt.color = color;
            pt.range = range;
            pt.intensity = intensity;
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                pt.intensity = Mathf.Lerp(intensity, 0f, t / duration);
                yield return null;
            }
            Destroy(go);
        }

        private IEnumerator SpawnBurstRing(Vector3 pos, Color color, float maxScale)
        {
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(ring.GetComponent<Collider>());
            ring.transform.position = pos;
            Renderer r = ring.GetComponent<Renderer>();
            if (r != null)
            {
                Shader sh = Shader.Find("AstralFrontier/AstralCelShader") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                Material m = new Material(sh);
                m.color = color;
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", color * 2.5f);
                r.material = m;
            }

            float t = 0f;
            while (t < 0.25f)
            {
                t += Time.deltaTime;
                float s = Mathf.Lerp(0.4f, maxScale, t / 0.25f);
                ring.transform.localScale = new Vector3(s, 0.25f, s);
                yield return null;
            }
            Destroy(ring);
        }
    }
}
