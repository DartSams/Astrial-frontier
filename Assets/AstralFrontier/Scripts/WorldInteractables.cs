using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    public enum ShrineBuffType
    {
        VoidHaste,
        Overcharge,
        AegisWard
    }

    /// <summary>
    /// Base class for proximity-interactive world objects (chests, buff shrines, resupply stations).
    /// Shares the same sleek minimal floating preview card style as LootDropPickup.
    /// </summary>
    public abstract class WorldInteractableBase : MonoBehaviour
    {
        public static WorldInteractableBase CurrentHighlighted { get; private set; }
        public static bool HasHighlightedInteractable => CurrentHighlighted != null;

        private static readonly List<WorldInteractableBase> ActiveInteractables = new List<WorldInteractableBase>();
        private static int _lastSelectionFrame = -1;
        private static int _lastInteractFrame = -1;

        public float interactRange = 4.2f;
        public Vector3 cardOffset = new Vector3(0f, 1.35f, 0f);

        protected virtual bool CanInteract => true;
        protected abstract string CardTag { get; }
        protected abstract string CardTitle { get; }
        protected abstract string CardSubtitle { get; }
        protected abstract Color CardAccentColor { get; }
        protected virtual string CardPrompt => "[E] Interact";
        protected abstract void OnInteract(PlayerController player);

        protected virtual void OnEnable()
        {
            if (!ActiveInteractables.Contains(this))
                ActiveInteractables.Add(this);
        }

        protected virtual void OnDisable()
        {
            ActiveInteractables.Remove(this);
            if (CurrentHighlighted == this)
                CurrentHighlighted = null;
        }

        protected virtual void Update()
        {
            PlayerController player = FindPlayer();
            if (player == null || player.isDead || !GameMenuManager.IsGameplayActive || player.IsAnyOverlayOpen())
            {
                if (CurrentHighlighted == this) CurrentHighlighted = null;
                return;
            }

            if (_lastSelectionFrame != Time.frameCount)
            {
                _lastSelectionFrame = Time.frameCount;
                UpdateNearestHighlight(player);
            }

            if (CurrentHighlighted == this && CanInteract && Input.GetKeyDown(KeyCode.E) && _lastInteractFrame != Time.frameCount)
            {
                _lastInteractFrame = Time.frameCount;
                OnInteract(player);
            }
        }

        private static void UpdateNearestHighlight(PlayerController player)
        {
            // If a physical loot drop is already highlighted right next to the player, let loot pickup win
            if (LootDropPickup.HasHighlightedLoot)
            {
                CurrentHighlighted = null;
                return;
            }

            Vector3 pPos = player.transform.position;
            WorldInteractableBase best = null;
            float bestDistSq = float.MaxValue;

            for (int i = ActiveInteractables.Count - 1; i >= 0; i--)
            {
                WorldInteractableBase item = ActiveInteractables[i];
                if (item == null || !item.isActiveAndEnabled)
                {
                    ActiveInteractables.RemoveAt(i);
                    continue;
                }
                if (!item.ShowCardWhenInRange) continue;

                Vector3 diff = item.transform.position - pPos;
                float distSq = diff.sqrMagnitude;
                float maxSq = item.interactRange * item.interactRange;
                if (distSq <= maxSq && distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = item;
                }
            }

            CurrentHighlighted = best;
        }

        protected virtual bool ShowCardWhenInRange => CanInteract;

        private void OnGUI()
        {
            if (CurrentHighlighted != this) return;
            if (!GameMenuManager.IsGameplayActive) return;
            PlayerController player = FindPlayer();
            if (player == null || player.isDead || player.IsAnyOverlayOpen()) return;

            LootDropPickup.DrawMinimalLootCard(
                Camera.main,
                transform.position + cardOffset,
                CardTag,
                CardTitle,
                CardSubtitle,
                CardAccentColor,
                CanInteract ? CardPrompt : "Recharging"
            );
        }

        protected static PlayerController FindPlayer()
        {
            GameObject go = GameObject.Find("PlayerHunter");
            if (go != null) return go.GetComponent<PlayerController>();
            return FindFirstObjectByType<PlayerController>();
        }

        protected static Material MakeRestrainedMat(Color baseColor, float metallic, float smoothness, Color emissionColor, float emissionMult)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Sprites/Default");
            Material m = new Material(sh);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
            if (m.HasProperty("_Color")) m.SetColor("_Color", baseColor);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (emissionMult > 0.01f && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emissionColor * emissionMult);
            }
            return m;
        }
    }

    // =========================================================================
    // 1. INTERACTIVE LOOT CHEST (SupplyCrate.fbx with hinged Crate_Lid)
    // =========================================================================
    public class InteractiveLootChest : WorldInteractableBase
    {
        public bool isHighTierCache;
        public bool isOpened;

        private Transform _lidTransform;
        private Quaternion _lidClosedRot;
        private Quaternion _lidOpenRot;
        private float _openAnimT;
        private bool _animatingLid;

        protected override bool CanInteract => !isOpened;
        protected override bool ShowCardWhenInRange => !isOpened;
        protected override string CardTag => isHighTierCache ? "HIGH-TIER CACHE" : "CACHE";
        protected override string CardTitle => isHighTierCache ? "Frontier Apex Cache" : "Astral Supply Chest";
        protected override string CardSubtitle => isHighTierCache
            ? "Rare weapon mods, monster parts, or medkits"
            : "Contains random weapon mods, parts, or medkits";
        protected override Color CardAccentColor => isHighTierCache
            ? new Color(0.98f, 0.78f, 0.24f)
            : new Color(0.24f, 0.86f, 1.0f);
        protected override string CardPrompt => "[E] Open";

        private void Awake()
        {
            interactRange = 4.2f;
            cardOffset = new Vector3(0f, 1.15f, 0f);
            FindLidTransform();
        }

        private void FindLidTransform()
        {
            if (_lidTransform != null) return;
            Transform[] children = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i].name.IndexOf("Crate_Lid", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _lidTransform = children[i];
                    _lidClosedRot = _lidTransform.localRotation;
                    _lidOpenRot = _lidClosedRot * Quaternion.Euler(-105f, 0f, 0f);
                    break;
                }
            }
        }

        protected override void Update()
        {
            base.Update();

            if (_animatingLid && _lidTransform != null)
            {
                _openAnimT = Mathf.Min(1f, _openAnimT + Time.deltaTime * 3.4f);
                float eased = 1f - Mathf.Pow(1f - _openAnimT, 3f);
                _lidTransform.localRotation = Quaternion.Slerp(_lidClosedRot, _lidOpenRot, eased);
                if (_openAnimT >= 1f)
                    _animatingLid = false;
            }
        }

        protected override void OnInteract(PlayerController player)
        {
            if (isOpened) return;
            isOpened = true;
            FindLidTransform();
            _animatingLid = true;
            _openAnimT = 0f;

            AudioManager.PlayLootPickup();

            // Roll 1-2 physical loot items and pop them right in front of the chest
            List<InventoryItem> rolled = LootTables.RollStalkerDrops();
            if (isHighTierCache)
            {
                // Ensure at least 2 drops for hidden/watchtower/temple caches
                List<InventoryItem> bonus = LootTables.RollStalkerDrops();
                if (bonus.Count > 0) rolled.Add(bonus[0]);
            }

            int spawnCount = Mathf.Clamp(rolled.Count, 1, 2);
            Vector3 frontBase = transform.position + transform.forward * 1.15f + Vector3.up * 0.55f;

            for (int i = 0; i < spawnCount; i++)
            {
                Vector3 sideOffset = transform.right * ((i - (spawnCount - 1) * 0.5f) * 0.75f);
                LootDropPickup.SpawnDrop(frontBase + sideOffset, rolled[i], true);
            }

            if (player != null)
            {
                player.ShowNotification(isHighTierCache
                    ? "Opened Frontier Apex Cache!"
                    : "Opened Astral Supply Chest!");
            }
        }
    }

    // =========================================================================
    // 2. EXPLOSIVE BARREL (20 HP, shoot or glaive-slash -> 75 AoE damage + chain)
    // =========================================================================
    public class ExplosiveBarrel : MonoBehaviour
    {
        public float maxHealth = 20f;
        public float blastRadius = 8.5f;
        public float blastDamage = 75f;
        public bool IsDetonated { get; private set; }

        private float _hp;
        private bool _fusing;

        private void Awake()
        {
            _hp = maxHealth;
        }

        public static ExplosiveBarrel Spawn(Vector3 position, Transform parent, string name = "ExplosiveBarrel")
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            if (!ProceduralWorldGenerator.TryResolveOffPathSpawn(ref position, 0.6f))
            {
                root.SetActive(false);
                Destroy(root);
                return null;
            }
            root.transform.position = position;

            Material bodyMat = MakeBarrelMat(new Color(0.76f, 0.16f, 0.12f), 0.35f, 0.45f, Color.black, 0f);
            Material bandMat = MakeBarrelMat(new Color(0.95f, 0.52f, 0.10f), 0.25f, 0.42f, new Color(0.95f, 0.45f, 0.08f), 0.45f);
            Material capMat = MakeBarrelMat(new Color(0.14f, 0.16f, 0.20f), 0.60f, 0.40f, Color.black, 0f);

            // Main canister cylinder (~1.15m tall, 0.62m wide)
            GameObject cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cyl.name = "CanisterBody";
            cyl.transform.SetParent(root.transform, false);
            cyl.transform.localPosition = new Vector3(0f, 0.58f, 0f);
            cyl.transform.localScale = new Vector3(0.62f, 0.56f, 0.62f);
            Destroy(cyl.GetComponent<Collider>());
            cyl.GetComponent<Renderer>().sharedMaterial = bodyMat;

            // Hazard warning band around middle
            GameObject band = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            band.name = "HazardBand";
            band.transform.SetParent(root.transform, false);
            band.transform.localPosition = new Vector3(0f, 0.62f, 0f);
            band.transform.localScale = new Vector3(0.645f, 0.14f, 0.645f);
            Destroy(band.GetComponent<Collider>());
            band.GetComponent<Renderer>().sharedMaterial = bandMat;

            // Top & bottom armored caps
            GameObject topCap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            topCap.name = "TopCap";
            topCap.transform.SetParent(root.transform, false);
            topCap.transform.localPosition = new Vector3(0f, 1.13f, 0f);
            topCap.transform.localScale = new Vector3(0.65f, 0.05f, 0.65f);
            Destroy(topCap.GetComponent<Collider>());
            topCap.GetComponent<Renderer>().sharedMaterial = capMat;

            GameObject botCap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            botCap.name = "BottomCap";
            botCap.transform.SetParent(root.transform, false);
            botCap.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            botCap.transform.localScale = new Vector3(0.66f, 0.05f, 0.66f);
            Destroy(botCap.GetComponent<Collider>());
            botCap.GetComponent<Renderer>().sharedMaterial = capMat;

            // Valve nozzle on top
            GameObject valve = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            valve.name = "Valve";
            valve.transform.SetParent(root.transform, false);
            valve.transform.localPosition = new Vector3(0.12f, 1.22f, 0f);
            valve.transform.localScale = new Vector3(0.14f, 0.06f, 0.14f);
            Destroy(valve.GetComponent<Collider>());
            valve.GetComponent<Renderer>().sharedMaterial = capMat;

            // Single clean capsule collider for shooting, slashing, and player collision
            CapsuleCollider cc = root.AddComponent<CapsuleCollider>();
            cc.center = new Vector3(0f, 0.60f, 0f);
            cc.radius = 0.36f;
            cc.height = 1.24f;

            return root.AddComponent<ExplosiveBarrel>();
        }

        private static Material MakeBarrelMat(Color baseColor, float metallic, float smoothness, Color emission, float emMult)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Sprites/Default");
            Material m = new Material(sh);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
            if (m.HasProperty("_Color")) m.SetColor("_Color", baseColor);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (emMult > 0.01f && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission * emMult);
            }
            return m;
        }

        public void TakeDamage(float amount, Vector3 hitPoint)
        {
            if (IsDetonated || _fusing) return;
            _hp -= Mathf.Max(1f, amount);
            AstralVFX.SpawnImpactSparks(hitPoint, Vector3.up, true, true);
            AudioManager.PlayHitmarker(false);

            if (_hp <= 0f)
            {
                StartCoroutine(FuseAndDetonate());
            }
        }

        private IEnumerator FuseAndDetonate()
        {
            _fusing = true;
            // Brief 0.15s hiss & spark warning
            AstralVFX.SpawnImpactSparks(transform.position + Vector3.up * 1.1f, Vector3.up, true, true);
            yield return new WaitForSeconds(0.15f);
            Detonate();
        }

        public void Detonate()
        {
            if (IsDetonated) return;
            IsDetonated = true;

            Vector3 center = transform.position + Vector3.up * 0.7f;

            // Fiery explosion particle burst + expanding shockwave ring (no blinding point light)
            SpawnExplosionParticles(center);
            DestructibleCrystalProp.SpawnExpandingRing(
                center,
                new Color(1.0f, 0.48f, 0.12f, 0.92f),
                0.5f,
                blastRadius,
                0.38f,
                0.32f,
                true
            );
            AudioManager.PlayShieldBreak();

            // Deal 75 AoE damage to nearby enemies + chain-detonate barrels & crystals
            Collider[] hits = Physics.OverlapSphere(center, blastRadius);
            HashSet<CrystalStalkerEnemy> hitStalkers = new HashSet<CrystalStalkerEnemy>();
            HashSet<CrystalBeastBoss> hitBosses = new HashSet<CrystalBeastBoss>();
            HashSet<ExplosiveBarrel> chainBarrels = new HashSet<ExplosiveBarrel>();
            HashSet<DestructibleCrystalProp> chainCrystals = new HashSet<DestructibleCrystalProp>();
            HashSet<IAstralDamageable> hitDamageables = new HashSet<IAstralDamageable>();

            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i] == null) continue;

                CrystalStalkerEnemy stalker = hits[i].GetComponentInParent<CrystalStalkerEnemy>();
                if (stalker != null && !stalker.isDead && hitStalkers.Add(stalker))
                {
                    stalker.TakeDamage(blastDamage, true);
                    PrototypeHUD.SpawnDamageNumber(stalker.transform.position + Vector3.up * 1.6f, blastDamage, true);
                }

                CrystalBeastBoss boss = hits[i].GetComponentInParent<CrystalBeastBoss>();
                if (boss != null && !boss.isDead && hitBosses.Add(boss))
                {
                    boss.TakeBodyDamage(blastDamage, false);
                    PrototypeHUD.SpawnDamageNumber(boss.transform.position + Vector3.up * 2.5f, blastDamage, true);
                }

                // New enemy archetypes (Void Marksman, Solar Juggernaut, Arc Swarm Drone)
                IAstralDamageable damageable = hits[i].GetComponentInParent<IAstralDamageable>();
                if (damageable != null && !damageable.IsDead && hitDamageables.Add(damageable))
                {
                    Vector3 dpos = damageable.DamageTransform != null ? damageable.DamageTransform.position : hits[i].bounds.center;
                    Vector3 away = dpos - center;
                    HitFeelSystem.SetPendingHit(dpos + Vector3.up * 0.6f, away.sqrMagnitude > 0.001f ? away.normalized : Vector3.up, HitFeelKind.RifleCrit);
                    damageable.TakeDamage(blastDamage, true);
                    HitFeelSystem.ClearPendingHit();
                }

                ExplosiveBarrel otherBarrel = hits[i].GetComponentInParent<ExplosiveBarrel>();
                if (otherBarrel != null && otherBarrel != this && !otherBarrel.IsDetonated && chainBarrels.Add(otherBarrel))
                {
                    otherBarrel.TakeDamage(999f, otherBarrel.transform.position);
                }

                DestructibleCrystalProp crystal = hits[i].GetComponentInParent<DestructibleCrystalProp>();
                if (crystal != null && !crystal.IsShattered && chainCrystals.Add(crystal))
                {
                    crystal.TakeDamage(999f, crystal.transform.position);
                }
            }

            Destroy(gameObject);
        }

        private static void SpawnExplosionParticles(Vector3 center)
        {
            GameObject psGo = new GameObject("BarrelExplosionFX");
            psGo.transform.position = center;
            ParticleSystem ps = psGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.7f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.65f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4.5f, 13.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.95f);
            main.gravityModifier = 0.85f;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.72f, 0.18f, 1f),
                new Color(0.95f, 0.24f, 0.08f, 0.95f)
            );
            main.stopAction = ParticleSystemStopAction.Destroy;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 36) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.45f;

            var renderer = psGo.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                    ?? Shader.Find("Sprites/Default");
                Material m = new Material(sh);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(1.0f, 0.55f, 0.14f, 1f));
                renderer.sharedMaterial = m;
            }

            ps.Play();
            Destroy(psGo, 1.5f);
        }
    }

    // =========================================================================
    // 3. ASTRAL BUFF SHRINE (Void Haste / Overcharge / Aegis Ward - 30s buff, 60s cd)
    // =========================================================================
    public class AstralBuffShrine : WorldInteractableBase
    {
        public ShrineBuffType buffType = ShrineBuffType.VoidHaste;
        public float buffDuration = 30f;
        public float cooldownDuration = 60f;

        private float _cooldownRemaining;
        private Transform _floatingOrb;
        private Vector3 _orbBasePos;

        protected override bool CanInteract => _cooldownRemaining <= 0f;
        protected override bool ShowCardWhenInRange => true;
        protected override string CardTag => "SHRINE";
        protected override string CardTitle
        {
            get
            {
                switch (buffType)
                {
                    case ShrineBuffType.Overcharge: return "Shrine of Overcharge";
                    case ShrineBuffType.AegisWard: return "Shrine of Aegis Ward";
                    default: return "Shrine of Void Haste";
                }
            }
        }
        protected override string CardSubtitle
        {
            get
            {
                if (_cooldownRemaining > 0f)
                    return $"Recharging ({Mathf.CeilToInt(_cooldownRemaining)}s)";
                switch (buffType)
                {
                    case ShrineBuffType.Overcharge: return "30s Combat Buff • +25% Damage & Fire Rate";
                    case ShrineBuffType.AegisWard: return "30s Combat Buff • Full Heal & +35% Armor";
                    default: return "30s Combat Buff • +30% Movement Speed";
                }
            }
        }
        protected override Color CardAccentColor
        {
            get
            {
                switch (buffType)
                {
                    case ShrineBuffType.Overcharge: return new Color(1.0f, 0.72f, 0.22f);
                    case ShrineBuffType.AegisWard: return new Color(0.32f, 0.96f, 0.62f);
                    default: return new Color(0.76f, 0.42f, 1.0f);
                }
            }
        }
        protected override string CardPrompt => "[E] Activate";

        public static AstralBuffShrine Spawn(Vector3 position, ShrineBuffType type, Transform parent, string name = "AstralBuffShrine")
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            if (!ProceduralWorldGenerator.TryResolveOffPathSpawn(ref position, 1.0f))
            {
                root.SetActive(false);
                Destroy(root);
                return null;
            }
            root.transform.position = position;

            AstralBuffShrine shrine = root.AddComponent<AstralBuffShrine>();
            shrine.buffType = type;
            shrine.interactRange = 4.5f;
            shrine.cardOffset = new Vector3(0f, 2.55f, 0f);

            Color runeCol = shrine.CardAccentColor;
            Material stoneMat = MakeRestrainedMat(new Color(0.34f, 0.36f, 0.40f), 0.08f, 0.30f, Color.black, 0f);
            Material darkMat = MakeRestrainedMat(new Color(0.18f, 0.20f, 0.25f), 0.20f, 0.36f, Color.black, 0f);
            Material runeMat = MakeRestrainedMat(runeCol, 0.15f, 0.60f, runeCol, 0.85f);

            // Stepped stone pedestal
            GameObject ped = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ped.name = "ShrinePedestal";
            ped.transform.SetParent(root.transform, false);
            ped.transform.localPosition = new Vector3(0f, 0.22f, 0f);
            ped.transform.localScale = new Vector3(1.55f, 0.44f, 1.55f);
            ped.GetComponent<Renderer>().sharedMaterial = darkMat;

            // Tapered carved obelisk shaft
            GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shaft.name = "ShrineObelisk";
            shaft.transform.SetParent(root.transform, false);
            shaft.transform.localPosition = new Vector3(0f, 1.32f, 0f);
            shaft.transform.localScale = new Vector3(0.76f, 1.80f, 0.76f);
            shaft.GetComponent<Renderer>().sharedMaterial = stoneMat;

            // Subtle glowing rune band
            GameObject runeBand = GameObject.CreatePrimitive(PrimitiveType.Cube);
            runeBand.name = "ShrineRuneBand";
            runeBand.transform.SetParent(root.transform, false);
            runeBand.transform.localPosition = new Vector3(0f, 1.48f, 0f);
            runeBand.transform.localScale = new Vector3(0.81f, 0.14f, 0.81f);
            Destroy(runeBand.GetComponent<Collider>());
            runeBand.GetComponent<Renderer>().sharedMaterial = runeMat;

            // Small floating crystal octahedron-like cube at top
            GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Cube);
            orb.name = "ShrineRelic";
            orb.transform.SetParent(root.transform, false);
            orb.transform.localPosition = new Vector3(0f, 2.65f, 0f);
            orb.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
            orb.transform.localScale = new Vector3(0.32f, 0.32f, 0.32f);
            Destroy(orb.GetComponent<Collider>());
            orb.GetComponent<Renderer>().sharedMaterial = runeMat;

            shrine._floatingOrb = orb.transform;
            shrine._orbBasePos = orb.transform.localPosition;
            return shrine;
        }

        protected override void Update()
        {
            base.Update();

            if (_cooldownRemaining > 0f)
                _cooldownRemaining = Mathf.Max(0f, _cooldownRemaining - Time.deltaTime);

            if (_floatingOrb != null)
            {
                float bob = Mathf.Sin(Time.time * 2.0f) * 0.10f;
                _floatingOrb.localPosition = _orbBasePos + new Vector3(0f, bob, 0f);
                _floatingOrb.Rotate(Vector3.up, (_cooldownRemaining > 0f ? 18f : 65f) * Time.deltaTime, Space.World);
            }
        }

        protected override void OnInteract(PlayerController player)
        {
            if (_cooldownRemaining > 0f || player == null) return;
            _cooldownRemaining = cooldownDuration;

            player.ApplyShrineBuff(buffType, buffDuration);
            AudioManager.PlayLootPickup();

            DestructibleCrystalProp.SpawnExpandingRing(
                transform.position + Vector3.up * 0.45f,
                CardAccentColor,
                0.5f,
                3.6f,
                0.45f,
                0.16f,
                false
            );
        }
    }

    // =========================================================================
    // 4. RESUPPLY STATION (Placed inside OutpostBuilding shelters)
    // =========================================================================
    public class ResupplyStation : WorldInteractableBase
    {
        private float _cooldownRemaining;

        protected override bool CanInteract => _cooldownRemaining <= 0f;
        protected override bool ShowCardWhenInRange => true;
        protected override string CardTag => "OUTPOST";
        protected override string CardTitle => "Field Resupply Station";
        protected override string CardSubtitle => _cooldownRemaining > 0f
            ? $"Ready in {Mathf.CeilToInt(_cooldownRemaining)}s"
            : "Restores Full Health & Magazine";
        protected override Color CardAccentColor => new Color(0.24f, 0.92f, 0.65f);
        protected override string CardPrompt => "[E] Resupply";

        public static ResupplyStation Spawn(Vector3 position, Quaternion rotation, Transform parent, string name = "FieldResupplyStation")
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = position;
            root.transform.rotation = rotation;

            ResupplyStation station = root.AddComponent<ResupplyStation>();
            station.interactRange = 4.2f;
            station.cardOffset = new Vector3(0f, 1.85f, 0f);

            Material chassisMat = MakeRestrainedMat(new Color(0.20f, 0.24f, 0.30f), 0.48f, 0.42f, Color.black, 0f);
            Material trimMat = MakeRestrainedMat(new Color(0.56f, 0.62f, 0.68f), 0.35f, 0.48f, Color.black, 0f);
            Material screenMat = MakeRestrainedMat(new Color(0.18f, 0.85f, 0.62f), 0.10f, 0.70f, new Color(0.18f, 0.88f, 0.65f), 0.65f);
            Material medMat = MakeRestrainedMat(new Color(0.85f, 0.22f, 0.22f), 0.20f, 0.45f, Color.black, 0f);

            // Base cabinet
            GameObject baseCab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            baseCab.name = "ResupplyCabinet";
            baseCab.transform.SetParent(root.transform, false);
            baseCab.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            baseCab.transform.localScale = new Vector3(1.55f, 1.10f, 0.72f);
            baseCab.GetComponent<Renderer>().sharedMaterial = chassisMat;

            // Upper terminal backboard
            GameObject back = GameObject.CreatePrimitive(PrimitiveType.Cube);
            back.name = "ResupplyBackboard";
            back.transform.SetParent(root.transform, false);
            back.transform.localPosition = new Vector3(0f, 1.48f, 0.22f);
            back.transform.localScale = new Vector3(1.45f, 0.88f, 0.24f);
            Destroy(back.GetComponent<Collider>());
            back.GetComponent<Renderer>().sharedMaterial = trimMat;

            // Subtle green status screen
            GameObject screen = GameObject.CreatePrimitive(PrimitiveType.Cube);
            screen.name = "ResupplyScreen";
            screen.transform.SetParent(root.transform, false);
            screen.transform.localPosition = new Vector3(-0.22f, 1.50f, 0.08f);
            screen.transform.localScale = new Vector3(0.74f, 0.44f, 0.06f);
            Destroy(screen.GetComponent<Collider>());
            screen.GetComponent<Renderer>().sharedMaterial = screenMat;

            // Medkit pack on right side of backboard
            GameObject med = GameObject.CreatePrimitive(PrimitiveType.Cube);
            med.name = "MedkitBay";
            med.transform.SetParent(root.transform, false);
            med.transform.localPosition = new Vector3(0.42f, 1.48f, 0.07f);
            med.transform.localScale = new Vector3(0.36f, 0.42f, 0.14f);
            Destroy(med.GetComponent<Collider>());
            med.GetComponent<Renderer>().sharedMaterial = medMat;

            return station;
        }

        protected override void Update()
        {
            base.Update();
            if (_cooldownRemaining > 0f)
                _cooldownRemaining = Mathf.Max(0f, _cooldownRemaining - Time.deltaTime);
        }

        protected override void OnInteract(PlayerController player)
        {
            if (_cooldownRemaining > 0f || player == null) return;
            _cooldownRemaining = 8f;

            player.Heal(player.maxHealth);
            ExoticWeaponController weapon = player.GetComponent<ExoticWeaponController>();
            if (weapon != null)
                weapon.RefillMagazine();

            AudioManager.PlayReload();
            AudioManager.PlayLootPickup();
            player.ShowNotification("Resupplied: Full Health & Magazine Restored!");
        }
    }
}
