using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    public enum EnemyAnimArchetype
    {
        FallenMarauder,
        HiveReaver,
        VexMarksman,
        CabalColossus,
        HiveBoss
    }

    /// <summary>
    /// Unified procedural animation & death sequence driver for all Astral Frontier enemies and bosses.
    /// Drives expressive idle breathing, archetype-tuned bipedal walk/chase gaits, telegraphed melee &
    /// ranged attack animations (with 3D slash arc VFX), additive hit-stagger flinches, and full
    /// collapse-to-ground + elemental dissolve death sequences without ever drifting the visual pivot.
    /// </summary>
    [DefaultExecutionOrder(450)]
    public class EnemyAnimationController : MonoBehaviour
    {
        private struct GaitProfile
        {
            public float refSpeed;
            public float strideCadence;
            public float strideBounce;
            public float rollAngle;
            public float yawTwist;
            public float forwardLean;
            public float idleBreathSpeed;
            public float idleBreathAmp;
            public float idleSwayYaw;
            public float idleHoverAmp;
            public float meleeWindupPitch;
            public float meleeStrikePitch;
            public float meleeSlashRadius;
            public float rangedRecoilDist;
            public float rangedRecoilPitch;
            public float flinchAngle;
            public float deathRestLift;
        }

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private Transform _visualRoot;
        private EnemyAnimArchetype _archetype = EnemyAnimArchetype.HiveReaver;
        private Color _factionAccent = new Color(0.28f, 0.96f, 0.62f, 1f);
        private GaitProfile _profile;

        // Pivot-safe base local transform of _visualRoot
        private Vector3 _baseLocalPos;
        private Quaternion _baseLocalRot = Quaternion.identity;
        private Vector3 _baseLocalScale = Vector3.one;
        private bool _baseCaptured;

        // Cached renderers & property block for zero-GC emissive telegraphs / dissolve flares
        private Renderer[] _renderers;
        private MaterialPropertyBlock _mpb;
        private bool _hasEmissiveOverride;
        private readonly Dictionary<Renderer, Color> _emissionBaselines = new Dictionary<Renderer, Color>();
        private float _emissionRepairUntil = -1f;
        private bool _watchHiveReaverSwap;

        // Movement tracking
        private Vector3 _prevWorldPos;
        private bool _hasPrevPos;
        private float _smoothedSpeed;
        private float _stridePhase;
        private float _idlePhase;

        // Melee attack state
        private bool _meleeActive;
        private float _meleeElapsed;
        private float _meleeWindup;
        private float _meleeStrike;
        private float _meleeRecover;
        private bool _meleeSlashSpawned;

        // Boss-specific attack choreography
        public enum BossAttackStyle { Cleave, Slam }
        private BossAttackStyle _bossAttackStyle = BossAttackStyle.Cleave;
        private bool _bossImpactSpawned;

        // Boss footstep tracking
        private int _lastFootStepIndex;
        private bool _hasFootStepIndex;

        // Ranged attack state
        private bool _rangedActive;
        private float _rangedElapsed;
        private float _rangedCharge;
        private float _rangedRecoilDuration = 0.30f;
        private float _rangedRecoilStrength = 1f;

        // Hit-stagger flinch state
        private float _flinchTimer;
        private float _flinchDuration = 0.24f;
        private Vector3 _flinchAxis = Vector3.right;
        private Vector3 _flinchLocalPush = Vector3.back;
        private float _flinchStrength = 1f;

        // Death sequence state
        private bool _isDying;
        private Coroutine _deathRoutine;

        public bool IsDying => _isDying;
        public Transform VisualRoot => _visualRoot;

        public void Init(Transform visualRoot, EnemyAnimArchetype archetype, Color factionAccent)
        {
            _archetype = archetype;
            _factionAccent = factionAccent;
            _profile = GetProfile(archetype);
            _watchHiveReaverSwap = (archetype == EnemyAnimArchetype.HiveReaver);
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _idlePhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            _stridePhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            _prevWorldPos = transform.position;
            _hasPrevPos = true;

            BindVisualRoot(visualRoot);
        }

        public void BindVisualRoot(Transform visualRoot)
        {
            if (visualRoot == null)
            {
                _visualRoot = null;
                _baseCaptured = false;
                CacheRenderers();
                return;
            }

            if (_visualRoot == visualRoot && _baseCaptured)
            {
                CacheRenderers();
                return;
            }

            // Restore previous root if we are rebinding (e.g. model swap)
            if (_visualRoot != null && _baseCaptured && _visualRoot != visualRoot)
            {
                _visualRoot.localPosition = _baseLocalPos;
                _visualRoot.localRotation = _baseLocalRot;
                _visualRoot.localScale = _baseLocalScale;
            }

            _visualRoot = visualRoot;
            _baseLocalPos = _visualRoot.localPosition;
            _baseLocalRot = _visualRoot.localRotation;
            _baseLocalScale = _visualRoot.localScale;
            _baseCaptured = true;

            CacheRenderers();
            RebindVisual();
        }

        public void RefreshRenderers()
        {
            CacheRenderers();
        }

        private void CacheRenderers()
        {
            if (_visualRoot != null)
            {
                _renderers = _visualRoot.GetComponentsInChildren<Renderer>(true);
            }
            else
            {
                _renderers = GetComponentsInChildren<Renderer>(true);
            }
        }

        public void TriggerMeleeAttack(float windup = 0.35f, float strike = 0.22f, float recover = 0.32f)
        {
            if (_isDying) return;
            _meleeActive = true;
            _meleeElapsed = 0f;
            _meleeWindup = Mathf.Max(0.08f, windup);
            _meleeStrike = Mathf.Max(0.08f, strike);
            _meleeRecover = Mathf.Max(0.10f, recover);
            _meleeSlashSpawned = false;
        }

        /// <summary>
        /// Boss attack animation with a distinct style: Cleave = rearing wind-up then a violent diagonal
        /// forward cleave with a large weapon arc; Slam = high two-armed rear-up then a downward plunge
        /// with a ground shockwave.
        /// </summary>
        public void TriggerBossAttack(BossAttackStyle style, float windup = 0.65f, float strike = 0.4f, float recover = 0.35f)
        {
            if (_isDying) return;
            _bossAttackStyle = style;
            _bossImpactSpawned = false;
            TriggerMeleeAttack(windup, strike, recover);
        }

        public void TriggerRangedAttack(float chargeTime = 0.45f)
        {
            if (_isDying) return;
            _rangedActive = true;
            _rangedElapsed = 0f;
            _rangedCharge = Mathf.Max(0.05f, chargeTime);
            _rangedRecoilDuration = 0.30f;
            _rangedRecoilStrength = 1f;
        }

        public void TriggerRangedRecoilOnly(float strength = 0.85f)
        {
            if (_isDying) return;
            _rangedActive = true;
            _rangedCharge = 0f;
            _rangedElapsed = 0f;
            _rangedRecoilDuration = 0.24f;
            _rangedRecoilStrength = Mathf.Clamp(strength, 0.35f, 1.5f);
        }

        public void TriggerHitFlinch(Vector3 hitDir, float strength = 1f)
        {
            if (_isDying) return;
            Vector3 flat = new Vector3(hitDir.x, 0f, hitDir.z);
            if (flat.sqrMagnitude < 0.0001f) flat = -transform.forward;
            Vector3 localDir = transform.InverseTransformDirection(flat.normalized);
            localDir.y = 0f;
            if (localDir.sqrMagnitude < 0.0001f) localDir = Vector3.back;
            localDir.Normalize();

            Vector3 axis = Vector3.Cross(Vector3.up, localDir);
            _flinchAxis = axis.sqrMagnitude > 0.0001f ? axis.normalized : Vector3.right;
            _flinchLocalPush = localDir;
            _flinchStrength = Mathf.Clamp(strength, 0.4f, 1.65f);
            _flinchDuration = 0.24f;
            _flinchTimer = _flinchDuration;
        }

        public void PlayDeathSequence(Vector3 killerPos, float duration = 1.35f, Action onComplete = null)
        {
            if (_isDying) return;
            _isDying = true;
            _meleeActive = false;
            _rangedActive = false;
            _flinchTimer = 0f;

            // Immediately disable physics/colliders so the dying corpse never blocks bullets or hurts the player
            CharacterController cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            Collider[] cols = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null) cols[i].enabled = false;
            }

            if (_deathRoutine != null) StopCoroutine(_deathRoutine);
            _deathRoutine = StartCoroutine(DeathSequenceRoutine(killerPos, Mathf.Max(0.65f, duration), onComplete));
        }

        public void ResetFromDeath()
        {
            if (_deathRoutine != null)
            {
                StopCoroutine(_deathRoutine);
                _deathRoutine = null;
            }
            _isDying = false;
            _meleeActive = false;
            _rangedActive = false;
            _flinchTimer = 0f;
            _smoothedSpeed = 0f;
            _prevWorldPos = transform.position;
            _hasPrevPos = true;

            ClearEmissiveOverride();

            if (_visualRoot != null && _baseCaptured)
            {
                _visualRoot.localPosition = _baseLocalPos;
                _visualRoot.localRotation = _baseLocalRot;
                _visualRoot.localScale = _baseLocalScale;
            }

            RestoreSkeletonBindPose();
            _skelMoveBlend = 0f;

            CacheRenderers();
        }


        // =====================================================================
        // SKELETAL BIPEDAL ANIMATION (rigged FBX: Hips/Spine/Chest/Head/arms/legs)
        // =====================================================================

        private sealed class RigBone
        {
            public Transform t;
            public Vector3 bindLocalPos;
            public Quaternion bindLocalRot = Quaternion.identity;
            // Anatomical axes expressed in this bone's own local space, measured at bind pose from the
            // enemy root, so the math never assumes the bone's local X/Y/Z matches Unity world axes.
            public Vector3 pitchAxis = Vector3.right;  // swing forward/back (around enemy right)
            public Vector3 yawAxis = Vector3.up;      // twist left/right (around enemy up)
            public Vector3 rollAxis = Vector3.forward; // lean/splay sideways (around enemy forward)
            // +1 or -1: sign of an AngleAxis angle around pitchAxis that swings a DOWNWARD-hanging limb forward.
            public float limbForwardSign = -1f;
            // +1 or -1: sign of an AngleAxis angle around pitchAxis that tips an UPWARD bone's top forward.
            public float torsoForwardSign = 1f;
            // +1 or -1: sign of an AngleAxis angle around rollAxis that moves a downward limb toward enemy right.
            public float limbRightSign = 1f;
        }

        private RigBone _bHips, _bSpine, _bChest, _bHead;
        private RigBone _bUpperArmL, _bForearmL, _bUpperArmR, _bForearmR;
        private RigBone _bThighL, _bShinL, _bThighR, _bShinR;
        private bool _hasSkeleton;
        private bool _skeletonScanned;
        private float _skelMoveBlend;

        public bool HasSkeleton => _hasSkeleton;

        /// <summary>Re-scan the hierarchy for the humanoid skeleton (call after a model swap).</summary>
        public void RebindVisual()
        {
            RestoreSkeletonBindPose();
            _skeletonScanned = false;
            ScanSkeleton();
        }

        private static string NormalizeBoneName(string n)
        {
            if (string.IsNullOrEmpty(n)) return string.Empty;
            n = n.Trim().ToLowerInvariant();
            // Blender duplicate suffix ".001" -> "_001"
            int dot = n.LastIndexOf('.');
            if (dot > 0 && dot < n.Length - 1)
            {
                bool digits = true;
                for (int i = dot + 1; i < n.Length; i++) if (!char.IsDigit(n[i])) { digits = false; break; }
                if (digits) n = n.Substring(0, dot);
            }
            n = n.Replace('.', '_').Replace(' ', '_').Replace('-', '_');
            // Namespace prefixes such as "mixamorig:Hips" or "Armature|Hips"
            int cut = Mathf.Max(n.LastIndexOf(':'), n.LastIndexOf('|'));
            if (cut >= 0 && cut < n.Length - 1) n = n.Substring(cut + 1);
            return n;
        }

        private static bool BoneNameIs(string boneName, params string[] keys)
        {
            string n = NormalizeBoneName(boneName);
            for (int k = 0; k < keys.Length; k++)
            {
                string key = keys[k];
                if (n == key) return true;
                // Prefixes such as "Armature_Hips" / "rig_thigh_l"
                if (n.EndsWith("_" + key, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private void ScanSkeleton()
        {
            _skeletonScanned = true;
            _hasSkeleton = false;
            _bHips = _bSpine = _bChest = _bHead = null;
            _bUpperArmL = _bForearmL = _bUpperArmR = _bForearmR = null;
            _bThighL = _bShinL = _bThighR = _bShinR = null;

            // Search only under the bound visual root. CrystalStalkerEnemy instances are spawned from the
            // (now rigged) CrystalBeastBoss FBX and later get a rigged HiveReaver_Model sibling; scanning the
            // whole enemy would bind the hidden boss rig's bones first and leave the visible Hive mesh frozen.
            Transform scanRoot = _visualRoot != null ? _visualRoot : transform;
            Transform[] all = scanRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t == null || t == transform) continue;
                string nm = t.name;
                if (_bHips == null && BoneNameIs(nm, "hips", "pelvis")) _bHips = MakeRigBone(t);
                else if (_bSpine == null && BoneNameIs(nm, "spine")) _bSpine = MakeRigBone(t);
                else if (_bChest == null && BoneNameIs(nm, "chest", "spine1", "spine_01", "upperchest", "upper_chest")) _bChest = MakeRigBone(t);
                else if (_bHead == null && BoneNameIs(nm, "head")) _bHead = MakeRigBone(t);
                else if (_bUpperArmL == null && BoneNameIs(nm, "upperarm_l", "upperarm_left", "l_upperarm", "leftarm", "arm_l")) _bUpperArmL = MakeRigBone(t);
                else if (_bForearmL == null && BoneNameIs(nm, "forearm_l", "forearm_left", "l_forearm", "leftforearm")) _bForearmL = MakeRigBone(t);
                else if (_bUpperArmR == null && BoneNameIs(nm, "upperarm_r", "upperarm_right", "r_upperarm", "rightarm", "arm_r")) _bUpperArmR = MakeRigBone(t);
                else if (_bForearmR == null && BoneNameIs(nm, "forearm_r", "forearm_right", "r_forearm", "rightforearm")) _bForearmR = MakeRigBone(t);
                else if (_bThighL == null && BoneNameIs(nm, "thigh_l", "thigh_left", "l_thigh", "leftupleg", "upperleg_l", "leg_l")) _bThighL = MakeRigBone(t);
                else if (_bShinL == null && BoneNameIs(nm, "shin_l", "shin_left", "l_shin", "leftleg", "calf_l", "lowerleg_l")) _bShinL = MakeRigBone(t);
                else if (_bThighR == null && BoneNameIs(nm, "thigh_r", "thigh_right", "r_thigh", "rightupleg", "upperleg_r", "leg_r")) _bThighR = MakeRigBone(t);
                else if (_bShinR == null && BoneNameIs(nm, "shin_r", "shin_right", "r_shin", "rightleg", "calf_r", "lowerleg_r")) _bShinR = MakeRigBone(t);
            }

            // Need both legs to walk; otherwise keep the procedural whole-body fallback.
            _hasSkeleton = _bThighL != null && _bThighR != null && (_bShinL != null || _bShinR != null || _bHips != null);

            if (_hasSkeleton)
            {
                DisableImportedAnimators();
                SkinnedMeshRenderer[] skins = GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < skins.Length; i++)
                {
                    // Keep skinned bounds live while limbs swing outside the bind-pose bounds (no pop-out culling).
                    if (skins[i] != null) skins[i].updateWhenOffscreen = true;
                }
            }
        }

        private void DisableImportedAnimators()
        {
            // Unity auto-adds an Animator to rigged FBX imports; it would overwrite our LateUpdate pose.
            Animator[] animators = GetComponentsInChildren<Animator>(true);
            for (int i = 0; i < animators.Length; i++)
            {
                if (animators[i] != null) animators[i].enabled = false;
            }
            Animation[] legacy = GetComponentsInChildren<Animation>(true);
            for (int i = 0; i < legacy.Length; i++)
            {
                if (legacy[i] != null) legacy[i].enabled = false;
            }
        }

        private RigBone MakeRigBone(Transform t)
        {
            RigBone b = new RigBone
            {
                t = t,
                bindLocalPos = t.localPosition,
                bindLocalRot = t.localRotation
            };

            Vector3 right = transform.right;
            Vector3 up = transform.up;
            Vector3 fwd = transform.forward;

            b.pitchAxis = SafeAxis(t.InverseTransformDirection(right), Vector3.right);
            b.yawAxis = SafeAxis(t.InverseTransformDirection(up), Vector3.up);
            b.rollAxis = SafeAxis(t.InverseTransformDirection(fwd), Vector3.forward);

            // Sign check (right-hand rule, which Unity's AngleAxis follows): a small positive rotation of a
            // vector v around axis k moves it along Cross(k, v). For a hanging limb v = -up, k = right:
            // Cross(right, -up) = -forward, so +angle swings the foot/hand BACKWARD. Hence forward = -angle.
            float limbDot = Vector3.Dot(Vector3.Cross(right, -up), fwd);
            b.limbForwardSign = limbDot > 0f ? 1f : -1f;
            float torsoDot = Vector3.Dot(Vector3.Cross(right, up), fwd);
            b.torsoForwardSign = torsoDot >= 0f ? 1f : -1f;
            float rightDot = Vector3.Dot(Vector3.Cross(fwd, -up), right);
            b.limbRightSign = rightDot >= 0f ? 1f : -1f;
            return b;
        }

        private static Vector3 SafeAxis(Vector3 v, Vector3 fallback)
        {
            return v.sqrMagnitude > 1e-8f ? v.normalized : fallback;
        }

        /// <summary>Positive forwardAngleDeg ALWAYS swings a hanging limb (leg or arm) toward +enemy.forward.</summary>
        private static void SwingBoneForward(RigBone b, float forwardAngleDeg, float yawDeg = 0f, float rollRightDeg = 0f)
        {
            if (b == null || b.t == null) return;
            Quaternion q = Quaternion.AngleAxis(b.limbForwardSign * forwardAngleDeg, b.pitchAxis);
            if (Mathf.Abs(yawDeg) > 0.001f) q = q * Quaternion.AngleAxis(yawDeg, b.yawAxis);
            if (Mathf.Abs(rollRightDeg) > 0.001f) q = q * Quaternion.AngleAxis(b.limbRightSign * rollRightDeg, b.rollAxis);
            b.t.localRotation = b.bindLocalRot * q;
        }

        /// <summary>Positive kneeBendDeg ALWAYS bends the shin BACKWARD (-enemy.forward): a natural knee bend.</summary>
        private static void BendKneeBackward(RigBone shin, float kneeBendDeg)
        {
            if (shin == null || shin.t == null) return;
            shin.t.localRotation = shin.bindLocalRot * Quaternion.AngleAxis(-shin.limbForwardSign * Mathf.Max(0f, kneeBendDeg), shin.pitchAxis);
        }

        /// <summary>Positive elbowBendDeg bends the forearm FORWARD (natural elbow flexion).</summary>
        private static void BendElbowForward(RigBone forearm, float elbowBendDeg, float extraForwardDeg = 0f)
        {
            SwingBoneForward(forearm, Mathf.Max(0f, elbowBendDeg) + extraForwardDeg);
        }

        /// <summary>Upper-body bone: positive forwardLeanDeg tips its top toward +enemy.forward; yaw twists around up.</summary>
        private static void PoseTorso(RigBone b, float forwardLeanDeg, float yawDeg = 0f, float rollDeg = 0f)
        {
            if (b == null || b.t == null) return;
            Quaternion q = Quaternion.AngleAxis(b.torsoForwardSign * forwardLeanDeg, b.pitchAxis);
            if (Mathf.Abs(yawDeg) > 0.001f) q = q * Quaternion.AngleAxis(yawDeg, b.yawAxis);
            if (Mathf.Abs(rollDeg) > 0.001f) q = q * Quaternion.AngleAxis(rollDeg, b.rollAxis);
            b.t.localRotation = b.bindLocalRot * q;
        }

        private static void OffsetBoneWorld(RigBone b, Vector3 worldOffset)
        {
            if (b == null || b.t == null) return;
            Transform p = b.t.parent;
            Vector3 local = p != null ? p.InverseTransformVector(worldOffset) : worldOffset;
            b.t.localPosition = b.bindLocalPos + local;
        }

        private static void RestoreBone(RigBone b)
        {
            if (b == null || b.t == null) return;
            b.t.localPosition = b.bindLocalPos;
            b.t.localRotation = b.bindLocalRot;
        }

        private void RestoreSkeletonBindPose()
        {
            RestoreBone(_bHips); RestoreBone(_bSpine); RestoreBone(_bChest); RestoreBone(_bHead);
            RestoreBone(_bUpperArmL); RestoreBone(_bForearmL); RestoreBone(_bUpperArmR); RestoreBone(_bForearmR);
            RestoreBone(_bThighL); RestoreBone(_bShinL); RestoreBone(_bThighR); RestoreBone(_bShinR);
        }

        private float SkeletonHeight()
        {
            if (_visualRoot == null) return 2f;
            Renderer[] rs = _visualRoot.GetComponentsInChildren<Renderer>(true);
            bool has = false;
            Bounds b = new Bounds();
            for (int i = 0; i < rs.Length; i++)
            {
                if (rs[i] == null || rs[i] is ParticleSystemRenderer || rs[i] is LineRenderer || rs[i] is TrailRenderer) continue;
                if (!has) { b = rs[i].bounds; has = true; }
                else b.Encapsulate(rs[i].bounds);
            }
            return has && b.size.y > 0.1f ? b.size.y : 2f;
        }

        private static float Smooth01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Attack curves shared by skeletal poses. Returns the slash-spawn moment via spawnSlash.</summary>
        private void EvaluateSkeletalAttack(out float windup, out float strike, out float recover, out bool active, out bool slam)
        {
            windup = strike = recover = 0f;
            active = _meleeActive;
            slam = _archetype == EnemyAnimArchetype.HiveBoss && _bossAttackStyle == BossAttackStyle.Slam;
            if (!_meleeActive) return;
            if (_meleeElapsed < _meleeWindup)
            {
                float t = Mathf.Clamp01(_meleeElapsed / _meleeWindup);
                windup = 1f - Mathf.Pow(1f - t, 2f);
            }
            else if (_meleeElapsed < _meleeWindup + _meleeStrike)
            {
                float t = Mathf.Clamp01((_meleeElapsed - _meleeWindup) / _meleeStrike);
                windup = 1f;
                strike = 1f - Mathf.Pow(1f - t, 3f);
            }
            else
            {
                float t = Mathf.Clamp01((_meleeElapsed - _meleeWindup - _meleeStrike) / _meleeRecover);
                windup = 1f;
                strike = 1f;
                recover = Smooth01(t);
            }
        }

        /// <summary>
        /// True bipedal skeletal pose: opposite-phase thigh stride, swing-phase knee flexion, double-frequency
        /// hip bob, pelvic yaw with torso counter-twist, opposite arm swing with bent elbows, overhead
        /// attacks, upper-body hit recoil. Always written from the cached bind pose (never accumulates).
        /// </summary>
        private void ApplySkeletalPose(float dt, float moveFactor)
        {
            _skelMoveBlend = Mathf.MoveTowards(_skelMoveBlend, moveFactor, dt * 4.5f);
            float m = Smooth01(_skelMoveBlend);
            float ph = _stridePhase;
            float s = Mathf.Sin(ph);
            float c = Mathf.Cos(ph);
            bool boss = _archetype == EnemyAnimArchetype.HiveBoss;
            float height = SkeletonHeight();

            // --- Legs: left forward with +sin, right forward with -sin (clearly one in front of the other) ---
            float fwdAmp = 32f, backAmp = 26f;
            float lRaw = s, rRaw = -s;
            float thighL = (lRaw >= 0f ? lRaw * fwdAmp : lRaw * backAmp) * m;
            float thighR = (rRaw >= 0f ? rRaw * fwdAmp : rRaw * backAmp) * m;

            // Knee flexes while that leg swings forward (foot lifted, passing under the body), straightens
            // before heel strike; slight bend through stance.
            float swingL = Mathf.Max(0f, c);
            float swingR = Mathf.Max(0f, -c);
            float kneeL = (4f + 44f * swingL * swingL) * m + 3f;
            float kneeR = (4f + 44f * swingR * swingR) * m + 3f;

            // --- Arms: opposite to the same-side leg (left arm forward when right leg forward) ---
            float armL = -s * 26f * m;
            float armR = s * 26f * m;
            float elbowL = 30f + 8f * Mathf.Max(0f, -s) * m;
            float elbowR = 30f + 8f * Mathf.Max(0f, s) * m;
            float armOutL = -7f, armOutR = 7f;

            // --- Hips ---
            float bob = -Mathf.Cos(2f * ph) * height * 0.018f * m; // lowest near each foot plant
            float breath = Mathf.Sin(_idlePhase) * height * 0.003f * (1f - m);
            float hipYaw = s * 6f * m;
            float hipDrop = 0f;

            // --- Torso ---
            float lean = Mathf.Lerp(1.5f, _profile.forwardLean * 0.45f, m) + Mathf.Sin(_idlePhase) * 0.8f;
            float chestYaw = -s * 8f * m + Mathf.Sin(_idlePhase * 0.7f) * 1.5f * (1f - m);
            float headLean = -lean * 0.5f;

            // --- Attack overlay ---
            EvaluateSkeletalAttack(out float wind, out float strike, out float rec, out bool attacking, out bool slam);
            if (attacking)
            {
                float held = 1f - rec; // 1 during windup/strike, fades through recovery
                if (slam)
                {
                    // Both arms rise overhead, then slam down; torso crouches into the impact.
                    float armUp = Mathf.Lerp(Mathf.Lerp(0f, 150f, wind), 15f, strike);
                    armUp = Mathf.Lerp(armUp, armL, rec);
                    armL = armR = armUp;
                    float elb = Mathf.Lerp(Mathf.Lerp(elbowL, 20f, wind), 8f, strike);
                    elbowL = elbowR = Mathf.Lerp(elb, 30f, rec);
                    armOutL = Mathf.Lerp(-7f, -22f, held);
                    armOutR = Mathf.Lerp(7f, 22f, held);
                    lean += Mathf.Lerp(Mathf.Lerp(0f, -14f, wind), 38f, strike) * held;
                    hipDrop += 0.10f * height * strike * held;
                    kneeL += 28f * strike * held;
                    kneeR += 28f * strike * held;
                    thighL += 12f * strike * held;
                    thighR += -6f * strike * held;
                }
                else
                {
                    // Right-arm overhead cleave: wind up high overhead (+115), twist torso back, then snap
                    // down through -45 with chest follow-through.
                    float rArm = Mathf.Lerp(Mathf.Lerp(armR, 115f, wind), -45f, strike);
                    armR = Mathf.Lerp(rArm, armR, rec);
                    float rElb = Mathf.Lerp(Mathf.Lerp(elbowR, 35f, wind), 6f, strike);
                    elbowR = Mathf.Lerp(rElb, elbowR, rec);
                    float lArm = Mathf.Lerp(armL, 35f, wind * held);
                    armL = lArm;
                    float torsoYaw = Mathf.Lerp(Mathf.Lerp(chestYaw, 28f, wind), -32f, strike);
                    chestYaw = Mathf.Lerp(torsoYaw, chestYaw, rec);
                    hipYaw += Mathf.Lerp(Mathf.Lerp(0f, 10f, wind), -12f, strike) * held;
                    lean += Mathf.Lerp(Mathf.Lerp(0f, -10f, wind), 22f, strike) * held;
                    headLean += 6f * strike * held;
                    // Step into the strike
                    thighL += 14f * strike * held;
                    kneeL += 10f * strike * held;
                    hipDrop += 0.03f * height * strike * held;
                }
            }

            // --- Ranged overlay: arms forward aiming, recoil kick ---
            if (_rangedActive)
            {
                float aim = 62f;
                if (_rangedCharge <= 0.001f || _rangedElapsed >= _rangedCharge)
                {
                    float t = Mathf.Clamp01((_rangedElapsed - _rangedCharge) / Mathf.Max(0.01f, _rangedRecoilDuration));
                    aim -= 16f * _rangedRecoilStrength * (1f - t);
                    lean -= 5f * (1f - t);
                }
                armR = Mathf.Lerp(armR, aim, 0.9f);
                armL = Mathf.Lerp(armL, aim - 8f, 0.75f);
                elbowR = 14f;
                elbowL = 28f;
            }

            // --- Hit stagger: quick upper-body recoil backward ---
            if (_flinchTimer > 0f)
            {
                float p = 1f - (_flinchTimer / Mathf.Max(0.01f, _flinchDuration));
                float f = p < 0.22f ? p / 0.22f : 1f - Smooth01((p - 0.22f) / 0.78f);
                float recoil = _profile.flinchAngle * _flinchStrength * f;
                lean -= recoil * 0.7f;
                headLean -= recoil * 0.6f;
                armL -= recoil * 0.5f;
                armR -= recoil * 0.5f;
            }

            // Write pose
            SwingBoneForward(_bThighL, thighL);
            SwingBoneForward(_bThighR, thighR);
            BendKneeBackward(_bShinL, kneeL);
            BendKneeBackward(_bShinR, kneeR);

            if (_bHips != null)
            {
                PoseTorso(_bHips, 0f, hipYaw);
                OffsetBoneWorld(_bHips, transform.up * (bob + breath - hipDrop));
            }
            PoseTorso(_bSpine, lean * (_bChest != null ? 0.45f : 1f), chestYaw * (_bChest != null ? 0.4f : 1f));
            PoseTorso(_bChest, lean * 0.55f, chestYaw * 0.6f);
            PoseTorso(_bHead, headLean, -chestYaw * 0.35f);

            SwingBoneForward(_bUpperArmL, armL, 0f, armOutL);
            SwingBoneForward(_bUpperArmR, armR, 0f, armOutR);
            BendElbowForward(_bForearmL, elbowL);
            BendElbowForward(_bForearmR, elbowR);
        }

        /// <summary>
        /// Articulated death collapse at progress p (0..1): stagger, knees buckle and hips drop, torso
        /// pitches down onto the ground, arms splay out. Holds the collapsed pose afterwards.
        /// </summary>
        private void ApplySkeletalDeathPose(float p, float side)
        {
            float height = SkeletonHeight();
            float stagger = Mathf.Sin(Mathf.Clamp01(p / 0.18f) * Mathf.PI * 0.5f) * (1f - Smooth01((p - 0.18f) / 0.2f));
            float buckle = Smooth01((p - 0.12f) / 0.40f);
            float fall = Smooth01((p - 0.42f) / 0.50f);
            fall *= fall * 0.35f + 0.65f;

            float knee = 6f + 118f * buckle;
            float thighFwd = 8f * stagger + 62f * buckle - 18f * fall;
            BendKneeBackward(_bShinL, knee);
            BendKneeBackward(_bShinR, knee * 0.92f);
            SwingBoneForward(_bThighL, thighFwd);
            SwingBoneForward(_bThighR, thighFwd * 0.85f + 6f * buckle);

            if (_bHips != null)
            {
                PoseTorso(_bHips, 10f * buckle + 20f * fall, side * 8f * fall);
                OffsetBoneWorld(_bHips, -transform.up * (height * (0.30f * buckle + 0.12f * fall)) + transform.forward * (height * 0.05f * fall));
            }

            float torsoPitch = -16f * stagger + 28f * buckle + 62f * fall;
            PoseTorso(_bSpine, torsoPitch * 0.5f, side * 6f * fall, side * 8f * fall);
            PoseTorso(_bChest, torsoPitch * 0.5f, side * 8f * fall, side * 6f * fall);
            PoseTorso(_bHead, -10f * stagger + 18f * fall, side * 10f * fall);

            // Arms splay outward and forward as the body hits the ground
            SwingBoneForward(_bUpperArmL, -20f * stagger + 25f * buckle + 30f * fall, 0f, -8f - 62f * Mathf.Max(buckle * 0.5f, fall));
            SwingBoneForward(_bUpperArmR, -20f * stagger + 20f * buckle + 38f * fall, 0f, 8f + 66f * Mathf.Max(buckle * 0.5f, fall));
            BendElbowForward(_bForearmL, 30f - 18f * fall);
            BendElbowForward(_bForearmR, 30f - 20f * fall);
        }

        private void LateUpdate()
        {
            if (_isDying) return;

            if (!_hasEmissiveOverride && _emissionRepairUntil > 0f)
            {
                if (Time.unscaledTime <= _emissionRepairUntil) RestoreBaselineEmission();
                else
                {
                    _emissionRepairUntil = -1f;
                    _emissionBaselines.Clear();
                }
            }

            // Detect HighDetailVisualUpgrade swapping CrystalStalkerEnemy to HiveReaver_Model
            if (_watchHiveReaverSwap)
            {
                Transform hiveModel = transform.Find("HiveReaver_Model");
                if (hiveModel != null && _visualRoot != hiveModel)
                {
                    BindVisualRoot(hiveModel);
                }
            }

            if (_visualRoot == null || !_baseCaptured) return;
            if (!GameMenuManager.IsGameplayActive) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0.00001f) return;

            // 1) Measure smoothed horizontal speed
            Vector3 currPos = transform.position;
            if (!_hasPrevPos)
            {
                _prevWorldPos = currPos;
                _hasPrevPos = true;
            }
            Vector3 delta = currPos - _prevWorldPos;
            _prevWorldPos = currPos;
            delta.y = 0f;
            float instantSpeed = delta.magnitude / dt;
            _smoothedSpeed = Mathf.Lerp(_smoothedSpeed, instantSpeed, 1f - Mathf.Exp(-10f * dt));

            float moveFactor = Mathf.Clamp01(_smoothedSpeed / Mathf.Max(0.5f, _profile.refSpeed));

            // 2) Advance idle & stride phases
            _idlePhase += dt * _profile.idleBreathSpeed;
            _stridePhase += dt * _profile.strideCadence * (0.45f + 0.75f * moveFactor);

            // 3) Idle breathing + sway + subtle hover
            float idleWeight = 1f - moveFactor * 0.65f;
            float breathSin = Mathf.Sin(_idlePhase);
            float breathScaleY = 1f + breathSin * _profile.idleBreathAmp * idleWeight;
            float breathScaleXZ = 1f - breathSin * (_profile.idleBreathAmp * 0.5f) * idleWeight;

            float idleYaw = Mathf.Sin(_idlePhase * 0.7f) * _profile.idleSwayYaw * idleWeight;
            float idleRoll = Mathf.Cos(_idlePhase * 0.5f) * (_profile.idleSwayYaw * 0.45f) * idleWeight;
            float idleHoverY = Mathf.Sin(_idlePhase * 1.35f) * _profile.idleHoverAmp * idleWeight;

            // 4) Expressive bipedal stride cycle
            float absSinStride = Mathf.Abs(Mathf.Sin(_stridePhase));
            float sinStride = Mathf.Sin(_stridePhase);
            float cosStride = Mathf.Cos(_stridePhase);

            float strideY = absSinStride * _profile.strideBounce * moveFactor;
            float strideRoll = sinStride * _profile.rollAngle * moveFactor;
            float strideYaw = cosStride * _profile.yawTwist * moveFactor;
            float stridePitch = _profile.forwardLean * moveFactor + (absSinStride - 0.5f) * 3.5f * moveFactor;

            // Subtle foot-plant squash & mid-stride stretch
            float plantFactor = (1f - absSinStride) * moveFactor;
            float strideScaleY = 1f - plantFactor * 0.035f + absSinStride * moveFactor * 0.025f;
            float strideScaleXZ = 1f + plantFactor * 0.025f - absSinStride * moveFactor * 0.015f;

            Vector3 posOffset = new Vector3(0f, idleHoverY + strideY, 0f);
            float pitch = stridePitch;
            float yaw = idleYaw + strideYaw;
            float roll = idleRoll + strideRoll;
            Vector3 scaleMult = new Vector3(
                breathScaleXZ * strideScaleXZ,
                breathScaleY * strideScaleY,
                breathScaleXZ * strideScaleXZ);

            float emissivePulse = 0f;

            // 4b) Boss heavy footstep: dust burst + thud each time an armored foot plants
            if (_archetype == EnemyAnimArchetype.HiveBoss)
            {
                int stepIndex = Mathf.FloorToInt(_stridePhase / Mathf.PI);
                if (!_hasFootStepIndex)
                {
                    _hasFootStepIndex = true;
                    _lastFootStepIndex = stepIndex;
                }
                else if (stepIndex != _lastFootStepIndex)
                {
                    _lastFootStepIndex = stepIndex;
                    if (moveFactor > 0.25f && !_meleeActive)
                    {
                        float side = (stepIndex & 1) == 0 ? 0.85f : -0.85f;
                        Vector3 foot = transform.position + transform.right * side + transform.forward * 0.55f + Vector3.up * 0.12f;
                        SpawnGroundImpactDustAndSparks(foot, false);
                    }
                }

                // Weight shift: the body drops slightly as each foot lands (stomp), rises mid-swing
                strideY = (absSinStride * absSinStride) * _profile.strideBounce * moveFactor;
                posOffset.y = idleHoverY + strideY;
                // Lateral weight shift toward the planted foot
                posOffset.x = cosStride * 0.16f * moveFactor;
            }

            // 5) Melee attack animation (Wind-up -> Explosive Strike Lunge + 3D Slash Arc -> Recovery)
            if (_meleeActive && _archetype == EnemyAnimArchetype.HiveBoss)
            {
                ApplyBossAttackPose(dt, ref pitch, ref yaw, ref roll, ref posOffset, ref scaleMult, ref emissivePulse);
            }
            else if (_meleeActive)
            {
                _meleeElapsed += dt;
                float totalMelee = _meleeWindup + _meleeStrike + _meleeRecover;
                if (_meleeElapsed >= totalMelee)
                {
                    _meleeActive = false;
                }
                else if (_meleeElapsed < _meleeWindup)
                {
                    float t = Mathf.Clamp01(_meleeElapsed / _meleeWindup);
                    float ease = 1f - Mathf.Pow(1f - t, 2f);
                    pitch += Mathf.Lerp(0f, _profile.meleeWindupPitch, ease);
                    yaw += Mathf.Lerp(0f, -32f, ease);
                    roll += Mathf.Lerp(0f, -10f, ease);
                    posOffset.y += ease * 0.16f;
                    posOffset.z -= ease * 0.18f;
                    scaleMult.y *= Mathf.Lerp(1f, 1.06f, ease);
                    scaleMult.x *= Mathf.Lerp(1f, 0.95f, ease);
                    // Warning emissive pulse so player clearly reads & dodges the strike
                    emissivePulse = Mathf.Max(emissivePulse, (0.65f + 0.55f * Mathf.Sin(t * Mathf.PI * 3f)) * 1.45f);
                }
                else if (_meleeElapsed < _meleeWindup + _meleeStrike)
                {
                    if (!_meleeSlashSpawned)
                    {
                        _meleeSlashSpawned = true;
                        SpawnMeleeSlashArcVFX();
                    }
                    float t = Mathf.Clamp01((_meleeElapsed - _meleeWindup) / _meleeStrike);
                    float snap = 1f - Mathf.Pow(1f - t, 3f);
                    pitch += Mathf.Lerp(_profile.meleeWindupPitch, _profile.meleeStrikePitch, snap);
                    yaw += Mathf.Lerp(-32f, 44f, snap);
                    roll += Mathf.Lerp(-10f, 14f, snap);
                    posOffset.y += Mathf.Lerp(0.16f, -0.05f, snap);
                    posOffset.z += Mathf.Lerp(-0.18f, 0.48f, snap);
                    scaleMult.z *= Mathf.Lerp(1f, 1.14f, Mathf.Sin(t * Mathf.PI));
                    emissivePulse = Mathf.Max(emissivePulse, (1f - t) * 1.8f);
                }
                else
                {
                    float t = Mathf.Clamp01((_meleeElapsed - _meleeWindup - _meleeStrike) / _meleeRecover);
                    float ease = Mathf.SmoothStep(1f, 0f, t);
                    pitch += _profile.meleeStrikePitch * ease;
                    yaw += 44f * ease;
                    roll += 14f * ease;
                    posOffset.y += -0.05f * ease;
                    posOffset.z += 0.48f * ease;
                }
            }

            // 6) Ranged attack animation (Aim/Charge Brace -> Crisp Recoil Kickback)
            if (_rangedActive)
            {
                _rangedElapsed += dt;
                float totalRanged = _rangedCharge + _rangedRecoilDuration;
                if (_rangedElapsed >= totalRanged)
                {
                    _rangedActive = false;
                }
                else if (_rangedCharge > 0.001f && _rangedElapsed < _rangedCharge)
                {
                    float t = Mathf.Clamp01(_rangedElapsed / _rangedCharge);
                    float brace = Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, t * 2.2f));
                    posOffset.y -= 0.06f * brace;
                    posOffset.z -= 0.05f * brace;
                    pitch -= 4.5f * brace;
                    yaw -= 8f * brace;
                    scaleMult.y *= 1f - 0.04f * brace;
                    scaleMult.x *= 1f + 0.03f * brace;
                    // Quick weapon-charge glow ramp
                    emissivePulse = Mathf.Max(emissivePulse, Mathf.Pow(t, 1.5f) * 1.35f);
                }
                else
                {
                    float t = Mathf.Clamp01((_rangedElapsed - _rangedCharge) / _rangedRecoilDuration);
                    float kick = t < 0.18f
                        ? (t / 0.18f)
                        : Mathf.Pow(1f - ((t - 0.18f) / 0.82f), 2f);
                    kick *= _rangedRecoilStrength;

                    posOffset.z -= _profile.rangedRecoilDist * kick;
                    posOffset.y += 0.03f * kick;
                    pitch += _profile.rangedRecoilPitch * kick;
                    yaw += 11f * kick;
                    roll -= 5f * kick;
                    emissivePulse = Mathf.Max(emissivePulse, (1f - t) * 0.9f);
                }
            }

            // 7) Additive Hit-Stagger Flinch
            Quaternion flinchRot = Quaternion.identity;
            if (_flinchTimer > 0f)
            {
                _flinchTimer = Mathf.Max(0f, _flinchTimer - dt);
                float p = 1f - (_flinchTimer / Mathf.Max(0.01f, _flinchDuration));
                float f = p < 0.22f
                    ? (p / 0.22f)
                    : 1f - Mathf.SmoothStep(0f, 1f, (p - 0.22f) / 0.78f);
                float rebound = Mathf.Sin(p * Mathf.PI * 2f) * (1f - p) * 0.28f;
                float angle = -_profile.flinchAngle * _flinchStrength * (f - rebound * 0.45f);
                flinchRot = Quaternion.AngleAxis(angle, _flinchAxis);
                posOffset += _flinchLocalPush * (0.12f * _flinchStrength * f);
                scaleMult.y *= 1f - 0.07f * f;
                scaleMult.x *= 1f + 0.06f * f;
            }

            if (!_skeletonScanned) ScanSkeleton();

            if (_hasSkeleton)
            {
                // Skeletal biped: the root only carries small attack lunges / ranged recoil translation.
                // No whole-body roll/yaw/pitch rocking (that was the waddle) and no squash scaling.
                Vector3 rootOffset = Vector3.zero;
                if (_meleeActive || _rangedActive)
                {
                    rootOffset.z = Mathf.Clamp(posOffset.z, -0.35f, 0.6f) * 0.5f;
                }
                _visualRoot.localPosition = _baseLocalPos + rootOffset;
                _visualRoot.localRotation = _baseLocalRot;
                _visualRoot.localScale = _baseLocalScale;

                ApplySkeletalPose(dt, moveFactor);

                if (emissivePulse > 0.02f)
                {
                    Color skelGlow = _factionAccent;
                    if (_archetype == EnemyAnimArchetype.HiveBoss && _meleeActive)
                    {
                        skelGlow = Color.Lerp(new Color(1.0f, 0.12f, 0.10f), _factionAccent, 0.35f);
                    }
                    ApplyEmissiveOverride(skelGlow * emissivePulse);
                }
                else if (_hasEmissiveOverride)
                {
                    ClearEmissiveOverride();
                }
                return;
            }

            // Apply cleanly from immutable base pose (NEVER accumulates drift)
            _visualRoot.localPosition = _baseLocalPos + posOffset;
            _visualRoot.localRotation = _baseLocalRot * Quaternion.Euler(pitch, yaw, roll) * flinchRot;
            _visualRoot.localScale = new Vector3(
                _baseLocalScale.x * scaleMult.x,
                _baseLocalScale.y * scaleMult.y,
                _baseLocalScale.z * scaleMult.z);

            if (emissivePulse > 0.02f)
            {
                Color glow = _factionAccent;
                if (_archetype == EnemyAnimArchetype.HiveBoss && _meleeActive)
                {
                    glow = Color.Lerp(new Color(1.0f, 0.12f, 0.10f), _factionAccent, 0.35f);
                }
                ApplyEmissiveOverride(glow * emissivePulse);
            }
            else if (_hasEmissiveOverride)
            {
                ClearEmissiveOverride();
            }
        }

        private void ApplyBossAttackPose(float dt, ref float pitch, ref float yaw, ref float roll, ref Vector3 posOffset, ref Vector3 scaleMult, ref float emissivePulse)
        {
            _meleeElapsed += dt;
            float total = _meleeWindup + _meleeStrike + _meleeRecover;
            bool slam = _bossAttackStyle == BossAttackStyle.Slam;
            if (_meleeElapsed >= total)
            {
                _meleeActive = false;
                return;
            }

            if (_meleeElapsed < _meleeWindup)
            {
                // Phase 1: big rearing wind-up — tilt back, rise up, twist the weapon shoulder back, glow
                float t = Mathf.Clamp01(_meleeElapsed / _meleeWindup);
                float ease = 1f - Mathf.Pow(1f - t, 3f);
                float tremble = Mathf.Sin(t * Mathf.PI * 9f) * 2.2f * t;
                if (slam)
                {
                    pitch += -46f * ease + tremble;
                    posOffset.y += 0.95f * ease;
                    posOffset.z -= 0.35f * ease;
                    roll += 4f * ease;
                    scaleMult.y *= 1f + 0.10f * ease;
                    scaleMult.x *= 1f + 0.06f * ease;
                }
                else
                {
                    pitch += -38f * ease + tremble;
                    yaw += -46f * ease;
                    roll += -18f * ease;
                    posOffset.y += 0.62f * ease;
                    posOffset.z -= 0.55f * ease;
                    scaleMult.y *= 1f + 0.07f * ease;
                }
                emissivePulse = Mathf.Max(emissivePulse, (0.9f + 0.8f * Mathf.Sin(t * Mathf.PI * 4f)) * (0.6f + 0.9f * t) * 1.6f);
            }
            else if (_meleeElapsed < _meleeWindup + _meleeStrike)
            {
                // Phase 2: violent strike
                float t = Mathf.Clamp01((_meleeElapsed - _meleeWindup) / _meleeStrike);
                float snap = 1f - Mathf.Pow(1f - t, 4f);
                if (slam)
                {
                    if (!_bossImpactSpawned && t >= 0.55f)
                    {
                        _bossImpactSpawned = true;
                        Vector3 impact = transform.position + transform.forward * 2.4f;
                        AstralVFX.SpawnBossSlamShockwave(impact, 6.2f);
                        SpawnGroundImpactDustAndSparks(impact + Vector3.up * 0.1f, true);
                        SpawnMeleeSlashArcVFX();
                        HitFeelSystem.TriggerCameraShake(0.30f, 0.28f);
                    }
                    pitch += Mathf.Lerp(-46f, 58f, snap);
                    posOffset.y += Mathf.Lerp(0.95f, -0.55f, snap);
                    posOffset.z += Mathf.Lerp(-0.35f, 0.95f, snap);
                    scaleMult.y *= Mathf.Lerp(1.10f, 0.86f, snap);
                    scaleMult.x *= Mathf.Lerp(1.06f, 1.12f, snap);
                    scaleMult.z *= Mathf.Lerp(1f, 1.10f, snap);
                }
                else
                {
                    if (!_meleeSlashSpawned)
                    {
                        _meleeSlashSpawned = true;
                        SpawnMeleeSlashArcVFX();
                    }
                    pitch += Mathf.Lerp(-38f, 52f, snap);
                    yaw += Mathf.Lerp(-46f, 58f, snap);
                    roll += Mathf.Lerp(-18f, 24f, snap);
                    posOffset.y += Mathf.Lerp(0.62f, -0.22f, snap);
                    posOffset.z += Mathf.Lerp(-0.55f, 1.25f, snap);
                    scaleMult.z *= Mathf.Lerp(1f, 1.16f, Mathf.Sin(t * Mathf.PI));
                }
                emissivePulse = Mathf.Max(emissivePulse, (1f - t * 0.6f) * 2.2f);
            }
            else
            {
                // Phase 3: brief recovery settle (small overshoot back to stance)
                float t = Mathf.Clamp01((_meleeElapsed - _meleeWindup - _meleeStrike) / _meleeRecover);
                float ease = Mathf.SmoothStep(1f, 0f, t);
                float settle = Mathf.Sin(t * Mathf.PI) * 0.12f;
                if (slam)
                {
                    pitch += 58f * ease;
                    posOffset.y += -0.55f * ease - settle;
                    posOffset.z += 0.95f * ease;
                }
                else
                {
                    pitch += 52f * ease;
                    yaw += 58f * ease;
                    roll += 24f * ease;
                    posOffset.y += -0.22f * ease - settle;
                    posOffset.z += 1.25f * ease;
                }
                emissivePulse = Mathf.Max(emissivePulse, ease * 0.5f);
            }
        }

        private IEnumerator DeathSequenceRoutine(Vector3 killerPos, float duration, Action onComplete)
        {
            // Ensure visual root is bound if available
            if (_watchHiveReaverSwap)
            {
                Transform swappedHive = transform.Find("HiveReaver_Model");
                if (swappedHive != null && _visualRoot != swappedHive) BindVisualRoot(swappedHive);
            }

            if (_visualRoot == null)
            {
                Transform candidate = transform.Find("HiveReaver_Model")
                    ?? transform.Find("VisualRoot")
                    ?? transform.Find("Boss_Body");
                if (candidate == null && transform.childCount > 0) candidate = transform.GetChild(0);
                if (candidate != null) BindVisualRoot(candidate);
            }

            bool isBoss = (_archetype == EnemyAnimArchetype.HiveBoss);
            if (!_skeletonScanned) ScanSkeleton();

            // Compute fall direction away from killer in local space
            Vector3 awayWorld = transform.position - killerPos;
            awayWorld.y = 0f;
            if (awayWorld.sqrMagnitude < 0.001f) awayWorld = -transform.forward;
            awayWorld.Normalize();

            Vector3 awayLocal = transform.InverseTransformDirection(awayWorld);
            awayLocal.y = 0f;
            if (awayLocal.sqrMagnitude < 0.001f) awayLocal = Vector3.back;
            awayLocal.Normalize();

            // Axis around which the body topples away from the killing blow
            Vector3 fallAxis = Vector3.Cross(Vector3.up, awayLocal);
            if (fallAxis.sqrMagnitude < 0.001f) fallAxis = Vector3.right;
            fallAxis.Normalize();

            // Check if hovering above floor (e.g. ArcSwarmDrone / FallenMarauder) so it drops onto the ground
            float groundDropDist = 0f;
            if (Physics.Raycast(transform.position + Vector3.up * 0.4f, Vector3.down, out RaycastHit groundHit, 9f, ~0, QueryTriggerInteraction.Ignore))
            {
                float d = (transform.position.y - groundHit.point.y);
                if (d > 0.18f) groundDropDist = d;
            }

            float phase1Dur = isBoss ? duration * 0.55f : duration * 0.41f; // ~0.55s for 1.35s, ~1.2s for 2.2s boss
            float phase2Dur = duration - phase1Dur;
            float targetFallAngle = isBoss ? 86f : UnityEngine.Random.Range(83f, 89f);
            float randomTwist = UnityEngine.Random.Range(-14f, 14f);

            if (isBoss)
            {
                yield return BossDeathCollapseRoutine(phase1Dur, awayLocal, awayWorld, groundDropDist);
            }

            // Phase 1: Death stagger & dramatic collapse onto the ground
            float t1 = 0f;
            while (!isBoss && t1 < phase1Dur)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                t1 += dt;
                float p = Mathf.Clamp01(t1 / phase1Dur);

                float fallAngle;
                float dropFrac;
                float slideBack;

                if (p < 0.20f)
                {
                    // Initial lethal stagger jerk backward
                    float sp = p / 0.20f;
                    float jerk = Mathf.Sin(sp * Mathf.PI * 0.5f);
                    fallAngle = jerk * 16f;
                    dropFrac = 0f;
                    slideBack = jerk * 0.22f;
                }
                else
                {
                    // Gravity-accelerated topple onto the ground with tiny settle bounce
                    float fp = (p - 0.20f) / 0.80f;
                    float accel = fp * fp;
                    float settle = fp > 0.82f ? Mathf.Sin(((fp - 0.82f) / 0.18f) * Mathf.PI) * -4.5f : 0f;
                    fallAngle = Mathf.Lerp(16f, targetFallAngle, accel) + settle;
                    dropFrac = accel;
                    slideBack = Mathf.Lerp(0.22f, isBoss ? 0.65f : 0.42f, fp);
                }

                if (_hasSkeleton)
                {
                    ApplySkeletalDeathPose(p, randomTwist >= 0f ? 1f : -1f);
                    if (_visualRoot != null && _baseCaptured)
                    {
                        // Articulated collapse carries the motion; the root only settles onto the floor
                        // (and drops if the enemy was hovering) with a small tip so it reads as fallen.
                        float tip = Smooth01((p - 0.45f) / 0.55f) * 22f;
                        _visualRoot.localPosition = _baseLocalPos + awayLocal * (slideBack * 0.4f)
                            + new Vector3(0f, -groundDropDist * dropFrac, 0f);
                        _visualRoot.localRotation = _baseLocalRot * Quaternion.AngleAxis(tip, fallAxis);
                        _visualRoot.localScale = _baseLocalScale;
                    }
                }
                else if (_visualRoot != null && _baseCaptured)
                {
                    // Pivot cleanly around feet with gentle lift so fallen torso rests on the ground
                    float restLift = Mathf.Sin(Mathf.Clamp01(fallAngle / 90f) * Mathf.PI * 0.5f) * _profile.deathRestLift;
                    Vector3 fallPos = _baseLocalPos
                        + awayLocal * slideBack
                        + new Vector3(0f, restLift - groundDropDist * dropFrac, 0f);

                    Quaternion toppleRot = Quaternion.AngleAxis(fallAngle, fallAxis)
                        * Quaternion.Euler(0f, randomTwist * p, 0f);

                    _visualRoot.localPosition = fallPos;
                    _visualRoot.localRotation = _baseLocalRot * toppleRot;
                    _visualRoot.localScale = _baseLocalScale;
                }

                // Brief initial hit glow
                ApplyEmissiveOverride(_factionAccent * (0.85f * (1f - p * 0.5f)));
                yield return null;
            }

            // Ground Impact VFX!
            Vector3 impactCenter = transform.position
                + awayWorld * (isBoss ? 1.35f : 0.75f)
                + Vector3.up * (0.25f - groundDropDist);

            SpawnGroundImpactDustAndSparks(impactCenter, isBoss);

            if (isBoss)
            {
                AstralVFX.SpawnBossSlamShockwave(impactCenter, 8.5f);
                AstralVFX.SpawnPartBreakExplosion(impactCenter + Vector3.up * 0.6f, _factionAccent);
                AstralVFX.SpawnPartBreakExplosion(impactCenter + Vector3.up * 1.1f, new Color(1.0f, 0.84f, 0.28f));
                HitFeelSystem.TriggerCameraShake(0.38f, 0.34f);
            }
            else
            {
                AstralVFX.SpawnImpactSparks(impactCenter + Vector3.up * 0.15f, Vector3.up, true, false);
            }

            // Spawn rising elemental ember/ash motes off the fallen corpse
            SpawnRisingEmberAsh(impactCenter, isBoss ? 30 : 12, phase2Dur * 1.15f);
            if (isBoss)
            {
                // Dark soulfire dissolve burst
                SpawnRisingEmberAsh(impactCenter + Vector3.up * 0.8f, 18, phase2Dur);
                AstralVFX.SpawnPartBreakExplosion(impactCenter + Vector3.up * 1.4f, new Color(0.55f, 0.08f, 0.12f));
            }

            // Phase 2: Elemental Dissolve & Ash Fade
            Vector3 fallenPos = (_visualRoot != null) ? _visualRoot.localPosition : _baseLocalPos;
            Quaternion fallenRot = (_visualRoot != null) ? _visualRoot.localRotation : _baseLocalRot;

            float t2 = 0f;
            while (t2 < phase2Dur)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                t2 += dt;
                float p = Mathf.Clamp01(t2 / phase2Dur);

                // Flare bright faction-colored glow along the fallen body, peaking mid-dissolve
                float glowCurve = Mathf.Sin(p * Mathf.PI);
                float glowIntensity = isBoss ? (1.2f + glowCurve * 3.8f) : (0.9f + glowCurve * 2.8f);
                ApplyEmissiveOverride(_factionAccent * glowIntensity);

                if (_visualRoot != null && _baseCaptured)
                {
                    // Hold fallen pose briefly while glowing, then dissolve/shrink into ash smoothly
                    float shrinkT = Mathf.Clamp01((p - (isBoss ? 0.22f : 0.30f)) / (isBoss ? 0.78f : 0.70f));
                    float smoothShrink = shrinkT * shrinkT * (3f - 2f * shrinkT);
                    float xzScale = Mathf.Lerp(1f, 0.02f, smoothShrink);
                    float yScale = Mathf.Lerp(1f, 0.005f, Mathf.Pow(shrinkT, 0.75f));

                    _visualRoot.localPosition = fallenPos + new Vector3(0f, -(isBoss ? 0.55f : 0.08f) * smoothShrink, 0f);
                    _visualRoot.localRotation = fallenRot;
                    _visualRoot.localScale = new Vector3(
                        _baseLocalScale.x * xzScale,
                        _baseLocalScale.y * yScale,
                        _baseLocalScale.z * xzScale);
                }

                yield return null;
            }

            ClearEmissiveOverride();
            _deathRoutine = null;

            if (onComplete != null)
            {
                onComplete.Invoke();
            }
            else
            {
                Destroy(gameObject);
            }
        }

        /// <summary>
        /// Boss death collapse: stagger back, buckle and drop to its knees, then tip heavily
        /// forward-sideways onto the ground with a dust/soulfire impact.
        /// </summary>
        private IEnumerator BossDeathCollapseRoutine(float duration, Vector3 awayLocal, Vector3 awayWorld, float groundDropDist)
        {
            float sideSign = UnityEngine.Random.value < 0.5f ? -1f : 1f;
            float t = 0f;
            while (t < duration)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                t += dt;
                float p = Mathf.Clamp01(t / duration);

                float pitch = 0f;     // + tips forward
                float roll = 0f;
                float drop = 0f;      // negative lowers body
                float back = 0f;
                float glow;

                if (p < 0.22f)
                {
                    // Lethal stagger backward, reeling
                    float sp = p / 0.22f;
                    float e = Mathf.Sin(sp * Mathf.PI * 0.5f);
                    pitch = -24f * e;
                    back = 0.55f * e;
                    roll = sideSign * 6f * e;
                    glow = 1.6f;
                }
                else if (p < 0.55f)
                {
                    // Buckle and drop heavily onto its knees
                    float kp = (p - 0.22f) / 0.33f;
                    float e = kp * kp * (3f - 2f * kp);
                    float bounce = kp > 0.8f ? Mathf.Sin(((kp - 0.8f) / 0.2f) * Mathf.PI) * 0.08f : 0f;
                    pitch = Mathf.Lerp(-24f, 14f, e);
                    back = Mathf.Lerp(0.55f, 0.15f, e);
                    drop = -1.05f * e + bounce;
                    roll = sideSign * Mathf.Lerp(6f, 10f, e);
                    glow = 1.2f;
                }
                else
                {
                    // Tip heavily forward-sideways onto the ground, accelerating, with a settle
                    float fp = (p - 0.55f) / 0.45f;
                    float accel = fp * fp;
                    float settle = fp > 0.82f ? Mathf.Sin(((fp - 0.82f) / 0.18f) * Mathf.PI) * -5f : 0f;
                    pitch = Mathf.Lerp(14f, 62f, accel) + settle * 0.5f;
                    roll = sideSign * (Mathf.Lerp(10f, 58f, accel) + settle);
                    drop = Mathf.Lerp(-1.05f, -1.25f, accel);
                    back = Mathf.Lerp(0.15f, -0.35f, fp);
                    glow = 1.0f + fp * 0.6f;
                }

                if (_hasSkeleton)
                {
                    ApplySkeletalDeathPose(p, sideSign);
                    if (_visualRoot != null && _baseCaptured)
                    {
                        float tip = Smooth01((p - 0.55f) / 0.45f) * 18f;
                        _visualRoot.localPosition = _baseLocalPos + awayLocal * back * 0.4f
                            + new Vector3(0f, -groundDropDist * Mathf.Clamp01((p - 0.55f) / 0.45f), 0f);
                        _visualRoot.localRotation = _baseLocalRot * Quaternion.Euler(tip, 0f, sideSign * tip * 0.5f);
                        _visualRoot.localScale = _baseLocalScale;
                    }
                }
                else if (_visualRoot != null && _baseCaptured)
                {
                    _visualRoot.localPosition = _baseLocalPos + awayLocal * back + new Vector3(0f, drop - groundDropDist * Mathf.Clamp01((p - 0.55f) / 0.45f), 0f);
                    _visualRoot.localRotation = _baseLocalRot * Quaternion.Euler(pitch, sideSign * 12f * p, roll);
                    _visualRoot.localScale = _baseLocalScale;
                }

                Color soulfire = Color.Lerp(new Color(0.9f, 0.10f, 0.12f), _factionAccent, 0.45f);
                ApplyEmissiveOverride(soulfire * glow);

                if (p >= 0.55f && !_bossDeathKneeDust && p < 0.62f)
                {
                    _bossDeathKneeDust = true;
                    SpawnGroundImpactDustAndSparks(transform.position + Vector3.up * 0.1f, true);
                }
                yield return null;
            }
            _bossDeathKneeDust = false;
        }

        private bool _bossDeathKneeDust;

        private void ApplyEmissiveOverride(Color emission)
        {
            if (_renderers == null || _renderers.Length == 0) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            _hasEmissiveOverride = true;
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer r = _renderers[i];
                if (r == null || !r.enabled) continue;
                r.GetPropertyBlock(_mpb);
                // Remember the emission this renderer had before our first override so clearing can restore
                // exactly that value instead of wiping the whole block (which would also erase a hit flash).
                if (!_emissionBaselines.ContainsKey(r))
                {
                    _emissionBaselines[r] = _mpb.HasColor(EmissionColorId)
                        ? _mpb.GetColor(EmissionColorId)
                        : GetMaterialEmission(r);
                }
                _mpb.SetColor(EmissionColorId, emission);
                r.SetPropertyBlock(_mpb);
            }
        }

        private void ClearEmissiveOverride()
        {
            if (!_hasEmissiveOverride) return;
            _hasEmissiveOverride = false;
            RestoreBaselineEmission();
            // HitFlashOverlay snapshots the property block when a hit lands. If a hit landed while our
            // telegraph/death glow was active, the flash restores that glowing snapshot when it ends
            // (~0.1s later). Keep re-asserting the baseline briefly so enemies never stay stuck glowing.
            _emissionRepairUntil = Time.unscaledTime + 0.4f;
        }

        private void RestoreBaselineEmission()
        {
            if (_emissionBaselines.Count == 0) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            foreach (KeyValuePair<Renderer, Color> kv in _emissionBaselines)
            {
                Renderer r = kv.Key;
                if (r == null || !r.HasPropertyBlock()) continue;
                r.GetPropertyBlock(_mpb);
                if (!_mpb.HasColor(EmissionColorId)) continue;
                Color cur = _mpb.GetColor(EmissionColorId);
                Color baseEm = kv.Value;
                if (Mathf.Abs(cur.r - baseEm.r) < 0.0005f && Mathf.Abs(cur.g - baseEm.g) < 0.0005f && Mathf.Abs(cur.b - baseEm.b) < 0.0005f) continue;
                _mpb.SetColor(EmissionColorId, baseEm);
                r.SetPropertyBlock(_mpb);
            }
        }

        private static Color GetMaterialEmission(Renderer r)
        {
            Material m = r.sharedMaterial;
            if (m != null && m.HasProperty(EmissionColorId)) return m.GetColor(EmissionColorId);
            return Color.black;
        }

        private void SpawnMeleeSlashArcVFX()
        {
            GameObject arcRoot = new GameObject("EnemyMeleeSlashArc");
            float height = _archetype == EnemyAnimArchetype.HiveBoss ? 1.85f : 1.15f;
            float fwdOffset = _archetype == EnemyAnimArchetype.HiveBoss ? 1.55f : 0.95f;
            arcRoot.transform.position = transform.position + transform.forward * fwdOffset + Vector3.up * height;
            arcRoot.transform.rotation = transform.rotation * Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(-22f, 22f));

            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard");
            Material mat = new Material(sh);
            Color bright = Color.Lerp(_factionAccent, Color.white, 0.35f);
            mat.color = bright;
            if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, bright);
            if (mat.HasProperty(ColorId)) mat.SetColor(ColorId, bright);

            int segs = 7;
            float radius = _profile.meleeSlashRadius;
            for (int i = 0; i < segs; i++)
            {
                float u = (float)i / (segs - 1);
                float ang = Mathf.Lerp(-68f, 68f, u) * Mathf.Deg2Rad;
                float taper = Mathf.Sin(u * Mathf.PI);

                GameObject blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
                blade.name = "SlashSeg";
                Collider c = blade.GetComponent<Collider>();
                if (c != null) Destroy(c);
                blade.transform.SetParent(arcRoot.transform, false);
                blade.transform.localPosition = new Vector3(Mathf.Sin(ang) * radius, 0f, Mathf.Cos(ang) * radius * 0.65f);
                blade.transform.localRotation = Quaternion.Euler(0f, ang * Mathf.Rad2Deg, 0f);
                blade.transform.localScale = new Vector3(
                    radius * 0.42f,
                    Mathf.Lerp(0.03f, 0.085f, taper),
                    Mathf.Lerp(0.05f, 0.22f, taper));

                Renderer r = blade.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = mat;
            }

            SlashArcFade fade = arcRoot.AddComponent<SlashArcFade>();
            fade.Init(mat, bright, 0.26f);
        }

        private void SpawnGroundImpactDustAndSparks(Vector3 center, bool isBoss)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard");

            // Dust puffs
            int dustCount = isBoss ? 12 : 7;
            Material dustMat = new Material(sh);
            Color dustCol = new Color(0.68f, 0.64f, 0.56f, 0.85f);
            dustMat.color = dustCol;
            if (dustMat.HasProperty(BaseColorId)) dustMat.SetColor(BaseColorId, dustCol);

            for (int i = 0; i < dustCount; i++)
            {
                GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Collider c = puff.GetComponent<Collider>();
                if (c != null) Destroy(c);

                float ang = (i / (float)dustCount) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.3f, 0.3f);
                Vector3 dir = new Vector3(Mathf.Cos(ang), UnityEngine.Random.Range(0.25f, 0.65f), Mathf.Sin(ang)).normalized;
                puff.transform.position = center + new Vector3(dir.x, 0.08f, dir.z) * UnityEngine.Random.Range(0.15f, isBoss ? 0.9f : 0.45f);
                float sz = UnityEngine.Random.Range(isBoss ? 0.32f : 0.16f, isBoss ? 0.62f : 0.32f);
                puff.transform.localScale = Vector3.one * sz;

                Renderer r = puff.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = dustMat;

                DeathMote mote = puff.AddComponent<DeathMote>();
                mote.Init(dir * UnityEngine.Random.Range(1.4f, isBoss ? 4.2f : 2.6f), -2.2f, UnityEngine.Random.Range(0.38f, 0.62f), true);
            }
            Destroy(dustMat, 0.8f);
        }

        private void SpawnRisingEmberAsh(Vector3 center, int count, float lifetime)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard");
            Material emberMat = new Material(sh);
            Color emberCol = Color.Lerp(_factionAccent, Color.white, 0.25f);
            emberMat.color = emberCol;
            if (emberMat.HasProperty(BaseColorId)) emberMat.SetColor(BaseColorId, emberCol);

            for (int i = 0; i < count; i++)
            {
                GameObject ember = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Collider c = ember.GetComponent<Collider>();
                if (c != null) Destroy(c);

                Vector2 ring = UnityEngine.Random.insideUnitCircle * (_archetype == EnemyAnimArchetype.HiveBoss ? 1.85f : 0.85f);
                ember.transform.position = center + new Vector3(ring.x, UnityEngine.Random.Range(0.05f, 0.55f), ring.y);
                float sz = UnityEngine.Random.Range(0.05f, 0.13f);
                ember.transform.localScale = new Vector3(sz, sz * 1.6f, sz);
                ember.transform.rotation = UnityEngine.Random.rotation;

                Renderer r = ember.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = emberMat;

                Vector3 vel = new Vector3(
                    UnityEngine.Random.Range(-0.55f, 0.55f),
                    UnityEngine.Random.Range(1.35f, 2.95f),
                    UnityEngine.Random.Range(-0.55f, 0.55f));
                DeathMote mote = ember.AddComponent<DeathMote>();
                mote.Init(vel, 0.45f, lifetime * UnityEngine.Random.Range(0.65f, 1.05f), false);
            }
            Destroy(emberMat, lifetime + 0.3f);
        }

        private static GaitProfile GetProfile(EnemyAnimArchetype arch)
        {
            switch (arch)
            {
                case EnemyAnimArchetype.FallenMarauder:
                    return new GaitProfile
                    {
                        refSpeed = 6.2f,
                        strideCadence = 10.5f,
                        strideBounce = 0.11f,
                        rollAngle = 7.5f,
                        yawTwist = 8.5f,
                        forwardLean = 12f,
                        idleBreathSpeed = 3.2f,
                        idleBreathAmp = 0.016f,
                        idleSwayYaw = 4.2f,
                        idleHoverAmp = 0.035f,
                        meleeWindupPitch = -24f,
                        meleeStrikePitch = 28f,
                        meleeSlashRadius = 1.15f,
                        rangedRecoilDist = 0.16f,
                        rangedRecoilPitch = -15f,
                        flinchAngle = 18f,
                        deathRestLift = 0.14f
                    };

                case EnemyAnimArchetype.HiveReaver:
                    return new GaitProfile
                    {
                        refSpeed = 6.0f,
                        strideCadence = 11.8f,
                        strideBounce = 0.14f,
                        rollAngle = 9.5f,
                        yawTwist = 11.0f,
                        forwardLean = 18f,
                        idleBreathSpeed = 3.6f,
                        idleBreathAmp = 0.020f,
                        idleSwayYaw = 5.0f,
                        idleHoverAmp = 0f,
                        meleeWindupPitch = -30f,
                        meleeStrikePitch = 34f,
                        meleeSlashRadius = 1.35f,
                        rangedRecoilDist = 0.14f,
                        rangedRecoilPitch = -12f,
                        flinchAngle = 17f,
                        deathRestLift = 0.16f
                    };

                case EnemyAnimArchetype.VexMarksman:
                    return new GaitProfile
                    {
                        refSpeed = 4.6f,
                        strideCadence = 8.6f,
                        strideBounce = 0.085f,
                        rollAngle = 4.8f,
                        yawTwist = 6.0f,
                        forwardLean = 7.0f,
                        idleBreathSpeed = 2.4f,
                        idleBreathAmp = 0.013f,
                        idleSwayYaw = 2.6f,
                        idleHoverAmp = 0f,
                        meleeWindupPitch = -20f,
                        meleeStrikePitch = 24f,
                        meleeSlashRadius = 1.2f,
                        rangedRecoilDist = 0.22f,
                        rangedRecoilPitch = -18f,
                        flinchAngle = 15f,
                        deathRestLift = 0.18f
                    };

                case EnemyAnimArchetype.CabalColossus:
                    return new GaitProfile
                    {
                        refSpeed = 4.0f,
                        strideCadence = 5.8f,
                        strideBounce = 0.15f,
                        rollAngle = 8.5f,
                        yawTwist = 7.5f,
                        forwardLean = 10f,
                        idleBreathSpeed = 1.9f,
                        idleBreathAmp = 0.018f,
                        idleSwayYaw = 2.8f,
                        idleHoverAmp = 0f,
                        meleeWindupPitch = -26f,
                        meleeStrikePitch = 30f,
                        meleeSlashRadius = 1.75f,
                        rangedRecoilDist = 0.16f,
                        rangedRecoilPitch = -12f,
                        flinchAngle = 8f,
                        deathRestLift = 0.24f
                    };

                case EnemyAnimArchetype.HiveBoss:
                default:
                    return new GaitProfile
                    {
                        refSpeed = 3.6f,
                        strideCadence = 4.6f,
                        strideBounce = 0.46f,
                        rollAngle = 13.5f,
                        yawTwist = 12.0f,
                        forwardLean = 15.0f,
                        idleBreathSpeed = 1.8f,
                        idleBreathAmp = 0.018f,
                        idleSwayYaw = 3.2f,
                        idleHoverAmp = 0f,
                        meleeWindupPitch = -28f,
                        meleeStrikePitch = 32f,
                        meleeSlashRadius = 2.45f,
                        rangedRecoilDist = 0.20f,
                        rangedRecoilPitch = -14f,
                        flinchAngle = 7f,
                        deathRestLift = 0.34f
                    };
            }
        }

        private class SlashArcFade : MonoBehaviour
        {
            private Material _mat;
            private Color _baseCol;
            private float _duration;
            private float _elapsed;

            public void Init(Material mat, Color col, float duration)
            {
                _mat = mat;
                _baseCol = col;
                _duration = Mathf.Max(0.05f, duration);
            }

            private void Update()
            {
                _elapsed += Time.deltaTime;
                float p = Mathf.Clamp01(_elapsed / _duration);
                transform.localScale = Vector3.Lerp(Vector3.one * 0.72f, Vector3.one * 1.45f, p);
                transform.Rotate(0f, 380f * Time.deltaTime, 0f, Space.Self);

                if (_mat != null)
                {
                    Color c = _baseCol * (1f - p);
                    c.a = 1f - p;
                    _mat.color = c;
                    if (_mat.HasProperty(BaseColorId)) _mat.SetColor(BaseColorId, c);
                }

                if (p >= 1f)
                {
                    if (_mat != null) Destroy(_mat);
                    Destroy(gameObject);
                }
            }
        }

        private class DeathMote : MonoBehaviour
        {
            private Vector3 _vel;
            private float _gravity;
            private float _lifetime;
            private float _elapsed;
            private Vector3 _startScale;
            private bool _expand;

            public void Init(Vector3 vel, float gravity, float lifetime, bool expand)
            {
                _vel = vel;
                _gravity = gravity;
                _lifetime = Mathf.Max(0.1f, lifetime);
                _startScale = transform.localScale;
                _expand = expand;
            }

            private void Update()
            {
                float dt = Time.deltaTime;
                _elapsed += dt;
                float p = Mathf.Clamp01(_elapsed / _lifetime);

                _vel.y += _gravity * dt;
                transform.position += _vel * dt;
                transform.Rotate(90f * dt, 140f * dt, 60f * dt, Space.Self);

                if (_expand)
                {
                    float s = p < 0.35f ? Mathf.Lerp(0.7f, 1.55f, p / 0.35f) : Mathf.Lerp(1.55f, 0.02f, (p - 0.35f) / 0.65f);
                    transform.localScale = _startScale * s;
                }
                else
                {
                    float s = 1f - p * p;
                    transform.localScale = _startScale * Mathf.Max(0.01f, s);
                }

                if (p >= 1f) Destroy(gameObject);
            }
        }
    }
}
