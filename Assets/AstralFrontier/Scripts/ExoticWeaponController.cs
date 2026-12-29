using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    public enum WeaponType
    {
        PulseRifle = 0,
        HandCannon = 1,
        AutoRifle = 2,
        ScatterShotgun = 3
    }

    public class ExoticWeaponController : MonoBehaviour
    {
        public struct WeaponConfig
        {
            public WeaponType type;
            public string displayName;
            public string shortName;
            public int maxMagazine;
            public float baseDamage;
            public float critMultiplier;
            public int pellets;
            public int burstCount;
            public float burstDelay;
            public float fireInterval;
            public float reloadDuration;
            public float maxRange;
            public float hipSpread;
            public float adsSpread;
            public float recoilPitch;
            public float recoilYaw;
            public float viewmodelKickZ;
            public float viewmodelKickPitch;
            public bool fullAuto;
            public Color accentColor;
            public Color tracerColor;
        }

        private static readonly WeaponConfig[] WeaponConfigs = new WeaponConfig[]
        {
            // [1] Astral Pulse Rifle (3-round burst)
            new WeaponConfig
            {
                type = WeaponType.PulseRifle,
                displayName = "ASTRAL PULSE RIFLE",
                shortName = "PULSE",
                maxMagazine = 36,
                baseDamage = 22f,
                critMultiplier = 1.6f,
                pellets = 1,
                burstCount = 3,
                burstDelay = 0.065f,
                fireInterval = 0.28f,
                reloadDuration = 1.45f,
                maxRange = 95f,
                hipSpread = 0.011f,
                adsSpread = 0.002f,
                recoilPitch = 0.72f,
                recoilYaw = 0.18f,
                viewmodelKickZ = 0.045f,
                viewmodelKickPitch = 4.2f,
                fullAuto = true,
                accentColor = new Color(0.14f, 0.94f, 1.0f),
                tracerColor = new Color(0.16f, 0.96f, 1.0f)
            },
            // [2] Void Hand Cannon (heavy deliberate revolver)
            new WeaponConfig
            {
                type = WeaponType.HandCannon,
                displayName = "VOID HAND CANNON",
                shortName = "HAND CANNON",
                maxMagazine = 10,
                baseDamage = 62f,
                critMultiplier = 2.0f,
                pellets = 1,
                burstCount = 1,
                burstDelay = 0f,
                fireInterval = 0.38f,
                reloadDuration = 1.60f,
                maxRange = 85f,
                hipSpread = 0.008f,
                adsSpread = 0.0012f,
                recoilPitch = 2.65f,
                recoilYaw = 0.36f,
                viewmodelKickZ = 0.095f,
                viewmodelKickPitch = 14.5f,
                fullAuto = false,
                accentColor = new Color(0.68f, 0.30f, 1.0f),
                tracerColor = new Color(0.76f, 0.34f, 1.0f)
            },
            // [3] Solar Auto Rifle (high-RPM full-auto)
            new WeaponConfig
            {
                type = WeaponType.AutoRifle,
                displayName = "SOLAR AUTO RIFLE",
                shortName = "AUTO",
                maxMagazine = 45,
                baseDamage = 15f,
                critMultiplier = 1.45f,
                pellets = 1,
                burstCount = 1,
                burstDelay = 0f,
                fireInterval = 0.095f,
                reloadDuration = 1.75f,
                maxRange = 85f,
                hipSpread = 0.018f,
                adsSpread = 0.0055f,
                recoilPitch = 0.52f,
                recoilYaw = 0.24f,
                viewmodelKickZ = 0.036f,
                viewmodelKickPitch = 3.2f,
                fullAuto = true,
                accentColor = new Color(1.0f, 0.62f, 0.14f),
                tracerColor = new Color(1.0f, 0.68f, 0.18f)
            },
            // [4] Arc Scatter Shotgun (8-pellet close-quarters blast)
            new WeaponConfig
            {
                type = WeaponType.ScatterShotgun,
                displayName = "ARC SCATTER SHOTGUN",
                shortName = "SHOTGUN",
                maxMagazine = 6,
                baseDamage = 18f,
                critMultiplier = 1.5f,
                pellets = 8,
                burstCount = 1,
                burstDelay = 0f,
                fireInterval = 0.68f,
                reloadDuration = 2.0f,
                maxRange = 34f,
                hipSpread = 0.056f,
                adsSpread = 0.036f,
                recoilPitch = 3.55f,
                recoilYaw = 0.65f,
                viewmodelKickZ = 0.135f,
                viewmodelKickPitch = 16.0f,
                fullAuto = false,
                accentColor = new Color(0.28f, 0.78f, 1.0f),
                tracerColor = new Color(0.40f, 0.86f, 1.0f)
            }
        };

        [Header("Active Weapon Telemetry (Synced Per Gun)")]
        public WeaponType ActiveWeapon = WeaponType.PulseRifle;
        public int maxMagazine = 36;
        public int currentAmmo = 36;
        public float baseDamagePerRound = 22f;
        public float burstDelay = 0.065f;
        public float timeBetweenBursts = 0.28f;
        public float reloadDuration = 1.45f;
        public float maxRange = 95f;

        [Header("Exotic Perk: Astral Resonance")]
        public int resonanceStacks;
        public bool isOvercharged;

        [Header("References")]
        public Transform muzzlePoint;
        public Camera aimCamera;

        public bool IsReloading { get; private set; }
        public float LastHitMarkerTime { get; private set; } = -10f;
        public bool LastHitWasCrit { get; private set; }
        public float RecoilBloom { get; private set; }
        public Transform FirstPersonViewmodelRoot => _fpPivot;
        public Transform ThirdPersonWeaponMount => _tpMount;

        public WeaponConfig ActiveConfig => WeaponConfigs[(int)ActiveWeapon];
        public static WeaponConfig GetConfig(WeaponType type) => WeaponConfigs[(int)type];

        private PlayerController _player;
        private SkillTreeManager _skillTree;
        private HunterAnimator _hunterAnim;

        private readonly int[] _magAmmo = new int[4] { 36, 10, 45, 6 };
        private bool _isFiringBurst;
        private float _nextFireAllowedTime;
        private float _lastScrollSwitchTime = -10f;
        private Coroutine _burstCoroutine;
        private Coroutine _reloadCoroutine;

        // 1st-person viewmodel & 3rd-person procedural weapon visuals
        private Transform _fpPivot;
        private readonly GameObject[] _fpModels = new GameObject[4];
        private readonly Transform[] _fpMuzzles = new Transform[4];
        private readonly List<Material> _fpAccentMats = new List<Material>();

        private Transform _tpMount;
        private readonly GameObject[] _tpModels = new GameObject[4];
        private readonly Transform[] _tpMuzzles = new Transform[4];
        private readonly HashSet<Renderer> _hiddenLegacyRenderers = new HashSet<Renderer>();
        private bool _visualsInitialized;
        private bool _fpVisible;

        // Procedural 1st-person viewmodel motion
        private float _vmKickZ;
        private float _vmKickPitch;
        private float _vmSwapDip;
        private float _vmReloadDip;
        private float _vmBobPhase;
        private Vector2 _vmSway;

        private void Awake()
        {
            _player = GetComponent<PlayerController>();
            _skillTree = GetComponent<SkillTreeManager>();
            _hunterAnim = GetComponent<HunterAnimator>();
            SyncActiveWeaponStats();
        }

        private void Start()
        {
            if (aimCamera == null) aimCamera = Camera.main;
            EnsureWeaponVisualsBuilt();
            ApplyActiveWeaponVisuals();
        }

        private void Update()
        {
            if (RecoilBloom > 0f)
            {
                RecoilBloom = Mathf.MoveTowards(RecoilBloom, 0f, Time.deltaTime * 3.8f);
            }

            if (!_visualsInitialized && aimCamera == null)
            {
                aimCamera = Camera.main;
            }
            if (!_visualsInitialized && aimCamera != null)
            {
                EnsureWeaponVisualsBuilt();
                ApplyActiveWeaponVisuals();
            }

            UpdateFirstPersonViewmodel();
            UpdateOverclockGlow();
        }

        public bool ShouldKeepRendererHiddenInThirdPerson(Renderer r)
        {
            return r != null && _hiddenLegacyRenderers.Contains(r);
        }

        public void SetFirstPersonViewmodelVisible(bool visible)
        {
            _fpVisible = visible;
            if (_fpPivot != null)
            {
                _fpPivot.gameObject.SetActive(visible);
            }
        }

        public void SwitchWeapon(WeaponType target)
        {
            if (target == ActiveWeapon) return;

            CancelActiveActionCoroutines();
            ActiveWeapon = target;
            SyncActiveWeaponStats();
            ApplyActiveWeaponVisuals();

            _vmSwapDip = 1.0f;
            _nextFireAllowedTime = Time.time + 0.14f;
            PersonaAudioDirector.PlayUITabSwitch();

            if (_player != null)
            {
                _player.ShowNotification($"Equipped: {ActiveConfig.displayName}  [{((int)target) + 1}]");
                _player.RefreshThirdPersonBodyVisibility(!(_player.IsFirstPerson && !_player.isDead));
            }
        }

        private void CancelActiveActionCoroutines()
        {
            if (_burstCoroutine != null)
            {
                StopCoroutine(_burstCoroutine);
                _burstCoroutine = null;
            }
            if (_reloadCoroutine != null)
            {
                StopCoroutine(_reloadCoroutine);
                _reloadCoroutine = null;
            }
            _isFiringBurst = false;
            IsReloading = false;
        }

        private void SyncActiveWeaponStats()
        {
            WeaponConfig cfg = ActiveConfig;
            maxMagazine = cfg.maxMagazine;
            currentAmmo = Mathf.Clamp(_magAmmo[(int)ActiveWeapon], 0, maxMagazine);
            _magAmmo[(int)ActiveWeapon] = currentAmmo;
            baseDamagePerRound = cfg.baseDamage;
            burstDelay = cfg.burstDelay;
            timeBetweenBursts = cfg.fireInterval;
            reloadDuration = cfg.reloadDuration;
            maxRange = cfg.maxRange;
        }

        public void HandleWeaponInput(bool uiBlocking)
        {
            if (uiBlocking || !GameMenuManager.IsGameplayActive || _player == null || _player.isDead) return;

            // Direct gun switching [1] - [4]
            if (Input.GetKeyDown(KeyCode.Alpha1)) SwitchWeapon(WeaponType.PulseRifle);
            else if (Input.GetKeyDown(KeyCode.Alpha2)) SwitchWeapon(WeaponType.HandCannon);
            else if (Input.GetKeyDown(KeyCode.Alpha3)) SwitchWeapon(WeaponType.AutoRifle);
            else if (Input.GetKeyDown(KeyCode.Alpha4)) SwitchWeapon(WeaponType.ScatterShotgun);

            // Mouse scroll wheel weapon cycling
            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.01f && Time.time >= _lastScrollSwitchTime + 0.12f)
            {
                _lastScrollSwitchTime = Time.time;
                int nextIdx = ((int)ActiveWeapon + (scroll > 0f ? -1 : 1) + 4) % 4;
                SwitchWeapon((WeaponType)nextIdx);
            }

            if (Input.GetKeyDown(KeyCode.R) && !IsReloading && currentAmmo < maxMagazine)
            {
                _reloadCoroutine = StartCoroutine(ReloadRoutine());
                return;
            }

            WeaponConfig cfg = ActiveConfig;
            bool fireInput = cfg.fullAuto ? Input.GetMouseButton(0) : Input.GetMouseButtonDown(0);
            if (fireInput && !IsReloading && !_isFiringBurst && Time.time >= _nextFireAllowedTime)
            {
                if (currentAmmo <= 0)
                {
                    _reloadCoroutine = StartCoroutine(ReloadRoutine());
                }
                else if (cfg.burstCount > 1)
                {
                    _burstCoroutine = StartCoroutine(FireBurstRoutine(cfg));
                }
                else
                {
                    FireSingleTriggerPull(cfg);
                }
            }
        }

        private float GetTotalFireRateMultiplier()
        {
            if (_player == null) return 1f;
            return _player.GetShrineFireRateMultiplier() * _player.GetOverclockFireRateMultiplier();
        }

        private float GetTotalDamageMultiplier()
        {
            float weaponMult = _skillTree != null ? _skillTree.GetWeaponDamageMultiplier() : 1f;
            float modDmgMult = InventoryManager.Instance != null ? InventoryManager.Instance.GetWeaponDamageMultiplier() : 1f;
            float shrineDmgMult = _player != null ? _player.GetShrineDamageMultiplier() : 1f;
            float overclockDmgMult = _player != null ? _player.GetOverclockDamageMultiplier() : 1f;
            return weaponMult * modDmgMult * shrineDmgMult * overclockDmgMult;
        }

        private IEnumerator FireBurstRoutine(WeaponConfig cfg)
        {
            _isFiringBurst = true;
            bool overchargedBurst = ConsumeOverchargeFlag();
            float stealthMult = _player != null ? _player.ConsumeStealthCritMultiplier() : 1f;
            int roundsToFire = Mathf.Min(cfg.burstCount, currentAmmo);

            for (int i = 0; i < roundsToFire; i++)
            {
                if (_player == null || _player.isDead) break;
                DecrementAmmo();
                FireWeaponShot(cfg, overchargedBurst, stealthMult);

                if (i < roundsToFire - 1)
                {
                    yield return new WaitForSeconds(cfg.burstDelay / GetTotalFireRateMultiplier());
                }
            }

            _nextFireAllowedTime = Time.time + (cfg.fireInterval / GetTotalFireRateMultiplier());
            _isFiringBurst = false;
            _burstCoroutine = null;
        }

        private void FireSingleTriggerPull(WeaponConfig cfg)
        {
            bool overchargedShot = ConsumeOverchargeFlag();
            float stealthMult = _player != null ? _player.ConsumeStealthCritMultiplier() : 1f;
            DecrementAmmo();
            FireWeaponShot(cfg, overchargedShot, stealthMult);
            _nextFireAllowedTime = Time.time + (cfg.fireInterval / GetTotalFireRateMultiplier());
        }

        private bool ConsumeOverchargeFlag()
        {
            if (!isOvercharged) return false;
            isOvercharged = false;
            resonanceStacks = 0;
            if (_player != null) _player.ShowNotification("ASTRAL RESONANCE OVERCHARGED SHOT!");
            return true;
        }

        private void DecrementAmmo()
        {
            currentAmmo = Mathf.Max(0, currentAmmo - 1);
            _magAmmo[(int)ActiveWeapon] = currentAmmo;
        }

        private Vector3 GetActiveMuzzlePosition()
        {
            int idx = (int)ActiveWeapon;
            if (_fpVisible && _fpMuzzles[idx] != null)
            {
                return _fpMuzzles[idx].position;
            }
            if (_tpMuzzles[idx] != null)
            {
                return _tpMuzzles[idx].position;
            }
            if (muzzlePoint != null) return muzzlePoint.position;
            return transform.position + Vector3.up * 1.45f + transform.right * 0.3f;
        }

        private void FireWeaponShot(WeaponConfig cfg, bool overcharged, float stealthMult)
        {
            if (aimCamera == null) aimCamera = Camera.main;
            if (aimCamera == null) return;

            bool isAds = _player != null && _player.IsADS;
            Vector3 startPos = GetActiveMuzzlePosition();

            // Audio & recoil kick (once per trigger pull / burst round, not per shotgun pellet!)
            AudioManager.PlayPulseBurst(overcharged || cfg.type == WeaponType.HandCannon || cfg.type == WeaponType.ScatterShotgun);
            float bloomGain = cfg.type == WeaponType.ScatterShotgun ? 0.65f : (cfg.type == WeaponType.HandCannon ? 0.48f : (isAds ? 0.18f : 0.32f));
            RecoilBloom = Mathf.Clamp01(RecoilBloom + bloomGain);

            if (_player != null)
            {
                float adsMult = isAds ? 0.62f : 1.0f;
                _player.AddRecoilKick(cfg.recoilPitch * adsMult, Random.Range(-cfg.recoilYaw, cfg.recoilYaw) * adsMult);
            }

            _vmKickZ = Mathf.Min(0.18f, _vmKickZ + cfg.viewmodelKickZ * (isAds ? 0.7f : 1f));
            _vmKickPitch = Mathf.Min(22f, _vmKickPitch + cfg.viewmodelKickPitch * (isAds ? 0.65f : 1f));

            if (_hunterAnim != null) _hunterAnim.TriggerWeaponRecoil(overcharged || cfg.type == WeaponType.ScatterShotgun);
            AstralVFX.SpawnMuzzleFlash(startPos, aimCamera.transform.forward, overcharged);
            StartCoroutine(MuzzlePointLightRoutine(startPos, overcharged ? new Color(1.0f, 0.78f, 0.25f) : cfg.accentColor, overcharged));

            float baseDmg = cfg.baseDamage * GetTotalDamageMultiplier() * stealthMult * (overcharged ? 2.0f : 1.0f);
            float partMult = _skillTree != null ? _skillTree.GetPartBreakMultiplier() : 1f;
            float modCritMult = InventoryManager.Instance != null ? InventoryManager.Instance.GetWeaponCritMultiplier() : 1f;

            bool anyMonsterHit = false;
            bool anyCritHit = false;
            Vector3 lastHitDir = aimCamera.transform.forward;
            int pelletCount = Mathf.Max(1, cfg.pellets);

            for (int p = 0; p < pelletCount; p++)
            {
                float spread = isAds ? cfg.adsSpread : cfg.hipSpread;
                // Keep first pellet of shotgun near center for crisp feel
                float sx = (p == 0 && pelletCount > 1) ? Random.Range(-spread * 0.25f, spread * 0.25f) : Random.Range(-spread, spread);
                float sy = (p == 0 && pelletCount > 1) ? Random.Range(-spread * 0.25f, spread * 0.25f) : Random.Range(-spread, spread);

                Ray ray = aimCamera.ViewportPointToRay(new Vector3(0.5f + sx, 0.5f + sy, 0f));
                Vector3 endPos = ray.origin + ray.direction * cfg.maxRange;
                Vector3 hitNormal = -ray.direction;
                bool hitAnything = false;
                bool pelletMonsterHit = false;
                bool pelletCrit = false;

                if (TryWeaponRaycast(ray, cfg.maxRange, out RaycastHit hit))
                {
                    hitAnything = true;
                    endPos = hit.point;
                    hitNormal = hit.normal;
                    lastHitDir = ray.direction;

                    ResolveHit(hit, ray.direction, cfg, baseDmg, partMult, modCritMult, stealthMult, overcharged,
                        out pelletMonsterHit, out pelletCrit);

                    if (pelletMonsterHit) anyMonsterHit = true;
                    if (pelletCrit) anyCritHit = true;
                }

                if (hitAnything && !pelletMonsterHit && (pelletCount == 1 || p % 2 == 0))
                {
                    AstralVFX.SpawnImpactSparks(endPos, hitNormal, pelletCrit, overcharged);
                }

                Color beamCol = overcharged ? new Color(1.0f, 0.80f, 0.22f, 1f) : cfg.tracerColor;
                StartCoroutine(SpawnTracerBeam(startPos, endPos, beamCol, overcharged, pelletCount > 1));
            }

            if (anyMonsterHit)
            {
                HitFeelKind confirmKind = overcharged
                    ? HitFeelKind.Overcharged
                    : (anyCritHit || cfg.type == WeaponType.ScatterShotgun || cfg.type == WeaponType.HandCannon
                        ? HitFeelKind.RifleCrit
                        : HitFeelKind.Rifle);
                HitFeelSystem.ConfirmMonsterHit(confirmKind, lastHitDir);
                AudioManager.PlayHitmarker(anyCritHit);
                LastHitMarkerTime = Time.time;
                LastHitWasCrit = anyCritHit;
            }
        }

        private void ResolveHit(
            RaycastHit hit,
            Vector3 rayDir,
            WeaponConfig cfg,
            float dmg,
            float partMult,
            float modCritMult,
            float stealthMult,
            bool overcharged,
            out bool hitMonster,
            out bool hitCrit)
        {
            hitMonster = false;
            hitCrit = false;

            ExplosiveBarrel barrel = hit.collider.GetComponentInParent<ExplosiveBarrel>();
            if (barrel != null && !barrel.IsDetonated)
            {
                barrel.TakeDamage(dmg, hit.point);
                LastHitMarkerTime = Time.time;
                LastHitWasCrit = true;
                hitCrit = true;
                return;
            }

            DestructibleCrystalProp crystal = hit.collider.GetComponentInParent<DestructibleCrystalProp>();
            if (crystal != null && !crystal.IsShattered)
            {
                crystal.TakeDamage(dmg, hit.point);
                LastHitMarkerTime = Time.time;
                LastHitWasCrit = false;
                return;
            }

            BreakableBossPart part = hit.collider.GetComponentInParent<BreakableBossPart>();
            if (part != null && !part.isBroken)
            {
                float partDmg = dmg * partMult * cfg.critMultiplier * modCritMult;
                HitFeelSystem.SetPendingHit(hit.point, rayDir, HitFeelKind.RifleCrit);
                part.TakePartDamage(partDmg, false);
                HitFeelSystem.ClearPendingHit();
                PrototypeHUD.SpawnDamageNumber(hit.point, partDmg, true);
                hitMonster = true;
                hitCrit = true;

                ChargeAstralResonance(overcharged);
                if (overcharged) SpawnCosmicShockwave(hit.point, dmg * 0.75f);
                return;
            }

            CrystalStalkerEnemy stalker = hit.collider.GetComponentInParent<CrystalStalkerEnemy>();
            if (stalker != null && !stalker.isDead)
            {
                bool stalkerCrit = stealthMult > 1.01f || (hit.point.y > stalker.transform.position.y + 1.05f);
                float finalDmg = stalkerCrit ? dmg * cfg.critMultiplier * modCritMult : dmg;
                HitFeelKind hk = stalkerCrit ? HitFeelKind.RifleCrit : (overcharged ? HitFeelKind.Overcharged : HitFeelKind.Rifle);
                HitFeelSystem.SetPendingHit(hit.point, rayDir, hk);
                stalker.TakeDamage(finalDmg, stalkerCrit);
                HitFeelSystem.ClearPendingHit();
                PrototypeHUD.SpawnDamageNumber(hit.point, finalDmg, stalkerCrit);
                hitMonster = true;
                hitCrit = stalkerCrit;

                if (stalkerCrit) ChargeAstralResonance(overcharged);
                if (overcharged) SpawnCosmicShockwave(hit.point, dmg * 0.75f);
                return;
            }

            CrystalBeastBoss boss = hit.collider.GetComponentInParent<CrystalBeastBoss>();
            if (boss != null && !boss.isDead)
            {
                bool bossCrit = stealthMult > 1.01f;
                float finalDmg = bossCrit ? dmg * cfg.critMultiplier * modCritMult : dmg;
                HitFeelKind hk = bossCrit ? HitFeelKind.RifleCrit : (overcharged ? HitFeelKind.Overcharged : HitFeelKind.Rifle);
                HitFeelSystem.SetPendingHit(hit.point, rayDir, hk);
                boss.TakeBodyDamage(finalDmg, false);
                HitFeelSystem.ClearPendingHit();
                PrototypeHUD.SpawnDamageNumber(hit.point, finalDmg, bossCrit);
                hitMonster = true;
                hitCrit = bossCrit;

                if (overcharged) SpawnCosmicShockwave(hit.point, dmg * 0.75f);
                return;
            }

            // Support all new enemy types implementing IAstralDamageable
            IAstralDamageable damageable = hit.collider.GetComponentInParent<IAstralDamageable>();
            if (damageable != null && !damageable.IsDead)
            {
                Transform dt = damageable.DamageTransform;
                bool isHeadCrit = stealthMult > 1.01f || (dt != null && hit.point.y > dt.position.y + 1.25f);
                float finalDmg = isHeadCrit ? dmg * cfg.critMultiplier * modCritMult : dmg;
                HitFeelKind hk = isHeadCrit ? HitFeelKind.RifleCrit : (overcharged ? HitFeelKind.Overcharged : HitFeelKind.Rifle);
                HitFeelSystem.SetPendingHit(hit.point, rayDir, hk);
                damageable.TakeDamage(finalDmg, isHeadCrit);
                HitFeelSystem.ClearPendingHit();
                PrototypeHUD.SpawnDamageNumber(hit.point, finalDmg, isHeadCrit);
                hitMonster = true;
                hitCrit = isHeadCrit;

                if (isHeadCrit) ChargeAstralResonance(overcharged);
                if (overcharged) SpawnCosmicShockwave(hit.point, dmg * 0.75f);
            }
        }

        private void ChargeAstralResonance(bool alreadyOvercharged)
        {
            if (alreadyOvercharged || isOvercharged) return;
            resonanceStacks++;
            if (resonanceStacks >= 3)
            {
                resonanceStacks = 3;
                isOvercharged = true;
                if (_player != null)
                {
                    _player.ShowNotification("Astral Resonance CHARGED! Next shot deals 2x Cosmic Shockwave!");
                }
            }
        }

        /// <summary>Radius of the forgiving assist SphereCast used when the precise aim ray misses every enemy.</summary>
        private const float AimAssistRadius = 0.26f;

        private bool IsShooterCollider(Collider c)
        {
            if (c == null) return false;
            if (_player != null && CollisionUtility.IsSelfCollider(c, _player.transform)) return true;
            if (CollisionUtility.IsSelfCollider(c, transform)) return true;
            // Camera-mounted objects (viewmodel etc.) must never swallow a shot in 1st or 3rd person
            if (aimCamera != null && CollisionUtility.IsSelfCollider(c, aimCamera.transform)) return true;
            return false;
        }

        private static bool IsLivingEnemyCollider(Collider c)
        {
            if (c == null) return false;
            BreakableBossPart part = c.GetComponentInParent<BreakableBossPart>();
            if (part != null) return !part.isBroken && (part.ownerBoss == null || !part.ownerBoss.isDead);
            CrystalStalkerEnemy stalker = c.GetComponentInParent<CrystalStalkerEnemy>();
            if (stalker != null) return !stalker.isDead;
            CrystalBeastBoss boss = c.GetComponentInParent<CrystalBeastBoss>();
            if (boss != null) return !boss.isDead;
            IAstralDamageable dmg = c.GetComponentInParent<IAstralDamageable>();
            if (dmg != null) return !dmg.IsDead;
            return false;
        }

        private static bool IsDeadEnemyCollider(Collider c)
        {
            if (c == null) return false;
            CrystalStalkerEnemy stalker = c.GetComponentInParent<CrystalStalkerEnemy>();
            if (stalker != null) return stalker.isDead;
            CrystalBeastBoss boss = c.GetComponentInParent<CrystalBeastBoss>();
            if (boss != null) return boss.isDead;
            IAstralDamageable dmg = c.GetComponentInParent<IAstralDamageable>();
            if (dmg != null) return dmg.IsDead;
            return false;
        }

        private bool TryWeaponRaycast(Ray ray, float range, out RaycastHit bestHit)
        {
            bestHit = default(RaycastHit);
            bool found = false;
            float blockDistance = range;

            RaycastHit[] hits = Physics.RaycastAll(ray, range, ~0, QueryTriggerInteraction.Collide);
            if (hits != null && hits.Length > 0)
            {
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

                int firstValidIdx = -1;
                for (int i = 0; i < hits.Length; i++)
                {
                    Collider c = hits[i].collider;
                    if (c == null || (c.isTrigger && c.gameObject.name != "EnemyHitbox")) continue;
                    if (IsShooterCollider(c)) continue;
                    if (IsDeadEnemyCollider(c)) continue; // corpses never block shots at living enemies behind them

                    firstValidIdx = i;
                    break;
                }

                if (firstValidIdx >= 0)
                {
                    bestHit = hits[firstValidIdx];
                    found = true;
                    blockDistance = bestHit.distance;

                    // Prefer intact BreakableBossPart when ray clips boss's CharacterController capsule / hitbox
                    CrystalBeastBoss hitBoss = bestHit.collider.GetComponentInParent<CrystalBeastBoss>();
                    BreakableBossPart directPart = bestHit.collider.GetComponentInParent<BreakableBossPart>();
                    if (hitBoss != null && !hitBoss.isDead && (directPart == null || directPart.isBroken))
                    {
                        float maxPartDist = bestHit.distance + 3.0f;
                        for (int i = firstValidIdx + 1; i < hits.Length; i++)
                        {
                            if (hits[i].distance > maxPartDist) break;
                            Collider c = hits[i].collider;
                            if (c == null || (c.isTrigger && c.gameObject.name != "EnemyHitbox")) continue;
                            BreakableBossPart part = c.GetComponentInParent<BreakableBossPart>();
                            if (part != null && !part.isBroken && part.ownerBoss == hitBoss)
                            {
                                bestHit = hits[i];
                                break;
                            }
                        }
                    }
                }
            }

            // Precise ray already struck a living enemy: keep it (preserves exact headshot / weakspot point)
            if (found && IsLivingEnemyCollider(bestHit.collider)) return true;

            // Forgiving fallback: a slightly thick cast along the same aim ray, never past the first solid
            // blocker, so shots that visually graze an enemy's limbs / silhouette / weapon still register.
            if (TryAimAssistSphereCast(ray, blockDistance, out RaycastHit assistHit))
            {
                bestHit = assistHit;
                return true;
            }

            return found;
        }

        private bool TryAimAssistSphereCast(Ray ray, float maxDistance, out RaycastHit assistHit)
        {
            assistHit = default(RaycastHit);
            if (maxDistance <= 0.05f) return false;

            RaycastHit[] hits = Physics.SphereCastAll(ray.origin, AimAssistRadius, ray.direction, maxDistance, ~0, QueryTriggerInteraction.Collide);
            if (hits == null || hits.Length == 0) return false;

            float bestDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit h = hits[i];
                Collider c = h.collider;
                if (c == null || (c.isTrigger && c.gameObject.name != "EnemyHitbox")) continue;
                if (IsShooterCollider(c)) continue;
                // SphereCast reports distance 0 for colliders overlapping the cast origin (e.g. camera inside geometry)
                if (h.distance <= 0.0001f) continue;
                if (h.distance > maxDistance + 0.001f) continue;
                if (!IsLivingEnemyCollider(c)) continue;

                // Make sure nothing solid stands between the camera and this enemy (no shooting through walls)
                if (IsOccludedFromRayOrigin(ray, h, maxDistance)) continue;

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    assistHit = h;
                    found = true;
                }
            }

            if (found)
            {
                // If the assist touched the boss body, prefer an intact breakable part near the aim ray
                BreakableBossPart directPart = assistHit.collider.GetComponentInParent<BreakableBossPart>();
                CrystalBeastBoss hitBoss = assistHit.collider.GetComponentInParent<CrystalBeastBoss>();
                if (hitBoss != null && (directPart == null || directPart.isBroken))
                {
                    BreakableBossPart[] parts = hitBoss.GetComponentsInChildren<BreakableBossPart>(false);
                    BreakableBossPart bestPart = null;
                    float bestPartScore = 0.55f;
                    for (int i = 0; i < parts.Length; i++)
                    {
                        BreakableBossPart p = parts[i];
                        if (p == null || p.isBroken) continue;
                        Collider pc = p.GetComponent<Collider>();
                        if (pc == null || !pc.enabled) continue;
                        Vector3 closest = pc.ClosestPoint(ray.origin + ray.direction * Mathf.Max(0f, assistHit.distance));
                        Vector3 toClosest = closest - ray.origin;
                        float along = Vector3.Dot(toClosest, ray.direction);
                        if (along < 0f || along > maxDistance + 0.5f) continue;
                        float lateral = (toClosest - ray.direction * along).magnitude;
                        if (lateral < bestPartScore)
                        {
                            bestPartScore = lateral;
                            bestPart = p;
                        }
                    }
                    if (bestPart != null)
                    {
                        Collider pc = bestPart.GetComponent<Collider>();
                        RaycastHit partHit;
                        if (pc.Raycast(ray, out partHit, maxDistance + 0.5f))
                        {
                            assistHit = partHit;
                        }
                    }
                }
            }

            return found;
        }

        private static Transform GetEnemyOwnerTransform(Collider c)
        {
            if (c == null) return null;
            BreakableBossPart part = c.GetComponentInParent<BreakableBossPart>();
            if (part != null) return part.ownerBoss != null ? part.ownerBoss.transform : part.transform;
            CrystalStalkerEnemy stalker = c.GetComponentInParent<CrystalStalkerEnemy>();
            if (stalker != null) return stalker.transform;
            CrystalBeastBoss boss = c.GetComponentInParent<CrystalBeastBoss>();
            if (boss != null) return boss.transform;
            IAstralDamageable dmg = c.GetComponentInParent<IAstralDamageable>();
            if (dmg is Component comp) return comp.transform;
            return c.transform;
        }

        private bool IsOccludedFromRayOrigin(Ray ray, RaycastHit enemyHit, float maxDistance)
        {
            // Cast a thin ray toward the point on the enemy the assist sphere touched.
            Vector3 targetPoint = enemyHit.point;
            Vector3 toTarget = targetPoint - ray.origin;
            float dist = toTarget.magnitude;
            if (dist <= 0.05f) return false;
            Vector3 dir = toTarget / dist;

            RaycastHit[] blockers = Physics.RaycastAll(ray.origin, dir, Mathf.Min(dist + 0.02f, maxDistance + AimAssistRadius + 0.05f), ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < blockers.Length; i++)
            {
                Collider c = blockers[i].collider;
                if (c == null || c.isTrigger) continue;
                if (IsShooterCollider(c)) continue;
                if (IsDeadEnemyCollider(c)) continue;
                if (c == enemyHit.collider) continue;
                // Same enemy (its other hitbox / CharacterController / breakable part) is not an occluder.
                // Compare against the enemy's own component transform, NOT transform.root, because enemies
                // and world geometry can share a common world-root parent.
                Transform owner = GetEnemyOwnerTransform(enemyHit.collider);
                if (owner != null && (c.transform == owner || c.transform.IsChildOf(owner))) continue;
                if (blockers[i].distance < dist - 0.03f) return true;
            }
            return false;
        }

        private void SpawnCosmicShockwave(Vector3 center, float bonusDamage)
        {
            StartCoroutine(ShockwaveVisualRoutine(center));

            Collider[] hits = Physics.OverlapSphere(center, 3.8f);
            HashSet<CrystalStalkerEnemy> splashStalkers = new HashSet<CrystalStalkerEnemy>();
            HashSet<BreakableBossPart> splashParts = new HashSet<BreakableBossPart>();
            HashSet<IAstralDamageable> splashDamageables = new HashSet<IAstralDamageable>();
            HashSet<DestructibleCrystalProp> splashCrystals = new HashSet<DestructibleCrystalProp>();

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i];
                if (col == null) continue;

                DestructibleCrystalProp crystal = col.GetComponentInParent<DestructibleCrystalProp>();
                if (crystal != null && !crystal.IsShattered && splashCrystals.Add(crystal))
                {
                    crystal.TakeDamage(bonusDamage * 0.75f, center);
                }

                BreakableBossPart part = col.GetComponentInParent<BreakableBossPart>();
                if (part != null && !part.isBroken && splashParts.Add(part))
                {
                    Vector3 away = part.transform.position - center;
                    HitFeelSystem.SetPendingHit(part.transform.position, away.sqrMagnitude > 0.001f ? away.normalized : Vector3.up, HitFeelKind.Overcharged);
                    part.TakePartDamage(bonusDamage * 0.5f, false);
                    HitFeelSystem.ClearPendingHit();
                }

                CrystalStalkerEnemy stalker = col.GetComponentInParent<CrystalStalkerEnemy>();
                if (stalker != null && !stalker.isDead && splashStalkers.Add(stalker))
                {
                    Vector3 away = stalker.transform.position - center;
                    HitFeelSystem.SetPendingHit(stalker.transform.position + Vector3.up * 0.6f, away.sqrMagnitude > 0.001f ? away.normalized : Vector3.up, HitFeelKind.Overcharged);
                    stalker.TakeDamage(bonusDamage * 0.75f, false);
                    HitFeelSystem.ClearPendingHit();
                    IAstralDamageable asDmg = stalker.GetComponent<IAstralDamageable>();
                    if (asDmg != null) splashDamageables.Add(asDmg);
                    continue;
                }

                IAstralDamageable dmgTarget = col.GetComponentInParent<IAstralDamageable>();
                if (dmgTarget != null && !dmgTarget.IsDead && splashDamageables.Add(dmgTarget))
                {
                    Vector3 tpos = dmgTarget.DamageTransform != null ? dmgTarget.DamageTransform.position : col.bounds.center;
                    Vector3 away = tpos - center;
                    HitFeelSystem.SetPendingHit(tpos + Vector3.up * 0.6f, away.sqrMagnitude > 0.001f ? away.normalized : Vector3.up, HitFeelKind.Overcharged);
                    dmgTarget.TakeDamage(bonusDamage * 0.75f, false);
                    HitFeelSystem.ClearPendingHit();
                }
            }
        }

        private IEnumerator ShockwaveVisualRoutine(Vector3 center)
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(sphere.GetComponent<Collider>());
            sphere.transform.position = center;
            Renderer r = sphere.GetComponent<Renderer>();
            if (r != null)
            {
                Shader sh = Shader.Find("AstralFrontier/AstralCelShader") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                Material m = new Material(sh);
                m.color = new Color(0.75f, 0.20f, 1.0f, 0.6f);
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", new Color(0.8f, 0.2f, 1.0f) * 3.0f);
                r.material = m;
            }

            float t = 0f;
            while (t < 0.28f)
            {
                t += Time.deltaTime;
                float s = Mathf.Lerp(0.4f, 4.2f, t / 0.28f);
                sphere.transform.localScale = Vector3.one * s;
                yield return null;
            }
            Destroy(sphere);
        }

        private IEnumerator SpawnTracerBeam(Vector3 start, Vector3 end, Color beamColor, bool overcharged, bool isPellet)
        {
            GameObject beamObj = new GameObject("WeaponTracer");
            LineRenderer lr = beamObj.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.SetPosition(0, start);
            lr.SetPosition(1, end);
            lr.startWidth = overcharged ? 0.10f : (isPellet ? 0.032f : 0.052f);
            lr.endWidth = overcharged ? 0.045f : (isPellet ? 0.014f : 0.02f);

            Material mat = new Material(Shader.Find("Sprites/Default"));
            mat.color = beamColor;
            lr.material = mat;
            lr.startColor = beamColor;
            lr.endColor = new Color(beamColor.r, beamColor.g, beamColor.b, 0.25f);

            GameObject bolt = null;
            Vector3 dir = end - start;
            float dist = dir.magnitude;
            if (!isPellet && dist > 0.1f)
            {
                bolt = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                bolt.name = "PlasmaBolt";
                Destroy(bolt.GetComponent<Collider>());
                bolt.transform.position = start;
                bolt.transform.rotation = Quaternion.LookRotation(dir.normalized) * Quaternion.Euler(90f, 0f, 0f);
                bolt.transform.localScale = new Vector3(0.05f, 0.42f, 0.05f);
                Renderer br = bolt.GetComponent<Renderer>();
                Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                if (s != null)
                {
                    Material bm = new Material(s);
                    Color bc = beamColor * 2.4f;
                    if (bm.HasProperty("_BaseColor")) bm.SetColor("_BaseColor", bc);
                    if (bm.HasProperty("_Color")) bm.SetColor("_Color", bc);
                    br.material = bm;
                }
            }

            float travelTime = Mathf.Clamp(dist / 150f, 0.035f, 0.12f);
            float el = 0f;
            while (el < travelTime)
            {
                el += Time.deltaTime;
                if (bolt != null) bolt.transform.position = Vector3.Lerp(start, end, el / travelTime);
                yield return null;
            }

            if (bolt != null) Destroy(bolt);
            if (beamObj != null) Destroy(beamObj);
        }

        private IEnumerator MuzzlePointLightRoutine(Vector3 pos, Color lightColor, bool overcharged)
        {
            GameObject lightGo = new GameObject("MuzzleFlashLight");
            lightGo.transform.position = pos;
            Light pt = lightGo.AddComponent<Light>();
            pt.type = LightType.Point;
            pt.color = lightColor;
            pt.range = 7.5f;
            pt.intensity = overcharged ? 7.5f : 5.0f;
            yield return new WaitForSeconds(0.055f);
            Destroy(lightGo);
        }

        public void RefillMagazine()
        {
            CancelActiveActionCoroutines();
            currentAmmo = maxMagazine;
            _magAmmo[(int)ActiveWeapon] = currentAmmo;
        }

        public void TriggerCastDip(float amount)
        {
            _vmSwapDip = Mathf.Max(_vmSwapDip, Mathf.Clamp01(amount));
        }

        public void TriggerSolarGrenadeCast(float impactDamage, float impactRadius, System.Action<Vector3> onImpactDamage)
        {
            EnsureWeaponVisualsBuilt();
            TriggerCastDip(0.38f);
            MagicAbilityVFX vfx = MagicAbilityVFX.GetOrCreate(_player);
            if (vfx != null)
            {
                vfx.CastSolarGrenade(impactDamage, impactRadius, onImpactDamage);
            }
        }

        public void TriggerOverclockSurgeCast(float duration)
        {
            EnsureWeaponVisualsBuilt();
            RefillMagazine();
            TriggerCastDip(0.30f);
            MagicAbilityVFX vfx = MagicAbilityVFX.GetOrCreate(_player);
            if (vfx != null)
            {
                vfx.CastOverclockSurge(duration, _fpPivot, _tpMount);
            }
        }

        private IEnumerator ReloadRoutine()
        {
            IsReloading = true;
            WeaponConfig cfg = ActiveConfig;
            if (_player != null) _player.ShowNotification($"Reloading {cfg.displayName}...");
            AudioManager.PlayReload();
            if (_hunterAnim != null) _hunterAnim.TriggerReload(cfg.reloadDuration);
            yield return new WaitForSeconds(cfg.reloadDuration);
            currentAmmo = cfg.maxMagazine;
            _magAmmo[(int)ActiveWeapon] = currentAmmo;
            IsReloading = false;
            _reloadCoroutine = null;
        }

        // ==================================================================
        // Procedural 3D Sci-Fi Weapon Models (1st-Person & 3rd-Person)
        // ==================================================================

        private void EnsureWeaponVisualsBuilt()
        {
            if (_visualsInitialized) return;
            if (aimCamera == null) aimCamera = Camera.main;

            // 1. Build 1st-person camera viewmodel pivot
            if (aimCamera != null)
            {
                GameObject fpGo = new GameObject("FP_WeaponViewmodelPivot");
                fpGo.transform.SetParent(aimCamera.transform, false);
                fpGo.transform.localPosition = new Vector3(0.28f, -0.24f, 0.56f);
                fpGo.transform.localRotation = Quaternion.identity;
                _fpPivot = fpGo.transform;

                for (int i = 0; i < 4; i++)
                {
                    _fpModels[i] = BuildGunModel((WeaponType)i, _fpPivot, true, out _fpMuzzles[i]);
                    _fpModels[i].SetActive(false);
                }

                _fpVisible = _player != null && _player.IsFirstPerson && !_player.isDead;
                _fpPivot.gameObject.SetActive(_fpVisible);
            }

            // 2. Build 3rd-person weapon mount on player's pulseRifleObject (or fallback)
            if (_player != null && _player.pulseRifleObject != null)
            {
                // Hide original imported single-gun mesh renderers while keeping the bone-attached transform
                Renderer[] legacy = _player.pulseRifleObject.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < legacy.Length; i++)
                {
                    if (legacy[i] != null)
                    {
                        legacy[i].enabled = false;
                        _hiddenLegacyRenderers.Add(legacy[i]);
                    }
                }
                GameObject tpMountGo = new GameObject("TP_ProceduralWeapons");
                tpMountGo.transform.SetParent(_player.pulseRifleObject.transform, false);
                tpMountGo.transform.localPosition = Vector3.zero;
                tpMountGo.transform.localRotation = Quaternion.identity;
                tpMountGo.transform.localScale = Vector3.one * 1.12f;
                _tpMount = tpMountGo.transform;
            }
            else
            {
                GameObject tpMountGo = new GameObject("TP_ProceduralWeapons");
                tpMountGo.transform.SetParent(transform, false);
                tpMountGo.transform.localPosition = new Vector3(0.32f, 1.24f, 0.44f);
                tpMountGo.transform.localRotation = Quaternion.identity;
                _tpMount = tpMountGo.transform;
            }

            for (int i = 0; i < 4; i++)
            {
                _tpModels[i] = BuildGunModel((WeaponType)i, _tpMount, false, out _tpMuzzles[i]);
                _tpModels[i].SetActive(false);
            }

            _visualsInitialized = true;
        }

        private void ApplyActiveWeaponVisuals()
        {
            int activeIdx = (int)ActiveWeapon;
            for (int i = 0; i < 4; i++)
            {
                if (_fpModels[i] != null) _fpModels[i].SetActive(i == activeIdx);
                if (_tpModels[i] != null) _tpModels[i].SetActive(i == activeIdx);
            }
        }

        private void UpdateFirstPersonViewmodel()
        {
            if (_fpPivot == null || !_fpVisible) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            bool isAds = _player != null && _player.IsADS;
            float speed = _player != null ? _player.CurrentHorizontalVelocity.magnitude : 0f;

            // Smooth recoil & swap recovery
            _vmKickZ = Mathf.Lerp(_vmKickZ, 0f, dt * 13f);
            _vmKickPitch = Mathf.Lerp(_vmKickPitch, 0f, dt * 12f);
            _vmSwapDip = Mathf.MoveTowards(_vmSwapDip, 0f, dt * 4.8f);
            _vmReloadDip = Mathf.Lerp(_vmReloadDip, IsReloading ? 1f : 0f, dt * 7f);

            // Subtle mouse look sway
            float mx = Mathf.Clamp(Input.GetAxis("Mouse X"), -2.5f, 2.5f);
            float my = Mathf.Clamp(Input.GetAxis("Mouse Y"), -2.5f, 2.5f);
            Vector2 targetSway = new Vector2(-mx * 0.0085f, -my * 0.0075f) * (isAds ? 0.35f : 1f);
            _vmSway = Vector2.Lerp(_vmSway, targetSway, dt * 10f);

            // Walk/sprint bob + subtle breathing idle
            float bobRate = (_player != null && _player.IsSprinting) ? 11.5f : 7.8f;
            float bobAmp = speed > 0.35f ? (isAds ? 0.004f : 0.013f) : 0.0022f;
            _vmBobPhase += dt * (speed > 0.35f ? bobRate : 1.8f);
            float bobX = Mathf.Cos(_vmBobPhase * 0.5f) * bobAmp;
            float bobY = Mathf.Abs(Mathf.Sin(_vmBobPhase)) * bobAmp * -1.1f;

            Vector3 basePos = isAds
                ? new Vector3(0.085f, -0.165f, 0.46f)
                : new Vector3(0.28f, -0.24f, 0.56f);

            float dipY = -0.22f * _vmSwapDip - 0.14f * _vmReloadDip;
            Vector3 desiredLocalPos = basePos
                + new Vector3(_vmSway.x + bobX, _vmSway.y + bobY + dipY, -_vmKickZ);

            _fpPivot.localPosition = Vector3.Lerp(_fpPivot.localPosition, desiredLocalPos, dt * 18f);

            float reloadTilt = _vmReloadDip * 28f;
            float swapPitch = _vmSwapDip * 24f;
            Quaternion desiredLocalRot = Quaternion.Euler(
                -_vmKickPitch + swapPitch + _vmReloadDip * 14f,
                _vmSway.x * 160f,
                -reloadTilt + _vmSway.x * 120f);
            _fpPivot.localRotation = Quaternion.Slerp(_fpPivot.localRotation, desiredLocalRot, dt * 18f);
        }

        private void UpdateOverclockGlow()
        {
            if (_fpAccentMats.Count == 0 || _player == null) return;
            bool surge = _player.IsOverclockActive;
            float mult = surge ? (3.2f + Mathf.Sin(Time.time * 14f) * 1.1f) : 2.2f;
            Color activeCol = surge
                ? Color.Lerp(ActiveConfig.accentColor, new Color(1.0f, 0.85f, 0.28f), 0.45f)
                : ActiveConfig.accentColor;

            for (int i = 0; i < _fpAccentMats.Count; i++)
            {
                Material m = _fpAccentMats[i];
                if (m != null && m.HasProperty("_EmissionColor"))
                {
                    m.SetColor("_EmissionColor", activeCol * mult);
                }
            }
        }

        private static string GetGunModelResourcePath(WeaponType type)
        {
            switch (type)
            {
                case WeaponType.PulseRifle:     return "AstralFrontierModels/Gun_PulseRifle";
                case WeaponType.HandCannon:     return "AstralFrontierModels/Gun_HandCannon";
                case WeaponType.AutoRifle:      return "AstralFrontierModels/Gun_SolarAutoRifle";
                case WeaponType.ScatterShotgun: return "AstralFrontierModels/Gun_ArcShotgun";
                default:                        return "AstralFrontierModels/Gun_PulseRifle";
            }
        }

        private static float GetTargetGunLength(WeaponType type)
        {
            switch (type)
            {
                case WeaponType.PulseRifle:     return 0.72f;
                case WeaponType.HandCannon:     return 0.36f;
                case WeaponType.AutoRifle:      return 0.76f;
                case WeaponType.ScatterShotgun: return 0.70f;
                default:                        return 0.70f;
            }
        }

        private GameObject BuildGunModel(WeaponType type, Transform parent, bool trackFpAccent, out Transform muzzle)
        {
            string resPath = GetGunModelResourcePath(type);
            GameObject prefab = Resources.Load<GameObject>(resPath);
            if (prefab == null)
            {
                return BuildProceduralGunModel(type, parent, trackFpAccent, out muzzle);
            }

            WeaponConfig cfg = WeaponConfigs[(int)type];
            GameObject root = new GameObject("Gun_" + type);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            GameObject inst = Instantiate(prefab, root.transform, false);
            inst.name = prefab.name;
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;

            // Strip any stray colliders on the imported gun mesh
            Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                Destroy(cols[i]);
            }

            // Compute combined local bounds to normalize scale and verify +Z forward orientation
            Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
            Bounds localBounds = new Bounds(Vector3.zero, Vector3.zero);
            bool hasBounds = false;
            Matrix4x4 rootWorldToLocal = root.transform.worldToLocalMatrix;
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null) continue;
                Bounds wb = r.bounds;
                Vector3 c = rootWorldToLocal.MultiplyPoint3x4(wb.center);
                Vector3 e = wb.extents;
                Bounds lb = new Bounds(c, e * 2f);
                if (!hasBounds) { localBounds = lb; hasBounds = true; }
                else localBounds.Encapsulate(lb);
            }

            float muzzleZ = 0.42f;
            float muzzleY = 0.04f;
            if (hasBounds && localBounds.size.sqrMagnitude > 0.0001f)
            {
                // If exported sideways (X clearly longer than Z), orient barrel along +Z
                if (localBounds.size.x > localBounds.size.z * 1.25f)
                {
                    inst.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                }

                float maxDim = Mathf.Max(localBounds.size.x, Mathf.Max(localBounds.size.y, localBounds.size.z));
                float targetLen = GetTargetGunLength(type);
                float normScale = maxDim > 0.001f ? (targetLen / maxDim) : 1f;
                inst.transform.localScale = Vector3.one * normScale;

                // Center grip nicely near pivot origin
                Vector3 offset = new Vector3(
                    -localBounds.center.x * normScale,
                    -localBounds.center.y * normScale,
                    -localBounds.center.z * normScale + targetLen * 0.16f);
                inst.transform.localPosition = offset;

                muzzleZ = targetLen * 0.66f;
                muzzleY = Mathf.Clamp(localBounds.extents.y * normScale * 0.25f, 0.01f, 0.08f);
            }

            // Polish materials & enhance emissive accent glow for both 1st and 3rd person
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null) continue;
                if (trackFpAccent)
                {
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }

                Material[] mats = r.materials;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null) continue;
                    string mn = mat.name.ToLowerInvariant();
                    bool isAccent = mn.Contains("glow") || mn.Contains("emiss") || mn.Contains("energy") ||
                                    mn.Contains("accent") || mn.Contains("core") || mn.Contains("coil") ||
                                    mn.Contains("optic") || mn.Contains("sight");
                    if (isAccent)
                    {
                        mat.EnableKeyword("_EMISSION");
                        if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", cfg.accentColor * 2.5f);
                        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", cfg.accentColor);
                        if (trackFpAccent) _fpAccentMats.Add(mat);
                    }
                    else
                    {
                        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", Mathf.Max(mat.GetFloat("_Metallic"), 0.58f));
                        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", Mathf.Max(mat.GetFloat("_Smoothness"), 0.62f));
                        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", Mathf.Max(mat.GetFloat("_Glossiness"), 0.62f));
                    }
                }
            }

            GameObject muzzleGo = new GameObject("Muzzle");
            muzzleGo.transform.SetParent(root.transform, false);
            muzzleGo.transform.localPosition = new Vector3(0f, muzzleY, muzzleZ);
            muzzle = muzzleGo.transform;
            return root;
        }

        private GameObject BuildProceduralGunModel(WeaponType type, Transform parent, bool trackFpAccent, out Transform muzzle)
        {
            GameObject root = new GameObject($"GunModel_{type}");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;

            WeaponConfig cfg = WeaponConfigs[(int)type];
            Material bodyMat = CreateGunMaterial(new Color(0.11f, 0.13f, 0.18f), Color.black, 0f);
            Material trimMat = CreateGunMaterial(new Color(0.24f, 0.28f, 0.36f), Color.black, 0f);
            Material accentMat = CreateGunMaterial(cfg.accentColor, cfg.accentColor, 2.2f);
            if (trackFpAccent) _fpAccentMats.Add(accentMat);

            Vector3 muzzleLocal = new Vector3(0f, 0.02f, 0.52f);

            switch (type)
            {
                case WeaponType.PulseRifle:
                    // Sleek bullpup receiver + twin cyan rails + holo optic
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, 0f, 0.02f), new Vector3(0.078f, 0.115f, 0.58f), bodyMat);
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, -0.04f, -0.18f), new Vector3(0.068f, 0.12f, 0.24f), trimMat);
                    // Extended barrel shroud
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.015f, 0.36f), new Vector3(0.056f, 0.068f, 0.28f), trimMat);
                    // Twin glowing Astral Cyan rails
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(-0.042f, 0.02f, 0.22f), new Vector3(0.014f, 0.022f, 0.44f), accentMat);
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0.042f, 0.02f, 0.22f), new Vector3(0.014f, 0.022f, 0.44f), accentMat);
                    // Holo optic & glowing lens
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.082f, 0.02f), new Vector3(0.054f, 0.048f, 0.11f), trimMat);
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.084f, 0.02f), new Vector3(0.036f, 0.028f, 0.012f), accentMat);
                    // Angled pistol grip
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, -0.10f, 0.03f), new Vector3(0.048f, 0.12f, 0.06f), bodyMat, new Vector3(16f, 0f, 0f));
                    muzzleLocal = new Vector3(0f, 0.015f, 0.52f);
                    break;

                case WeaponType.HandCannon:
                    // Chunky futuristic Destiny-style heavy revolver
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.02f, 0.16f), new Vector3(0.074f, 0.11f, 0.36f), bodyMat);
                    // Heavy vented upper barrel shroud
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.045f, 0.24f), new Vector3(0.056f, 0.058f, 0.32f), trimMat);
                    // Glowing Void Violet revolver cylinder
                    AddPart(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.01f, 0.08f), new Vector3(0.095f, 0.065f, 0.095f), accentMat, new Vector3(90f, 0f, 0f));
                    // Violet top energy strip & muzzle sight
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.080f, 0.22f), new Vector3(0.018f, 0.014f, 0.28f), accentMat);
                    // Ergonomic heavy grip
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, -0.095f, -0.02f), new Vector3(0.052f, 0.145f, 0.072f), trimMat, new Vector3(22f, 0f, 0f));
                    muzzleLocal = new Vector3(0f, 0.035f, 0.42f);
                    break;

                case WeaponType.AutoRifle:
                    // Tactical carbine + curved magazine + solar heat fins
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, 0f, 0.06f), new Vector3(0.082f, 0.105f, 0.50f), bodyMat);
                    // Forward shroud & barrel
                    AddPart(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.01f, 0.38f), new Vector3(0.034f, 0.18f, 0.034f), trimMat, new Vector3(90f, 0f, 0f));
                    // 3 glowing Solar Gold/Orange heat-vent fins
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.058f, 0.16f), new Vector3(0.092f, 0.016f, 0.036f), accentMat);
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.058f, 0.23f), new Vector3(0.092f, 0.016f, 0.036f), accentMat);
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.058f, 0.30f), new Vector3(0.092f, 0.016f, 0.036f), accentMat);
                    // Curved lower magazine
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, -0.115f, 0.14f), new Vector3(0.044f, 0.15f, 0.078f), trimMat, new Vector3(-14f, 0f, 0f));
                    // Grip & stock
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, -0.095f, -0.04f), new Vector3(0.048f, 0.12f, 0.06f), bodyMat, new Vector3(18f, 0f, 0f));
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, -0.015f, -0.24f), new Vector3(0.058f, 0.095f, 0.18f), trimMat);
                    muzzleLocal = new Vector3(0f, 0.01f, 0.56f);
                    break;

                case WeaponType.ScatterShotgun:
                    // Heavy wide twin-barrel receiver + Arc induction coils
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, 0f, 0.06f), new Vector3(0.115f, 0.125f, 0.44f), bodyMat);
                    // Twin side-by-side heavy barrels
                    AddPart(root.transform, PrimitiveType.Cylinder, new Vector3(-0.028f, 0.026f, 0.34f), new Vector3(0.042f, 0.22f, 0.042f), trimMat, new Vector3(90f, 0f, 0f));
                    AddPart(root.transform, PrimitiveType.Cylinder, new Vector3(0.028f, 0.026f, 0.34f), new Vector3(0.042f, 0.22f, 0.042f), trimMat, new Vector3(90f, 0f, 0f));
                    // Under-barrel pump grip
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, -0.042f, 0.30f), new Vector3(0.088f, 0.056f, 0.18f), bodyMat);
                    // Crackling Arc Electric Blue induction coils
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.026f, 0.28f), new Vector3(0.124f, 0.065f, 0.024f), accentMat);
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.026f, 0.40f), new Vector3(0.124f, 0.065f, 0.024f), accentMat);
                    // Heavy stock & grip
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, -0.025f, -0.22f), new Vector3(0.078f, 0.11f, 0.20f), trimMat);
                    AddPart(root.transform, PrimitiveType.Cube, new Vector3(0f, -0.10f, -0.04f), new Vector3(0.054f, 0.12f, 0.065f), bodyMat, new Vector3(20f, 0f, 0f));
                    muzzleLocal = new Vector3(0f, 0.026f, 0.56f);
                    break;
            }

            GameObject muzzleGo = new GameObject("Muzzle");
            muzzleGo.transform.SetParent(root.transform, false);
            muzzleGo.transform.localPosition = muzzleLocal;
            muzzle = muzzleGo.transform;

            return root;
        }

        private static void AddPart(Transform parent, PrimitiveType prim, Vector3 localPos, Vector3 localScale, Material mat, Vector3 localEuler = default(Vector3))
        {
            GameObject part = GameObject.CreatePrimitive(prim);
            Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localRotation = Quaternion.Euler(localEuler);
            part.transform.localScale = localScale;
            Renderer r = part.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
        }

        private static Material CreateGunMaterial(Color baseColor, Color emissionColor, float emissionIntensity)
        {
            Shader sh = Shader.Find("AstralFrontier/AstralCelShader")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard");
            Material m = new Material(sh);
            m.color = baseColor;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
            if (emissionIntensity > 0.01f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emissionColor * emissionIntensity);
            }
            return m;
        }
    }
}
