#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace AstralFrontier.Editor
{
    public static class AstralFrontierLevelBuilder
    {
        private const string BaseAssetPath = "Assets/AstralFrontier";
        private const string ModelsPath = BaseAssetPath + "/Models";
        private const string MaterialsPath = BaseAssetPath + "/Materials";
        private const string TexturesPath = BaseAssetPath + "/Textures";
        private const string AudioPath = BaseAssetPath + "/Audio";
        private const string AnimationsPath = BaseAssetPath + "/Animations";
        private const string ScenesPath = BaseAssetPath + "/Scenes";
        private const string HunterRiggedFbxPath = ModelsPath + "/HunterCharacterRigged.fbx";
        private const string HunterControllerPath = AnimationsPath + "/HunterAnimatorController.controller";
        private const string SceneFile = ScenesPath + "/AstralFrontier_Level01.unity";

        [MenuItem("Astral Frontier/Build Full Level Scene")]
        public static void BuildFullLevelScene()
        {
            EnsureDirectories();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Shader celShader = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("AstralFrontier/AstralCelShader")
                ?? Shader.Find("Standard");

            // 0. Configure normal maps, PBR textured materials, rigged Hunter FBX, and AnimatorController
            ConfigureNormalMapImporters();
            EnsurePbrMaterials(celShader);
            ConfigureRiggedHunterModel();
            AnimatorController hunterController = BuildHunterAnimatorController();

            // 1. Skybox & Lighting
            SetupSkyAndLighting(celShader);

            // 2. Seeded Procedural World Generator (generates preview archipelago in Editor + randomizes on Play)
            ProceduralWorldGenerator worldGen = BuildProceduralWorldGenerator();
            worldGen.GenerateWorld(worldGen.currentSeed);

            // 3. URP Global Post-Processing Volume (Bloom, ACES Tonemapping, Vignette, ColorAdjustments)
            SetupPostProcessingVolume();

            // 4. Centralized Sci-Fi AudioManager (12 WAV SFX)
            BuildAudioManager();

            // 5. Player Spawn (HunterCharacterRigged.fbx + Avatar + AnimatorController) + Weapons + Third-Person Camera
            BuildPlayerAndCamera(worldGen.SpawnPadPosition, worldGen.SpawnPadRotation, celShader, hunterController);

            EditorSceneManager.SaveScene(scene, SceneFile);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Astral Frontier] Full Level scene built and saved at " + SceneFile + ". Press Play to explore!");
        }

        private static void EnsureDirectories()
        {
            if (!Directory.Exists(ScenesPath)) Directory.CreateDirectory(ScenesPath);
            if (!Directory.Exists(MaterialsPath)) Directory.CreateDirectory(MaterialsPath);
            if (!Directory.Exists(AnimationsPath)) Directory.CreateDirectory(AnimationsPath);
            AssetDatabase.Refresh();
        }

        private static void SetupSkyAndLighting(Shader celShader)
        {
            // Apply procedural URP Astral Skybox
            Shader skyShader = Shader.Find("AstralFrontier/AstralSkybox");
            if (skyShader != null)
            {
                string skyMatPath = MaterialsPath + "/AstralSkybox_Mat.mat";
                Material skyMat = AssetDatabase.LoadAssetAtPath<Material>(skyMatPath);
                if (skyMat == null)
                {
                    skyMat = new Material(skyShader);
                    skyMat.name = "AstralSkybox_Mat";
                    AssetDatabase.CreateAsset(skyMat, skyMatPath);
                }
                else
                {
                    skyMat.shader = skyShader;
                }
                RenderSettings.skybox = skyMat;
            }

            // Warm golden-violet directional sun
            GameObject sunObj = new GameObject("AstralSun_Key");
            Light sun = sunObj.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.90f, 0.78f);
            sun.intensity = 0.95f;
            sun.shadows = LightShadows.Soft;
            sunObj.transform.rotation = Quaternion.Euler(36f, -32f, 0f);

            // Subtle cosmic teal rim fill directional light
            GameObject fillObj = new GameObject("AstralRim_Fill");
            Light fill = fillObj.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.color = new Color(0.45f, 0.78f, 1.0f);
            fill.intensity = 0.14f;
            fill.shadows = LightShadows.None;
            fillObj.transform.rotation = Quaternion.Euler(22f, 148f, 0f);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.22f, 0.24f, 0.46f);
            RenderSettings.ambientEquatorColor = new Color(0.28f, 0.16f, 0.38f);
            RenderSettings.ambientGroundColor = new Color(0.09f, 0.09f, 0.18f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.11f, 0.08f, 0.22f);
            RenderSettings.fogDensity = 0.0038f;
        }

        private static void BuildVista(Shader celShader)
        {
            GameObject vistaRoot = new GameObject("CosmicVista");

            // Huge Ringed Planet hanging dramatically in the northern twilight sky
            GameObject planet = InstantiateModel("RingedPlanet", new Vector3(-72f, 92f, -235f), Quaternion.Euler(12f, 24f, -14f), vistaRoot.transform);
            if (planet != null)
            {
                planet.transform.localScale = Vector3.one * 7.2f;
                ApplyCelShaderToHierarchy(planet, celShader);
                WorldPropAnimator pAnim = planet.AddComponent<WorldPropAnimator>();
                pAnim.rotateSpeed = new Vector3(0f, 1.35f, 0.25f);
            }

            // 5 Distant Floating Vista Islands with Spire silhouettes
            Vector3[] vistaPositions = new Vector3[]
            {
                new Vector3(-96f, -16f, -72f),
                new Vector3(110f, 20f, -86f),
                new Vector3(-112f, 14f, 44f),
                new Vector3(102f, -24f, 68f),
                new Vector3(24f, 32f, -155f)
            };
            float[] vistaScales = new float[] { 0.85f, 0.72f, 0.65f, 0.90f, 1.05f };

            for (int i = 0; i < vistaPositions.Length; i++)
            {
                GameObject vIsl = InstantiateModel("FloatingIsland", vistaPositions[i], Quaternion.Euler(0f, i * 68f, 0f), vistaRoot.transform);
                if (vIsl != null)
                {
                    vIsl.name = "VistaIsland_" + (i + 1);
                    vIsl.transform.localScale = Vector3.one * vistaScales[i];
                    ApplyCelShaderToHierarchy(vIsl, celShader);
                    WorldPropAnimator vIslAnim = vIsl.AddComponent<WorldPropAnimator>();
                    vIslAnim.bobAmplitude = 1.3f + i * 0.25f;
                    vIslAnim.bobFrequency = 0.35f + i * 0.05f;
                    vIslAnim.phaseOffset = i * 1.25f;

                    GameObject vSpire = InstantiateModel("SpireTower", vistaPositions[i] + new Vector3(0f, -0.2f, 0f), Quaternion.Euler(0f, i * 45f, 0f), vistaRoot.transform);
                    if (vSpire != null)
                    {
                        vSpire.name = "VistaSpire_" + (i + 1);
                        vSpire.transform.localScale = Vector3.one * (vistaScales[i] * 1.15f);
                        ApplyCelShaderToHierarchy(vSpire, celShader);
                        WorldPropAnimator vSpAnim = vSpire.AddComponent<WorldPropAnimator>();
                        vSpAnim.bobAmplitude = 1.3f + i * 0.25f;
                        vSpAnim.bobFrequency = 0.35f + i * 0.05f;
                        vSpAnim.phaseOffset = i * 1.25f;
                    }
                }
            }
        }

        private static void BuildLandingOutpost(Shader celShader)
        {
            GameObject root = new GameObject("Island1_LandingOutpost");

            GameObject island = InstantiateModel("FloatingIsland", new Vector3(0f, 0f, 48.5f), Quaternion.Euler(0f, 180f, 0f), root.transform);
            if (island != null)
            {
                island.name = "OutpostIsland";
                island.transform.localScale = new Vector3(0.58f, 0.72f, 0.58f);
                ApplyCelShaderToHierarchy(island, celShader);
                AddMeshColliders(island);
            }

            // Grand Ancient Archway framing the northern exit onto Energy Bridge 1
            GameObject arch = InstantiateModel("AncientArchway", new Vector3(0f, 0f, 38.4f), Quaternion.identity, root.transform);
            if (arch != null)
            {
                ApplyCelShaderToHierarchy(arch, celShader);
                AddMeshColliders(arch);
                AddPointLight(arch.transform, "ArchKeystoneLight", new Vector3(0f, 5.8f, 0f), new Color(0.10f, 0.92f, 1.0f), 14f, 2.2f);
                WorldPropAnimator archAnim = arch.AddComponent<WorldPropAnimator>();
                archAnim.pulseScaleAmplitude = 0.008f;
                archAnim.pulseFrequency = 1.6f;
            }

            // Fate Wheel Gambling Terminal on right side of outpost
            GameObject fate = InstantiateModel("FateTerminal", new Vector3(5.6f, 0f, 46.0f), Quaternion.Euler(0f, -140f, 0f), root.transform);
            if (fate != null)
            {
                ApplyCelShaderToHierarchy(fate, celShader);
                AddBoxCollider(fate, new Vector3(0f, 1.3f, 0f), new Vector3(2.2f, 2.6f, 2.2f));
                AddPointLight(fate.transform, "FateTerminalLight", new Vector3(0f, 2.4f, 0.3f), new Color(1.0f, 0.76f, 0.22f), 13f, 2.6f);
                WorldPropAnimator fateAnim = fate.AddComponent<WorldPropAnimator>();
                fateAnim.pulseScaleAmplitude = 0.015f;
                fateAnim.pulseFrequency = 2.2f;
                AddAmbientVfx(fate.transform, "FateTerminalVFX", new Vector3(0f, 0.6f, 0f), AmbientVfxType.FateTerminalAura, new Color(1.0f, 0.78f, 0.22f), new Color(0.14f, 0.94f, 1.0f), 1.4f, 1.0f);
            }

            // Tactical cover barriers & crystal clusters
            PlaceProp("TacticalCoverBarrier", new Vector3(-5.8f, 0f, 44.5f), Quaternion.Euler(0f, 25f, 0f), Vector3.one, root.transform, celShader, true);
            PlaceProp("TacticalCoverBarrier", new Vector3(6.2f, 0f, 52.0f), Quaternion.Euler(0f, -35f, 0f), Vector3.one, root.transform, celShader, true);
            PlaceCrystal("CrystalCluster", new Vector3(-7.8f, 0f, 51.5f), Quaternion.Euler(0f, 35f, 0f), 1.05f, root.transform, celShader, new Color(0.68f, 0.22f, 1.0f));
            PlaceCrystal("CrystalCluster", new Vector3(8.0f, 0f, 41.8f), Quaternion.Euler(0f, -50f, 0f), 0.90f, root.transform, celShader, new Color(0.10f, 0.92f, 1.0f));
            AddAmbientVfx(root.transform, "OutpostCosmicMotes", new Vector3(0f, 5.0f, 48.5f), AmbientVfxType.CosmicMotes, new Color(0.16f, 0.94f, 1.0f), new Color(0.75f, 0.28f, 1.0f), 15f, 0.9f);
        }

        private static void BuildSpirePlaza(Shader celShader)
        {
            GameObject root = new GameObject("Island2_ShatteredSpirePlaza");

            // Main central island scaled 1.15x
            GameObject island = InstantiateModel("FloatingIsland", Vector3.zero, Quaternion.identity, root.transform);
            if (island != null)
            {
                island.name = "PlazaIsland";
                island.transform.localScale = new Vector3(1.15f, 1.0f, 1.15f);
                ApplyCelShaderToHierarchy(island, celShader);
                AddMeshColliders(island);
            }

            // Iconic central-west SpireTower landmark
            GameObject spire = InstantiateModel("SpireTower", new Vector3(-9.5f, 0f, -5.5f), Quaternion.Euler(0f, 28f, 0f), root.transform);
            if (spire != null)
            {
                ApplyCelShaderToHierarchy(spire, celShader);
                AddMeshColliders(spire);
                AddPointLight(spire.transform, "SpireCoreLight_Low", new Vector3(0f, 5.0f, 0f), new Color(0.68f, 0.20f, 1.0f), 22f, 3.2f);
                AddPointLight(spire.transform, "SpireCoreLight_High", new Vector3(0f, 15.0f, 0f), new Color(0.12f, 0.90f, 1.0f), 26f, 3.0f);
            }

            // Elevated Ruin Sniper / Assassin Perches + Jump Pads to launch onto them
            BuildElevatedPerch("ElevatedPerch_East", new Vector3(13.5f, 5.0f, -8.0f), new Vector3(7.0f, 0.7f, 7.0f), root.transform, celShader);
            BuildElevatedPerch("ElevatedPerch_West", new Vector3(-13.5f, 5.0f, 11.0f), new Vector3(6.5f, 0.7f, 6.5f), root.transform, celShader);

            // Jump Pad 1: Plaza -> East Sniper Perch
            BuildJumpPad("JumpPad_ToEastPerch", new Vector3(8.5f, 0f, 2.5f), Quaternion.identity, new Vector3(5.2f, 16.5f, -9.8f), "Launched to East Sniper Perch!", root.transform, celShader);
            // Jump Pad 2: Plaza -> West Assassin Perch
            BuildJumpPad("JumpPad_ToWestPerch", new Vector3(-7.2f, 0f, 16.5f), Quaternion.identity, new Vector3(-6.2f, 16.5f, -5.2f), "Launched to West Assassin Perch!", root.transform, celShader);
            // Jump Pad 3: North Rim Aerial Launch straight across chasm into Boss Sanctuary!
            BuildJumpPad("JumpPad_ToBossArena", new Vector3(-6.8f, 0f, -21.8f), Quaternion.identity, new Vector3(2.8f, 18.2f, -15.5f), "AERIAL LAUNCH into Boss Sanctuary!", root.transform, celShader);

            // Tactical cover gunfight lanes
            PlaceProp("TacticalCoverBarrier", new Vector3(-3.8f, 0f, 12.0f), Quaternion.Euler(0f, 12f, 0f), Vector3.one, root.transform, celShader, true);
            PlaceProp("TacticalCoverBarrier", new Vector3(4.5f, 0f, 10.5f), Quaternion.Euler(0f, -18f, 0f), Vector3.one, root.transform, celShader, true);
            PlaceProp("TacticalCoverBarrier", new Vector3(0.5f, 0f, -1.5f), Quaternion.Euler(0f, 8f, 0f), Vector3.one, root.transform, celShader, true);
            PlaceProp("TacticalCoverBarrier", new Vector3(9.5f, 0f, -12.5f), Quaternion.Euler(0f, -35f, 0f), Vector3.one, root.transform, celShader, true);
            PlaceProp("TacticalCoverBarrier", new Vector3(-5.2f, 0f, -15.5f), Quaternion.Euler(0f, 22f, 0f), Vector3.one, root.transform, celShader, true);

            // Glowing crystal formations
            PlaceCrystal("CrystalCluster", new Vector3(16.5f, 0f, 9.5f), Quaternion.Euler(0f, 15f, 0f), 1.35f, root.transform, celShader, new Color(0.68f, 0.22f, 1.0f));
            PlaceCrystal("CrystalCluster", new Vector3(-18.5f, 0f, -1.5f), Quaternion.Euler(0f, -40f, 0f), 1.25f, root.transform, celShader, new Color(0.10f, 0.92f, 1.0f));
            PlaceCrystal("CrystalCluster", new Vector3(12.0f, 0f, -19.5f), Quaternion.Euler(0f, 110f, 0f), 1.15f, root.transform, celShader, new Color(0.68f, 0.22f, 1.0f));

            // 3 Patrolling PvE Crystal Stalker enemies
            BuildCrystalStalker("CrystalStalker_Plaza_1", new Vector3(-4.5f, 0f, 6.5f), root.transform, celShader, true);
            BuildCrystalStalker("CrystalStalker_Plaza_2", new Vector3(7.5f, 0f, -3.5f), root.transform, celShader, true);
            BuildCrystalStalker("CrystalStalker_Plaza_3", new Vector3(1.5f, 0f, -14.5f), root.transform, celShader, true);
            AddAmbientVfx(root.transform, "PlazaCosmicMotes", new Vector3(0f, 6.0f, 0f), AmbientVfxType.CosmicMotes, new Color(0.14f, 0.92f, 1.0f), new Color(0.70f, 0.24f, 1.0f), 26f, 1.25f);
        }

        private static void BuildBossSanctuary(Shader celShader)
        {
            GameObject root = new GameObject("Island3_AstralTitanSanctuary");

            GameObject island = InstantiateModel("FloatingIsland", new Vector3(0f, 0f, -56.0f), Quaternion.Euler(0f, 45f, 0f), root.transform);
            if (island != null)
            {
                island.name = "BossSanctuaryIsland";
                island.transform.localScale = new Vector3(0.92f, 0.95f, 0.92f);
                ApplyCelShaderToHierarchy(island, celShader);
                AddMeshColliders(island);
            }

            // Grand Ancient Archway at arena entrance
            GameObject arch = InstantiateModel("AncientArchway", new Vector3(0f, 0f, -38.8f), Quaternion.identity, root.transform);
            if (arch != null)
            {
                ApplyCelShaderToHierarchy(arch, celShader);
                AddMeshColliders(arch);
                AddPointLight(arch.transform, "BossGateLight", new Vector3(0f, 5.8f, 0f), new Color(0.68f, 0.22f, 1.0f), 18f, 2.8f);
                WorldPropAnimator archAnim = arch.AddComponent<WorldPropAnimator>();
                archAnim.pulseScaleAmplitude = 0.008f;
                archAnim.pulseFrequency = 1.6f;
            }

            // Twin dramatic flanking Spire Towers framing the boss arena
            PlaceProp("SpireTower", new Vector3(-14.5f, 0f, -64.5f), Quaternion.Euler(0f, 18f, 0f), Vector3.one * 0.78f, root.transform, celShader, true);
            PlaceProp("SpireTower", new Vector3(14.5f, 0f, -64.5f), Quaternion.Euler(0f, -18f, 0f), Vector3.one * 0.78f, root.transform, celShader, true);

            // Arena cover barriers & glowing crystal clusters
            PlaceProp("TacticalCoverBarrier", new Vector3(-7.5f, 0f, -47.5f), Quaternion.Euler(0f, 25f, 0f), Vector3.one, root.transform, celShader, true);
            PlaceProp("TacticalCoverBarrier", new Vector3(7.5f, 0f, -47.5f), Quaternion.Euler(0f, -25f, 0f), Vector3.one, root.transform, celShader, true);
            PlaceProp("TacticalCoverBarrier", new Vector3(-11.0f, 0f, -57.5f), Quaternion.Euler(0f, 75f, 0f), Vector3.one, root.transform, celShader, true);
            PlaceProp("TacticalCoverBarrier", new Vector3(11.0f, 0f, -57.5f), Quaternion.Euler(0f, -75f, 0f), Vector3.one, root.transform, celShader, true);

            PlaceCrystal("CrystalCluster", new Vector3(-13.5f, 0f, -50.0f), Quaternion.Euler(0f, 30f, 0f), 1.45f, root.transform, celShader, new Color(0.68f, 0.22f, 1.0f));
            PlaceCrystal("CrystalCluster", new Vector3(13.5f, 0f, -50.0f), Quaternion.Euler(0f, -45f, 0f), 1.45f, root.transform, celShader, new Color(0.10f, 0.92f, 1.0f));
            PlaceCrystal("CrystalCluster", new Vector3(0f, 0f, -72.0f), Quaternion.Euler(0f, 10f, 0f), 1.70f, root.transform, celShader, new Color(0.68f, 0.22f, 1.0f));

            // Crystal Beast Boss with all 4 BreakableBossPart child meshes auto-wired
            GameObject boss = InstantiateModel("CrystalBeastBoss", new Vector3(0f, 0f, -58.5f), Quaternion.identity, root.transform);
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
            AddAmbientVfx(root.transform, "SanctuaryCosmicMotes", new Vector3(0f, 6.5f, -56.0f), AmbientVfxType.CosmicMotes, new Color(0.78f, 0.22f, 1.0f), new Color(0.14f, 0.94f, 1.0f), 22f, 1.15f);
        }

        private static void BuildExtractionOverlook(Shader celShader)
        {
            GameObject root = new GameObject("Island4_ExtractionOverlook");
            float yOff = 0.25f;

            GameObject island = InstantiateModel("FloatingIsland", new Vector3(50.0f, yOff, 0f), Quaternion.Euler(0f, -90f, 0f), root.transform);
            if (island != null)
            {
                island.name = "ExtractionIsland";
                island.transform.localScale = new Vector3(0.62f, 0.78f, 0.62f);
                ApplyCelShaderToHierarchy(island, celShader);
                AddMeshColliders(island);
            }

            // Defensive tactical cover ring around beacon
            PlaceProp("TacticalCoverBarrier", new Vector3(45.0f, yOff, 4.8f), Quaternion.Euler(0f, 130f, 0f), Vector3.one, root.transform, celShader, true);
            PlaceProp("TacticalCoverBarrier", new Vector3(45.0f, yOff, -4.8f), Quaternion.Euler(0f, 50f, 0f), Vector3.one, root.transform, celShader, true);
            PlaceProp("TacticalCoverBarrier", new Vector3(55.5f, yOff, 5.2f), Quaternion.Euler(0f, -135f, 0f), Vector3.one, root.transform, celShader, true);

            PlaceCrystal("CrystalCluster", new Vector3(57.5f, yOff, -6.5f), Quaternion.Euler(0f, 20f, 0f), 1.2f, root.transform, celShader, new Color(1.0f, 0.76f, 0.22f));
            PlaceCrystal("CrystalCluster", new Vector3(56.5f, yOff, 7.8f), Quaternion.Euler(0f, -65f, 0f), 1.1f, root.transform, celShader, new Color(0.10f, 0.92f, 1.0f));

            // Golden Extraction Beacon
            GameObject beacon = InstantiateModel("ExtractionBeacon", new Vector3(51.5f, yOff, 0f), Quaternion.identity, root.transform);
            if (beacon != null)
            {
                ApplyCelShaderToHierarchy(beacon, celShader);
                AddMeshColliders(beacon);
                WorldPropAnimator bAnim = beacon.AddComponent<WorldPropAnimator>();
                bAnim.rotateSpeed = new Vector3(0f, 16f, 0f);
                bAnim.pulseScaleAmplitude = 0.016f;
                bAnim.pulseFrequency = 2.4f;
                AddAmbientVfx(beacon.transform, "ExtractionEmberVFX", new Vector3(0f, 0.4f, 0f), AmbientVfxType.ExtractionEmbers, new Color(1.0f, 0.80f, 0.22f), new Color(1.0f, 0.46f, 0.12f), 2.2f, 1.0f);
                ExtractionBeacon eb = beacon.AddComponent<ExtractionBeacon>();

                // Pulsing golden sky beam (saved .mat asset so it never turns pink in URP)
                GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                beam.name = "ExtractionSkyBeam";
                Object.DestroyImmediate(beam.GetComponent<Collider>());
                beam.transform.SetParent(beacon.transform, false);
                beam.transform.localPosition = new Vector3(0f, 25f, 0f);
                beam.transform.localScale = new Vector3(0.45f, 25f, 0.45f);
                beam.GetComponent<Renderer>().sharedMaterial = GetOrCreateSavedCelMaterial(
                    "ExtractionSkyBeam_Cel", celShader,
                    new Color(1.0f, 0.78f, 0.18f), new Color(1.0f, 0.75f, 0.15f), 4.5f);
                beam.SetActive(false);
                eb.skyBeamObject = beam;

                Light pt = AddPointLight(beacon.transform, "BeaconPointLight", new Vector3(0f, 3.4f, 0f), new Color(1.0f, 0.78f, 0.25f), 18f, 2.8f);
                eb.beaconLight = pt;

                // Extraction-wave Crystal Stalker template (inactive until extraction starts)
                GameObject template = BuildCrystalStalker("ExtractionStalker_Template", new Vector3(51.5f, yOff, 0f), root.transform, celShader, false);
                eb.stalkerTemplate = template;
                eb.extractionWaveCount = 0; // GD-31: no ambush wave when extraction starts

                // 3 Wave spawn points around the overlook perimeter
                Vector3[] spCoords = new Vector3[]
                {
                    new Vector3(41.5f, yOff, 3.5f),
                    new Vector3(41.5f, yOff, -3.5f),
                    new Vector3(57.5f, yOff, 0f)
                };
                Transform[] spawnPts = new Transform[spCoords.Length];
                for (int i = 0; i < spCoords.Length; i++)
                {
                    GameObject sp = new GameObject("ExtractionWaveSpawn_" + (i + 1));
                    sp.transform.SetParent(root.transform, false);
                    sp.transform.position = spCoords[i];
                    spawnPts[i] = sp.transform;
                }
                eb.waveSpawnPoints = spawnPts;
            }
            AddAmbientVfx(root.transform, "ExtractionCosmicMotes", new Vector3(50.0f, 5.5f, 0f), AmbientVfxType.CosmicMotes, new Color(1.0f, 0.80f, 0.24f), new Color(0.16f, 0.94f, 1.0f), 15f, 0.95f);
        }

        private static void BuildEnergyBridge(string name, Vector3 pos, Quaternion rot, Shader celShader)
        {
            GameObject bridge = InstantiateModel("EnergyBridge", pos, rot, null);
            if (bridge == null) return;
            bridge.name = name;
            ApplyCelShaderToHierarchy(bridge, celShader);

            // Smooth, snag-free walkable BoxCollider deck flush with top surface
            BoxCollider deckCol = bridge.AddComponent<BoxCollider>();
            deckCol.center = new Vector3(0f, -0.22f, 0f);
            deckCol.size = new Vector3(4.2f, 0.46f, 14.4f);
            deckCol.isTrigger = false;

            AddPointLight(bridge.transform, "BridgeCyanGlow", new Vector3(0f, 1.4f, 0f), new Color(0.10f, 0.92f, 1.0f), 14f, 2.0f);
        }

        private static void BuildElevatedPerch(string name, Vector3 pos, Vector3 size, Transform parent, Shader celShader)
        {
            GameObject perch = new GameObject(name);
            perch.transform.SetParent(parent, false);
            perch.transform.position = pos;

            // Stone platform slab with solid BoxCollider
            GameObject slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = "PerchSlab";
            slab.transform.SetParent(perch.transform, false);
            slab.transform.localScale = size;
            slab.GetComponent<Renderer>().sharedMaterial = GetOrCreateSavedCelMaterial(
                "RuinPerchStone_Cel", celShader, new Color(0.38f, 0.43f, 0.52f), Color.black, 0f);

            // Supporting stone column reaching down to plaza floor
            GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pillar.name = "PerchPillar";
            pillar.transform.SetParent(perch.transform, false);
            pillar.transform.localPosition = new Vector3(0f, -pos.y * 0.5f, 0f);
            pillar.transform.localScale = new Vector3(2.2f, pos.y * 0.5f, 2.2f);
            pillar.GetComponent<Renderer>().sharedMaterial = GetOrCreateSavedCelMaterial(
                "RuinPerchObsidian_Cel", celShader, new Color(0.10f, 0.13f, 0.20f), Color.black, 0f);

            // Tactical cover on top of perch
            PlaceProp("TacticalCoverBarrier", pos + new Vector3(0f, size.y * 0.5f, -size.z * 0.28f), Quaternion.identity, Vector3.one * 0.9f, perch.transform, celShader, true);
        }

        private static void BuildJumpPad(string name, Vector3 pos, Quaternion rot, Vector3 launchVelocity, string message, Transform parent, Shader celShader)
        {
            GameObject pad = InstantiateModel("JumpPad", pos, rot, parent);
            if (pad == null) return;
            pad.name = name;
            ApplyCelShaderToHierarchy(pad, celShader);

            // Solid base collider so player can step onto pad
            BoxCollider solid = pad.AddComponent<BoxCollider>();
            solid.center = new Vector3(0f, 0.18f, 0f);
            solid.size = new Vector3(2.3f, 0.36f, 2.3f);

            // Trigger zone slightly above pad surface to launch PlayerController
            GameObject trigObj = new GameObject("LaunchTrigger");
            trigObj.transform.SetParent(pad.transform, false);
            BoxCollider trig = trigObj.AddComponent<BoxCollider>();
            trig.isTrigger = true;
            trig.center = new Vector3(0f, 0.65f, 0f);
            trig.size = new Vector3(2.1f, 0.95f, 2.1f);

            JumpPad jp = trigObj.AddComponent<JumpPad>();
            jp.launchVelocity = launchVelocity;
            jp.launchMessage = message;
            jp.padLight = AddPointLight(pad.transform, "JumpPadLight", new Vector3(0f, 1.1f, 0f), new Color(0.10f, 0.94f, 1.0f), 9f, 2.2f);
            WorldPropAnimator jpAnim = pad.AddComponent<WorldPropAnimator>();
            jpAnim.pulseScaleAmplitude = 0.024f;
            jpAnim.pulseFrequency = 3.2f;
            AddAmbientVfx(pad.transform, "JumpPadVFX", new Vector3(0f, 0.25f, 0f), AmbientVfxType.JumpPadStream, new Color(0.10f, 0.96f, 1.0f), new Color(0.65f, 0.95f, 1.0f), 1.1f, 1.0f);
        }

        private static GameObject BuildCrystalStalker(string name, Vector3 pos, Transform parent, Shader celShader, bool active)
        {
            GameObject stalker = InstantiateModel("CrystalBeastBoss", pos, Quaternion.identity, parent);
            if (stalker == null) return null;
            stalker.name = name;
            stalker.transform.localScale = Vector3.one * 0.36f;
            ApplyCelShaderToHierarchy(stalker, celShader);

            // Give the agile crystal hound a clean hit collider + AI script
            BoxCollider col = stalker.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.5f, 0f);
            col.size = new Vector3(2.6f, 3.0f, 4.4f);

            CrystalStalkerEnemy ai = stalker.AddComponent<CrystalStalkerEnemy>();
            ai.enemyName = "Crystal Stalker";
            ai.maxHealth = 140f;
            ai.currentHealth = 140f;
            ai.patrolRadius = 7.5f;
            ai.aggroRange = 22f;

            stalker.SetActive(active);
            return stalker;
        }

        private static void BuildPlayerAndCamera(Vector3 spawnPos, Quaternion spawnRot, Shader celShader, AnimatorController hunterController)
        {
            GameObject player = new GameObject("AstralPlayer");
            player.transform.position = spawnPos;
            player.transform.rotation = spawnRot;

            CharacterController cc = player.AddComponent<CharacterController>();
            cc.height = 1.9f;
            cc.radius = 0.42f;
            cc.center = new Vector3(0f, 0.95f, 0f);
            cc.stepOffset = 0.45f;
            cc.slopeLimit = 48f;
            cc.skinWidth = 0.06f;
            cc.minMoveDistance = 0f;

            // Real Rigged Exo-Hunter Character with baked skeletal animations
            GameObject hunterVis = InstantiateModel("HunterCharacterRigged", Vector3.zero, Quaternion.identity, player.transform)
                ?? InstantiateModel("HunterCharacter", Vector3.zero, Quaternion.identity, player.transform);
            Animator hunterAnimComp = null;
            if (hunterVis != null)
            {
                hunterVis.name = "HunterVisual";
                hunterVis.transform.localPosition = Vector3.zero;
                hunterVis.transform.localRotation = Quaternion.identity;
                ApplyHunterPbrMaterials(hunterVis, celShader);

                hunterAnimComp = hunterVis.GetComponentInChildren<Animator>(true);
                if (hunterAnimComp == null)
                {
                    hunterAnimComp = hunterVis.AddComponent<Animator>();
                }
                Avatar hunterAvatar = LoadHunterAvatar();
                if (hunterAvatar != null)
                {
                    hunterAnimComp.avatar = hunterAvatar;
                }
                hunterAnimComp.applyRootMotion = false;
                hunterAnimComp.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                if (hunterController != null)
                {
                    hunterAnimComp.runtimeAnimatorController = hunterController;
                }
            }

            // Mounted Exotic Pulse Rifle (HunterAnimator attaches it to Hand.R / Weapon bone at Start)
            GameObject rifle = InstantiateModel("ExoticPulseRifle", Vector3.zero, Quaternion.identity, player.transform);
            Transform muzzle = null;
            if (rifle != null)
            {
                rifle.transform.localPosition = new Vector3(0.36f, 1.24f, 0.46f);
                rifle.transform.localRotation = Quaternion.identity;
                ApplyCelShaderToHierarchy(rifle, celShader);

                GameObject muzzleObj = new GameObject("MuzzlePoint");
                muzzleObj.transform.SetParent(rifle.transform, false);
                muzzleObj.transform.localPosition = new Vector3(0f, 0.05f, 0.52f);
                muzzle = muzzleObj.transform;
            }

            // Mounted Energy Glaive (swapped in when vaulting / slashing)
            GameObject glaive = InstantiateModel("EnergyGlaive", Vector3.zero, Quaternion.identity, player.transform);
            if (glaive != null)
            {
                glaive.transform.localPosition = new Vector3(0.42f, 1.18f, 0.34f);
                glaive.transform.localRotation = Quaternion.Euler(58f, 0f, -15f);
                ApplyCelShaderToHierarchy(glaive, celShader);
                glaive.SetActive(false);
            }

            // Third-person Main Camera with URP Post-Processing enabled
            GameObject camObj = new GameObject("Main Camera");
            camObj.tag = "MainCamera";
            Camera cam = camObj.AddComponent<Camera>();
            cam.fieldOfView = 65f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 800f;
            cam.clearFlags = CameraClearFlags.Skybox;
            UniversalAdditionalCameraData camData = camObj.GetComponent<UniversalAdditionalCameraData>()
                ?? camObj.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.stopNaN = true;
            camObj.AddComponent<AudioListener>();
            camObj.transform.position = spawnPos + spawnRot * new Vector3(0.85f, 2.05f, -4.4f);
            camObj.transform.rotation = spawnRot;

            // Core Gameplay Scripts
            PlayerController pc = player.AddComponent<PlayerController>();
            pc.playerCamera = cam;
            pc.pulseRifleObject = rifle;
            pc.energyGlaiveObject = glaive;
            pc.respawnPosition = spawnPos;

            ExoticWeaponController wc = player.AddComponent<ExoticWeaponController>();
            wc.muzzlePoint = muzzle;

            player.AddComponent<SkillTreeManager>();
            player.AddComponent<FateWheelGambling>();
            HunterAnimator ha = player.AddComponent<HunterAnimator>();
            ha.visualRoot = hunterVis != null ? hunterVis.transform : null;
            ha.animator = hunterAnimComp;
            player.AddComponent<InventoryManager>();
            player.AddComponent<InventoryUI>();
            player.AddComponent<ControlsMenuUI>();
            player.AddComponent<GameMenuManager>();
            player.AddComponent<PrototypeHUD>();
        }

        private static GameObject PlaceProp(string modelName, Vector3 pos, Quaternion rot, Vector3 scale, Transform parent, Shader celShader, bool addCollider)
        {
            GameObject go = InstantiateModel(modelName, pos, rot, parent);
            if (go == null) return null;
            go.transform.localScale = scale;
            ApplyCelShaderToHierarchy(go, celShader);
            if (addCollider) AddMeshColliders(go);
            return go;
        }

        private static void PlaceCrystal(string modelName, Vector3 pos, Quaternion rot, float scale, Transform parent, Shader celShader, Color lightColor)
        {
            GameObject go = PlaceProp(modelName, pos, rot, Vector3.one * scale, parent, celShader, true);
            if (go != null)
            {
                AddPointLight(go.transform, "CrystalGlowLight", new Vector3(0f, 1.5f, 0f), lightColor, 11f * scale, 1.8f);
                AddAmbientVfx(go.transform, "CrystalSparkleVFX", new Vector3(0f, 1.3f, 0f), AmbientVfxType.CrystalSparkles, lightColor, new Color(0.14f, 0.94f, 1.0f), 1.35f * scale, 1.0f);
            }
        }

        private static AstralAmbientVFX AddAmbientVfx(Transform parent, string name, Vector3 localPos, AmbientVfxType type, Color primary, Color secondary, float radius, float mult)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            AstralAmbientVFX vfx = go.AddComponent<AstralAmbientVFX>();
            vfx.vfxType = type;
            vfx.primaryColor = primary;
            vfx.secondaryColor = secondary;
            vfx.areaRadius = radius;
            vfx.emissionMultiplier = mult;
            return vfx;
        }

        private static Light AddPointLight(Transform parent, string name, Vector3 localPos, Color color, float range, float intensity)
        {
            // Point lights disabled to keep world lighting clean and never blinding
            return null;
        }

        private static void AddMeshColliders(GameObject root)
        {
            CollisionUtility.EnsureSolidMeshColliders(root);
        }

        private static void AddBoxCollider(GameObject go, Vector3 center, Vector3 size)
        {
            if (go.GetComponent<Collider>() == null)
            {
                BoxCollider bc = go.AddComponent<BoxCollider>();
                bc.center = center;
                bc.size = size;
            }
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

        private static GameObject InstantiateModel(string modelName, Vector3 pos, Quaternion rot, Transform parent)
        {
            string assetPath = ModelsPath + "/" + modelName + ".fbx";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null)
            {
                Debug.LogWarning("[Astral Frontier] Model not found at " + assetPath);
                return null;
            }
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name = modelName;
            if (parent != null) instance.transform.SetParent(parent, false);
            instance.transform.position = pos;
            instance.transform.rotation = rot;
            return instance;
        }

        private static Material GetOrCreateSavedCelMaterial(string matName, Shader celShader, Color baseCol, Color emissionCol, float emissionStrength)
        {
            string matPath = MaterialsPath + "/" + matName + ".mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (m == null)
            {
                m = new Material(celShader);
                m.name = matName;
                if (m.HasProperty("_Color")) m.SetColor("_Color", baseCol);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseCol);
                if (emissionStrength > 0f && m.HasProperty("_EmissionColor"))
                {
                    m.SetColor("_EmissionColor", emissionCol);
                    if (m.HasProperty("_EmissionStrength")) m.SetFloat("_EmissionStrength", emissionStrength);
                }
                AssetDatabase.CreateAsset(m, matPath);
            }
            return m;
        }

        private static void ConfigureNormalMapImporters()
        {
            string[] normalFiles =
            {
                TexturesPath + "/tex_basalt_normal.png",
                TexturesPath + "/tex_outpost_hex_normal.png",
                TexturesPath + "/tex_crystal_normal.png",
                TexturesPath + "/tex_spire_stone_normal.png"
            };
            bool anyChanged = false;
            foreach (string path in normalFiles)
            {
                TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti != null && ti.textureType != TextureImporterType.NormalMap)
                {
                    ti.textureType = TextureImporterType.NormalMap;
                    ti.wrapMode = TextureWrapMode.Repeat;
                    ti.SaveAndReimport();
                    anyChanged = true;
                }
            }
            if (anyChanged) AssetDatabase.Refresh();
        }

        private static Material _matBasaltIsland;
        private static Material _matOutpostHex;
        private static Material _matAstralCrystal;
        private static Material _matSpireStone;
        private static Material _matEnergyBridge;
        private static Material _matJumpPad;
        private static Material _matGoldAccent;
        private static Material _matBossArmor;
        private static Material _matBossCrystal;
        private static Material _matStalker;
        private static Material _matSkyBeam;

        private static ProceduralWorldGenerator BuildProceduralWorldGenerator()
        {
            GameObject genObj = new GameObject("ProceduralWorldGenerator");
            ProceduralWorldGenerator gen = genObj.AddComponent<ProceduralWorldGenerator>();
            gen.currentSeed = 420771;
            gen.randomizeSeedOnStart = true;

            gen.floatingIslandPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsPath + "/FloatingIsland.fbx");
            gen.energyBridgePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsPath + "/EnergyBridge.fbx");
            gen.jumpPadPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsPath + "/JumpPad.fbx");
            gen.spireTowerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsPath + "/SpireTower.fbx");
            gen.ancientArchwayPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsPath + "/AncientArchway.fbx");
            gen.coverBarrierPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsPath + "/TacticalCoverBarrier.fbx");
            gen.crystalClusterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsPath + "/CrystalCluster.fbx");
            gen.fateTerminalPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsPath + "/FateTerminal.fbx");
            gen.extractionBeaconPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsPath + "/ExtractionBeacon.fbx");
            gen.ringedPlanetPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsPath + "/RingedPlanet.fbx");
            gen.crystalBeastBossPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsPath + "/CrystalBeastBoss.fbx");
            gen.outpostBuildingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsPath + "/OutpostBuilding.fbx");
            gen.ruinedTemplePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsPath + "/RuinedTemple.fbx");
            gen.watchtowerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsPath + "/Watchtower.fbx");
            gen.supplyCratePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsPath + "/SupplyCrate.fbx");

            gen.matBasalt = _matBasaltIsland;
            gen.matOutpostHex = _matOutpostHex;
            gen.matCrystal = _matAstralCrystal;
            gen.matSpireStone = _matSpireStone;
            gen.matEnergyBridge = _matEnergyBridge;
            gen.matJumpPad = _matJumpPad;
            gen.matGoldAccent = _matGoldAccent;
            gen.matBossArmor = _matBossArmor;
            gen.matBossCrystal = _matBossCrystal;
            gen.matStalker = _matStalker;
            gen.matSkyBeam = _matSkyBeam;

            return gen;
        }

        private static Avatar LoadHunterAvatar()
        {
            Avatar av = AssetDatabase.LoadAssetAtPath<Avatar>(HunterRiggedFbxPath);
            if (av != null) return av;
            Object[] all = AssetDatabase.LoadAllAssetsAtPath(HunterRiggedFbxPath);
            if (all != null)
            {
                foreach (Object obj in all)
                {
                    if (obj is Avatar found) return found;
                }
            }
            return null;
        }

        private static void EnsurePbrMaterials(Shader urpLit)
        {
            _matBasaltIsland = CreateOrUpdatePbrMaterial(
                "Mat_BasaltIsland", urpLit,
                TexturesPath + "/tex_basalt_albedo.png",
                TexturesPath + "/tex_basalt_normal.png",
                new Vector2(6f, 6f), new Color(0.85f, 0.85f, 0.92f),
                0.10f, 0.25f, 1.35f, Color.black);

            _matOutpostHex = CreateOrUpdatePbrMaterial(
                "Mat_OutpostHex", urpLit,
                TexturesPath + "/tex_outpost_hex_albedo.png",
                TexturesPath + "/tex_outpost_hex_normal.png",
                new Vector2(3f, 3f), new Color(0.90f, 0.94f, 1.0f),
                0.65f, 0.58f, 1.20f, Color.black);

            _matAstralCrystal = CreateOrUpdatePbrMaterial(
                "Mat_AstralCrystal", urpLit,
                TexturesPath + "/tex_crystal_albedo.png",
                TexturesPath + "/tex_crystal_normal.png",
                new Vector2(2f, 2f), new Color(0.55f, 0.95f, 1.0f),
                0.20f, 0.88f, 1.50f, new Color(0.18f, 1.45f, 1.85f));

            _matSpireStone = CreateOrUpdatePbrMaterial(
                "Mat_SpireStone", urpLit,
                TexturesPath + "/tex_spire_stone_albedo.png",
                TexturesPath + "/tex_spire_stone_normal.png",
                new Vector2(3f, 3f), new Color(0.88f, 0.86f, 0.95f),
                0.18f, 0.32f, 1.30f, Color.black);

            _matEnergyBridge = CreateOrUpdatePbrMaterial(
                "Mat_EnergyBridge", urpLit,
                TexturesPath + "/tex_outpost_hex_albedo.png",
                TexturesPath + "/tex_outpost_hex_normal.png",
                new Vector2(2f, 6f), new Color(0.28f, 0.84f, 0.98f),
                0.45f, 0.78f, 1.0f, new Color(0.10f, 1.15f, 1.55f));

            _matJumpPad = CreateOrUpdatePbrMaterial(
                "Mat_JumpPad", urpLit,
                TexturesPath + "/tex_outpost_hex_albedo.png",
                TexturesPath + "/tex_outpost_hex_normal.png",
                new Vector2(2f, 2f), new Color(0.32f, 0.90f, 1.0f),
                0.60f, 0.75f, 1.10f, new Color(0.12f, 1.25f, 1.65f));

            _matGoldAccent = CreateOrUpdatePbrMaterial(
                "Mat_GoldAccent", urpLit,
                TexturesPath + "/tex_outpost_hex_albedo.png",
                TexturesPath + "/tex_outpost_hex_normal.png",
                new Vector2(2f, 2f), new Color(0.98f, 0.78f, 0.24f),
                0.78f, 0.72f, 0.95f, new Color(1.25f, 0.88f, 0.16f));

            _matBossArmor = CreateOrUpdatePbrMaterial(
                "Mat_BossArmor", urpLit,
                TexturesPath + "/tex_basalt_albedo.png",
                TexturesPath + "/tex_basalt_normal.png",
                new Vector2(3f, 3f), new Color(0.22f, 0.18f, 0.30f),
                0.55f, 0.48f, 1.40f, new Color(0.18f, 0.06f, 0.30f));

            _matBossCrystal = CreateOrUpdatePbrMaterial(
                "Mat_BossCrystal", urpLit,
                TexturesPath + "/tex_crystal_albedo.png",
                TexturesPath + "/tex_crystal_normal.png",
                new Vector2(2f, 2f), new Color(0.84f, 0.32f, 1.0f),
                0.22f, 0.90f, 1.50f, new Color(1.55f, 0.28f, 2.15f));

            _matStalker = CreateOrUpdatePbrMaterial(
                "Mat_Stalker", urpLit,
                TexturesPath + "/tex_basalt_albedo.png",
                TexturesPath + "/tex_basalt_normal.png",
                new Vector2(2f, 2f), new Color(0.32f, 0.22f, 0.42f),
                0.45f, 0.52f, 1.25f, new Color(0.45f, 0.12f, 0.75f));

            _matSkyBeam = GetOrCreateSavedCelMaterial(
                "ExtractionSkyBeam_Cel", urpLit,
                new Color(1.0f, 0.78f, 0.18f), new Color(1.0f, 0.75f, 0.15f), 4.5f);
        }

        private static Material CreateOrUpdatePbrMaterial(
            string matName, Shader shader, string albedoPath, string normalPath,
            Vector2 tiling, Color tint, float metallic, float smoothness, float bumpScale, Color hdrEmission)
        {
            string matPath = MaterialsPath + "/" + matName + ".mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (m == null)
            {
                m = new Material(shader);
                m.name = matName;
                AssetDatabase.CreateAsset(m, matPath);
            }
            else
            {
                m.shader = shader;
            }

            Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
            Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);

            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            if (m.HasProperty("_Color")) m.SetColor("_Color", tint);
            if (albedo != null && m.HasProperty("_BaseMap"))
            {
                m.SetTexture("_BaseMap", albedo);
                m.SetTextureScale("_BaseMap", tiling);
            }
            if (normal != null && m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", normal);
                m.SetTextureScale("_BumpMap", tiling);
                if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", bumpScale);
                m.EnableKeyword("_NORMALMAP");
            }
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (hdrEmission.maxColorComponent > 0.01f && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", hdrEmission);
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        private static void ConfigureRiggedHunterModel()
        {
            ModelImporter importer = AssetImporter.GetAtPath(HunterRiggedFbxPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogWarning("[Astral Frontier] HunterCharacterRigged.fbx not found at " + HunterRiggedFbxPath);
                return;
            }

            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;

            // Always prefer defaultClipAnimations when available so loopTime flags are cleanly enforced
            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            if (clips == null || clips.Length == 0)
            {
                clips = importer.clipAnimations;
            }

            HashSet<string> loopClipNames = new HashSet<string>
            {
                "idle", "idle_aim", "idle_glaive", "idle_shoot",
                "walk", "run", "run_back", "run_left", "run_right", "run_shoot"
            };
            HashSet<string> oneShotClipNames = new HashSet<string>
            {
                "shoot", "reload", "melee_slash", "hurt", "hurt_2", "death", "roll"
            };

            if (clips != null && clips.Length > 0)
            {
                for (int i = 0; i < clips.Length; i++)
                {
                    string shortName = ExtractClipShortName(clips[i].name);
                    if (loopClipNames.Contains(shortName))
                    {
                        clips[i].loopTime = true;
                    }
                    else if (oneShotClipNames.Contains(shortName))
                    {
                        clips[i].loopTime = false;
                    }
                    else
                    {
                        clips[i].loopTime = shortName.Contains("idle") || shortName.Contains("walk") || shortName.Contains("run");
                    }
                }
                importer.clipAnimations = clips;
            }

            importer.SaveAndReimport();
        }

        private static string ExtractClipShortName(string rawName)
        {
            if (string.IsNullOrEmpty(rawName)) return "";
            int barIdx = rawName.LastIndexOf('|');
            string s = (barIdx >= 0 && barIdx < rawName.Length - 1) ? rawName.Substring(barIdx + 1) : rawName;
            return s.Trim().ToLowerInvariant();
        }

        private static AnimatorController BuildHunterAnimatorController()
        {
            Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(HunterRiggedFbxPath);
            Dictionary<string, AnimationClip> clipsByKey = new Dictionary<string, AnimationClip>();
            if (subAssets != null)
            {
                foreach (Object obj in subAssets)
                {
                    AnimationClip clip = obj as AnimationClip;
                    if (clip == null || clip.name.StartsWith("__preview__")) continue;
                    string shortName = ExtractClipShortName(clip.name);
                    if (!string.IsNullOrEmpty(shortName) && !clipsByKey.ContainsKey(shortName))
                    {
                        clipsByKey[shortName] = clip;
                    }
                }
            }

            if (clipsByKey.Count == 0)
            {
                Debug.LogWarning("[Astral Frontier] No AnimationClips found inside " + HunterRiggedFbxPath);
                return null;
            }

            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(HunterControllerPath) != null)
            {
                AssetDatabase.DeleteAsset(HunterControllerPath);
            }

            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(HunterControllerPath);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("MoveX", AnimatorControllerParameterType.Float);
            controller.AddParameter("MoveZ", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsSprinting", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsAiming", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Shoot", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Reload", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Melee", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Hurt", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Death", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Respawn", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Roll", AnimatorControllerParameterType.Trigger);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;

            // Exact match after last '|' first; guarded substring fallback so "run" NEVER matches "run_back" or "run_shoot"
            AnimationClip FindClip(params string[] keys)
            {
                foreach (string k in keys)
                {
                    string lk = k.ToLowerInvariant();
                    if (clipsByKey.TryGetValue(lk, out AnimationClip exact)) return exact;
                }
                foreach (string k in keys)
                {
                    string lk = k.ToLowerInvariant();
                    if (lk.Length < 4) continue;
                    foreach (var kv in clipsByKey)
                    {
                        if (kv.Key.Contains(lk)) return kv.Value;
                    }
                }
                return null;
            }

            int boundCount = 0;
            AnimatorState MakeState(string stateName, Vector3 pos, params string[] clipKeys)
            {
                AnimatorState st = sm.AddState(stateName, pos);
                AnimationClip c = FindClip(clipKeys);
                st.motion = c;
                if (c != null) boundCount++;
                return st;
            }

            AnimatorState sIdle = MakeState("Idle", new Vector3(240, 60, 0), "idle", "idle_neutral");
            sm.defaultState = sIdle;
            AnimatorState sIdleAim = MakeState("Idle_Aim", new Vector3(240, 140, 0), "idle_aim", "idle_gun_pointing", "idle");
            AnimatorState sWalk = MakeState("Walk", new Vector3(520, 60, 0), "walk");
            AnimatorState sRun = MakeState("Run", new Vector3(800, 60, 0), "run");
            AnimatorState sRunBack = MakeState("Run_Back", new Vector3(520, -40, 0), "run_back", "walk");
            AnimatorState sRunLeft = MakeState("Run_Left", new Vector3(400, -110, 0), "run_left", "walk");
            AnimatorState sRunRight = MakeState("Run_Right", new Vector3(640, -110, 0), "run_right", "walk");
            AnimatorState sRunShoot = MakeState("Run_Shoot", new Vector3(800, 140, 0), "run_shoot", "run");
            AnimatorState sShoot = MakeState("Shoot", new Vector3(520, 220, 0), "shoot", "idle_shoot");
            AnimatorState sReload = MakeState("Reload", new Vector3(520, 290, 0), "reload", "idle_aim");
            AnimatorState sMelee = MakeState("Melee", new Vector3(520, 360, 0), "melee_slash");
            AnimatorState sRoll = MakeState("Roll", new Vector3(520, 430, 0), "roll", "run");
            AnimatorState sHurt = MakeState("Hurt", new Vector3(240, 290, 0), "hurt", "hurt_2");
            AnimatorState sDeath = MakeState("Death", new Vector3(240, 390, 0), "death");

            AnimatorStateTransition AddTrans(AnimatorState from, AnimatorState to, float dur, bool exitTime = false)
            {
                AnimatorStateTransition tr = from.AddTransition(to);
                tr.hasExitTime = exitTime;
                tr.exitTime = exitTime ? 0.85f : 0f;
                tr.duration = dur;
                tr.hasFixedDuration = true;
                return tr;
            }

            // Idle <-> Idle_Aim
            var tIdleToAim = AddTrans(sIdle, sIdleAim, 0.12f);
            tIdleToAim.AddCondition(AnimatorConditionMode.If, 0, "IsAiming");
            tIdleToAim.AddCondition(AnimatorConditionMode.Less, 0.15f, "Speed");

            var tAimToIdle = AddTrans(sIdleAim, sIdle, 0.14f);
            tAimToIdle.AddCondition(AnimatorConditionMode.IfNot, 0, "IsAiming");

            // Idle / Idle_Aim <-> Walk (Speed > 0.15f / Speed < 0.15f, dur 0.10f)
            var tIdleToWalk = AddTrans(sIdle, sWalk, 0.10f);
            tIdleToWalk.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");

            var tAimToWalk = AddTrans(sIdleAim, sWalk, 0.10f);
            tAimToWalk.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");

            var tWalkToIdle = AddTrans(sWalk, sIdle, 0.10f);
            tWalkToIdle.AddCondition(AnimatorConditionMode.Less, 0.15f, "Speed");

            // Walk <-> Run (IsSprinting == true OR Speed > 6.5f / IsSprinting == false && Speed < 6.5f, dur 0.12f)
            var tWalkToRunSprint = AddTrans(sWalk, sRun, 0.12f);
            tWalkToRunSprint.AddCondition(AnimatorConditionMode.If, 0, "IsSprinting");

            var tWalkToRunSpeed = AddTrans(sWalk, sRun, 0.12f);
            tWalkToRunSpeed.AddCondition(AnimatorConditionMode.Greater, 6.5f, "Speed");

            var tRunToWalk = AddTrans(sRun, sWalk, 0.12f);
            tRunToWalk.AddCondition(AnimatorConditionMode.IfNot, 0, "IsSprinting");
            tRunToWalk.AddCondition(AnimatorConditionMode.Less, 6.5f, "Speed");
            tRunToWalk.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");

            var tRunToIdle = AddTrans(sRun, sIdle, 0.12f);
            tRunToIdle.AddCondition(AnimatorConditionMode.Less, 0.15f, "Speed");

            // Directional Strafe & Backpedal (Run_Back, Run_Left, Run_Right)
            var tWalkToBack = AddTrans(sWalk, sRunBack, 0.10f);
            tWalkToBack.AddCondition(AnimatorConditionMode.Less, -0.45f, "MoveZ");
            tWalkToBack.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");

            var tBackToWalk = AddTrans(sRunBack, sWalk, 0.10f);
            tBackToWalk.AddCondition(AnimatorConditionMode.Greater, -0.35f, "MoveZ");
            tBackToWalk.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");

            var tBackToIdle = AddTrans(sRunBack, sIdle, 0.10f);
            tBackToIdle.AddCondition(AnimatorConditionMode.Less, 0.15f, "Speed");

            var tWalkToLeft = AddTrans(sWalk, sRunLeft, 0.10f);
            tWalkToLeft.AddCondition(AnimatorConditionMode.Less, -0.55f, "MoveX");
            tWalkToLeft.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");

            var tLeftToWalk = AddTrans(sRunLeft, sWalk, 0.10f);
            tLeftToWalk.AddCondition(AnimatorConditionMode.Greater, -0.45f, "MoveX");
            tLeftToWalk.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");

            var tLeftToIdle = AddTrans(sRunLeft, sIdle, 0.10f);
            tLeftToIdle.AddCondition(AnimatorConditionMode.Less, 0.15f, "Speed");

            var tWalkToRight = AddTrans(sWalk, sRunRight, 0.10f);
            tWalkToRight.AddCondition(AnimatorConditionMode.Greater, 0.55f, "MoveX");
            tWalkToRight.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");

            var tRightToWalk = AddTrans(sRunRight, sWalk, 0.10f);
            tRightToWalk.AddCondition(AnimatorConditionMode.Less, 0.45f, "MoveX");
            tRightToWalk.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");

            var tRightToIdle = AddTrans(sRunRight, sIdle, 0.10f);
            tRightToIdle.AddCondition(AnimatorConditionMode.Less, 0.15f, "Speed");

            // Walk <-> Run_Shoot when moving & aiming
            var tWalkToRunShoot = AddTrans(sWalk, sRunShoot, 0.12f);
            tWalkToRunShoot.AddCondition(AnimatorConditionMode.If, 0, "IsAiming");
            tWalkToRunShoot.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");

            var tRunShootToWalk = AddTrans(sRunShoot, sWalk, 0.12f);
            tRunShootToWalk.AddCondition(AnimatorConditionMode.IfNot, 0, "IsAiming");
            tRunShootToWalk.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");

            var tRunShootToIdleAim = AddTrans(sRunShoot, sIdleAim, 0.12f);
            tRunShootToIdleAim.AddCondition(AnimatorConditionMode.Less, 0.15f, "Speed");

            // AnyState one-shot action triggers
            AnimatorStateTransition AddAny(AnimatorState to, string trigger, float dur)
            {
                AnimatorStateTransition tr = sm.AddAnyStateTransition(to);
                tr.AddCondition(AnimatorConditionMode.If, 0, trigger);
                tr.duration = dur;
                tr.hasFixedDuration = true;
                tr.canTransitionToSelf = false;
                return tr;
            }

            AddAny(sShoot, "Shoot", 0.08f);
            AddTrans(sShoot, sIdleAim, 0.14f, true);

            AddAny(sReload, "Reload", 0.12f);
            AddTrans(sReload, sIdle, 0.16f, true);

            AddAny(sMelee, "Melee", 0.08f);
            AddTrans(sMelee, sIdle, 0.14f, true);

            AddAny(sRoll, "Roll", 0.10f);
            AddTrans(sRoll, sIdle, 0.14f, true);

            AddAny(sHurt, "Hurt", 0.07f);
            AddTrans(sHurt, sIdle, 0.16f, true);

            AddAny(sDeath, "Death", 0.10f);
            var tRespawn = AddTrans(sDeath, sIdle, 0.18f);
            tRespawn.AddCondition(AnimatorConditionMode.If, 0, "Respawn");

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Astral Frontier] Built HunterAnimatorController: {boundCount}/14 states bound from {clipsByKey.Count} FBX clips (Idle={(sIdle.motion != null ? sIdle.motion.name : "NULL")}, Walk={(sWalk.motion != null ? sWalk.motion.name : "NULL")}, Run={(sRun.motion != null ? sRun.motion.name : "NULL")}).");
            return controller;
        }

        private static void SetupPostProcessingVolume()
        {
            string profilePath = MaterialsPath + "/AstralPostProcessProfile.asset";
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath) != null)
            {
                AssetDatabase.DeleteAsset(profilePath);
            }

            VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, profilePath);

            // Persist every VolumeComponent as a sub-asset so Bloom & Lens Flare stay strictly OFF
            Bloom bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(10f);
            bloom.intensity.Override(0f);
            bloom.scatter.Override(0f);
            bloom.active = false;
            AssetDatabase.AddObjectToAsset(bloom, profile);

            ScreenSpaceLensFlare flare = profile.Add<ScreenSpaceLensFlare>(true);
            flare.intensity.Override(0f);
            flare.active = false;
            AssetDatabase.AddObjectToAsset(flare, profile);

            Tonemapping tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            AssetDatabase.AddObjectToAsset(tone, profile);

            Vignette vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.18f);
            vig.smoothness.Override(0.42f);
            AssetDatabase.AddObjectToAsset(vig, profile);

            ColorAdjustments ca = profile.Add<ColorAdjustments>(true);
            ca.contrast.Override(12f);
            ca.saturation.Override(12f);
            AssetDatabase.AddObjectToAsset(ca, profile);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            GameObject volGo = new GameObject("GlobalPostProcessVolume");
            volGo.transform.position = new Vector3(0f, 45f, 0f);
            Volume vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10f;
            vol.sharedProfile = profile;
        }

        private static void BuildAudioManager()
        {
            GameObject go = new GameObject("AudioManager");
            AudioManager am = go.AddComponent<AudioManager>();
            am.pulseBurst = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioPath + "/sfx_pulse_burst.wav");
            am.reload = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioPath + "/sfx_reload.wav");
            am.glaiveSlash = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioPath + "/sfx_glaive_slash.wav");
            am.hitmarker = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioPath + "/sfx_hitmarker.wav");
            am.critHit = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioPath + "/sfx_crit_hit.wav");
            am.playerHurt = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioPath + "/sfx_player_hurt.wav");
            am.shieldBreak = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioPath + "/sfx_shield_break.wav");
            am.footstep = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioPath + "/sfx_footstep.wav");
            am.jumpJet = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioPath + "/sfx_jump_jet.wav");
            am.lootPickup = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioPath + "/sfx_loot_pickup.wav");
            am.bossRoar = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioPath + "/sfx_boss_roar.wav");
            am.death = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioPath + "/sfx_death.wav");
        }

        private static void ApplyHunterPbrMaterials(GameObject root, Shader urpLit)
        {
            if (urpLit == null) return;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                Material[] pbrMats = new Material[mats.Length];
                for (int i = 0; i < mats.Length; i++)
                {
                    Material src = mats[i];
                    string srcName = src != null ? src.name : "HunterArmor";
                    string matPath = MaterialsPath + "/Hunter_" + srcName + "_URP.mat";
                    Material m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (m == null)
                    {
                        m = new Material(urpLit);
                        m.name = "Hunter_" + srcName + "_URP";
                        AssetDatabase.CreateAsset(m, matPath);
                    }
                    else
                    {
                        m.shader = urpLit;
                    }

                    string n = srcName.ToLowerInvariant();
                    if (n.Contains("accent_dark"))
                    {
                        m.SetColor("_BaseColor", new Color(0.90f, 0.66f, 0.18f));
                        m.SetFloat("_Metallic", 0.85f);
                        m.SetFloat("_Smoothness", 0.72f);
                    }
                    else if (n.Contains("accent"))
                    {
                        m.SetColor("_BaseColor", new Color(0.11f, 0.15f, 0.30f));
                        m.SetFloat("_Metallic", 0.15f);
                        m.SetFloat("_Smoothness", 0.42f);
                    }
                    else if (n.Contains("black"))
                    {
                        m.SetColor("_BaseColor", new Color(0.05f, 0.06f, 0.10f));
                        m.SetFloat("_Metallic", 0.35f);
                        m.SetFloat("_Smoothness", 0.48f);
                    }
                    else if (n == "material" || n.Contains("visor"))
                    {
                        m.SetColor("_BaseColor", new Color(0.12f, 0.94f, 1.0f));
                        m.SetFloat("_Metallic", 0.1f);
                        m.SetFloat("_Smoothness", 0.9f);
                        m.EnableKeyword("_EMISSION");
                        m.SetColor("_EmissionColor", new Color(0.25f, 2.2f, 2.6f));
                    }
                    else
                    {
                        m.SetColor("_BaseColor", new Color(0.16f, 0.19f, 0.28f));
                        m.SetFloat("_Metallic", 0.65f);
                        m.SetFloat("_Smoothness", 0.65f);
                    }
                    EditorUtility.SetDirty(m);
                    pbrMats[i] = m;
                }
                r.sharedMaterials = pbrMats;
            }
        }

        private static void ApplyCelShaderToHierarchy(GameObject root, Shader urpLit)
        {
            if (urpLit == null) return;
            string rootName = root.name.ToLowerInvariant();
            bool isIsland = rootName.Contains("island");
            bool isSpire = rootName.Contains("spire");
            bool isCrystal = rootName.Contains("crystal");
            bool isTech = rootName.Contains("bridge") || rootName.Contains("cover") || rootName.Contains("arch") || rootName.Contains("pad") || rootName.Contains("fate");

            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                Material[] outMats = new Material[mats.Length];
                for (int i = 0; i < mats.Length; i++)
                {
                    Material src = mats[i];
                    string srcName = src != null ? src.name : "Default";
                    bool isGlow = srcName.Contains("Cyan")
                        || srcName.Contains("Violet")
                        || srcName.Contains("Gold_Glow")
                        || srcName.Contains("GoldenCore")
                        || srcName.Contains("Energy")
                        || srcName.Contains("Visor")
                        || srcName.Contains("Glow");

                    if (!isGlow)
                    {
                        if (isIsland && _matBasaltIsland != null) { outMats[i] = _matBasaltIsland; continue; }
                        if (isSpire && _matSpireStone != null) { outMats[i] = _matSpireStone; continue; }
                        if (isCrystal && _matAstralCrystal != null) { outMats[i] = _matAstralCrystal; continue; }
                        if (isTech && _matOutpostHex != null) { outMats[i] = _matOutpostHex; continue; }
                    }

                    string matName = srcName + "_URP";
                    string matPath = MaterialsPath + "/" + matName + ".mat";
                    Material m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (m == null)
                    {
                        m = new Material(urpLit);
                        m.name = matName;
                        if (src != null)
                        {
                            Color baseCol = src.HasProperty("_BaseColor")
                                ? src.GetColor("_BaseColor")
                                : (src.HasProperty("_Color") ? src.color : Color.gray);
                            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseCol);
                            if (m.HasProperty("_Color")) m.SetColor("_Color", baseCol);
                            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", isGlow ? 0.15f : 0.35f);
                            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", isGlow ? 0.85f : 0.45f);
                            if (isGlow && m.HasProperty("_EmissionColor"))
                            {
                                m.EnableKeyword("_EMISSION");
                                m.SetColor("_EmissionColor", baseCol * 2.2f);
                            }
                        }
                        AssetDatabase.CreateAsset(m, matPath);
                    }
                    outMats[i] = m;
                }
                r.sharedMaterials = outMats;
            }
        }
    }
}
#endif
