#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AstralFrontier.Editor
{
    public static class AstralFrontierPrototypeSetup
    {
        private const string BaseAssetPath = "Assets/AstralFrontier";
        private const string ModelsPath = BaseAssetPath + "/Models";
        private const string ScenesPath = BaseAssetPath + "/Scenes";
        private const string SceneFile = ScenesPath + "/AstralFrontier_Prototype.unity";

        [MenuItem("Astral Frontier/Build Prototype Scene")]
        public static void BuildPrototypeScene()
        {
            if (!Directory.Exists(ScenesPath))
            {
                Directory.CreateDirectory(ScenesPath);
                AssetDatabase.Refresh();
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Shader celShader = Shader.Find("AstralFrontier/AstralCelShader") ?? Shader.Find("Standard");

            // 1. Atmospheric Lighting & Stylized Sky
            SetupLighting();

            // 2. Floating Island Combat Arena
            GameObject island = InstantiateModel("FloatingIsland", Vector3.zero, Quaternion.identity);
            if (island != null)
            {
                ApplyCelShaderToHierarchy(island, celShader);
                foreach (MeshFilter mf in island.GetComponentsInChildren<MeshFilter>())
                {
                    if (mf.gameObject.GetComponent<Collider>() == null)
                    {
                        mf.gameObject.AddComponent<MeshCollider>();
                    }
                }
            }

            // 3. Golden Extraction Beacon
            GameObject beacon = InstantiateModel("ExtractionBeacon", new Vector3(0f, 0f, 11.5f), Quaternion.identity);
            if (beacon != null)
            {
                ApplyCelShaderToHierarchy(beacon, celShader);
                ExtractionBeacon eb = beacon.AddComponent<ExtractionBeacon>();

                // Pulsing golden sky beam
                GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                beam.name = "ExtractionSkyBeam";
                Object.DestroyImmediate(beam.GetComponent<Collider>());
                beam.transform.SetParent(beacon.transform, false);
                beam.transform.localPosition = new Vector3(0f, 25f, 0f);
                beam.transform.localScale = new Vector3(0.45f, 25f, 0.45f);
                Material beamMat = new Material(celShader);
                beamMat.color = new Color(1.0f, 0.78f, 0.18f, 0.85f);
                if (beamMat.HasProperty("_EmissionColor")) beamMat.SetColor("_EmissionColor", new Color(1.0f, 0.75f, 0.15f));
                if (beamMat.HasProperty("_EmissionStrength")) beamMat.SetFloat("_EmissionStrength", 4.5f);
                beam.GetComponent<Renderer>().sharedMaterial = beamMat;
                beam.SetActive(false);
                eb.skyBeamObject = beam;

                GameObject lightObj = new GameObject("BeaconPointLight");
                lightObj.transform.SetParent(beacon.transform, false);
                lightObj.transform.localPosition = new Vector3(0f, 3.2f, 0f);
                Light pt = lightObj.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.color = new Color(1.0f, 0.78f, 0.25f);
                pt.range = 14f;
                pt.intensity = 2.2f;
                eb.beaconLight = pt;
            }

            // 4. Crystal Beast Boss with auto-wired BreakableBossPart child meshes
            GameObject boss = InstantiateModel("CrystalBeastBoss", new Vector3(0f, 0f, -6.5f), Quaternion.identity);
            if (boss != null)
            {
                ApplyCelShaderToHierarchy(boss, celShader);
                CrystalBeastBoss bossComp = boss.AddComponent<CrystalBeastBoss>();

                foreach (Transform child in boss.GetComponentsInChildren<Transform>(true))
                {
                    if (child == boss.transform) continue;
                    MeshFilter mf = child.GetComponent<MeshFilter>();
                    if (mf == null) continue;

                    if (child.gameObject.GetComponent<Collider>() == null)
                    {
                        child.gameObject.AddComponent<BoxCollider>();
                    }

                    if (child.name == "Part_CrownHorns")
                    {
                        AttachBreakablePart(child.gameObject, BossPartType.CrownHorns, "Crown Horns", 170f, bossComp);
                    }
                    else if (child.name == "Part_LeftWingCrystal")
                    {
                        AttachBreakablePart(child.gameObject, BossPartType.LeftWingCrystal, "Left Wing Crystal", 190f, bossComp);
                    }
                    else if (child.name == "Part_RightWingCrystal")
                    {
                        AttachBreakablePart(child.gameObject, BossPartType.RightWingCrystal, "Right Wing Crystal", 190f, bossComp);
                    }
                    else if (child.name == "Part_TailCore")
                    {
                        AttachBreakablePart(child.gameObject, BossPartType.TailCore, "Tail Reactor Core", 160f, bossComp);
                    }
                }
                bossComp.DiscoverParts();
                boss.AddComponent<BossAnimator>();
            }

            // 5. Third-Person Player + Mounted ExoticPulseRifle & EnergyGlaive + Main Camera
            BuildPlayerAndCamera(celShader);

            EditorSceneManager.SaveScene(scene, SceneFile);
            AssetDatabase.Refresh();
            Debug.Log($"[Astral Frontier] Prototype scene built and saved at {SceneFile}. Press Play to test!");
        }

        private static void SetupLighting()
        {
            GameObject sunObj = new GameObject("AstralSun");
            Light sun = sunObj.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.94f, 0.85f);
            sun.intensity = 1.45f;
            sun.shadows = LightShadows.Soft;
            sunObj.transform.rotation = Quaternion.Euler(46f, -32f, 0f);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.18f, 0.24f, 0.42f);
            RenderSettings.ambientEquatorColor = new Color(0.24f, 0.16f, 0.34f);
            RenderSettings.ambientGroundColor = new Color(0.08f, 0.08f, 0.14f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.09f, 0.08f, 0.18f);
            RenderSettings.fogDensity = 0.008f;
        }

        private static GameObject InstantiateModel(string modelName, Vector3 pos, Quaternion rot)
        {
            string assetPath = $"{ModelsPath}/{modelName}.fbx";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null)
            {
                Debug.LogWarning($"[Astral Frontier] Model not found at {assetPath}");
                return null;
            }
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name = modelName;
            instance.transform.position = pos;
            instance.transform.rotation = rot;
            return instance;
        }

        private static void AttachBreakablePart(GameObject go, BossPartType type, string displayName, float hp, CrystalBeastBoss owner)
        {
            BreakableBossPart bp = go.GetComponent<BreakableBossPart>() ?? go.AddComponent<BreakableBossPart>();
            bp.partType = type;
            bp.partDisplayName = displayName;
            bp.maxHealth = hp;
            bp.currentHealth = hp;
            bp.ownerBoss = owner;
        }

        private static void BuildPlayerAndCamera(Shader celShader)
        {
            GameObject player = new GameObject("AstralPlayer");
            player.transform.position = new Vector3(0f, 1.4f, 16.5f);
            player.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

            CharacterController cc = player.AddComponent<CharacterController>();
            cc.height = 1.9f;
            cc.radius = 0.42f;
            cc.center = new Vector3(0f, 0.95f, 0f);

            // Stylized Hunter visual capsule + glowing cyan visor
            GameObject bodyVis = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            bodyVis.name = "HunterBody";
            Object.DestroyImmediate(bodyVis.GetComponent<Collider>());
            bodyVis.transform.SetParent(player.transform, false);
            bodyVis.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            bodyVis.transform.localScale = new Vector3(0.75f, 0.95f, 0.75f);
            Material bodyMat = new Material(celShader);
            bodyMat.color = new Color(0.16f, 0.22f, 0.34f);
            bodyVis.GetComponent<Renderer>().sharedMaterial = bodyMat;

            GameObject visor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visor.name = "HunterVisor";
            Object.DestroyImmediate(visor.GetComponent<Collider>());
            visor.transform.SetParent(player.transform, false);
            visor.transform.localPosition = new Vector3(0f, 1.56f, 0.32f);
            visor.transform.localScale = new Vector3(0.42f, 0.14f, 0.16f);
            Material visorMat = new Material(celShader);
            visorMat.color = new Color(0.10f, 0.94f, 1.0f);
            if (visorMat.HasProperty("_EmissionColor")) visorMat.SetColor("_EmissionColor", new Color(0.10f, 0.94f, 1.0f));
            if (visorMat.HasProperty("_EmissionStrength")) visorMat.SetFloat("_EmissionStrength", 3.5f);
            visor.GetComponent<Renderer>().sharedMaterial = visorMat;

            // Mount ExoticPulseRifle
            GameObject rifle = InstantiateModel("ExoticPulseRifle", Vector3.zero, Quaternion.identity);
            Transform muzzleTransform = null;
            if (rifle != null)
            {
                ApplyCelShaderToHierarchy(rifle, celShader);
                rifle.transform.SetParent(player.transform, false);
                rifle.transform.localPosition = new Vector3(0.44f, 1.24f, 0.55f);
                rifle.transform.localRotation = Quaternion.identity;

                GameObject muzzle = new GameObject("MuzzlePoint");
                muzzle.transform.SetParent(rifle.transform, false);
                muzzle.transform.localPosition = new Vector3(0f, 0.05f, 0.52f);
                muzzleTransform = muzzle.transform;
            }

            // Mount EnergyGlaive
            GameObject glaive = InstantiateModel("EnergyGlaive", Vector3.zero, Quaternion.identity);
            if (glaive != null)
            {
                ApplyCelShaderToHierarchy(glaive, celShader);
                glaive.transform.SetParent(player.transform, false);
                glaive.transform.localPosition = new Vector3(0.55f, 1.18f, 0.45f);
                glaive.transform.localRotation = Quaternion.Euler(28f, 0f, -15f);
                glaive.SetActive(false);
            }

            // Main Camera
            GameObject camObj = new GameObject("Main Camera");
            camObj.tag = "MainCamera";
            Camera cam = camObj.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.06f, 0.14f);
            camObj.AddComponent<AudioListener>();
            camObj.transform.position = player.transform.position + new Vector3(-0.85f, 2.05f, 4.4f);
            camObj.transform.LookAt(player.transform.position + Vector3.up * 1.4f);

            // Attach gameplay scripts
            SkillTreeManager skillTree = player.AddComponent<SkillTreeManager>();
            FateWheelGambling fateWheel = player.AddComponent<FateWheelGambling>();
            ExoticWeaponController weapon = player.AddComponent<ExoticWeaponController>();
            PlayerController pc = player.AddComponent<PlayerController>();
            player.AddComponent<HunterAnimator>();
            player.AddComponent<GameMenuManager>();
            player.AddComponent<PrototypeHUD>();

            pc.playerCamera = cam;
            pc.pulseRifleObject = rifle;
            pc.energyGlaiveObject = glaive;
            weapon.aimCamera = cam;
            weapon.muzzlePoint = muzzleTransform;
        }

        private static void ApplyCelShaderToHierarchy(GameObject root, Shader celShader)
        {
            if (celShader == null) return;
            string matsDir = BaseAssetPath + "/Materials";
            if (!Directory.Exists(matsDir))
            {
                Directory.CreateDirectory(matsDir);
                AssetDatabase.Refresh();
            }

            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                Material[] celMats = new Material[mats.Length];
                for (int i = 0; i < mats.Length; i++)
                {
                    Material src = mats[i];
                    string matName = (src != null ? src.name : "Default") + "_Cel";
                    string matPath = $"{matsDir}/{matName}.mat";
                    Material m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (m == null)
                    {
                        m = new Material(celShader);
                        m.name = matName;
                        if (src != null)
                        {
                            Color baseCol = src.HasProperty("_BaseColor")
                                ? src.GetColor("_BaseColor")
                                : (src.HasProperty("_Color") ? src.color : Color.gray);
                            m.SetColor("_Color", baseCol);

                            bool isGlow = src.name.Contains("Cyan") || src.name.Contains("Violet") || src.name.Contains("Gold_Glow") || src.name.Contains("GoldenCore");
                            if (isGlow)
                            {
                                m.SetColor("_EmissionColor", baseCol);
                                m.SetFloat("_EmissionStrength", 2.4f);
                            }
                        }
                        AssetDatabase.CreateAsset(m, matPath);
                    }
                    celMats[i] = m;
                }
                r.sharedMaterials = celMats;
            }
        }
    }
}
#endif
