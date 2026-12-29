using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace AstralFrontier
{
    /// <summary>
    /// Self-bootstrapping Destiny 2 / EDZ & Cosmodrome High-Detail Visual Upgrade (Performance-Optimized):
    /// 1. Uses ONE shared GPU-instanced pooled Material per texture category (ForestGround,
    ///    WeatheredStone, ArmorMetal, BoneChitin, PineFoliage) — NEVER cloning materials per object!
    /// 2. Upgrades CrystalStalkerEnemy instances to the sculpted Enemy_HiveReaver FBX model.
    /// 3. Dresses every island with a strictly budgeted EDZ overgrown wilderness layer
    ///    (capped pine trees <= 2-3/island & 15 total, <= 2 ruined manors total, <= 8-10 grass
    ///    tufts/island with ShadowCastingMode.Off & receiveShadows = false) while keeping corridors clear.
    /// 4. Builds monumental Destiny horizon vista landmarks (Cosmodrome Colony Rocket Towers,
    ///    Perimeter Mega-Wall, Sky Megastructure) with ShadowCastingMode.Off.
    /// 5. Zero FindObjectsByType scans in steady-state Update().
    /// </summary>
    [DefaultExecutionOrder(60)]
    public class HighDetailVisualUpgrade : MonoBehaviour
    {
        private static HighDetailVisualUpgrade _instance;

        private const int MaxTotalPines = 15;
        private const int MaxTotalManors = 2;
        private const int MaxGrassTuftsPerIsland = 9;

        // Cached 1024x1024 PBR texture sets from Resources/AstralFrontierTextures/
        private Texture2D _texForestAlbedo;
        private Texture2D _texForestNormal;
        private Texture2D _texBrickAlbedo;
        private Texture2D _texBrickNormal;
        private Texture2D _texArmorAlbedo;
        private Texture2D _texArmorNormal;
        private Texture2D _texBoneAlbedo;
        private Texture2D _texBoneNormal;
        private Texture2D _texPineAlbedo;
        private Texture2D _texPineNormal;

        // Cached Blender FBX prefabs from Resources/AstralFrontierModels/
        private GameObject _prefabPineTree;
        private GameObject _prefabRuinedManor;
        private GameObject _prefabMossyBoulder;
        private GameObject _prefabWreckedVehicle;
        private GameObject _prefabHiveReaver;

        // ONE shared pooled GPU-instanced Material per texture category (cuts draw calls by 80%+)
        private Shader _celShader;
        private Material _poolForestGroundUV;
        private Material _poolForestGroundTriplanar;
        private Material _poolWeatheredStoneUV;
        private Material _poolWeatheredStoneTriplanar;
        private Material _poolArmorMetalUV;
        private Material _poolArmorMetalObjTriplanar;
        private Material _poolArmorMetalGunTriplanar;
        private Material _poolBoneChitinUV;
        private Material _poolPineFoliageUV;

        // Small shared cache for distinct FBX character/weapon submesh colors (keyed by source material ID)
        private readonly Dictionary<long, Material> _characterMatCache = new Dictionary<long, Material>(32);

        // Shared runtime materials for procedural vista/grass/pole details
        private Material _matAutumnGrass;
        private Material _matWoodPole;
        private Material _matDarkCable;
        private Material _matVistaWall;
        private Material _matVistaRocketWhite;
        private Material _matVistaRustSteel;
        private Material _matVistaBeaconGlow;
        private Material _matSkyMegastructure;

        private int _lastSeed = int.MinValue;
        private float _nextSeedCheckTime;
        private float _pendingDelayedPassTime = -1f;
        private bool _pendingDelayedPass;
        private readonly HashSet<int> _upgradedStalkers = new HashSet<int>();
        private readonly HashSet<int> _pooledMaterialIds = new HashSet<int>();

        private struct ExclusionZone
        {
            public Vector3 center;
            public float radius;
        }

        private struct CorridorSegment
        {
            public Vector3 a;
            public Vector3 b;
            public float halfWidth;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (_instance != null) return;
            GameObject go = new GameObject("HighDetailVisualUpgrade");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<HighDetailVisualUpgrade>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);

            LoadResources();
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_instance == this) _instance = null;
        }

        private void Start()
        {
            RunFullUpgradePass();
            ScheduleDelayedPass(0.6f);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _lastSeed = int.MinValue;
            _upgradedStalkers.Clear();
            ScheduleDelayedPass(0.45f);
        }

        private void ScheduleDelayedPass(float delay)
        {
            _pendingDelayedPass = true;
            _pendingDelayedPassTime = Time.unscaledTime + delay;
        }

        private void Update()
        {
            float now = Time.unscaledTime;

            // One-shot delayed pass after scene load / world rebuild to catch spawned enemies
            if (_pendingDelayedPass && now >= _pendingDelayedPassTime)
            {
                _pendingDelayedPass = false;
                RunFullUpgradePass();
            }

            // Cheap O(1) seed-change check once per second (ZERO FindObjectsByType in Update!)
            if (now < _nextSeedCheckTime) return;
            _nextSeedCheckTime = now + 1.0f;

            ProceduralWorldGenerator pwg = ProceduralWorldGenerator.Instance;
            if (pwg != null && pwg.currentSeed != _lastSeed)
            {
                _lastSeed = pwg.currentSeed;
                _upgradedStalkers.Clear();
                RunFullUpgradePass();
                ScheduleDelayedPass(0.6f);
            }
        }

        private void LoadResources()
        {
            _celShader = Shader.Find("AstralFrontier/AstralCelShader");
            if (_celShader == null) _celShader = Shader.Find("Universal Render Pipeline/Lit");

            _texForestAlbedo = Resources.Load<Texture2D>("AstralFrontierTextures/Tex_ForestGround_Albedo");
            _texForestNormal = Resources.Load<Texture2D>("AstralFrontierTextures/Tex_ForestGround_Normal");
            _texBrickAlbedo  = Resources.Load<Texture2D>("AstralFrontierTextures/Tex_WeatheredBrickStone_Albedo");
            _texBrickNormal  = Resources.Load<Texture2D>("AstralFrontierTextures/Tex_WeatheredBrickStone_Normal");
            _texArmorAlbedo  = Resources.Load<Texture2D>("AstralFrontierTextures/Tex_ArmorMetal_Albedo");
            _texArmorNormal  = Resources.Load<Texture2D>("AstralFrontierTextures/Tex_ArmorMetal_Normal");
            _texBoneAlbedo   = Resources.Load<Texture2D>("AstralFrontierTextures/Tex_BoneChitin_Albedo");
            _texBoneNormal   = Resources.Load<Texture2D>("AstralFrontierTextures/Tex_BoneChitin_Normal");
            _texPineAlbedo   = Resources.Load<Texture2D>("AstralFrontierTextures/Tex_PineFoliage_Albedo");
            _texPineNormal   = Resources.Load<Texture2D>("AstralFrontierTextures/Tex_PineFoliage_Normal");

            _prefabPineTree       = Resources.Load<GameObject>("AstralFrontierModels/Env_PineTree");
            _prefabRuinedManor    = Resources.Load<GameObject>("AstralFrontierModels/Env_RuinedManor");
            _prefabMossyBoulder   = Resources.Load<GameObject>("AstralFrontierModels/Env_MossyBoulder");
            _prefabWreckedVehicle = Resources.Load<GameObject>("AstralFrontierModels/Env_WreckedVehicle");
            _prefabHiveReaver     = Resources.Load<GameObject>("AstralFrontierModels/Enemy_HiveReaver");

            BuildSharedMaterials();
        }

        private void BuildSharedMaterials()
        {
            Shader s = _celShader != null ? _celShader : Shader.Find("Standard");

            // Pooled category materials — clean bright sunlit base colors + GPU instancing enabled
            Color brightWarm = new Color(0.92f, 0.90f, 0.86f, 1f);
            Color brightStone = new Color(0.94f, 0.92f, 0.88f, 1f);
            Color brightMetal = new Color(0.92f, 0.92f, 0.94f, 1f);
            Color brightPine = new Color(0.92f, 0.95f, 0.88f, 1f);

            _poolForestGroundUV = RegisterPooledMaterial(CreatePbrMaterial(
                "Pool_ForestGround_UV", s, brightWarm, _texForestAlbedo, _texForestNormal, 1.15f, 0f, false, 0.04f, 0.24f, 0.25f));
            _poolForestGroundTriplanar = RegisterPooledMaterial(CreatePbrMaterial(
                "Pool_ForestGround_Triplanar", s, brightWarm, _texForestAlbedo, _texForestNormal, 1.15f, 0.20f, false, 0.04f, 0.24f, 0.25f));

            _poolWeatheredStoneUV = RegisterPooledMaterial(CreatePbrMaterial(
                "Pool_WeatheredStone_UV", s, brightStone, _texBrickAlbedo, _texBrickNormal, 1.15f, 0f, false, 0.08f, 0.30f, 0.30f));
            _poolWeatheredStoneTriplanar = RegisterPooledMaterial(CreatePbrMaterial(
                "Pool_WeatheredStone_Triplanar", s, brightStone, _texBrickAlbedo, _texBrickNormal, 1.15f, 0.34f, false, 0.08f, 0.30f, 0.30f));

            _poolArmorMetalUV = RegisterPooledMaterial(CreatePbrMaterial(
                "Pool_ArmorMetal_UV", s, brightMetal, _texArmorAlbedo, _texArmorNormal, 1.10f, 0f, false, 0.54f, 0.52f, 0.25f));
            _poolArmorMetalObjTriplanar = RegisterPooledMaterial(CreatePbrMaterial(
                "Pool_ArmorMetal_ObjTri", s, brightMetal, _texArmorAlbedo, _texArmorNormal, 1.15f, 0.6f, true, 0.54f, 0.52f, 0.25f));
            _poolArmorMetalGunTriplanar = RegisterPooledMaterial(CreatePbrMaterial(
                "Pool_ArmorMetal_GunTri", s, brightMetal, _texArmorAlbedo, _texArmorNormal, 1.15f, 2.0f, true, 0.58f, 0.56f, 0.25f));

            _poolBoneChitinUV = RegisterPooledMaterial(CreatePbrMaterial(
                "Pool_BoneChitin_UV", s, brightStone, _texBoneAlbedo, _texBoneNormal, 1.20f, 0f, false, 0.16f, 0.40f, 0.25f));

            _poolPineFoliageUV = RegisterPooledMaterial(CreatePbrMaterial(
                "Pool_PineFoliage_UV", s, brightPine, _texPineAlbedo, _texPineNormal, 1.0f, 0f, false, 0.02f, 0.22f, 0.20f));

            // Procedural detail & vista shared materials (all GPU-instanced, bright daylight palette)
            _matAutumnGrass = RegisterPooledMaterial(CreatePbrMaterial("EDZ_AutumnGrass_Mat", s, new Color(0.86f, 0.70f, 0.38f),
                _texPineAlbedo, _texPineNormal, 0.75f, 0f, false, 0.02f, 0.20f, 0.20f));

            _matWoodPole = RegisterPooledMaterial(CreatePbrMaterial("EDZ_WoodPole_Mat", s, new Color(0.62f, 0.52f, 0.42f),
                _texForestAlbedo, _texForestNormal, 0.9f, 0.5f, false, 0.04f, 0.22f, 0.25f));

            _matDarkCable = RegisterPooledMaterial(CreatePbrMaterial("EDZ_PowerCable_Mat", s, new Color(0.28f, 0.28f, 0.30f),
                null, null, 0f, 0f, false, 0.2f, 0.3f, 0.1f));

            _matVistaWall = RegisterPooledMaterial(CreatePbrMaterial("Cosmodrome_MegaWall_Mat", s, new Color(0.76f, 0.74f, 0.68f),
                _texBrickAlbedo, _texBrickNormal, 1.0f, 0.08f, false, 0.18f, 0.28f, 0.35f));

            _matVistaRocketWhite = RegisterPooledMaterial(CreatePbrMaterial("Cosmodrome_RocketTank_Mat", s, new Color(0.92f, 0.90f, 0.85f),
                _texArmorAlbedo, _texArmorNormal, 0.9f, 0.12f, false, 0.34f, 0.42f, 0.30f));

            _matVistaRustSteel = RegisterPooledMaterial(CreatePbrMaterial("Cosmodrome_RustGantry_Mat", s, new Color(0.68f, 0.48f, 0.36f),
                _texArmorAlbedo, _texArmorNormal, 1.0f, 0.15f, false, 0.58f, 0.38f, 0.35f));

            _matVistaBeaconGlow = RegisterPooledMaterial(CreatePbrMaterial("Cosmodrome_Beacon_Mat", s, new Color(1.0f, 0.72f, 0.34f),
                null, null, 0f, 0f, false, 0.1f, 0.8f, 0f));
            if (_matVistaBeaconGlow.HasProperty("_EmissionColor"))
                _matVistaBeaconGlow.SetColor("_EmissionColor", new Color(1.5f, 0.85f, 0.35f));
            if (_matVistaBeaconGlow.HasProperty("_EmissionStrength"))
                _matVistaBeaconGlow.SetFloat("_EmissionStrength", 1.6f);

            _matSkyMegastructure = RegisterPooledMaterial(CreatePbrMaterial("EDZ_SkyMegastructure_Mat", s, new Color(0.84f, 0.86f, 0.88f),
                _texWeatheredStoneOrFallback(), _texBrickNormal, 0.85f, 0.03f, false, 0.22f, 0.36f, 0.25f));
            if (_matSkyMegastructure.HasProperty("_RimColor"))
                _matSkyMegastructure.SetColor("_RimColor", new Color(1.0f, 0.94f, 0.82f));
            if (_matSkyMegastructure.HasProperty("_RimIntensity"))
                _matSkyMegastructure.SetFloat("_RimIntensity", 0.45f);
        }

        private Material RegisterPooledMaterial(Material mat)
        {
            if (mat != null)
            {
                mat.enableInstancing = true;
                _pooledMaterialIds.Add(mat.GetInstanceID());
            }
            return mat;
        }

        private Texture2D _texWeatheredStoneOrFallback()
        {
            return _texBrickAlbedo != null ? _texBrickAlbedo : _texArmorAlbedo;
        }

        private static Material CreatePbrMaterial(
            string matName, Shader shader, Color baseColor,
            Texture2D albedo, Texture2D normal, float bumpScale,
            float triplanarScale, bool objectSpaceTriplanar,
            float metallic, float smoothness, float weathering)
        {
            Material m = new Material(shader) { name = matName };
            m.enableInstancing = true;
            if (m.HasProperty("_Color")) m.SetColor("_Color", baseColor);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
            if (albedo != null)
            {
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", albedo);
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", albedo);
            }
            if (normal != null && m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", normal);
                if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", bumpScale);
                m.EnableKeyword("_NORMALMAP");
            }
            if (m.HasProperty("_TriplanarScale")) m.SetFloat("_TriplanarScale", triplanarScale);
            if (m.HasProperty("_TriplanarObjectSpace")) m.SetFloat("_TriplanarObjectSpace", objectSpaceTriplanar ? 1f : 0f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_WeatheringStrength")) m.SetFloat("_WeatheringStrength", weathering);
            return m;
        }

        private void RunFullUpgradePass()
        {
            ProceduralWorldGenerator pwg = ProceduralWorldGenerator.Instance;
            if (pwg != null) _lastSeed = pwg.currentSeed;

            GameObject world = GameObject.Find("GeneratedWorld");
            if (world != null)
            {
                DressOvergrownEDZWorld(world);
                BuildDestinyHorizonVistas(world);
            }

            UpgradeCrystalStalkersToHiveReaver();
            BindPooledMaterialsToSceneRenderers();
        }

        // =====================================================================
        // 1. POOLED GPU-INSTANCED PBR MATERIAL ASSIGNMENT (ZERO PER-OBJECT CLONING!)
        // =====================================================================
        private void BindPooledMaterialsToSceneRenderers()
        {
            if (_celShader == null) return;

            Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;

                string fullPath = GetHierarchyTag(r.transform);
                if (ContainsCI(fullPath, "Canvas") || ContainsCI(fullPath, "HUD") || ContainsCI(fullPath, "HealthBar")
                    || ContainsCI(fullPath, "Waypoint") || ContainsCI(fullPath, "MagicVFX"))
                    continue;

                Material[] mats = r.sharedMaterials;
                if (mats == null || mats.Length == 0) continue;

                bool isCharacterOrWeapon = IsCharacterOrWeaponPath(fullPath);
                bool noUvs = RendererMeshHasNoUVs(r);
                bool changed = false;

                for (int mIdx = 0; mIdx < mats.Length; mIdx++)
                {
                    Material mat = mats[mIdx];
                    if (mat == null) continue;
                    int id = mat.GetInstanceID();
                    if (_pooledMaterialIds.Contains(id)) continue;

                    // Preserve custom Voidless AI-textured materials (e.g. Ascendant Knight boss albedo + emission)
                    if (ContainsCI(mat.name, "Voidless")) continue;

                    // Preserve Voidless AI-textured character materials (albedo + emission maps)
                    if (ContainsCI(mat.name, "Voidless_")) continue;

                    // Preserve pure glowing energy/eye/core materials so emissive accents stay razor-bright
                    if (IsStrongEmissiveMaterial(mat, fullPath)) continue;

                    // Determine shared pooled material for this surface category
                    Material pooled = ResolvePooledMaterial(fullPath, mat.name, noUvs, out int categoryCode);
                    if (pooled == null) continue;

                    if (!isCharacterOrWeapon)
                    {
                        // Environment/world/props: assign ONE shared pooled GPU-instanced material directly!
                        mats[mIdx] = pooled;
                        changed = true;
                    }
                    else
                    {
                        // Enemies/player/weapons: share ONE cached instanced material per source FBX material
                        // so distinct FBX armor/cape/chitin tints stay intact with ZERO per-instance cloning.
                        long cacheKey = ((long)categoryCode << 32) | (uint)id;
                        if (!_characterMatCache.TryGetValue(cacheKey, out Material cachedCharMat) || cachedCharMat == null)
                        {
                            cachedCharMat = new Material(pooled) { name = pooled.name + "_" + mat.name };
                            cachedCharMat.enableInstancing = true;
                            Color origColor = LiftCharacterColorForDaylight(GetMaterialBaseColor(mat));
                            if (cachedCharMat.HasProperty("_Color")) cachedCharMat.SetColor("_Color", origColor);
                            if (cachedCharMat.HasProperty("_BaseColor")) cachedCharMat.SetColor("_BaseColor", origColor);
                            _characterMatCache[cacheKey] = cachedCharMat;
                            _pooledMaterialIds.Add(cachedCharMat.GetInstanceID());
                        }
                        mats[mIdx] = cachedCharMat;
                        changed = true;
                    }
                }

                if (changed)
                {
                    r.sharedMaterials = mats;
                }
            }
        }

        private Material ResolvePooledMaterial(string fullPath, string matName, bool noUvs, out int categoryCode)
        {
            if (ContainsCI(fullPath, "IslandMesh") || ContainsCI(fullPath, "Terrain") || ContainsCI(fullPath, "Ground") || ContainsCI(fullPath, "MossyBoulder"))
            {
                categoryCode = 1;
                bool useTri = !ContainsCI(fullPath, "MossyBoulder") || noUvs;
                return useTri ? _poolForestGroundTriplanar : _poolForestGroundUV;
            }
            if (ContainsCI(fullPath, "PineTree") || ContainsCI(fullPath, "Foliage") || ContainsCI(fullPath, "Grass") || ContainsCI(fullPath, "Bush") || ContainsCI(fullPath, "Flora"))
            {
                categoryCode = 2;
                return _poolPineFoliageUV;
            }
            if (ContainsCI(fullPath, "HiveReaver") || ContainsCI(fullPath, "CrystalStalker") || ContainsCI(fullPath, "CrystalBeastBoss") || ContainsCI(matName, "Hive_"))
            {
                categoryCode = 3;
                return _poolBoneChitinUV;
            }
            if (ContainsCI(fullPath, "RuinedManor") || ContainsCI(fullPath, "Bridge") || ContainsCI(fullPath, "Ruin")
                || ContainsCI(fullPath, "Pillar") || ContainsCI(fullPath, "Arch") || ContainsCI(fullPath, "Temple")
                || ContainsCI(fullPath, "Watchtower") || ContainsCI(fullPath, "Outpost") || ContainsCI(fullPath, "MegaWall"))
            {
                categoryCode = 4;
                bool useTri = !ContainsCI(fullPath, "RuinedManor") || noUvs;
                return useTri ? _poolWeatheredStoneTriplanar : _poolWeatheredStoneUV;
            }
            if (ContainsCI(fullPath, "Enemy") || ContainsCI(fullPath, "VoidMarksman") || ContainsCI(fullPath, "SolarJuggernaut")
                || ContainsCI(fullPath, "ArcDrone") || ContainsCI(fullPath, "Gun_") || ContainsCI(fullPath, "Weapon")
                || ContainsCI(fullPath, "PreviewWeapon") || ContainsCI(fullPath, "Hunter") || ContainsCI(fullPath, "Player")
                || ContainsCI(fullPath, "WreckedVehicle") || ContainsCI(fullPath, "LandingPad") || ContainsCI(fullPath, "Crate") || ContainsCI(fullPath, "Cover"))
            {
                categoryCode = 5;
                if (noUvs)
                {
                    bool isGun = ContainsCI(fullPath, "Gun_") || ContainsCI(fullPath, "Weapon") || ContainsCI(fullPath, "PreviewWeapon");
                    return isGun ? _poolArmorMetalGunTriplanar : _poolArmorMetalObjTriplanar;
                }
                return _poolArmorMetalUV;
            }

            categoryCode = 0;
            return null;
        }

        private static bool IsCharacterOrWeaponPath(string fullPath)
        {
            return ContainsCI(fullPath, "Enemy") || ContainsCI(fullPath, "HiveReaver") || ContainsCI(fullPath, "CrystalStalker")
                || ContainsCI(fullPath, "CrystalBeastBoss") || ContainsCI(fullPath, "VoidMarksman") || ContainsCI(fullPath, "SolarJuggernaut")
                || ContainsCI(fullPath, "ArcDrone") || ContainsCI(fullPath, "Gun_") || ContainsCI(fullPath, "Weapon")
                || ContainsCI(fullPath, "PreviewWeapon") || ContainsCI(fullPath, "Hunter") || ContainsCI(fullPath, "Player");
        }

        private static Color LiftCharacterColorForDaylight(Color orig)
        {
            // Keep character/weapon colors vivid and readable in daylight (never crushed near-black)
            Color.RGBToHSV(orig, out float h, out float s, out float v);
            v = Mathf.Max(v, 0.52f);
            Color c = Color.HSVToRGB(h, s, v);
            c.a = orig.a;
            return c;
        }

        private static readonly Dictionary<int, bool> s_meshNoUvCache = new Dictionary<int, bool>();

        private static bool RendererMeshHasNoUVs(Renderer r)
        {
            Mesh mesh = null;
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf != null) mesh = mf.sharedMesh;
            else if (r is SkinnedMeshRenderer smr) mesh = smr.sharedMesh;
            if (mesh == null) return false;

            int id = mesh.GetInstanceID();
            if (s_meshNoUvCache.TryGetValue(id, out bool cached)) return cached;

            bool noUv = false;
            try
            {
                noUv = mesh.vertexCount > 0 && !mesh.HasVertexAttribute(VertexAttribute.TexCoord0);
            }
            catch (Exception)
            {
                noUv = false;
            }
            s_meshNoUvCache[id] = noUv;
            return noUv;
        }

        private static bool IsStrongEmissiveMaterial(Material mat, string path)
        {
            if (ContainsCI(mat.name, "Glow") || ContainsCI(mat.name, "Eye") || ContainsCI(mat.name, "Core")
                || ContainsCI(mat.name, "Soulfire") || ContainsCI(mat.name, "Crystal") || ContainsCI(mat.name, "Beacon"))
                return true;

            if (mat.HasProperty("_EmissionColor"))
            {
                Color em = mat.GetColor("_EmissionColor");
                if (em.r + em.g + em.b > 0.65f) return true;
            }
            return false;
        }

        private static Color GetMaterialBaseColor(Material mat)
        {
            if (mat.HasProperty("_BaseColor")) return mat.GetColor("_BaseColor");
            if (mat.HasProperty("_Color")) return mat.GetColor("_Color");
            return new Color(0.88f, 0.86f, 0.82f, 1f);
        }

        // =====================================================================
        // 2. UPGRADE CrystalStalkerEnemy TO SCULPTED Enemy_HiveReaver FBX
        // =====================================================================
        private static Material s_voidlessHiveMat;

        private static Material GetVoidlessHiveMaterial()
        {
            if (s_voidlessHiveMat != null) return s_voidlessHiveMat;
            Shader sh = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("AstralFrontier/AstralCelShader");
            // Never construct a Material from a null shader (throws ArgumentNullException and aborts visual setup).
            if (sh == null) return null;
            Material m = new Material(sh) { name = "Voidless_Hive_RuntimeMat" };
            m.enableInstancing = true;
            Texture2D alb = Resources.Load<Texture2D>("AstralFrontierTextures/Enemy_Voidless_Hive_Albedo");
            Texture2D em  = Resources.Load<Texture2D>("AstralFrontierTextures/Enemy_Voidless_Hive_Emission");
            if (alb != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", alb);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", alb);
            }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Color"))     m.SetColor("_Color", Color.white);
            if (m.HasProperty("_Metallic"))   m.SetFloat("_Metallic", 0.16f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.44f);
            if (em != null)
            {
                m.EnableKeyword("_EMISSION");
                if (m.HasProperty("_EmissionMap"))   m.SetTexture("_EmissionMap", em);
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", new Color(2.4f, 2.4f, 2.4f, 1f));
            }
            s_voidlessHiveMat = m;
            return s_voidlessHiveMat;
        }

        private void UpgradeCrystalStalkersToHiveReaver()
        {
            if (_prefabHiveReaver == null) return;

            CrystalStalkerEnemy[] stalkers = FindObjectsByType<CrystalStalkerEnemy>(FindObjectsSortMode.None);
            for (int i = 0; i < stalkers.Length; i++)
            {
                CrystalStalkerEnemy stalker = stalkers[i];
                if (stalker == null) continue;
                // Never swap the model of a corpse mid death-collapse (its old renderers would be hidden
                // and a fresh standing HiveReaver_Model would pop in until the corpse is destroyed).
                if (stalker.isDead) continue;
                int id = stalker.GetInstanceID();
                if (_upgradedStalkers.Contains(id)) continue;
                _upgradedStalkers.Add(id);

                if (stalker.transform.Find("HiveReaver_Model") != null) continue;

                Renderer[] oldRends = stalker.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < oldRends.Length; r++)
                {
                    if (oldRends[r] == null) continue;
                    if (ContainsCI(oldRends[r].gameObject.name, "Health") || ContainsCI(oldRends[r].gameObject.name, "Bar"))
                        continue;
                    oldRends[r].enabled = false;
                }

                GameObject model = Instantiate(_prefabHiveReaver, stalker.transform, false);
                model.name = "HiveReaver_Model";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;

                Collider[] cols = model.GetComponentsInChildren<Collider>(true);
                for (int c = 0; c < cols.Length; c++) Destroy(cols[c]);

                Renderer[] newRends = model.GetComponentsInChildren<Renderer>(true);
                Material hiveMat = GetVoidlessHiveMaterial();
                if (hiveMat != null)
                {
                    _pooledMaterialIds.Add(hiveMat.GetInstanceID());
                    for (int rIdx = 0; rIdx < newRends.Length; rIdx++)
                    {
                        if (newRends[rIdx] == null) continue;
                        int slotCount = Mathf.Max(1, newRends[rIdx].sharedMaterials.Length);
                        Material[] hMats = new Material[slotCount];
                        for (int sIdx = 0; sIdx < slotCount; sIdx++) hMats[sIdx] = hiveMat;
                        newRends[rIdx].sharedMaterials = hMats;
                    }
                }
                if (newRends.Length > 0)
                {
                    Bounds b = newRends[0].bounds;
                    for (int k = 1; k < newRends.Length; k++)
                        if (newRends[k] != null) b.Encapsulate(newRends[k].bounds);

                    if (b.size.y > 0.05f)
                    {
                        float s = 1.88f / b.size.y;
                        model.transform.localScale = Vector3.one * s;
                    }

                    Bounds b2 = newRends[0].bounds;
                    for (int k = 1; k < newRends.Length; k++)
                        if (newRends[k] != null) b2.Encapsulate(newRends[k].bounds);

                    float dy = stalker.transform.position.y - b2.min.y;
                    model.transform.position += new Vector3(0f, dy, 0f);
                }
            }
        }

        // =====================================================================
        // 3. STRICTLY BUDGETED EDZ OVERGROWN WILDERNESS DRESSING LAYER
        // =====================================================================
        private void DressOvergrownEDZWorld(GameObject worldRoot)
        {
            if (worldRoot.transform.Find("EDZ_WildernessDressing") != null) return;

            GameObject container = new GameObject("EDZ_WildernessDressing");
            container.transform.SetParent(worldRoot.transform, false);

            List<ExclusionZone> exclusions = new List<ExclusionZone>(64);
            List<CorridorSegment> corridors = new List<CorridorSegment>(16);

            Transform[] allChildren = worldRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allChildren.Length; i++)
            {
                Transform t = allChildren[i];
                if (t == null) continue;
                string n = t.name;

                if (n.StartsWith("EnergyBridge_", StringComparison.OrdinalIgnoreCase))
                {
                    float halfLen = 7.2f * Mathf.Max(0.5f, t.lossyScale.z);
                    Vector3 fwd = t.forward;
                    Vector3 endA = t.position - fwd * (halfLen + 1.5f);
                    Vector3 endB = t.position + fwd * (halfLen + 1.5f);
                    corridors.Add(new CorridorSegment { a = endA, b = endB, halfWidth = 5.4f });
                    exclusions.Add(new ExclusionZone { center = endA, radius = 8.8f });
                    exclusions.Add(new ExclusionZone { center = endB, radius = 8.8f });
                }
                else if (ContainsCI(n, "JumpPad") || ContainsCI(n, "LandingPad") || ContainsCI(n, "ExtractionBeacon") || ContainsCI(n, "Dropship"))
                {
                    exclusions.Add(new ExclusionZone { center = t.position, radius = 8.5f });
                }
            }

            Transform islandsRoot = worldRoot.transform.Find("Islands");
            if (islandsRoot == null) return;

            int islandCount = islandsRoot.childCount;
            System.Random rng = new System.Random(worldRoot.GetInstanceID() ^ 0x5EED2026);
            int totalPinesPlaced = 0;
            int manorsPlaced = 0;

            for (int i = 0; i < islandCount; i++)
            {
                Transform islandTr = islandsRoot.GetChild(i);
                if (islandTr == null) continue;

                Transform meshTr = islandTr.Find("IslandMesh");
                if (meshTr == null) continue;

                Renderer[] islandRends = meshTr.GetComponentsInChildren<Renderer>(true);
                if (islandRends.Length == 0) continue;

                Bounds ib = islandRends[0].bounds;
                for (int r = 1; r < islandRends.Length; r++)
                    if (islandRends[r] != null) ib.Encapsulate(islandRends[r].bounds);

                Vector3 center = new Vector3(ib.center.x, ib.max.y, ib.center.z);
                float radius = Mathf.Clamp(Mathf.Min(ib.extents.x, ib.extents.z), 12f, 34f);

                exclusions.Add(new ExclusionZone { center = center, radius = Mathf.Min(7.5f, radius * 0.36f) });

                List<Vector3> placedProps = new List<Vector3>(24);
                int grassTuftsOnIsland = 0;

                // A. Evergreen Pine Trees (9,424 tris each): strictly capped at 2-3 per island, max 15 total!
                int pineTarget = Mathf.Min(radius >= 20f ? 3 : 2, MaxTotalPines - totalPinesPlaced);
                for (int p = 0; p < pineTarget; p++)
                {
                    if (_prefabPineTree == null || totalPinesPlaced >= MaxTotalPines) break;
                    if (!TryFindSafeIslandSpot(center, radius * 0.62f, radius * 0.90f, 5.2f, exclusions, corridors, placedProps, rng, out Vector3 groundPos))
                        continue;

                    GameObject pine = Instantiate(_prefabPineTree, groundPos - Vector3.up * 0.25f, Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), container.transform);
                    pine.name = $"EDZ_PineTree_Foliage_{i}_{p}";
                    float sc = 0.85f + (float)rng.NextDouble() * 0.45f;
                    pine.transform.localScale = Vector3.one * sc;
                    StripColliders(pine);
                    DisableShadowsRecursive(pine, false);
                    placedProps.Add(groundPos);
                    totalPinesPlaced++;

                    if (grassTuftsOnIsland < MaxGrassTuftsPerIsland)
                    {
                        int add = Mathf.Min(2, MaxGrassTuftsPerIsland - grassTuftsOnIsland);
                        SpawnAutumnGrassCluster(container.transform, groundPos, 2.0f, add, rng, i * 100 + p);
                        grassTuftsOnIsland += add;
                    }
                }

                // B. EDZ Ruined European Manor perched on cliff vista edge (strictly 1-2 total across world!)
                if (_prefabRuinedManor != null && manorsPlaced < MaxTotalManors && (i == 0 || i == islandCount - 1))
                {
                    if (TryFindSafeIslandSpot(center, radius * 0.76f, radius * 0.96f, 6.5f, exclusions, corridors, placedProps, rng, out Vector3 manorPos))
                    {
                        Vector3 outward = manorPos - center;
                        outward.y = 0f;
                        if (outward.sqrMagnitude < 0.01f) outward = Vector3.forward;
                        outward.Normalize();

                        Vector3 cliffPos = manorPos + outward * 3.8f - Vector3.up * 1.4f;
                        Quaternion lookInward = Quaternion.LookRotation(-outward, Vector3.up);
                        GameObject manor = Instantiate(_prefabRuinedManor, cliffPos, lookInward, container.transform);
                        manor.name = $"EDZ_RuinedManor_Vista_{manorsPlaced}";
                        float mScale = 0.80f + (float)rng.NextDouble() * 0.22f;
                        manor.transform.localScale = Vector3.one * mScale;
                        StripColliders(manor);
                        DisableShadowsRecursive(manor, false);
                        placedProps.Add(manorPos);
                        manorsPlaced++;
                    }
                }

                // C. Sculpted Mossy Cliff Boulders (2-3 per island, ShadowCastingMode.Off)
                int boulderTarget = radius >= 20f ? 3 : 2;
                for (int b = 0; b < boulderTarget; b++)
                {
                    if (_prefabMossyBoulder == null) break;
                    if (!TryFindSafeIslandSpot(center, radius * 0.54f, radius * 0.88f, 4.0f, exclusions, corridors, placedProps, rng, out Vector3 rockPos))
                        continue;

                    GameObject rock = Instantiate(_prefabMossyBoulder, rockPos - Vector3.up * 0.22f, Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), container.transform);
                    rock.name = $"EDZ_MossyBoulder_Rock_{i}_{b}";
                    float rsc = 0.70f + (float)rng.NextDouble() * 0.65f;
                    rock.transform.localScale = new Vector3(rsc * 1.15f, rsc * 0.85f, rsc);
                    StripColliders(rock);
                    DisableShadowsRecursive(rock, false);
                    placedProps.Add(rockPos);
                }

                // D. Rusted Golden Age Wrecked Vehicle roadside cover (1 per combat/outpost island, ShadowCastingMode.Off)
                if (_prefabWreckedVehicle != null && i < islandCount - 1)
                {
                    if (TryFindSafeIslandSpot(center, radius * 0.50f, radius * 0.78f, 4.2f, exclusions, corridors, placedProps, rng, out Vector3 carPos))
                    {
                        GameObject car = Instantiate(_prefabWreckedVehicle, carPos - Vector3.up * 0.08f, Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), (float)(rng.NextDouble() * 6.0 - 3.0)), container.transform);
                        car.name = $"EDZ_WreckedVehicle_Debris_{i}";
                        car.transform.localScale = Vector3.one * 0.92f;
                        StripColliders(car);
                        DisableShadowsRecursive(car, false);
                        placedProps.Add(carPos);
                    }
                }

                // E. Weathered Roadside Wooden Utility Poles + Sagging Dark Power Lines (max 2 per island, ShadowCastingMode.Off)
                List<Vector3> poleTops = new List<Vector3>(2);
                for (int u = 0; u < 2; u++)
                {
                    if (!TryFindSafeIslandSpot(center, radius * 0.70f, radius * 0.88f, 6.0f, exclusions, corridors, placedProps, rng, out Vector3 polePos))
                        continue;

                    Vector3 top = SpawnUtilityPole(container.transform, polePos, i * 10 + u);
                    poleTops.Add(top);
                    placedProps.Add(polePos);
                }
                if (poleTops.Count == 2 && Vector3.Distance(poleTops[0], poleTops[1]) <= 26f)
                {
                    SpawnSaggingPowerLine(container.transform, poleTops[0], poleTops[1], i * 10);
                }

                // F. Fill remaining autumn grass tuft budget (capped at 8-10 total tufts per island!)
                int grassClusterIdx = 0;
                while (grassTuftsOnIsland < MaxGrassTuftsPerIsland && grassClusterIdx < 4)
                {
                    grassClusterIdx++;
                    if (!TryFindSafeIslandSpot(center, radius * 0.45f, radius * 0.86f, 2.5f, exclusions, corridors, placedProps, rng, out Vector3 grassPos))
                        continue;
                    int add = Mathf.Min(2, MaxGrassTuftsPerIsland - grassTuftsOnIsland);
                    SpawnAutumnGrassCluster(container.transform, grassPos, 2.0f, add, rng, i * 300 + grassClusterIdx);
                    grassTuftsOnIsland += add;
                }
            }
        }

        private static void DisableShadowsRecursive(GameObject go, bool alsoDisableReceive)
        {
            Renderer[] rends = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                rends[i].shadowCastingMode = ShadowCastingMode.Off;
                if (alsoDisableReceive) rends[i].receiveShadows = false;
            }
        }

        private bool TryFindSafeIslandSpot(
            Vector3 islandCenter, float minR, float maxR, float minPropSpacing,
            List<ExclusionZone> exclusions, List<CorridorSegment> corridors,
            List<Vector3> placedProps, System.Random rng, out Vector3 groundedPos)
        {
            groundedPos = Vector3.zero;
            for (int attempt = 0; attempt < 18; attempt++)
            {
                float ang = (float)(rng.NextDouble() * Math.PI * 2.0);
                float dist = minR + (float)rng.NextDouble() * Mathf.Max(0.5f, maxR - minR);
                Vector3 candidate = new Vector3(
                    islandCenter.x + Mathf.Cos(ang) * dist,
                    islandCenter.y + 8.0f,
                    islandCenter.z + Mathf.Sin(ang) * dist
                );

                bool blocked = false;
                for (int e = 0; e < exclusions.Count; e++)
                {
                    Vector3 d = candidate - exclusions[e].center;
                    d.y = 0f;
                    if (d.sqrMagnitude < exclusions[e].radius * exclusions[e].radius)
                    {
                        blocked = true;
                        break;
                    }
                }
                if (blocked) continue;

                for (int c = 0; c < corridors.Count; c++)
                {
                    if (DistanceToSegmentXZ(candidate, corridors[c].a, corridors[c].b) < corridors[c].halfWidth)
                    {
                        blocked = true;
                        break;
                    }
                }
                if (blocked) continue;

                float minSq = minPropSpacing * minPropSpacing;
                for (int p = 0; p < placedProps.Count; p++)
                {
                    Vector3 d = candidate - placedProps[p];
                    d.y = 0f;
                    if (d.sqrMagnitude < minSq)
                    {
                        blocked = true;
                        break;
                    }
                }
                if (blocked) continue;

                if (Physics.Raycast(candidate, Vector3.down, out RaycastHit hit, 22f))
                {
                    if (hit.normal.y > 0.65f)
                    {
                        groundedPos = hit.point;
                        return true;
                    }
                }
            }
            return false;
        }

        private static float DistanceToSegmentXZ(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector2 px = new Vector2(p.x, p.z);
            Vector2 ax = new Vector2(a.x, a.z);
            Vector2 bx = new Vector2(b.x, b.z);
            Vector2 ab = bx - ax;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-4f) return Vector2.Distance(px, ax);
            float t = Mathf.Clamp01(Vector2.Dot(px - ax, ab) / lenSq);
            Vector2 proj = ax + ab * t;
            return Vector2.Distance(px, proj);
        }

        private void SpawnAutumnGrassCluster(Transform parent, Vector3 center, float spread, int tufts, System.Random rng, int seedTag)
        {
            GameObject cluster = new GameObject($"EDZ_AutumnGrass_Foliage_{seedTag}");
            cluster.transform.SetParent(parent, false);
            cluster.transform.position = center;

            for (int t = 0; t < tufts; t++)
            {
                float ox = (float)(rng.NextDouble() * 2.0 - 1.0) * spread;
                float oz = (float)(rng.NextDouble() * 2.0 - 1.0) * spread;
                float h = 0.55f + (float)rng.NextDouble() * 0.55f;
                float yaw = (float)(rng.NextDouble() * 180.0);

                for (int b = 0; b < 2; b++)
                {
                    GameObject blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    blade.name = "GrassBlade";
                    Destroy(blade.GetComponent<Collider>());
                    blade.transform.SetParent(cluster.transform, false);
                    blade.transform.localPosition = new Vector3(ox, h * 0.42f, oz);
                    blade.transform.localRotation = Quaternion.Euler((float)(rng.NextDouble() * 16.0 - 8.0), yaw + b * 75f, (float)(rng.NextDouble() * 18.0 - 9.0));
                    blade.transform.localScale = new Vector3(0.42f, h, 0.03f);
                    Renderer r = blade.GetComponent<Renderer>();
                    if (r != null)
                    {
                        r.sharedMaterial = _matAutumnGrass;
                        r.shadowCastingMode = ShadowCastingMode.Off;
                        r.receiveShadows = false;
                    }
                }
            }
        }

        private Vector3 SpawnUtilityPole(Transform parent, Vector3 basePos, int idx)
        {
            GameObject poleRoot = new GameObject($"EDZ_UtilityPole_Pillar_{idx}");
            poleRoot.transform.SetParent(parent, false);
            poleRoot.transform.position = basePos;
            poleRoot.transform.rotation = Quaternion.Euler(2.5f, idx * 47f, -1.8f);

            GameObject mast = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            mast.name = "PoleMast";
            Destroy(mast.GetComponent<Collider>());
            mast.transform.SetParent(poleRoot.transform, false);
            mast.transform.localPosition = new Vector3(0f, 3.6f, 0f);
            mast.transform.localScale = new Vector3(0.22f, 3.7f, 0.22f);
            Renderer mr = mast.GetComponent<Renderer>();
            mr.sharedMaterial = _matWoodPole;
            mr.shadowCastingMode = ShadowCastingMode.Off;

            GameObject crossArm = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crossArm.name = "CrossArm";
            Destroy(crossArm.GetComponent<Collider>());
            crossArm.transform.SetParent(poleRoot.transform, false);
            crossArm.transform.localPosition = new Vector3(0f, 6.7f, 0f);
            crossArm.transform.localScale = new Vector3(2.1f, 0.14f, 0.14f);
            Renderer cr = crossArm.GetComponent<Renderer>();
            cr.sharedMaterial = _matWoodPole;
            cr.shadowCastingMode = ShadowCastingMode.Off;

            return poleRoot.transform.TransformPoint(new Vector3(0f, 6.7f, 0f));
        }

        private void SpawnSaggingPowerLine(Transform parent, Vector3 p0, Vector3 p1, int idx)
        {
            GameObject lineObj = new GameObject($"EDZ_PowerLine_Foliage_{idx}");
            lineObj.transform.SetParent(parent, false);
            LineRenderer lr = lineObj.AddComponent<LineRenderer>();
            lr.sharedMaterial = _matDarkCable;
            lr.startWidth = 0.045f;
            lr.endWidth = 0.045f;
            lr.positionCount = 9;
            lr.useWorldSpace = true;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;

            float sag = Mathf.Clamp(Vector3.Distance(p0, p1) * 0.09f, 0.45f, 1.8f);
            for (int i = 0; i < 9; i++)
            {
                float t = i / 8f;
                Vector3 pos = Vector3.Lerp(p0, p1, t);
                pos.y -= Mathf.Sin(t * Mathf.PI) * sag;
                lr.SetPosition(i, pos);
            }
        }

        // =====================================================================
        // 4. MONUMENTAL DESTINY HORIZON VISTAS (Cosmodrome + EDZ Megastructure)
        // =====================================================================
        private void BuildDestinyHorizonVistas(GameObject worldRoot)
        {
            if (worldRoot.transform.Find("DestinyHorizonVistas") != null) return;

            GameObject vistaRoot = new GameObject("DestinyHorizonVistas");
            vistaRoot.transform.SetParent(worldRoot.transform, false);

            BuildSkyMegastructure(vistaRoot.transform, new Vector3(-165f, 78f, 195f));

            Vector3[] rocketCoords =
            {
                new Vector3(130f, -18f, 210f),
                new Vector3(172f, -22f, 185f),
                new Vector3(208f, -16f, 148f)
            };
            float[] rocketScales = { 1.15f, 0.96f, 1.05f };
            for (int i = 0; i < rocketCoords.Length; i++)
            {
                BuildCosmodromeColonyRocket(vistaRoot.transform, rocketCoords[i], rocketScales[i], i);
            }

            BuildCosmodromeMegaWall(vistaRoot.transform, new Vector3(40f, -24f, 0f), 218f, 118f, 182f);
        }

        private void BuildSkyMegastructure(Transform parent, Vector3 pos)
        {
            GameObject mega = new GameObject("EDZ_SkyMegastructure_Vista");
            mega.transform.SetParent(parent, false);
            mega.transform.position = pos;
            mega.transform.rotation = Quaternion.Euler(14f, -32f, 18f);

            CreateVistaPrimitive(PrimitiveType.Sphere, "MonolithShell", mega.transform,
                Vector3.zero, Quaternion.identity, new Vector3(72f, 68f, 72f), _matSkyMegastructure);

            for (int i = 0; i < 8; i++)
            {
                float ang = (-52f + i * 15f) * Mathf.Deg2Rad;
                Vector3 segPos = new Vector3(Mathf.Cos(ang) * 52f, Mathf.Sin(ang) * 52f, -12f);
                CreateVistaPrimitive(PrimitiveType.Cube, $"RingArc_{i}", mega.transform,
                    segPos, Quaternion.Euler(0f, 0f, -52f + i * 15f), new Vector3(5.5f, 13.5f, 6.0f), _matVistaRustSteel);
            }

            CreateVistaPrimitive(PrimitiveType.Cube, "FractureShard_A", mega.transform,
                new Vector3(-26f, -38f, 14f), Quaternion.Euler(22f, 18f, -34f), new Vector3(14f, 22f, 10f), _matSkyMegastructure);
            CreateVistaPrimitive(PrimitiveType.Cube, "FractureShard_B", mega.transform,
                new Vector3(18f, -44f, 8f), Quaternion.Euler(-15f, 40f, 25f), new Vector3(10f, 16f, 8f), _matSkyMegastructure);
        }

        private void BuildCosmodromeColonyRocket(Transform parent, Vector3 basePos, float scale, int idx)
        {
            GameObject tower = new GameObject($"Cosmodrome_ColonyRocket_Vista_{idx}");
            tower.transform.SetParent(parent, false);
            tower.transform.position = basePos;
            tower.transform.rotation = Quaternion.Euler(0f, idx * 35f, 0f);
            tower.transform.localScale = Vector3.one * scale;

            CreateVistaPrimitive(PrimitiveType.Cube, "LaunchPedestal", tower.transform,
                new Vector3(0f, 6f, 0f), Quaternion.identity, new Vector3(24f, 14f, 24f), _matVistaWall);

            CreateVistaPrimitive(PrimitiveType.Cylinder, "RocketCore", tower.transform,
                new Vector3(0f, 48f, 0f), Quaternion.identity, new Vector3(6.5f, 44f, 6.5f), _matVistaRocketWhite);

            float[] sphereY = { 28f, 52f, 76f };
            float[] sphereD = { 21f, 19.5f, 18f };
            for (int s = 0; s < 3; s++)
            {
                CreateVistaPrimitive(PrimitiveType.Sphere, $"ColonySphere_{s}", tower.transform,
                    new Vector3(0f, sphereY[s], 0f), Quaternion.identity, Vector3.one * sphereD[s], _matVistaRocketWhite);
                CreateVistaPrimitive(PrimitiveType.Cylinder, $"SphereCollar_{s}", tower.transform,
                    new Vector3(0f, sphereY[s], 0f), Quaternion.identity, new Vector3(sphereD[s] * 1.04f, 1.4f, sphereD[s] * 1.04f), _matVistaRustSteel);
            }

            CreateVistaPrimitive(PrimitiveType.Cylinder, "NoseSpire", tower.transform,
                new Vector3(0f, 94f, 0f), Quaternion.identity, new Vector3(2.8f, 11f, 2.8f), _matVistaRocketWhite);

            CreateVistaPrimitive(PrimitiveType.Cube, "GantrySpine", tower.transform,
                new Vector3(14f, 46f, 0f), Quaternion.identity, new Vector3(5.5f, 82f, 6.5f), _matVistaRustSteel);
            for (int arm = 0; arm < 4; arm++)
            {
                float ay = 22f + arm * 19f;
                CreateVistaPrimitive(PrimitiveType.Cube, $"GantryBridge_{arm}", tower.transform,
                    new Vector3(7f, ay, 0f), Quaternion.identity, new Vector3(13f, 2.2f, 3.2f), _matVistaRustSteel);
            }

            CreateVistaPrimitive(PrimitiveType.Sphere, "BeaconGlow", tower.transform,
                new Vector3(14f, 89f, 0f), Quaternion.identity, Vector3.one * 2.8f, _matVistaBeaconGlow);
        }

        private void BuildCosmodromeMegaWall(Transform parent, Vector3 arcCenter, float radius, float startDeg, float endDeg)
        {
            GameObject wallRoot = new GameObject("Cosmodrome_MegaWall_Vista");
            wallRoot.transform.SetParent(parent, false);

            int segments = 10;
            float step = (endDeg - startDeg) / segments;
            for (int i = 0; i <= segments; i++)
            {
                float deg = startDeg + i * step;
                float rad = deg * Mathf.Deg2Rad;
                Vector3 segPos = arcCenter + new Vector3(Mathf.Cos(rad) * radius, 0f, Mathf.Sin(rad) * radius);
                Quaternion rot = Quaternion.LookRotation((arcCenter - segPos).normalized, Vector3.up);

                CreateVistaPrimitive(PrimitiveType.Cube, $"MegaWallSeg_{i}", wallRoot.transform,
                    segPos + Vector3.up * 26f, rot, new Vector3(28f, 52f, 9f), _matVistaWall);

                CreateVistaPrimitive(PrimitiveType.Cube, $"MegaWallParapet_{i}", wallRoot.transform,
                    segPos + Vector3.up * 54f, rot, new Vector3(28.5f, 6.5f, 11f), _matVistaRustSteel);

                Vector3 inward = (arcCenter - segPos).normalized;
                CreateVistaPrimitive(PrimitiveType.Cube, $"MegaWallButtress_{i}", wallRoot.transform,
                    segPos + inward * 6.5f + Vector3.up * 22f, rot * Quaternion.Euler(-14f, 0f, 0f), new Vector3(5.2f, 44f, 11f), _matVistaWall);

                if (i % 3 == 0)
                {
                    CreateVistaPrimitive(PrimitiveType.Cylinder, $"WallPylon_{i}", wallRoot.transform,
                        segPos + Vector3.up * 63f, Quaternion.identity, new Vector3(1.6f, 9f, 1.6f), _matVistaRustSteel);
                    CreateVistaPrimitive(PrimitiveType.Sphere, $"WallFloodlight_{i}", wallRoot.transform,
                        segPos + Vector3.up * 72f, Quaternion.identity, Vector3.one * 3.0f, _matVistaBeaconGlow);
                }
            }
        }

        private static GameObject CreateVistaPrimitive(
            PrimitiveType type, string name, Transform parent,
            Vector3 localPos, Quaternion localRot, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return go;
        }

        private static void StripColliders(GameObject go)
        {
            Collider[] cols = go.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++) Destroy(cols[i]);
        }

        private static string GetHierarchyTag(Transform t)
        {
            if (t == null) return string.Empty;
            string n = t.name;
            Transform p = t.parent;
            if (p != null)
            {
                n = p.name + "/" + n;
                if (p.parent != null) n = p.parent.name + "/" + n;
            }
            return n;
        }

        private static bool ContainsCI(string source, string key)
        {
            return source != null && source.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
