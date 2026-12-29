using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    public enum MagicElement
    {
        Void,
        Solar,
        Arc
    }

    /// <summary>
    /// Articulated 3D left-hand magic casting rig (works in both 1st-person and 3rd-person)
    /// plus visceral 3D spell VFX & projectiles:
    /// - Nova Bomb [F]: Hand-condensed Black Hole -> homing Void projectile -> 2-stage Implosion + Supernova + 4 Seeker Bolts
    /// - Solar Grenade [Q]: Hand-conjured molten orb -> fiery arc -> 4-second Solar Sunspot Vortex with burn AoE ticks
    /// - Overclock Surge [E]: Hand-snapped Arc lightning shockwave (staggers/zaps nearby enemies) + animated weapon lightning arcs
    /// - Stealth Blink [C]: Departure & arrival Void Rift portal rings with swirling motes
    /// </summary>
    public class MagicAbilityVFX : MonoBehaviour
    {
        private PlayerController _player;
        private Camera _cam;

        // First-person & third-person casting hand rigs
        private CastHandRig _fpRig;
        private CastHandRig _tpRig;

        // Active animation state
        private Coroutine _castAnimRoutine;
        private Coroutine _weaponArcRoutine;
        private System.Action<Vector3, Vector3> _pendingReleaseCallback;
        private bool _pendingReleaseFired;
        private float _fovOffset;
        private float _targetFovOffset;
        private bool _isCasting;

        // Cached shared shaders/materials
        private static Shader _litShader;
        private static Shader _unlitColorShader;
        private static Shader _additiveShader;

        /// <summary>
        /// Subtle dynamic FOV offset applied by PlayerController during spell channel/release.
        /// </summary>
        public float CameraFovOffset => _fovOffset;
        public bool IsCasting => _isCasting;

        private class FingerRig
        {
            public Transform Proximal;
            public Transform Distal;
            public Vector3 RestProximalEuler;
            public Vector3 OpenProximalEuler;
            public Vector3 ThrustProximalEuler;
            public Vector3 RestDistalEuler;
            public Vector3 OpenDistalEuler;
        }

        private class CastHandRig
        {
            public GameObject Root;
            public Transform ArmPivot;
            public Transform WristPivot;
            public Transform PalmAnchor;
            public Transform SigilOuter;
            public Transform SigilInner;
            public Transform RingA;
            public Transform RingB;
            public Light PalmLight;
            public Material SigilMat;
            public Material TrimMat;
            public Material RingMat;
            public List<FingerRig> Fingers = new List<FingerRig>();
            public Vector3 RestPos;
            public Vector3 ChannelPos;
            public Vector3 ThrustPos;
            public Vector3 RestEuler;
            public Vector3 ChannelEuler;
            public Vector3 ThrustEuler;
        }

        public static MagicAbilityVFX GetOrCreate(PlayerController player)
        {
            if (player == null) return null;
            MagicAbilityVFX existing = player.GetComponent<MagicAbilityVFX>();
            if (existing != null) return existing;
            MagicAbilityVFX created = player.gameObject.AddComponent<MagicAbilityVFX>();
            created.Initialize(player);
            return created;
        }

        public void Initialize(PlayerController player)
        {
            _player = player;
            _cam = player != null && player.playerCamera != null ? player.playerCamera : Camera.main;
            EnsureRigsBuilt();
        }

        private void Awake()
        {
            if (_player == null) _player = GetComponent<PlayerController>();
        }

        private void Start()
        {
            if (_player == null) _player = GetComponent<PlayerController>();
            if (_cam == null) _cam = _player != null && _player.playerCamera != null ? _player.playerCamera : Camera.main;
            EnsureRigsBuilt();
        }

        private void Update()
        {
            _fovOffset = Mathf.Lerp(_fovOffset, _targetFovOffset, Time.deltaTime * 11f);
            if (!_isCasting && Mathf.Abs(_fovOffset) < 0.02f)
            {
                _fovOffset = 0f;
            }

            if (_cam == null && _player != null)
            {
                _cam = _player.playerCamera != null ? _player.playerCamera : Camera.main;
                if (_cam != null && _fpRig == null) EnsureRigsBuilt();
            }

            SyncRigVisibility();
        }

        private void OnDestroy()
        {
            if (_fpRig != null && _fpRig.Root != null) Destroy(_fpRig.Root);
            if (_tpRig != null && _tpRig.Root != null) Destroy(_tpRig.Root);
        }

        private void SyncRigVisibility()
        {
            bool alive = _player != null && !_player.isDead && GameMenuManager.IsGameplayActive;
            bool fp = _player != null && _player.IsFirstPerson;

            if (_fpRig != null && _fpRig.Root != null)
            {
                bool showFp = alive && fp && _isCasting;
                if (_fpRig.Root.activeSelf != showFp) _fpRig.Root.SetActive(showFp);
            }

            if (_tpRig != null && _tpRig.Root != null)
            {
                bool showTp = alive && !fp && _isCasting;
                if (_tpRig.Root.activeSelf != showTp) _tpRig.Root.SetActive(showTp);
            }
        }

        private CastHandRig ActiveRig => (_player != null && _player.IsFirstPerson && _fpRig != null) ? _fpRig : _tpRig;

        // =====================================================================
        // RIG CONSTRUCTION (Articulated Armored Left Casting Hand & Forearm)
        // =====================================================================
        private void EnsureRigsBuilt()
        {
            if (_cam != null && _fpRig == null)
            {
                _fpRig = BuildCastHandRig("FP_MagicCastHandPivot", _cam.transform, true);
                _fpRig.Root.SetActive(false);
            }

            if (_tpRig == null && transform != null)
            {
                _tpRig = BuildCastHandRig("TP_MagicCastHandPivot", transform, false);
                _tpRig.Root.SetActive(false);
            }
        }

        private CastHandRig BuildCastHandRig(string rootName, Transform parent, bool isFirstPerson)
        {
            CastHandRig rig = new CastHandRig();
            rig.Root = new GameObject(rootName);
            rig.Root.transform.SetParent(parent, false);

            if (isFirstPerson)
            {
                rig.RestPos = new Vector3(-0.42f, -0.58f, 0.24f);
                rig.ChannelPos = new Vector3(-0.22f, -0.14f, 0.48f);
                rig.ThrustPos = new Vector3(-0.10f, -0.08f, 0.68f);

                rig.RestEuler = new Vector3(38f, 22f, -18f);
                rig.ChannelEuler = new Vector3(-10f, 16f, 8f);
                rig.ThrustEuler = new Vector3(-22f, 6f, -6f);
            }
            else
            {
                rig.RestPos = new Vector3(-0.38f, 1.18f, 0.14f);
                rig.ChannelPos = new Vector3(-0.34f, 1.46f, 0.52f);
                rig.ThrustPos = new Vector3(-0.20f, 1.48f, 0.84f);

                rig.RestEuler = new Vector3(36f, 12f, -10f);
                rig.ChannelEuler = new Vector3(-12f, 10f, 4f);
                rig.ThrustEuler = new Vector3(-20f, 4f, -4f);
            }

            rig.Root.transform.localPosition = rig.RestPos;
            rig.Root.transform.localRotation = Quaternion.Euler(rig.RestEuler);
            rig.Root.transform.localScale = isFirstPerson ? Vector3.one * 0.88f : Vector3.one * 0.96f;

            Material gunmetalMat = CreateLitMaterial(new Color(0.16f, 0.18f, 0.22f), 0.72f, 0.62f, Color.black);
            Material gloveMat = CreateLitMaterial(new Color(0.09f, 0.10f, 0.13f), 0.22f, 0.38f, Color.black);
            Material goldMat = CreateLitMaterial(new Color(0.76f, 0.60f, 0.28f), 0.85f, 0.72f, Color.black);
            rig.TrimMat = CreateLitMaterial(new Color(0.68f, 0.30f, 1.0f), 0.5f, 0.85f, new Color(0.78f, 0.32f, 1.0f) * 3.0f);
            rig.SigilMat = CreateAdditiveColorMaterial(new Color(0.78f, 0.34f, 1.0f, 0.92f));
            rig.RingMat = CreateAdditiveColorMaterial(new Color(0.92f, 0.45f, 1.0f, 0.85f));

            GameObject armPivotGo = new GameObject("ArmPivot");
            armPivotGo.transform.SetParent(rig.Root.transform, false);
            rig.ArmPivot = armPivotGo.transform;

            // Armored Forearm & Bracer
            CreatePrimitiveChild("ForearmCore", PrimitiveType.Capsule, rig.ArmPivot,
                new Vector3(0f, -0.01f, -0.22f), new Vector3(90f, 0f, 0f), new Vector3(0.088f, 0.18f, 0.082f), gloveMat);

            CreatePrimitiveChild("BracerMain", PrimitiveType.Cube, rig.ArmPivot,
                new Vector3(0f, 0.008f, -0.15f), Vector3.zero, new Vector3(0.102f, 0.088f, 0.22f), gunmetalMat);

            CreatePrimitiveChild("BracerRidgeTop", PrimitiveType.Cube, rig.ArmPivot,
                new Vector3(0f, 0.052f, -0.15f), Vector3.zero, new Vector3(0.068f, 0.018f, 0.19f), gunmetalMat);

            CreatePrimitiveChild("BracerGoldTrimFront", PrimitiveType.Cube, rig.ArmPivot,
                new Vector3(0f, 0.008f, -0.045f), Vector3.zero, new Vector3(0.108f, 0.094f, 0.022f), goldMat);

            CreatePrimitiveChild("BracerGoldTrimBack", PrimitiveType.Cube, rig.ArmPivot,
                new Vector3(0f, 0.008f, -0.255f), Vector3.zero, new Vector3(0.108f, 0.094f, 0.022f), goldMat);

            CreatePrimitiveChild("BracerEnergyChannel", PrimitiveType.Cube, rig.ArmPivot,
                new Vector3(0f, 0.060f, -0.15f), Vector3.zero, new Vector3(0.022f, 0.010f, 0.165f), rig.TrimMat);

            // Wrist & Palm
            GameObject wristGo = new GameObject("WristPivot");
            wristGo.transform.SetParent(rig.ArmPivot, false);
            wristGo.transform.localPosition = new Vector3(0f, 0f, -0.02f);
            rig.WristPivot = wristGo.transform;

            CreatePrimitiveChild("PalmGlove", PrimitiveType.Cube, rig.WristPivot,
                new Vector3(0f, 0f, 0.055f), Vector3.zero, new Vector3(0.096f, 0.036f, 0.105f), gloveMat);

            CreatePrimitiveChild("BackHandPlate", PrimitiveType.Cube, rig.WristPivot,
                new Vector3(0f, 0.022f, 0.052f), Vector3.zero, new Vector3(0.088f, 0.014f, 0.086f), gunmetalMat);

            CreatePrimitiveChild("KnuckleGuard", PrimitiveType.Cube, rig.WristPivot,
                new Vector3(0f, 0.024f, 0.098f), Vector3.zero, new Vector3(0.094f, 0.018f, 0.020f), goldMat);

            // Articulated Fingers (4 fingers + thumb)
            float[] fingerX = new float[] { -0.036f, -0.012f, 0.012f, 0.036f };
            float[] fingerLen = new float[] { 0.050f, 0.058f, 0.054f, 0.044f };
            float[] spreadYaw = new float[] { -14f, -4f, 5f, 15f };

            for (int i = 0; i < 4; i++)
            {
                FingerRig f = new FingerRig();
                GameObject proxGo = new GameObject($"FingerProx_{i}");
                proxGo.transform.SetParent(rig.WristPivot, false);
                proxGo.transform.localPosition = new Vector3(fingerX[i], 0.004f, 0.106f);

                CreatePrimitiveChild("ProxMesh", PrimitiveType.Cube, proxGo.transform,
                    new Vector3(0f, 0f, fingerLen[i] * 0.5f), Vector3.zero, new Vector3(0.018f, 0.018f, fingerLen[i]), gloveMat);

                GameObject distGo = new GameObject($"FingerDist_{i}");
                distGo.transform.SetParent(proxGo.transform, false);
                distGo.transform.localPosition = new Vector3(0f, 0f, fingerLen[i]);

                CreatePrimitiveChild("DistMesh", PrimitiveType.Cube, distGo.transform,
                    new Vector3(0f, 0f, fingerLen[i] * 0.42f), Vector3.zero, new Vector3(0.015f, 0.015f, fingerLen[i] * 0.84f), gunmetalMat);

                f.Proximal = proxGo.transform;
                f.Distal = distGo.transform;
                f.RestProximalEuler = new Vector3(34f, spreadYaw[i] * 0.35f, 0f);
                f.OpenProximalEuler = new Vector3(-16f, spreadYaw[i] * 1.45f, 0f);
                f.ThrustProximalEuler = new Vector3(-28f, spreadYaw[i] * 1.75f, 0f);
                f.RestDistalEuler = new Vector3(44f, 0f, 0f);
                f.OpenDistalEuler = new Vector3(8f, 0f, 0f);
                rig.Fingers.Add(f);
            }

            // Thumb (on the right side of the left hand)
            {
                FingerRig thumb = new FingerRig();
                GameObject tProx = new GameObject("ThumbProx");
                tProx.transform.SetParent(rig.WristPivot, false);
                tProx.transform.localPosition = new Vector3(0.052f, -0.004f, 0.052f);

                CreatePrimitiveChild("ThumbProxMesh", PrimitiveType.Cube, tProx.transform,
                    new Vector3(0f, 0f, 0.024f), Vector3.zero, new Vector3(0.021f, 0.020f, 0.048f), gloveMat);

                GameObject tDist = new GameObject("ThumbDist");
                tDist.transform.SetParent(tProx.transform, false);
                tDist.transform.localPosition = new Vector3(0f, 0f, 0.046f);

                CreatePrimitiveChild("ThumbDistMesh", PrimitiveType.Cube, tDist.transform,
                    new Vector3(0f, 0f, 0.018f), Vector3.zero, new Vector3(0.018f, 0.017f, 0.036f), gunmetalMat);

                thumb.Proximal = tProx.transform;
                thumb.Distal = tDist.transform;
                thumb.RestProximalEuler = new Vector3(14f, 34f, 0f);
                thumb.OpenProximalEuler = new Vector3(-10f, 52f, 0f);
                thumb.ThrustProximalEuler = new Vector3(-18f, 58f, 0f);
                thumb.RestDistalEuler = new Vector3(24f, 0f, 0f);
                thumb.OpenDistalEuler = new Vector3(4f, 0f, 0f);
                rig.Fingers.Add(thumb);
            }

            // Palm Anchor (hovering just in front of open palm where spells condense & launch!)
            GameObject palmAnchorGo = new GameObject("PalmSpellAnchor");
            palmAnchorGo.transform.SetParent(rig.WristPivot, false);
            palmAnchorGo.transform.localPosition = new Vector3(0f, 0.05f, 0.17f);
            rig.PalmAnchor = palmAnchorGo.transform;

            // Holographic Rune Sigil & Swirling Energy Rings above palm
            rig.SigilOuter = BuildSegmentedRing("PalmSigilOuter", rig.PalmAnchor, 0.088f, 0.010f, 12, rig.SigilMat);
            rig.SigilInner = BuildSegmentedRing("PalmSigilInner", rig.PalmAnchor, 0.052f, 0.008f, 8, rig.RingMat);
            rig.RingA = BuildSegmentedRing("ChannelRingA", rig.PalmAnchor, 0.13f, 0.007f, 10, rig.RingMat);
            rig.RingB = BuildSegmentedRing("ChannelRingB", rig.PalmAnchor, 0.16f, 0.006f, 10, rig.SigilMat);
            rig.RingA.localRotation = Quaternion.Euler(55f, 20f, 0f);
            rig.RingB.localRotation = Quaternion.Euler(-45f, 65f, 30f);

            Light palmLight = palmAnchorGo.AddComponent<Light>();
            palmLight.type = LightType.Point;
            palmLight.color = new Color(0.75f, 0.30f, 1.0f);
            palmLight.range = 4.5f;
            palmLight.intensity = 0f;
            rig.PalmLight = palmLight;

            return rig;
        }

        private static Transform BuildSegmentedRing(string name, Transform parent, float radius, float thickness, int segments, Material mat)
        {
            GameObject ringGo = new GameObject(name);
            ringGo.transform.SetParent(parent, false);
            float segLen = (2f * Mathf.PI * radius / Mathf.Max(3, segments)) * 0.78f;

            for (int i = 0; i < segments; i++)
            {
                float angle = (i / (float)segments) * Mathf.PI * 2f;
                float x = Mathf.Cos(angle) * radius;
                float y = Mathf.Sin(angle) * radius;

                GameObject seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = $"Seg_{i}";
                Destroy(seg.GetComponent<Collider>());
                seg.transform.SetParent(ringGo.transform, false);
                seg.transform.localPosition = new Vector3(x, y, 0f);
                seg.transform.localRotation = Quaternion.Euler(0f, 0f, angle * Mathf.Rad2Deg);
                seg.transform.localScale = new Vector3(thickness, segLen, thickness * 0.55f);

                Renderer r = seg.GetComponent<Renderer>();
                if (r != null && mat != null)
                {
                    r.sharedMaterial = mat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }
            }
            return ringGo.transform;
        }

        private static GameObject CreatePrimitiveChild(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localEuler, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(localEuler);
            go.transform.localScale = localScale;

            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null)
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return go;
        }

        private void ApplyElementPalette(CastHandRig rig, MagicElement element)
        {
            if (rig == null) return;
            Color primary;
            Color secondary;

            switch (element)
            {
                case MagicElement.Solar:
                    primary = new Color(1.0f, 0.48f, 0.08f);
                    secondary = new Color(1.0f, 0.82f, 0.24f);
                    break;
                case MagicElement.Arc:
                    primary = new Color(0.16f, 0.90f, 1.0f);
                    secondary = new Color(1.0f, 0.88f, 0.34f);
                    break;
                default: // Void
                    primary = new Color(0.66f, 0.18f, 1.0f);
                    secondary = new Color(0.94f, 0.38f, 1.0f);
                    break;
            }

            if (rig.TrimMat != null)
            {
                rig.TrimMat.color = primary;
                if (rig.TrimMat.HasProperty("_EmissionColor"))
                {
                    rig.TrimMat.SetColor("_EmissionColor", primary * 3.4f);
                }
            }
            if (rig.SigilMat != null)
            {
                SetMaterialColor(rig.SigilMat, new Color(primary.r, primary.g, primary.b, 0.92f));
            }
            if (rig.RingMat != null)
            {
                SetMaterialColor(rig.RingMat, new Color(secondary.r, secondary.g, secondary.b, 0.88f));
            }
            if (rig.PalmLight != null)
            {
                rig.PalmLight.color = primary;
            }
        }

        private void ApplyFingerPose(CastHandRig rig, float openT, float thrustT)
        {
            if (rig == null) return;
            for (int i = 0; i < rig.Fingers.Count; i++)
            {
                FingerRig f = rig.Fingers[i];
                Vector3 proxEuler = Vector3.Lerp(f.RestProximalEuler, f.OpenProximalEuler, openT);
                if (thrustT > 0.001f)
                {
                    proxEuler = Vector3.Lerp(proxEuler, f.ThrustProximalEuler, thrustT);
                }
                Vector3 distEuler = Vector3.Lerp(f.RestDistalEuler, f.OpenDistalEuler, Mathf.Clamp01(openT + thrustT));
                f.Proximal.localRotation = Quaternion.Euler(proxEuler);
                f.Distal.localRotation = Quaternion.Euler(distEuler);
            }
        }

        private void StartCastAnimation(MagicElement element, float channelDuration, float releaseDuration, float recoverDuration, float fovPull, float fovPunch, System.Action<Vector3, Vector3> onRelease, GameObject inHandProp = null, float inHandMaxScale = 1f)
        {
            EnsureRigsBuilt();
            if (_castAnimRoutine != null)
            {
                StopCoroutine(_castAnimRoutine);
                _castAnimRoutine = null;
                if (!_pendingReleaseFired && _pendingReleaseCallback != null)
                {
                    _pendingReleaseFired = true;
                    _pendingReleaseCallback(GetCurrentPalmWorldPosition(), GetAimDirection());
                }
            }
            _pendingReleaseCallback = onRelease;
            _pendingReleaseFired = false;
            _castAnimRoutine = StartCoroutine(CastAnimationRoutine(element, channelDuration, releaseDuration, recoverDuration, fovPull, fovPunch, onRelease, inHandProp, inHandMaxScale));
        }

        private IEnumerator CastAnimationRoutine(
            MagicElement element,
            float channelDuration,
            float releaseDuration,
            float recoverDuration,
            float fovPull,
            float fovPunch,
            System.Action<Vector3, Vector3> onRelease,
            GameObject inHandProp,
            float inHandMaxScale)
        {
            _isCasting = true;
            ApplyElementPalette(_fpRig, element);
            ApplyElementPalette(_tpRig, element);
            SyncRigVisibility();

            Transform propTransform = inHandProp != null ? inHandProp.transform : null;
            Vector3 propFullScale = propTransform != null ? propTransform.localScale * inHandMaxScale : Vector3.one;
            Transform propDisk = propTransform != null ? propTransform.Find("AccretionDiskPivot") : null;
            Transform propShards = propTransform != null ? propTransform.Find("OrbitingVoidShards") : null;

            // Phase 1: Raise & Channel
            float elapsed = 0f;
            _targetFovOffset = -fovPull;
            while (elapsed < channelDuration)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, channelDuration));
                float ease = Mathf.SmoothStep(0f, 1f, t);

                PoseBothRigs(
                    ease,
                    0f,
                    ease,
                    0f,
                    Mathf.Lerp(0.15f, 1.0f, ease),
                    Mathf.Lerp(1.65f, 0.55f, ease), // rings spiral inward!
                    Mathf.Lerp(0.5f, 5.2f, ease),
                    dt);

                if (propTransform != null)
                {
                    CastHandRig active = ActiveRig;
                    if (active != null && active.PalmAnchor != null)
                    {
                        propTransform.position = active.PalmAnchor.position;
                    }
                    propTransform.localScale = propFullScale * Mathf.Lerp(0.12f, 1.0f, ease);
                    if (propDisk != null) propDisk.Rotate(0f, 0f, dt * 620f, Space.Self);
                    if (propShards != null) propShards.Rotate(dt * 160f, dt * 360f, dt * 90f, Space.Self);
                }
                yield return null;
            }

            // Compute exact palm launch origin & aim direction
            Vector3 aimDir = GetAimDirection();
            Vector3 launchOrigin = GetCurrentPalmWorldPosition();

            // Release callback!
            _pendingReleaseFired = true;
            _pendingReleaseCallback = null;
            if (onRelease != null)
            {
                onRelease(launchOrigin, aimDir);
            }

            // Phase 2: Thrust / Release
            elapsed = 0f;
            _targetFovOffset = fovPunch;
            while (elapsed < releaseDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, releaseDuration));
                float punch = Mathf.Sin(t * Mathf.PI * 0.5f);

                PoseBothRigs(
                    1f,
                    punch,
                    1f,
                    punch,
                    Mathf.Lerp(1.0f, 1.45f, punch),
                    Mathf.Lerp(0.55f, 1.85f, punch),
                    Mathf.Lerp(7.5f, 2.5f, t),
                    Time.deltaTime);
                yield return null;
            }

            // Phase 3: Follow-Through & Lower
            elapsed = 0f;
            _targetFovOffset = 0f;
            while (elapsed < recoverDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, recoverDuration));
                float easeOut = 1f - Mathf.SmoothStep(0f, 1f, t);

                PoseBothRigs(
                    easeOut,
                    easeOut * 0.4f,
                    easeOut,
                    0f,
                    easeOut * 0.9f,
                    Mathf.Lerp(1.85f, 0.2f, t),
                    easeOut * 2.2f,
                    Time.deltaTime);
                yield return null;
            }

            if (_fpRig != null && _fpRig.PalmLight != null) _fpRig.PalmLight.intensity = 0f;
            if (_tpRig != null && _tpRig.PalmLight != null) _tpRig.PalmLight.intensity = 0f;
            _targetFovOffset = 0f;
            _isCasting = false;
            SyncRigVisibility();
            _castAnimRoutine = null;
        }

        private void PoseBothRigs(float raiseT, float thrustT, float fingerOpenT, float fingerThrustT, float sigilScale, float ringScale, float lightIntensity, float dt)
        {
            PoseSingleRig(_fpRig, raiseT, thrustT, fingerOpenT, fingerThrustT, sigilScale, ringScale, lightIntensity, dt);
            PoseSingleRig(_tpRig, raiseT, thrustT, fingerOpenT, fingerThrustT, sigilScale, ringScale, lightIntensity, dt);
        }

        private void PoseSingleRig(CastHandRig rig, float raiseT, float thrustT, float fingerOpenT, float fingerThrustT, float sigilScale, float ringScale, float lightIntensity, float dt)
        {
            if (rig == null || rig.Root == null) return;

            Vector3 pos = Vector3.Lerp(rig.RestPos, rig.ChannelPos, raiseT);
            Vector3 euler = Vector3.Lerp(rig.RestEuler, rig.ChannelEuler, raiseT);
            if (thrustT > 0.001f)
            {
                pos = Vector3.Lerp(pos, rig.ThrustPos, thrustT);
                euler = Vector3.Lerp(euler, rig.ThrustEuler, thrustT);
            }

            rig.Root.transform.localPosition = pos;
            rig.Root.transform.localRotation = Quaternion.Euler(euler);
            ApplyFingerPose(rig, fingerOpenT, fingerThrustT);

            if (rig.SigilOuter != null)
            {
                rig.SigilOuter.localScale = Vector3.one * sigilScale;
                rig.SigilOuter.Rotate(0f, 0f, dt * 280f, Space.Self);
            }
            if (rig.SigilInner != null)
            {
                rig.SigilInner.localScale = Vector3.one * sigilScale;
                rig.SigilInner.Rotate(0f, 0f, -dt * 420f, Space.Self);
            }
            if (rig.RingA != null)
            {
                rig.RingA.localScale = Vector3.one * ringScale;
                rig.RingA.Rotate(dt * 240f, dt * 360f, 0f, Space.Self);
            }
            if (rig.RingB != null)
            {
                rig.RingB.localScale = Vector3.one * ringScale;
                rig.RingB.Rotate(-dt * 310f, dt * 220f, dt * 190f, Space.Self);
            }
            if (rig.PalmLight != null)
            {
                rig.PalmLight.intensity = lightIntensity;
            }
        }

        private Vector3 GetAimDirection()
        {
            Camera cam = _cam != null ? _cam : Camera.main;
            if (cam != null) return cam.transform.forward.normalized;
            return _player != null ? _player.transform.forward.normalized : Vector3.forward;
        }

        private Vector3 GetCurrentPalmWorldPosition()
        {
            CastHandRig active = ActiveRig;
            if (active != null && active.PalmAnchor != null && active.Root != null && active.Root.activeInHierarchy)
            {
                return active.PalmAnchor.position;
            }
            Camera cam = _cam != null ? _cam : Camera.main;
            if (cam != null && _player != null && _player.IsFirstPerson)
            {
                return cam.transform.position + cam.transform.forward * 0.65f - cam.transform.right * 0.14f - cam.transform.up * 0.08f;
            }
            return transform.position + Vector3.up * 1.48f + transform.forward * 0.72f - transform.right * 0.22f;
        }

        // =====================================================================
        // 1. NOVA BOMB — BLACK HOLE SUPER ([F])
        // =====================================================================
        public void CastNovaBomb(float directDamage, float splashDamage, float explosionRadius)
        {
            EnsureRigsBuilt();

            // Build the miniature Black Hole that condenses in the palm during Phase 1 (0.32s)
            GameObject blackHole = BuildBlackHoleVisual("NovaBomb_BlackHole", 0.34f);
            blackHole.transform.position = GetCurrentPalmWorldPosition();

            // Spawn inward-spiraling Void charge motes in the palm
            SpawnInwardChargeParticles(blackHole.transform, new Color(0.75f, 0.22f, 1.0f), new Color(1.0f, 0.42f, 0.96f), 0.34f);

            // Subtle charge sound
            PersonaAudioDirector.PlayUISkillUnlock();

            StartCastAnimation(
                MagicElement.Void,
                0.32f, // Phase 1: Hand Condense
                0.15f, // Phase 2: Thrust / Release
                0.40f, // Phase 3: Follow-Through & Lower
                4.5f,  // subtle FOV pull during condense
                5.5f,  // dramatic FOV punch on release
                (origin, aimDir) =>
                {
                    if (blackHole != null)
                    {
                        blackHole.transform.position = origin + aimDir * 0.35f;
                        blackHole.transform.localScale = Vector3.one * 1.15f;
                        TrailRenderer bhTrail = blackHole.GetComponent<TrailRenderer>();
                        if (bhTrail != null)
                        {
                            bhTrail.Clear();
                            bhTrail.emitting = true;
                        }
                    }
                    AudioManager.PlayJumpJet();
                    HitFeelSystem.TriggerCameraKick(0.18f, 0.16f);
                    StartCoroutine(NovaBombProjectileRoutine(blackHole, origin + aimDir * 0.35f, aimDir, directDamage, splashDamage, explosionRadius));
                },
                blackHole,
                0.34f);
        }

        private GameObject BuildBlackHoleVisual(string name, float coreRadius)
        {
            GameObject root = new GameObject(name);

            // 1. Pure pitch-black Event Horizon Core Sphere
            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            core.name = "EventHorizonCore";
            Destroy(core.GetComponent<Collider>());
            core.transform.SetParent(root.transform, false);
            core.transform.localScale = Vector3.one * (coreRadius * 2f);
            Renderer coreR = core.GetComponent<Renderer>();
            if (coreR != null)
            {
                coreR.material = CreateUnlitSolidMaterial(new Color(0.01f, 0.0f, 0.03f, 1f));
                coreR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            // 2. Outer Gravitational Lensing Halo (translucent violet rim sphere)
            GameObject halo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            halo.name = "GravitationalHalo";
            Destroy(halo.GetComponent<Collider>());
            halo.transform.SetParent(root.transform, false);
            halo.transform.localScale = Vector3.one * (coreRadius * 2.55f);
            Renderer haloR = halo.GetComponent<Renderer>();
            if (haloR != null)
            {
                haloR.material = CreateAdditiveColorMaterial(new Color(0.55f, 0.12f, 1.0f, 0.36f));
                haloR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            // 3. Tilted Fast-Spinning Accretion Disk (outer violet + inner bright magenta ring)
            GameObject diskPivot = new GameObject("AccretionDiskPivot");
            diskPivot.transform.SetParent(root.transform, false);
            diskPivot.transform.localRotation = Quaternion.Euler(68f, 14f, -18f);

            Material outerDiskMat = CreateAdditiveColorMaterial(new Color(0.66f, 0.18f, 1.0f, 0.88f));
            Material innerDiskMat = CreateAdditiveColorMaterial(new Color(0.98f, 0.44f, 1.0f, 0.95f));
            BuildSegmentedRing("AccretionOuter", diskPivot.transform, coreRadius * 1.95f, coreRadius * 0.24f, 18, outerDiskMat);
            BuildSegmentedRing("AccretionInner", diskPivot.transform, coreRadius * 1.38f, coreRadius * 0.16f, 14, innerDiskMat);

            // Flat glowing accretion disc sheen
            GameObject flatDisc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            flatDisc.name = "AccretionDiscSheen";
            Destroy(flatDisc.GetComponent<Collider>());
            flatDisc.transform.SetParent(diskPivot.transform, false);
            flatDisc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            flatDisc.transform.localScale = new Vector3(coreRadius * 4.0f, 0.015f, coreRadius * 4.0f);
            Renderer flatR = flatDisc.GetComponent<Renderer>();
            if (flatR != null)
            {
                flatR.material = CreateAdditiveColorMaterial(new Color(0.60f, 0.16f, 1.0f, 0.34f));
                flatR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            // 4. Orbiting Dark Void Shards (6 shards)
            GameObject shardPivot = new GameObject("OrbitingVoidShards");
            shardPivot.transform.SetParent(root.transform, false);
            Material shardMat = CreateLitMaterial(new Color(0.08f, 0.02f, 0.16f), 0.4f, 0.8f, new Color(0.75f, 0.20f, 1.0f) * 2.4f);
            for (int i = 0; i < 6; i++)
            {
                float angle = (i / 6f) * Mathf.PI * 2f;
                float r = coreRadius * (1.8f + (i % 2) * 0.45f);
                float y = ((i % 3) - 1) * coreRadius * 0.5f;
                GameObject shard = GameObject.CreatePrimitive(PrimitiveType.Cube);
                shard.name = $"VoidShard_{i}";
                Destroy(shard.GetComponent<Collider>());
                shard.transform.SetParent(shardPivot.transform, false);
                shard.transform.localPosition = new Vector3(Mathf.Cos(angle) * r, y, Mathf.Sin(angle) * r);
                shard.transform.localRotation = Quaternion.Euler(i * 35f, i * 55f, 22f);
                shard.transform.localScale = new Vector3(coreRadius * 0.20f, coreRadius * 0.42f, coreRadius * 0.16f);
                Renderer sr = shard.GetComponent<Renderer>();
                if (sr != null)
                {
                    sr.sharedMaterial = shardMat;
                    sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }

            // 5. Pulsing Purple Point Light
            Light light = root.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.74f, 0.22f, 1.0f);
            light.range = 12f;
            light.intensity = 6.5f;

            // 6. Swirling Dark-Violet Void Ribbon Trail
            TrailRenderer trail = root.AddComponent<TrailRenderer>();
            trail.emitting = false;
            trail.time = 0.55f;
            trail.startWidth = coreRadius * 2.2f;
            trail.endWidth = 0.04f;
            trail.minVertexDistance = 0.12f;
            trail.material = AstralVFX.GetAdditiveParticleMaterial();
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            Gradient g = new Gradient();
            g.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(0.95f, 0.45f, 1.0f), 0f),
                    new GradientColorKey(new Color(0.55f, 0.10f, 0.95f), 0.45f),
                    new GradientColorKey(new Color(0.14f, 0.02f, 0.30f), 1f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0.95f, 0f),
                    new GradientAlphaKey(0.58f, 0.55f),
                    new GradientAlphaKey(0f, 1f)
                });
            trail.colorGradient = g;

            // 7. Inward-pulled gravitational dust motes around the Black Hole
            SpawnGravitationalMotes(root.transform, coreRadius * 3.4f);

            return root;
        }

        private IEnumerator NovaBombProjectileRoutine(GameObject blackHole, Vector3 startPos, Vector3 initialDir, float directDamage, float splashDamage, float explosionRadius)
        {
            if (blackHole == null) yield break;

            Transform diskPivot = blackHole.transform.Find("AccretionDiskPivot");
            Transform shardPivot = blackHole.transform.Find("OrbitingVoidShards");
            Light bhLight = blackHole.GetComponent<Light>();

            Vector3 pos = startPos;
            Vector3 dir = initialDir.normalized;
            const float speed = 24.0f;
            const float maxFlightTime = 3.8f;
            const float sphereRadius = 0.55f;

            float elapsed = 0f;
            Collider directHitCol = null;

            while (elapsed < maxFlightTime && blackHole != null)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                elapsed += dt;

                // Gentle homing guidance toward nearest living enemy within a forward cone
                Transform homingTarget = FindBestHomingEnemy(pos, dir, 46f, 0.78f);
                if (homingTarget != null)
                {
                    Vector3 toTarget = (homingTarget.position + Vector3.up * 0.8f - pos).normalized;
                    dir = Vector3.RotateTowards(dir, toTarget, dt * 1.85f, 0f).normalized;
                }

                float stepDist = speed * dt;
                Vector3 nextPos = pos + dir * stepDist;

                // Swept SphereCast ignoring player's own hierarchy
                RaycastHit[] hits = Physics.SphereCastAll(pos, sphereRadius, dir, stepDist + 0.12f, ~0, QueryTriggerInteraction.Ignore);
                float bestDist = float.MaxValue;
                bool impacted = false;
                Vector3 impactPoint = nextPos;

                for (int i = 0; i < hits.Length; i++)
                {
                    Collider col = hits[i].collider;
                    if (col == null) continue;
                    if (_player != null && col.transform.IsChildOf(_player.transform)) continue;

                    if (hits[i].distance < bestDist)
                    {
                        bestDist = hits[i].distance;
                        impactPoint = hits[i].point;
                        directHitCol = col;
                        impacted = true;
                    }
                }

                // Spin accretion disk & orbiting void shards dramatically
                if (diskPivot != null) diskPivot.Rotate(0f, 0f, dt * 760f, Space.Self);
                if (shardPivot != null) shardPivot.Rotate(dt * 190f, dt * 420f, dt * 120f, Space.Self);
                if (bhLight != null) bhLight.intensity = 6.5f + Mathf.Sin(elapsed * 22f) * 1.8f;

                if (impacted)
                {
                    pos = impactPoint;
                    blackHole.transform.position = pos;
                    break;
                }

                pos = nextPos;
                blackHole.transform.position = pos;
                yield return null;
            }

            // Phase 3: 2-Stage Void Detonation (Implosion -> Supernova Explosion)
            yield return StartCoroutine(NovaBombDetonationRoutine(blackHole, pos, directHitCol, directDamage, splashDamage, explosionRadius));
        }

        private IEnumerator NovaBombDetonationRoutine(GameObject blackHole, Vector3 center, Collider directHitCol, float directDamage, float splashDamage, float explosionRadius)
        {
            // STAGE 1: IMPLOSION (~0.18s) — rapid compression + inward gravity ring + tugging nearby non-boss enemies inward
            const float implosionDuration = 0.18f;
            Vector3 initialScale = blackHole != null ? blackHole.transform.localScale : Vector3.one;
            Light bhLight = blackHole != null ? blackHole.GetComponent<Light>() : null;

            GameObject gravityRing = BuildSegmentedRing("ImplosionGravityRing", null, 1.0f, 0.08f, 20,
                CreateAdditiveColorMaterial(new Color(0.82f, 0.28f, 1.0f, 0.92f))).gameObject;
            gravityRing.transform.position = center;
            gravityRing.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            // Gather nearby non-boss enemies to tug gently inward during the 0.18s implosion
            List<Transform> tugTargets = new List<Transform>();
            Collider[] pullCols = Physics.OverlapSphere(center, explosionRadius * 1.05f);
            HashSet<Transform> seenPull = new HashSet<Transform>();
            for (int i = 0; i < pullCols.Length; i++)
            {
                Collider col = pullCols[i];
                if (col == null) continue;
                if (_player != null && col.transform.IsChildOf(_player.transform)) continue;
                if (col.GetComponentInParent<CrystalBeastBoss>() != null) continue; // never yank boss

                CrystalStalkerEnemy stalker = col.GetComponentInParent<CrystalStalkerEnemy>();
                if (stalker != null && !stalker.isDead && seenPull.Add(stalker.transform))
                {
                    tugTargets.Add(stalker.transform);
                    continue;
                }

                IAstralDamageable dmg = col.GetComponentInParent<IAstralDamageable>();
                if (dmg != null && !dmg.IsDead && dmg.DamageTransform != null && seenPull.Add(dmg.DamageTransform))
                {
                    tugTargets.Add(dmg.DamageTransform);
                }
            }

            float elapsed = 0f;
            while (elapsed < implosionDuration)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                float t = Mathf.Clamp01(elapsed / implosionDuration);

                if (blackHole != null)
                {
                    float compress = Mathf.Lerp(1.15f, 0.14f, t * t);
                    blackHole.transform.localScale = initialScale * compress;
                }
                if (gravityRing != null)
                {
                    float ringRadius = Mathf.Lerp(explosionRadius * 0.85f, 0.35f, t);
                    gravityRing.transform.localScale = Vector3.one * ringRadius;
                    gravityRing.transform.Rotate(0f, 0f, dt * 420f, Space.Self);
                }
                if (bhLight != null)
                {
                    bhLight.intensity = Mathf.Lerp(6f, 18f, t);
                    bhLight.color = Color.Lerp(new Color(0.65f, 0.15f, 1f), new Color(1f, 0.82f, 1f), t);
                }

                // Gentle inward gravitational pull on non-boss enemies
                for (int i = 0; i < tugTargets.Count; i++)
                {
                    Transform tt = tugTargets[i];
                    if (tt == null) continue;
                    Vector3 toCenter = center - tt.position;
                    toCenter.y = 0f;
                    float dist = toCenter.magnitude;
                    if (dist > 1.2f)
                    {
                        Vector3 step = toCenter.normalized * (Mathf.Min(dist - 1.0f, 8.5f * dt));
                        CharacterController cc = tt.GetComponent<CharacterController>();
                        if (cc != null && cc.enabled)
                        {
                            cc.Move(step);
                        }
                        else
                        {
                            tt.position += step;
                        }
                    }
                }

                yield return null;
            }

            if (gravityRing != null) Destroy(gravityRing);
            if (blackHole != null) Destroy(blackHole);

            // STAGE 2: SUPERNOVA EXPLOSION
            PersonaAudioDirector.PlayPartBreakStinger();
            AudioManager.PlayShieldBreak();
            HitFeelSystem.TriggerHitStop(0.055f, 0.12f);
            HitFeelSystem.TriggerCameraShake(0.42f, 0.45f);
            HitFeelSystem.TriggerCameraKick(0.32f, 0.24f);

            AstralVFX.SpawnMagicNovaBurst(center, explosionRadius);
            StartCoroutine(SupernovaVisualRoutine(center, explosionRadius));
            SpawnSupernovaShardBurst(center, explosionRadius);

            // Apply massive Direct (260) + Splash (160) Void AoE Damage
            ApplyNovaBombDamage(center, directHitCol, directDamage, splashDamage, explosionRadius);

            // Scatter 4 mini seeker Void bolts outward that home in on nearby enemies!
            for (int i = 0; i < 4; i++)
            {
                float angle = (i * 90f + Random.Range(-18f, 18f)) * Mathf.Deg2Rad;
                Vector3 boltDir = new Vector3(Mathf.Cos(angle), Random.Range(0.38f, 0.65f), Mathf.Sin(angle)).normalized;
                StartCoroutine(VoidSeekerBoltRoutine(center + Vector3.up * 0.45f, boltDir, splashDamage * 0.25f));
            }
        }

        private void ApplyNovaBombDamage(Vector3 center, Collider directHitCol, float directDamage, float splashDamage, float radius)
        {
            Collider[] hits = Physics.OverlapSphere(center, radius);
            HashSet<CrystalBeastBoss> bossesHit = new HashSet<CrystalBeastBoss>();
            HashSet<CrystalStalkerEnemy> stalkersHit = new HashSet<CrystalStalkerEnemy>();
            HashSet<BreakableBossPart> partsHit = new HashSet<BreakableBossPart>();
            HashSet<IAstralDamageable> damageablesHit = new HashSet<IAstralDamageable>();
            HashSet<DestructibleCrystalProp> crystalsHit = new HashSet<DestructibleCrystalProp>();
            HashSet<ExplosiveBarrel> barrelsHit = new HashSet<ExplosiveBarrel>();

            // Identify direct-hit targets so they receive the full directDamage (260) instead of splashDamage (160)
            CrystalBeastBoss directBoss = directHitCol != null ? directHitCol.GetComponentInParent<CrystalBeastBoss>() : null;
            CrystalStalkerEnemy directStalker = directHitCol != null ? directHitCol.GetComponentInParent<CrystalStalkerEnemy>() : null;
            BreakableBossPart directPart = directHitCol != null ? directHitCol.GetComponentInParent<BreakableBossPart>() : null;
            IAstralDamageable directDmg = directHitCol != null ? directHitCol.GetComponentInParent<IAstralDamageable>() : null;

            bool anyMonsterHit = false;

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i];
                if (col == null) continue;
                if (_player != null && col.transform.IsChildOf(_player.transform)) continue;

                ExplosiveBarrel barrel = col.GetComponentInParent<ExplosiveBarrel>();
                if (barrel != null && !barrel.IsDetonated && barrelsHit.Add(barrel))
                {
                    barrel.TakeDamage(splashDamage, center);
                    continue;
                }

                DestructibleCrystalProp crystal = col.GetComponentInParent<DestructibleCrystalProp>();
                if (crystal != null && !crystal.IsShattered && crystalsHit.Add(crystal))
                {
                    crystal.TakeDamage(splashDamage, center);
                    continue;
                }

                BreakableBossPart part = col.GetComponentInParent<BreakableBossPart>();
                if (part != null && !part.isBroken && partsHit.Add(part))
                {
                    float dmg = (part == directPart) ? directDamage : splashDamage * 0.85f;
                    Vector3 pd = part.transform.position - center;
                    HitFeelSystem.SetPendingHit(part.transform.position, pd.sqrMagnitude > 0.001f ? pd.normalized : Vector3.forward, HitFeelKind.Nova);
                    part.TakePartDamage(dmg, part == directPart);
                    HitFeelSystem.ClearPendingHit();
                    PrototypeHUD.SpawnDamageNumber(part.transform.position + Vector3.up * 0.3f, dmg, true);
                    anyMonsterHit = true;
                }

                CrystalStalkerEnemy stalker = col.GetComponentInParent<CrystalStalkerEnemy>();
                if (stalker != null && !stalker.isDead && stalkersHit.Add(stalker))
                {
                    bool isDirect = stalker == directStalker;
                    float dmg = isDirect ? directDamage : splashDamage;
                    Vector3 sd = stalker.transform.position - center;
                    sd.y = 0f;
                    HitFeelSystem.SetPendingHit(stalker.transform.position + Vector3.up * 0.6f, sd.sqrMagnitude > 0.001f ? sd.normalized : Vector3.forward, HitFeelKind.Nova);
                    stalker.TakeDamage(dmg, isDirect);
                    HitFeelSystem.ClearPendingHit();
                    PrototypeHUD.SpawnDamageNumber(stalker.transform.position + Vector3.up * 1.2f, dmg, isDirect);
                    IAstralDamageable asDmg = stalker.GetComponent<IAstralDamageable>();
                    if (asDmg != null) damageablesHit.Add(asDmg);
                    anyMonsterHit = true;
                    continue;
                }

                CrystalBeastBoss boss = col.GetComponentInParent<CrystalBeastBoss>();
                if (boss != null && !boss.isDead && bossesHit.Add(boss))
                {
                    bool isDirect = boss == directBoss;
                    float dmg = isDirect ? directDamage : splashDamage;
                    Vector3 bd = boss.transform.position - center;
                    bd.y = 0f;
                    bd = bd.sqrMagnitude > 0.001f ? bd.normalized : Vector3.forward;
                    HitFeelSystem.SetPendingHit(boss.transform.position + Vector3.up * 1.3f - bd * 1.2f, bd, HitFeelKind.Nova);
                    boss.TakeBodyDamage(dmg, isDirect);
                    HitFeelSystem.ClearPendingHit();
                    boss.ApplyStagger(2.2f);
                    PrototypeHUD.SpawnDamageNumber(boss.transform.position + Vector3.up * 2.2f, dmg, isDirect);
                    IAstralDamageable asDmg = boss.GetComponent<IAstralDamageable>();
                    if (asDmg != null) damageablesHit.Add(asDmg);
                    anyMonsterHit = true;
                    continue;
                }

                IAstralDamageable dmgTarget = col.GetComponentInParent<IAstralDamageable>();
                if (dmgTarget != null && !dmgTarget.IsDead && damageablesHit.Add(dmgTarget))
                {
                    bool isDirect = dmgTarget == directDmg;
                    float dmg = isDirect ? directDamage : splashDamage;
                    Vector3 targetPos = dmgTarget.DamageTransform != null ? dmgTarget.DamageTransform.position : col.bounds.center;
                    Vector3 td = targetPos - center;
                    td.y = 0f;
                    Vector3 dir = td.sqrMagnitude > 0.001f ? td.normalized : Vector3.forward;
                    HitFeelSystem.SetPendingHit(targetPos + Vector3.up * 0.6f, dir, HitFeelKind.Nova);
                    dmgTarget.TakeDamage(dmg, isDirect);
                    HitFeelSystem.ClearPendingHit();
                    PrototypeHUD.SpawnDamageNumber(targetPos + Vector3.up * 1.3f, dmg, isDirect);
                    anyMonsterHit = true;
                }
            }

            if (anyMonsterHit)
            {
                AudioManager.PlayHitmarker(true);
                PrototypeHUD.NotifyHit(true);
                HitFeelSystem.ConfirmMonsterHit(HitFeelKind.Nova, transform.forward);
            }
        }

        private IEnumerator SupernovaVisualRoutine(Vector3 center, float radius)
        {
            // Inner bright magenta flash sphere
            GameObject innerSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            innerSphere.name = "NovaSupernovaInner";
            Destroy(innerSphere.GetComponent<Collider>());
            innerSphere.transform.position = center;
            Material innerMat = CreateAdditiveColorMaterial(new Color(1.0f, 0.52f, 1.0f, 0.95f));
            Renderer innerR = innerSphere.GetComponent<Renderer>();
            if (innerR != null)
            {
                innerR.material = innerMat;
                innerR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            // Outer dark-violet shockwave dome
            GameObject outerSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            outerSphere.name = "NovaSupernovaOuter";
            Destroy(outerSphere.GetComponent<Collider>());
            outerSphere.transform.position = center;
            Material outerMat = CreateAdditiveColorMaterial(new Color(0.54f, 0.12f, 1.0f, 0.72f));
            Renderer outerR = outerSphere.GetComponent<Renderer>();
            if (outerR != null)
            {
                outerR.material = outerMat;
                outerR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            // Horizontal shockwave ring
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "NovaShockwaveRing";
            Destroy(ring.GetComponent<Collider>());
            ring.transform.position = center + Vector3.up * 0.15f;
            Material ringMat = CreateAdditiveColorMaterial(new Color(0.88f, 0.34f, 1.0f, 0.90f));
            Renderer ringR = ring.GetComponent<Renderer>();
            if (ringR != null)
            {
                ringR.material = ringMat;
                ringR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            Light flash = outerSphere.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = new Color(0.82f, 0.30f, 1.0f);
            flash.range = radius * 2.4f;
            flash.intensity = 16f;

            const float duration = 0.65f;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float easeOut = 1f - (1f - t) * (1f - t) * (1f - t);

                float innerScale = Mathf.Lerp(0.8f, radius * 1.15f, easeOut);
                float outerScale = Mathf.Lerp(1.0f, radius * 2.0f, easeOut);
                float ringDiameter = Mathf.Lerp(1.4f, radius * 2.35f, easeOut);

                innerSphere.transform.localScale = Vector3.one * innerScale;
                outerSphere.transform.localScale = Vector3.one * outerScale;
                ring.transform.localScale = new Vector3(ringDiameter, 0.08f, ringDiameter);

                SetMaterialColor(innerMat, new Color(1.0f, 0.52f, 1.0f, (1f - t) * (1f - t) * 0.95f));
                SetMaterialColor(outerMat, new Color(0.54f, 0.12f, 1.0f, (1f - t) * 0.65f));
                SetMaterialColor(ringMat, new Color(0.88f, 0.34f, 1.0f, (1f - t) * 0.88f));
                flash.intensity = Mathf.Lerp(16f, 0f, t);

                yield return null;
            }

            Destroy(innerSphere);
            Destroy(outerSphere);
            Destroy(ring);
            Destroy(innerMat);
            Destroy(outerMat);
            Destroy(ringMat);
        }

        private IEnumerator VoidSeekerBoltRoutine(Vector3 startPos, Vector3 initialDir, float damage)
        {
            GameObject bolt = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bolt.name = "NovaSeekerBolt";
            Destroy(bolt.GetComponent<Collider>());
            bolt.transform.position = startPos;
            bolt.transform.localScale = Vector3.one * 0.24f;

            Material boltMat = CreateAdditiveColorMaterial(new Color(0.92f, 0.36f, 1.0f, 0.98f));
            Renderer r = bolt.GetComponent<Renderer>();
            if (r != null)
            {
                r.material = boltMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            TrailRenderer tr = bolt.AddComponent<TrailRenderer>();
            tr.time = 0.28f;
            tr.startWidth = 0.22f;
            tr.endWidth = 0.02f;
            tr.material = AstralVFX.GetAdditiveParticleMaterial();
            tr.startColor = new Color(0.96f, 0.44f, 1.0f, 0.95f);
            tr.endColor = new Color(0.45f, 0.08f, 0.92f, 0f);

            Vector3 pos = startPos;
            Vector3 vel = initialDir.normalized * 13.5f;
            float elapsed = 0f;
            const float maxLife = 1.6f;

            while (elapsed < maxLife && bolt != null)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                elapsed += dt;

                // Brief outward scatter (0.22s), then aggressive homing to nearest enemy within 16m
                if (elapsed > 0.20f)
                {
                    Transform target = FindBestHomingEnemy(pos, vel.normalized, 16f, -1f);
                    if (target != null)
                    {
                        Vector3 desired = (target.position + Vector3.up * 0.85f - pos).normalized * 18.5f;
                        vel = Vector3.Lerp(vel, desired, dt * 8.5f);
                    }
                    else
                    {
                        vel += Vector3.down * (9.5f * dt);
                    }
                }

                Vector3 step = vel * dt;
                float dist = step.magnitude;
                if (dist > 0.001f && Physics.Raycast(pos, step / dist, out RaycastHit hit, dist + 0.22f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (_player == null || !hit.collider.transform.IsChildOf(_player.transform))
                    {
                        pos = hit.point;
                        ApplySeekerMiniBlast(pos, damage);
                        break;
                    }
                }

                pos += step;
                bolt.transform.position = pos;
                yield return null;
            }

            if (bolt != null) Destroy(bolt);
            if (boltMat != null) Destroy(boltMat);
        }

        private void ApplySeekerMiniBlast(Vector3 center, float damage)
        {
            Collider[] cols = Physics.OverlapSphere(center, 2.6f);
            HashSet<IAstralDamageable> hitSet = new HashSet<IAstralDamageable>();
            HashSet<CrystalBeastBoss> bosses = new HashSet<CrystalBeastBoss>();
            HashSet<CrystalStalkerEnemy> stalkers = new HashSet<CrystalStalkerEnemy>();

            for (int i = 0; i < cols.Length; i++)
            {
                Collider c = cols[i];
                if (c == null) continue;
                if (_player != null && c.transform.IsChildOf(_player.transform)) continue;

                CrystalStalkerEnemy st = c.GetComponentInParent<CrystalStalkerEnemy>();
                if (st != null && !st.isDead && stalkers.Add(st))
                {
                    st.TakeDamage(damage, false);
                    PrototypeHUD.SpawnDamageNumber(st.transform.position + Vector3.up * 1.1f, damage, false);
                    IAstralDamageable asD = st.GetComponent<IAstralDamageable>();
                    if (asD != null) hitSet.Add(asD);
                    continue;
                }

                CrystalBeastBoss boss = c.GetComponentInParent<CrystalBeastBoss>();
                if (boss != null && !boss.isDead && bosses.Add(boss))
                {
                    boss.TakeBodyDamage(damage, false);
                    PrototypeHUD.SpawnDamageNumber(boss.transform.position + Vector3.up * 1.8f, damage, false);
                    IAstralDamageable asD = boss.GetComponent<IAstralDamageable>();
                    if (asD != null) hitSet.Add(asD);
                    continue;
                }

                IAstralDamageable d = c.GetComponentInParent<IAstralDamageable>();
                if (d != null && !d.IsDead && hitSet.Add(d))
                {
                    d.TakeDamage(damage, false);
                    Vector3 p = d.DamageTransform != null ? d.DamageTransform.position : center;
                    PrototypeHUD.SpawnDamageNumber(p + Vector3.up * 1.0f, damage, false);
                }
            }

            StartCoroutine(QuickRingPulseRoutine(center, new Color(0.86f, 0.32f, 1.0f, 0.85f), 2.8f, 0.28f));
        }

        // =====================================================================
        // 2. SOLAR GRENADE ([Q]) — Molten Orb -> 4-Second Solar Sunspot Vortex
        // =====================================================================
        public void CastSolarGrenade(float impactDamage, float impactRadius, System.Action<Vector3> onImpactDamage)
        {
            EnsureRigsBuilt();

            // Molten fire orb conjured in the palm
            GameObject moltenOrb = BuildSolarOrbVisual("SolarGrenade_MoltenOrb");
            moltenOrb.transform.position = GetCurrentPalmWorldPosition();

            StartCastAnimation(
                MagicElement.Solar,
                0.18f, // Phase 1: Raise & Conjure molten orb
                0.12f, // Phase 2: Hurl forward
                0.30f, // Phase 3: Lower
                2.0f,
                2.4f,
                (origin, aimDir) =>
                {
                    Vector3 launchVel = aimDir.normalized * 20.5f + Vector3.up * 5.2f;
                    if (moltenOrb != null)
                    {
                        moltenOrb.transform.position = origin + aimDir * 0.20f;
                        moltenOrb.transform.localScale = Vector3.one * 0.28f;
                        TrailRenderer orbTr = moltenOrb.GetComponent<TrailRenderer>();
                        if (orbTr != null)
                        {
                            orbTr.Clear();
                            orbTr.emitting = true;
                        }
                    }
                    AudioManager.PlayJumpJet();
                    HitFeelSystem.TriggerCameraKick(0.10f, 0.12f);
                    StartCoroutine(SolarGrenadeFlightRoutine(moltenOrb, origin + aimDir * 0.20f, launchVel, impactDamage, impactRadius, onImpactDamage));
                },
                moltenOrb,
                0.65f);
        }

        private GameObject BuildSolarOrbVisual(string name)
        {
            GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name = name;
            Destroy(orb.GetComponent<Collider>());
            orb.transform.localScale = Vector3.one * 0.24f;

            Material coreMat = CreateLitMaterial(new Color(1.0f, 0.62f, 0.10f), 0.2f, 0.9f, new Color(1.0f, 0.65f, 0.14f) * 4.5f);
            Renderer r = orb.GetComponent<Renderer>();
            if (r != null)
            {
                r.material = coreMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            // Outer glowing corona shell
            GameObject corona = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            corona.name = "SolarCorona";
            Destroy(corona.GetComponent<Collider>());
            corona.transform.SetParent(orb.transform, false);
            corona.transform.localScale = Vector3.one * 1.55f;
            Renderer cr = corona.GetComponent<Renderer>();
            if (cr != null)
            {
                cr.material = CreateAdditiveColorMaterial(new Color(1.0f, 0.42f, 0.06f, 0.45f));
                cr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            Light pt = orb.AddComponent<Light>();
            pt.type = LightType.Point;
            pt.color = new Color(1.0f, 0.56f, 0.12f);
            pt.range = 8.0f;
            pt.intensity = 5.5f;

            TrailRenderer tr = orb.AddComponent<TrailRenderer>();
            tr.emitting = false;
            tr.time = 0.34f;
            tr.startWidth = 0.26f;
            tr.endWidth = 0.02f;
            tr.material = AstralVFX.GetAdditiveParticleMaterial();
            tr.startColor = new Color(1.0f, 0.78f, 0.20f, 0.95f);
            tr.endColor = new Color(1.0f, 0.24f, 0.02f, 0f);

            return orb;
        }

        private IEnumerator SolarGrenadeFlightRoutine(GameObject orb, Vector3 startPos, Vector3 initialVelocity, float impactDamage, float impactRadius, System.Action<Vector3> onImpactDamage)
        {
            Vector3 pos = startPos;
            Vector3 vel = initialVelocity;
            float elapsed = 0f;
            const float maxFlight = 2.6f;

            while (elapsed < maxFlight && orb != null)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                elapsed += dt;
                vel += Vector3.down * (19.5f * dt);
                Vector3 next = pos + vel * dt;
                Vector3 delta = next - pos;
                float dist = delta.magnitude;

                if (dist > 0.001f && Physics.Raycast(pos, delta / dist, out RaycastHit hit, dist + 0.16f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (_player == null || !hit.collider.transform.IsChildOf(_player.transform))
                    {
                        pos = hit.point + hit.normal * 0.08f;
                        break;
                    }
                }

                pos = next;
                orb.transform.position = pos;
                orb.transform.Rotate(dt * 240f, dt * 360f, 0f, Space.Self);
                yield return null;
            }

            if (orb != null) Destroy(orb);

            // Initial Solar explosion
            HitFeelSystem.TriggerCameraShake(0.22f, 0.24f);
            AudioManager.PlayShieldBreak();
            if (onImpactDamage != null) onImpactDamage(pos);

            // Spawn persistent 4-second Solar Sunspot Vortex!
            StartCoroutine(SolarSunspotVortexRoutine(pos, Mathf.Max(4.2f, impactRadius * 0.88f), Mathf.Max(14f, impactDamage * 0.22f)));
        }

        private IEnumerator SolarSunspotVortexRoutine(Vector3 center, float radius, float burnDamagePerTick)
        {
            // Snap gently to ground if hovering slightly above terrain
            if (Physics.Raycast(center + Vector3.up * 0.8f, Vector3.down, out RaycastHit groundHit, 4.0f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (_player == null || !groundHit.collider.transform.IsChildOf(_player.transform))
                {
                    center = groundHit.point + Vector3.up * 0.06f;
                }
            }

            GameObject root = new GameObject("SolarSunspotVortex");
            root.transform.position = center;

            Material outerRingMat = CreateAdditiveColorMaterial(new Color(1.0f, 0.42f, 0.06f, 0.88f));
            Material innerRingMat = CreateAdditiveColorMaterial(new Color(1.0f, 0.78f, 0.18f, 0.92f));
            Material coreMat = CreateAdditiveColorMaterial(new Color(1.0f, 0.50f, 0.08f, 0.42f));

            Transform outerRing = BuildSegmentedRing("SunspotOuterRing", root.transform, radius * 0.85f, 0.16f, 18, outerRingMat);
            outerRing.localRotation = Quaternion.Euler(90f, 0f, 0f);
            outerRing.localPosition = Vector3.up * 0.08f;

            Transform innerRing = BuildSegmentedRing("SunspotInnerRing", root.transform, radius * 0.48f, 0.12f, 14, innerRingMat);
            innerRing.localRotation = Quaternion.Euler(90f, 0f, 0f);
            innerRing.localPosition = Vector3.up * 0.16f;

            GameObject coreDisc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            coreDisc.name = "SunspotCoreDisc";
            Destroy(coreDisc.GetComponent<Collider>());
            coreDisc.transform.SetParent(root.transform, false);
            coreDisc.transform.localPosition = Vector3.up * 0.04f;
            coreDisc.transform.localScale = new Vector3(radius * 1.45f, 0.03f, radius * 1.45f);
            Renderer coreR = coreDisc.GetComponent<Renderer>();
            if (coreR != null)
            {
                coreR.material = coreMat;
                coreR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            Light sunLight = root.AddComponent<Light>();
            sunLight.type = LightType.Point;
            sunLight.color = new Color(1.0f, 0.52f, 0.10f);
            sunLight.range = radius * 2.2f;
            sunLight.intensity = 6.5f;

            // Rising lava ember column
            SpawnSunspotEmbers(root.transform, radius * 0.78f, 4.0f);

            const float duration = 4.0f;
            const float tickInterval = 0.5f;
            float elapsed = 0f;
            float nextTick = 0.45f;

            while (elapsed < duration)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                float t = Mathf.Clamp01(elapsed / duration);
                float fade = t > 0.80f ? (1f - (t - 0.80f) / 0.20f) : 1f;

                outerRing.Rotate(0f, 0f, dt * 150f, Space.Self);
                innerRing.Rotate(0f, 0f, -dt * 240f, Space.Self);
                sunLight.intensity = (5.8f + Mathf.Sin(elapsed * 16f) * 1.5f) * fade;

                SetMaterialColor(outerRingMat, new Color(1.0f, 0.42f, 0.06f, 0.88f * fade));
                SetMaterialColor(innerRingMat, new Color(1.0f, 0.78f, 0.18f, 0.92f * fade));
                SetMaterialColor(coreMat, new Color(1.0f, 0.50f, 0.08f, 0.42f * fade));

                if (elapsed >= nextTick && elapsed < duration - 0.05f)
                {
                    nextTick += tickInterval;
                    ApplySolarBurnTick(center, radius, burnDamagePerTick);
                }

                yield return null;
            }

            Destroy(root);
            Destroy(outerRingMat);
            Destroy(innerRingMat);
            Destroy(coreMat);
        }

        private void ApplySolarBurnTick(Vector3 center, float radius, float burnDmg)
        {
            Collider[] cols = Physics.OverlapSphere(center, radius);
            HashSet<IAstralDamageable> hitSet = new HashSet<IAstralDamageable>();
            HashSet<CrystalBeastBoss> bosses = new HashSet<CrystalBeastBoss>();
            HashSet<CrystalStalkerEnemy> stalkers = new HashSet<CrystalStalkerEnemy>();

            for (int i = 0; i < cols.Length; i++)
            {
                Collider c = cols[i];
                if (c == null) continue;
                if (_player != null && c.transform.IsChildOf(_player.transform)) continue;

                CrystalStalkerEnemy st = c.GetComponentInParent<CrystalStalkerEnemy>();
                if (st != null && !st.isDead && stalkers.Add(st))
                {
                    st.TakeDamage(burnDmg, false);
                    PrototypeHUD.SpawnDamageNumber(st.transform.position + Vector3.up * 1.15f, burnDmg, false);
                    IAstralDamageable asD = st.GetComponent<IAstralDamageable>();
                    if (asD != null) hitSet.Add(asD);
                    continue;
                }

                CrystalBeastBoss boss = c.GetComponentInParent<CrystalBeastBoss>();
                if (boss != null && !boss.isDead && bosses.Add(boss))
                {
                    boss.TakeBodyDamage(burnDmg, false);
                    PrototypeHUD.SpawnDamageNumber(boss.transform.position + Vector3.up * 2.0f, burnDmg, false);
                    IAstralDamageable asD = boss.GetComponent<IAstralDamageable>();
                    if (asD != null) hitSet.Add(asD);
                    continue;
                }

                IAstralDamageable d = c.GetComponentInParent<IAstralDamageable>();
                if (d != null && !d.IsDead && hitSet.Add(d))
                {
                    d.TakeDamage(burnDmg, false);
                    Vector3 p = d.DamageTransform != null ? d.DamageTransform.position : center;
                    PrototypeHUD.SpawnDamageNumber(p + Vector3.up * 1.1f, burnDmg, false);
                }
            }
        }

        // =====================================================================
        // 3. OVERCLOCK SURGE ([E]) — Arc Lightning Shockwave & Weapon Supercharge
        // =====================================================================
        public void CastOverclockSurge(float duration, Transform fpWeaponPivot, Transform tpWeaponMount)
        {
            EnsureRigsBuilt();

            StartCastAnimation(
                MagicElement.Arc,
                0.15f, // crisp hand snap charge
                0.12f,
                0.28f,
                1.8f,
                3.0f,
                (origin, aimDir) =>
                {
                    Vector3 burstCenter = transform.position + Vector3.up * 1.0f;
                    HitFeelSystem.TriggerCameraShake(0.18f, 0.22f);
                    StartCoroutine(ArcShockwaveRoutine(burstCenter, 6.5f));
                    ApplyArcShockwaveZap(burstCenter, 6.5f, 35f);
                });

            // Wrap animated electric Arc lightning arcs around the active weapon for the buff duration!
            if (_weaponArcRoutine != null)
            {
                StopCoroutine(_weaponArcRoutine);
                _weaponArcRoutine = null;
            }
            _weaponArcRoutine = StartCoroutine(WeaponElectricArcsRoutine(duration, fpWeaponPivot, tpWeaponMount));
        }

        private IEnumerator ArcShockwaveRoutine(Vector3 center, float radius)
        {
            // Expanding cyan-gold Arc ring
            StartCoroutine(QuickRingPulseRoutine(center, new Color(0.20f, 0.94f, 1.0f, 0.95f), radius * 2.0f, 0.42f));
            StartCoroutine(QuickRingPulseRoutine(center + Vector3.up * 0.25f, new Color(1.0f, 0.88f, 0.30f, 0.85f), radius * 1.65f, 0.36f));

            // 8 jagged radial lightning bolts shooting outward
            List<LineRenderer> bolts = new List<LineRenderer>();
            Material boltMat = CreateAdditiveColorMaterial(new Color(0.45f, 0.96f, 1.0f, 0.95f));
            for (int i = 0; i < 8; i++)
            {
                GameObject go = new GameObject($"ArcShockBolt_{i}");
                LineRenderer lr = go.AddComponent<LineRenderer>();
                lr.material = boltMat;
                lr.positionCount = 7;
                lr.startWidth = 0.09f;
                lr.endWidth = 0.02f;
                lr.useWorldSpace = true;
                lr.startColor = new Color(1.0f, 0.94f, 0.45f, 1f);
                lr.endColor = new Color(0.16f, 0.92f, 1.0f, 0.9f);
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                bolts.Add(lr);
            }

            const float dur = 0.36f;
            float elapsed = 0f;
            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / dur);
                float curR = Mathf.Lerp(0.6f, radius, 1f - (1f - t) * (1f - t));

                for (int i = 0; i < bolts.Count; i++)
                {
                    LineRenderer lr = bolts[i];
                    if (lr == null) continue;
                    float ang = (i / (float)bolts.Count) * Mathf.PI * 2f + t * 0.6f;
                    Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    Vector3 perp = new Vector3(-dir.z, 0f, dir.x);

                    for (int p = 0; p < 7; p++)
                    {
                        float frac = p / 6f;
                        float jitter = (p == 0 || p == 6) ? 0f : Random.Range(-0.42f, 0.42f);
                        float yJitter = (p == 0 || p == 6) ? 0f : Random.Range(-0.28f, 0.38f);
                        lr.SetPosition(p, center + dir * (curR * frac) + perp * jitter + Vector3.up * yJitter);
                    }
                    lr.startWidth = Mathf.Lerp(0.09f, 0.0f, t);
                    lr.endWidth = Mathf.Lerp(0.03f, 0.0f, t);
                }
                yield return null;
            }

            for (int i = 0; i < bolts.Count; i++)
            {
                if (bolts[i] != null) Destroy(bolts[i].gameObject);
            }
            Destroy(boltMat);
        }

        private void ApplyArcShockwaveZap(Vector3 center, float radius, float damage)
        {
            Collider[] cols = Physics.OverlapSphere(center, radius);
            HashSet<IAstralDamageable> hitSet = new HashSet<IAstralDamageable>();
            HashSet<CrystalBeastBoss> bosses = new HashSet<CrystalBeastBoss>();
            HashSet<CrystalStalkerEnemy> stalkers = new HashSet<CrystalStalkerEnemy>();
            bool hitAny = false;

            for (int i = 0; i < cols.Length; i++)
            {
                Collider c = cols[i];
                if (c == null) continue;
                if (_player != null && c.transform.IsChildOf(_player.transform)) continue;

                CrystalStalkerEnemy st = c.GetComponentInParent<CrystalStalkerEnemy>();
                if (st != null && !st.isDead && stalkers.Add(st))
                {
                    st.TakeDamage(damage, false);
                    HitFeelSystem.FlashRenderers(st.gameObject, new Color(0.28f, 0.94f, 1.0f), 0.22f);
                    PrototypeHUD.SpawnDamageNumber(st.transform.position + Vector3.up * 1.15f, damage, false);
                    IAstralDamageable asD = st.GetComponent<IAstralDamageable>();
                    if (asD != null) hitSet.Add(asD);
                    hitAny = true;
                    continue;
                }

                CrystalBeastBoss boss = c.GetComponentInParent<CrystalBeastBoss>();
                if (boss != null && !boss.isDead && bosses.Add(boss))
                {
                    boss.TakeBodyDamage(damage, false);
                    boss.ApplyStagger(0.8f);
                    PrototypeHUD.SpawnDamageNumber(boss.transform.position + Vector3.up * 2.0f, damage, false);
                    IAstralDamageable asD = boss.GetComponent<IAstralDamageable>();
                    if (asD != null) hitSet.Add(asD);
                    hitAny = true;
                    continue;
                }

                IAstralDamageable d = c.GetComponentInParent<IAstralDamageable>();
                if (d != null && !d.IsDead && hitSet.Add(d))
                {
                    d.TakeDamage(damage, false);
                    Vector3 p = d.DamageTransform != null ? d.DamageTransform.position : center;
                    PrototypeHUD.SpawnDamageNumber(p + Vector3.up * 1.1f, damage, false);
                    hitAny = true;
                }
            }

            if (hitAny)
            {
                AudioManager.PlayHitmarker(false);
                PrototypeHUD.NotifyHit(false);
            }
        }

        private IEnumerator WeaponElectricArcsRoutine(float duration, Transform fpWeaponPivot, Transform tpWeaponMount)
        {
            Material arcMat = CreateAdditiveColorMaterial(new Color(0.32f, 0.94f, 1.0f, 0.95f));
            LineRenderer[] arcs = new LineRenderer[2];
            for (int i = 0; i < 2; i++)
            {
                GameObject go = new GameObject($"OverclockWeaponArc_{i}");
                LineRenderer lr = go.AddComponent<LineRenderer>();
                lr.material = arcMat;
                lr.positionCount = 6;
                lr.startWidth = 0.018f;
                lr.endWidth = 0.008f;
                lr.useWorldSpace = true;
                lr.startColor = i == 0 ? new Color(0.24f, 0.94f, 1.0f, 0.95f) : new Color(1.0f, 0.88f, 0.30f, 0.95f);
                lr.endColor = i == 0 ? new Color(1.0f, 0.92f, 0.40f, 0.85f) : new Color(0.20f, 0.92f, 1.0f, 0.85f);
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                arcs[i] = lr;
            }

            float elapsed = 0f;
            while (elapsed < duration && _player != null && !_player.isDead)
            {
                elapsed += Time.deltaTime;
                Transform anchor = (_player.IsFirstPerson && fpWeaponPivot != null && fpWeaponPivot.gameObject.activeInHierarchy)
                    ? fpWeaponPivot
                    : tpWeaponMount;

                bool show = anchor != null && GameMenuManager.IsGameplayActive;
                for (int i = 0; i < arcs.Length; i++)
                {
                    if (arcs[i] == null) continue;
                    arcs[i].enabled = show;
                    if (!show) continue;

                    float len = _player.IsFirstPerson ? 0.38f : 0.52f;
                    float jitterAmp = _player.IsFirstPerson ? 0.036f : 0.055f;
                    Vector3 baseStart = anchor.position - anchor.forward * (len * 0.25f);
                    Vector3 baseEnd = anchor.position + anchor.forward * (len * 0.85f);

                    for (int p = 0; p < 6; p++)
                    {
                        float frac = p / 5f;
                        Vector3 pt = Vector3.Lerp(baseStart, baseEnd, frac);
                        float phase = Time.time * 28f + i * 3.1f + p * 1.7f;
                        pt += anchor.right * (Mathf.Sin(phase) * jitterAmp + Random.Range(-jitterAmp * 0.5f, jitterAmp * 0.5f));
                        pt += anchor.up * (Mathf.Cos(phase * 1.3f) * jitterAmp + Random.Range(-jitterAmp * 0.5f, jitterAmp * 0.5f));
                        arcs[i].SetPosition(p, pt);
                    }
                }
                yield return null;
            }

            for (int i = 0; i < arcs.Length; i++)
            {
                if (arcs[i] != null) Destroy(arcs[i].gameObject);
            }
            Destroy(arcMat);
            _weaponArcRoutine = null;
        }

        // =====================================================================
        // 4. STEALTH BLINK / VOID DASH ([C]) — Departure & Arrival Void Rifts
        // =====================================================================
        public void CastVoidBlink(Vector3 departurePos, Vector3 arrivalPos)
        {
            EnsureRigsBuilt();

            // Crisp quick Void hand flick
            StartCastAnimation(
                MagicElement.Void,
                0.08f,
                0.10f,
                0.22f,
                1.5f,
                4.0f,
                null);

            StartCoroutine(VoidRiftPortalRoutine(departurePos + Vector3.up * 1.0f, true));
            StartCoroutine(VoidRiftPortalRoutine(arrivalPos + Vector3.up * 1.0f, false));
        }

        private IEnumerator VoidRiftPortalRoutine(Vector3 center, bool isDeparture)
        {
            GameObject root = new GameObject(isDeparture ? "VoidRift_Departure" : "VoidRift_Arrival");
            root.transform.position = center;

            Material ringMat = CreateAdditiveColorMaterial(isDeparture
                ? new Color(0.68f, 0.18f, 1.0f, 0.95f)
                : new Color(0.92f, 0.36f, 1.0f, 0.95f));

            Transform portalRing = BuildSegmentedRing("RiftRing", root.transform, 0.9f, 0.08f, 16, ringMat);
            portalRing.rotation = Quaternion.LookRotation(_player != null ? _player.transform.forward : Vector3.forward, Vector3.up);

            Light riftLight = root.AddComponent<Light>();
            riftLight.type = LightType.Point;
            riftLight.color = new Color(0.75f, 0.22f, 1.0f);
            riftLight.range = 6.5f;
            riftLight.intensity = 6.0f;

            SpawnVoidRiftMotes(center, isDeparture);

            const float dur = 0.42f;
            float elapsed = 0f;
            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / dur);

                float scale = isDeparture
                    ? Mathf.Lerp(1.25f, 0.08f, t * t)   // departure collapses inward
                    : Mathf.Lerp(0.18f, 1.55f, 1f - (1f - t) * (1f - t)); // arrival bursts outward

                portalRing.localScale = Vector3.one * scale;
                portalRing.Rotate(0f, 0f, Time.deltaTime * (isDeparture ? 360f : -420f), Space.Self);
                SetMaterialColor(ringMat, new Color(0.78f, 0.26f, 1.0f, (1f - t) * 0.95f));
                riftLight.intensity = Mathf.Lerp(6.0f, 0f, t);

                yield return null;
            }

            Destroy(root);
            Destroy(ringMat);
        }

        // =====================================================================
        // HELPERS: Homing Target Finder, Particles, Materials & Quick Rings
        // =====================================================================
        private Transform FindBestHomingEnemy(Vector3 origin, Vector3 forward, float maxRange, float minDot)
        {
            Collider[] cols = Physics.OverlapSphere(origin, maxRange);
            Transform best = null;
            float bestScore = float.MaxValue;

            for (int i = 0; i < cols.Length; i++)
            {
                Collider col = cols[i];
                if (col == null) continue;
                if (_player != null && col.transform.IsChildOf(_player.transform)) continue;

                Transform candidate = null;
                CrystalStalkerEnemy st = col.GetComponentInParent<CrystalStalkerEnemy>();
                if (st != null && !st.isDead)
                {
                    candidate = st.transform;
                }
                else
                {
                    CrystalBeastBoss boss = col.GetComponentInParent<CrystalBeastBoss>();
                    if (boss != null && !boss.isDead)
                    {
                        candidate = boss.transform;
                    }
                    else
                    {
                        IAstralDamageable dmg = col.GetComponentInParent<IAstralDamageable>();
                        if (dmg != null && !dmg.IsDead && dmg.DamageTransform != null)
                        {
                            candidate = dmg.DamageTransform;
                        }
                    }
                }

                if (candidate == null) continue;

                Vector3 toTarget = candidate.position + Vector3.up * 0.8f - origin;
                float dist = toTarget.magnitude;
                if (dist < 0.8f || dist > maxRange) continue;

                float dot = Vector3.Dot(forward, toTarget / dist);
                if (dot < minDot) continue;

                // Favor enemies closest to center of aim ray and nearer to projectile
                float score = dist * (1.35f - dot);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }

            return best;
        }

        private IEnumerator QuickRingPulseRoutine(Vector3 center, Color color, float maxDiameter, float duration)
        {
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "MagicPulseRing";
            Destroy(ring.GetComponent<Collider>());
            ring.transform.position = center;
            ring.transform.localScale = new Vector3(0.4f, 0.05f, 0.4f);

            Material mat = CreateAdditiveColorMaterial(color);
            Renderer r = ring.GetComponent<Renderer>();
            if (r != null)
            {
                r.material = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float d = Mathf.Lerp(0.4f, maxDiameter, 1f - (1f - t) * (1f - t));
                ring.transform.localScale = new Vector3(d, 0.05f, d);
                SetMaterialColor(mat, new Color(color.r, color.g, color.b, color.a * (1f - t)));
                yield return null;
            }

            Destroy(ring);
            Destroy(mat);
        }

        private void SpawnInwardChargeParticles(Transform parent, Color colA, Color colB, float duration)
        {
            GameObject go = new GameObject("ChargeVortexPS");
            go.transform.SetParent(parent, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = duration;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.20f, 0.34f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(-2.4f, -1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
            main.startColor = new ParticleSystem.MinMaxGradient(colA, colB);
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 48;

            var emission = ps.emission;
            emission.rateOverTime = 95f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.45f;

            ConfigureParticleRenderer(go);
            ps.Play();
            Destroy(go, duration + 0.5f);
        }

        private void SpawnGravitationalMotes(Transform parent, float radius)
        {
            GameObject go = new GameObject("GravityMotesPS");
            go.transform.SetParent(parent, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 4.0f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.50f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(-3.6f, -1.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.72f, 0.20f, 1.0f), new Color(1.0f, 0.48f, 1.0f));
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 60;

            var emission = ps.emission;
            emission.rateOverTime = 65f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius;

            ConfigureParticleRenderer(go);
            ps.Play();
        }

        private void SpawnSupernovaShardBurst(Vector3 center, float radius)
        {
            GameObject go = new GameObject("SupernovaShardsPS");
            go.transform.position = center;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.6f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(radius * 1.1f, radius * 2.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.52f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.95f, 0.36f, 1.0f), new Color(0.38f, 0.06f, 0.85f));
            main.gravityModifier = 0.35f;
            main.maxParticles = 120;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 85) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.45f;

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new GradientColorKey[] { new GradientColorKey(new Color(1f, 0.65f, 1f), 0f), new GradientColorKey(new Color(0.42f, 0.06f, 0.88f), 1f) },
                new GradientAlphaKey[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = g;

            ConfigureParticleRenderer(go);
            ps.Play();
            Destroy(go, 1.4f);
        }

        private void SpawnSunspotEmbers(Transform parent, float radius, float duration)
        {
            GameObject go = new GameObject("SunspotEmbersPS");
            go.transform.SetParent(parent, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = duration;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.35f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.28f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1.0f, 0.78f, 0.16f), new Color(1.0f, 0.30f, 0.04f));
            main.maxParticles = 90;

            var emission = ps.emission;
            emission.rateOverTime = 42f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = radius;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new GradientColorKey[] { new GradientColorKey(new Color(1f, 0.86f, 0.25f), 0f), new GradientColorKey(new Color(1f, 0.22f, 0.02f), 1f) },
                new GradientAlphaKey[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = g;

            ConfigureParticleRenderer(go);
            ps.Play();
        }

        private void SpawnVoidRiftMotes(Vector3 center, bool inward)
        {
            GameObject go = new GameObject("VoidRiftMotesPS");
            go.transform.position = center;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.35f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.48f);
            main.startSpeed = inward ? new ParticleSystem.MinMaxCurve(-3.5f, -1.6f) : new ParticleSystem.MinMaxCurve(2.4f, 5.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.24f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.84f, 0.30f, 1.0f), new Color(0.45f, 0.08f, 0.90f));
            main.maxParticles = 45;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 32) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = inward ? 1.35f : 0.35f;

            ConfigureParticleRenderer(go);
            ps.Play();
            Destroy(go, 0.9f);
        }

        private static void ConfigureParticleRenderer(GameObject go)
        {
            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.renderMode = ParticleSystemRenderMode.Billboard;
                psr.sharedMaterial = AstralVFX.GetAdditiveParticleMaterial();
                psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
        }

        private static Material CreateLitMaterial(Color baseColor, float metallic, float smoothness, Color emission)
        {
            if (_litShader == null)
            {
                _litShader = Shader.Find("AstralFrontier/AstralCelShader")
                    ?? Shader.Find("Universal Render Pipeline/Lit")
                    ?? Shader.Find("Standard");
            }
            Material m = new Material(_litShader != null ? _litShader : Shader.Find("Sprites/Default"));
            m.color = baseColor;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            if (emission.maxColorComponent > 0.001f)
            {
                m.EnableKeyword("_EMISSION");
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission);
            }
            return m;
        }

        private static Material CreateUnlitSolidMaterial(Color color)
        {
            if (_unlitColorShader == null)
            {
                _unlitColorShader = Shader.Find("Universal Render Pipeline/Unlit")
                    ?? Shader.Find("Unlit/Color")
                    ?? Shader.Find("Sprites/Default");
            }
            Material m = new Material(_unlitColorShader != null ? _unlitColorShader : Shader.Find("Sprites/Default"));
            SetMaterialColor(m, color);
            return m;
        }

        private static Material CreateAdditiveColorMaterial(Color color)
        {
            if (_additiveShader == null)
            {
                _additiveShader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                    ?? Shader.Find("Particles/Standard Unlit")
                    ?? Shader.Find("Legacy Shaders/Particles/Additive")
                    ?? Shader.Find("Sprites/Default");
            }
            Material m = new Material(_additiveShader != null ? _additiveShader : Shader.Find("Sprites/Default"));
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 2f); // Additive
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.renderQueue = 3000;
            SetMaterialColor(m, color);
            return m;
        }

        private static void SetMaterialColor(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", c);
        }
    }
}
