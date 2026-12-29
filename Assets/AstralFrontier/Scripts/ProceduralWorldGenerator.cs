using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    public enum IslandBiome
    {
        ObsidianSpireRuins,
        CyanCrystalShelf,
        GoldenOutpostGarrison,
        AmethystRiftRidge
    }

    public enum IslandRole
    {
        OutpostSpawn,
        CombatLoot,
        BossSanctuary,
        ExtractionOverlook
    }

    /// <summary>
    /// Seeded procedural floating-island archipelago generator for Astral Frontier.
    /// Creates a deterministic, playable layout of spawn outpost, 4-6 combat/loot islands
    /// across 4 distinct biome themes, a Boss Sanctuary, an Extraction Overlook,
    /// dynamic Energy Bridges & ballistic Jump Pads, randomized enemy squads, and sky vistas.
    /// </summary>
    public class ProceduralWorldGenerator : MonoBehaviour
    {
        public static ProceduralWorldGenerator Instance { get; private set; }

        [Header("Seed Settings")]
        public int currentSeed = 420771;
        public bool randomizeSeedOnStart = true;

        [Header("FBX Model Prefabs (Auto-Wired by Level Builder)")]
        public GameObject floatingIslandPrefab;
        public GameObject energyBridgePrefab;
        public GameObject jumpPadPrefab;
        public GameObject spireTowerPrefab;
        public GameObject ancientArchwayPrefab;
        public GameObject coverBarrierPrefab;
        public GameObject crystalClusterPrefab;
        public GameObject fateTerminalPrefab;
        public GameObject extractionBeaconPrefab;
        public GameObject ringedPlanetPrefab;
        public GameObject crystalBeastBossPrefab;
        public GameObject outpostBuildingPrefab;
        public GameObject ruinedTemplePrefab;
        public GameObject watchtowerPrefab;
        public GameObject supplyCratePrefab;

        [Header("PBR Materials (Auto-Wired by Level Builder)")]
        public Material matBasalt;
        public Material matOutpostHex;
        public Material matCrystal;
        public Material matSpireStone;
        public Material matEnergyBridge;
        public Material matJumpPad;
        public Material matGoldAccent;
        public Material matBossArmor;
        public Material matBossCrystal;
        public Material matStalker;
        public Material matSkyBeam;

        public int LastIslandCount { get; private set; }
        public Vector3 SpawnPadPosition { get; private set; } = new Vector3(0f, 0.25f, 0f);
        public Quaternion SpawnPadRotation { get; private set; } = Quaternion.identity;

        private GameObject _worldRoot;
        private int _shrinesPlacedInWorld;

        // FloatingIsland.fbx base walkable radius at scale 1.0 is ~20.5m
        private const float BaseIslandModelRadius = 20.5f;
        // EnergyBridge.fbx base walkable deck length at scale 1.0 is 14.4m along local Z
        private const float BaseBridgeModelLength = 14.4f;

        private class IslandNode
        {
            public int id;
            public string name;
            public IslandRole role;
            public IslandBiome biome;
            public Vector3 center;
            public float radius;
            public int depth;
            public List<Vector3> reservedPoints = new List<Vector3>();
        }

        private class IslandLink
        {
            public IslandNode from;
            public IslandNode to;
            public bool forceBridge;
            public bool useBridge;
        }

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            if (randomizeSeedOnStart)
            {
                int seed = UnityEngine.Random.Range(100000, 999999);
                GenerateWorld(seed);
            }
            else if (GameObject.Find("GeneratedWorld") == null)
            {
                GenerateWorld(currentSeed);
            }
            else
            {
                _worldRoot = GameObject.Find("GeneratedWorld");
                if (_worldRoot != null)
                {
                    CollisionUtility.EnsureSolidMeshColliders(_worldRoot);
                    Physics.SyncTransforms();
                }
            }
        }

        private void Update()
        {
            if (!GameMenuManager.IsGameplayActive) return;

            if (Input.GetKeyDown(KeyCode.F5))
            {
                PlayerController player = FindPlayer();
                if (player == null || !player.IsAnyOverlayOpen())
                {
                    GenerateNewRandomWorld();
                }
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void GenerateNewRandomWorld()
        {
            int seed = UnityEngine.Random.Range(100000, 999999);
            GenerateWorld(seed);

            PlayerController player = FindPlayer();
            if (player != null)
            {
                player.ShowNotification($"NEW FRONTIER GENERATED — Seed #{currentSeed} ({LastIslandCount} Islands)");
            }
        }

        public void GenerateWorld(int seed)
        {
            currentSeed = seed;
            System.Random rng = new System.Random(seed);

            ClearPreviousWorld();

            _shrinesPlacedInWorld = 0;
            _worldRoot = new GameObject("GeneratedWorld");

            // 1. Build archipelago node graph
            List<IslandNode> nodes = new List<IslandNode>();
            List<IslandLink> links = new List<IslandLink>();
            BuildArchipelagoGraph(rng, nodes, links);
            LastIslandCount = nodes.Count;

            // Compute spawn facing direction toward Island 1
            SpawnPadPosition = nodes[0].center + new Vector3(0f, 0.25f, 0f);
            if (nodes.Count > 1)
            {
                Vector3 toFirst = nodes[1].center - nodes[0].center;
                toFirst.y = 0f;
                SpawnPadRotation = toFirst.sqrMagnitude > 0.01f
                    ? Quaternion.LookRotation(toFirst.normalized, Vector3.up)
                    : Quaternion.identity;
            }
            else
            {
                SpawnPadRotation = Quaternion.identity;
            }

            // 2. Reserve connection landing spots on every island before placing props
            ReserveConnectionPoints(links);

            // 2b. Decide bridge vs jump-pad for every link up front, then register every clear
            //     corridor / exclusion zone BEFORE any island content is placed.
            ResetClearanceRegistry();
            PlanConnections(links, rng);
            BuildClearanceRegistry(nodes, links);

            // 3. Instantiate islands, biomes, props, enemies, boss, and extraction beacon
            Transform islandsContainer = CreateContainer("Islands", _worldRoot.transform);
            for (int i = 0; i < nodes.Count; i++)
            {
                BuildIslandGeometryAndContent(nodes[i], links, rng, islandsContainer);
            }

            // 4. Instantiate dynamic connections (Energy Bridges or Bidirectional Ballistic Jump Pads)
            Transform connectionsContainer = CreateContainer("Connections", _worldRoot.transform);
            for (int i = 0; i < links.Count; i++)
            {
                BuildConnection(links[i], rng, connectionsContainer);
            }

            // 5. Distant Sky Vista (6-9 floating vista islands + 1-2 Ringed Planets)
            Transform vistaContainer = CreateContainer("CosmicVista", _worldRoot.transform);
            BuildSkyVista(rng, nodes, vistaContainer);

            // 5b. Safety sweep: relocate/remove any solid prop that still overlaps a bridge deck,
            //     bridge approach apron, travel lane, or reserved clear circle.
            int swept = SweepPropsBlockingPaths(_worldRoot);
            if (swept > 0)
            {
                Debug.Log($"[Astral Frontier] Path-clearance sweep relocated/removed {swept} prop(s) blocking bridges or walkways.");
            }

            // Sync physics transforms immediately so frame-1 CharacterController & raycasts see all generated floors/walls
            Physics.SyncTransforms();

            // 6. Reset player & re-bind HUD references at runtime
            if (Application.isPlaying)
            {
                SpawnPadPosition = CollisionUtility.FindSafeGroundPosition(SpawnPadPosition, 0.45f, 1.9f, null, 5.0f);
                ResetPlayerAndSceneRefs();
            }

            Debug.Log($"[Astral Frontier] Generated procedural world Seed #{currentSeed} with {nodes.Count} islands and {links.Count} connections.");
        }

        private void ClearPreviousWorld()
        {
            if (_worldRoot != null)
            {
                DestroyObjectSafe(_worldRoot);
                _worldRoot = null;
            }

            GameObject existing = GameObject.Find("GeneratedWorld");
            while (existing != null)
            {
                existing.name = "GeneratedWorld_Disposing";
                DestroyObjectSafe(existing);
                existing = GameObject.Find("GeneratedWorld");
            }
        }

        private void DestroyObjectSafe(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying)
            {
                Destroy(go);
            }
            else
            {
                DestroyImmediate(go);
            }
        }

        // ------------------------------------------------------------------
        // 1. Archipelago Graph Generation
        // ------------------------------------------------------------------

        private void BuildArchipelagoGraph(System.Random rng, List<IslandNode> nodes, List<IslandLink> links)
        {
            // Island 0: Outpost Spawn Island at origin
            IslandNode spawn = new IslandNode
            {
                id = 0,
                name = "Island0_OutpostSpawn",
                role = IslandRole.OutpostSpawn,
                biome = IslandBiome.GoldenOutpostGarrison,
                center = Vector3.zero,
                radius = 18.0f,
                depth = 0
            };
            spawn.reservedPoints.Add(spawn.center); // Clear spawn pad
            nodes.Add(spawn);

            // Main path: 3 to 4 combat/loot islands
            int mainCombatCount = rng.Next(3, 5);
            float baseHeadingDeg = Range(rng, -25f, 25f);
            IslandNode prev = spawn;

            for (int i = 0; i < mainCombatCount; i++)
            {
                float radius = Range(rng, 15.5f, 22.5f);
                float gap = Range(rng, 11.5f, 16.5f);
                float headingDrift = i == 0 ? 0f : Range(rng, -36f, 36f);
                float heading = baseHeadingDeg + headingDrift;

                // Keep Island 0 -> Island 1 elevation gentle so the entrance bridge is clean
                float yDelta = i == 0 ? Range(rng, -1.2f, 1.4f) : Range(rng, -4.5f, 5.5f);
                float targetY = Mathf.Clamp(prev.center.y + yDelta, -5.0f, 12.0f);

                Vector3 pos = FindNonOverlappingPosition(nodes, prev, radius, gap, heading, targetY, rng);
                IslandNode combatNode = new IslandNode
                {
                    id = nodes.Count,
                    name = $"Island{nodes.Count}_Combat_{i + 1}",
                    role = IslandRole.CombatLoot,
                    biome = PickRandomBiome(rng),
                    center = pos,
                    radius = radius,
                    depth = i + 1
                };
                nodes.Add(combatNode);
                links.Add(new IslandLink { from = prev, to = combatNode, forceBridge = (i == 0) });

                baseHeadingDeg = heading;
                prev = combatNode;
            }

            // Side Loot Spurs: 1 to 2 branching combat/loot islands (so total combat/loot = 4..6)
            int spurTarget = Mathf.Clamp(rng.Next(1, 3), 1, 6 - mainCombatCount);
            for (int s = 0; s < spurTarget; s++)
            {
                int anchorIdx = rng.Next(1, Mathf.Max(2, mainCombatCount));
                IslandNode anchor = nodes[anchorIdx];
                float sideSign = (s % 2 == 0) ? 1f : -1f;
                if (rng.NextDouble() < 0.5) sideSign = -sideSign;

                float spurHeading = baseHeadingDeg + sideSign * Range(rng, 68f, 98f);
                float radius = Range(rng, 15.0f, 20.5f);
                float gap = Range(rng, 11.5f, 17.0f);
                float targetY = Mathf.Clamp(anchor.center.y + Range(rng, -4.0f, 6.0f), -5.0f, 12.0f);

                Vector3 pos = FindNonOverlappingPosition(nodes, anchor, radius, gap, spurHeading, targetY, rng);
                if (IsPositionClear(nodes, pos, radius, 7.5f))
                {
                    IslandNode spurNode = new IslandNode
                    {
                        id = nodes.Count,
                        name = $"Island{nodes.Count}_LootSpur_{s + 1}",
                        role = IslandRole.CombatLoot,
                        biome = PickRandomBiome(rng),
                        center = pos,
                        radius = radius,
                        depth = anchor.depth + 1
                    };
                    nodes.Add(spurNode);
                    links.Add(new IslandLink { from = anchor, to = spurNode, forceBridge = false });
                }
            }

            // Boss Sanctuary Island at the end of the main path
            float bossRadius = 26.0f;
            float bossGap = Range(rng, 12.5f, 16.0f);
            float bossHeading = baseHeadingDeg + Range(rng, -20f, 20f);
            float bossY = Mathf.Clamp(prev.center.y + Range(rng, -2.0f, 4.0f), -3.0f, 12.0f);
            Vector3 bossPos = FindNonOverlappingPosition(nodes, prev, bossRadius, bossGap, bossHeading, bossY, rng);

            IslandNode bossNode = new IslandNode
            {
                id = nodes.Count,
                name = $"Island{nodes.Count}_BossSanctuary",
                role = IslandRole.BossSanctuary,
                biome = IslandBiome.ObsidianSpireRuins,
                center = bossPos,
                radius = bossRadius,
                depth = prev.depth + 1
            };
            bossNode.reservedPoints.Add(bossNode.center); // Boss arena center
            nodes.Add(bossNode);
            links.Add(new IslandLink { from = prev, to = bossNode, forceBridge = false });

            // Extraction Overlook Island branching off near Boss Sanctuary
            float extRadius = 18.0f;
            float extGap = Range(rng, 12.0f, 15.5f);
            float extSide = rng.NextDouble() < 0.5 ? 1f : -1f;
            float extHeading = bossHeading + extSide * Range(rng, 68f, 95f);
            float extY = Mathf.Clamp(bossNode.center.y + Range(rng, 2.0f, 5.0f), 0f, 15.0f);
            Vector3 extPos = FindNonOverlappingPosition(nodes, bossNode, extRadius, extGap, extHeading, extY, rng);

            IslandNode extNode = new IslandNode
            {
                id = nodes.Count,
                name = $"Island{nodes.Count}_ExtractionOverlook",
                role = IslandRole.ExtractionOverlook,
                biome = IslandBiome.GoldenOutpostGarrison,
                center = extPos,
                radius = extRadius,
                depth = bossNode.depth + 1
            };
            extNode.reservedPoints.Add(extNode.center); // Extraction beacon center
            nodes.Add(extNode);
            links.Add(new IslandLink { from = bossNode, to = extNode, forceBridge = false });
        }

        private Vector3 FindNonOverlappingPosition(
            List<IslandNode> existing, IslandNode anchor, float newRadius, float gap,
            float preferredHeadingDeg, float targetY, System.Random rng)
        {
            float dist = anchor.radius + newRadius + gap;
            float[] offsets = { 0f, 22f, -22f, 45f, -45f, 70f, -70f, 100f, -100f, 135f, -135f };
            for (int attempt = 0; attempt < offsets.Length; attempt++)
            {
                float rad = (preferredHeadingDeg + offsets[attempt]) * Mathf.Deg2Rad;
                Vector3 candidate = new Vector3(
                    anchor.center.x + Mathf.Sin(rad) * dist,
                    targetY,
                    anchor.center.z + Mathf.Cos(rad) * dist
                );
                if (IsPositionClear(existing, candidate, newRadius, 8.5f))
                {
                    return candidate;
                }
            }

            // Fallback: push slightly further along preferred heading
            float fallbackRad = preferredHeadingDeg * Mathf.Deg2Rad;
            return new Vector3(
                anchor.center.x + Mathf.Sin(fallbackRad) * (dist + 10f),
                targetY,
                anchor.center.z + Mathf.Cos(fallbackRad) * (dist + 10f)
            );
        }

        private bool IsPositionClear(List<IslandNode> existing, Vector3 candidate, float radius, float minEdgeClearance)
        {
            for (int i = 0; i < existing.Count; i++)
            {
                Vector3 d = candidate - existing[i].center;
                d.y = 0f;
                float minDist = radius + existing[i].radius + minEdgeClearance;
                if (d.magnitude < minDist) return false;
            }
            return true;
        }

        private void ReserveConnectionPoints(List<IslandLink> links)
        {
            for (int i = 0; i < links.Count; i++)
            {
                IslandNode a = links[i].from;
                IslandNode b = links[i].to;
                Vector3 dir = b.center - a.center;
                dir.y = 0f;
                if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;
                dir.Normalize();

                a.reservedPoints.Add(a.center + dir * (a.radius - 3.0f));
                b.reservedPoints.Add(b.center - dir * (b.radius - 3.0f));
            }
        }

        // ------------------------------------------------------------------
        // 2. Island Geometry, Biome Props & Combat Encounters
        // ------------------------------------------------------------------

        private void BuildIslandGeometryAndContent(IslandNode node, List<IslandLink> links, System.Random rng, Transform parent)
        {
            GameObject root = new GameObject(node.name);
            root.transform.SetParent(parent, false);

            // Base floating island mesh scaled to node.radius
            if (floatingIslandPrefab != null)
            {
                float xzScale = node.radius / BaseIslandModelRadius;
                float yScale = Mathf.Clamp(xzScale * 0.92f, 0.68f, 1.15f);
                Quaternion rot = Quaternion.Euler(0f, Range(rng, 0f, 360f), 0f);
                GameObject islandMesh = InstantiatePrefab(floatingIslandPrefab, node.center, rot, root.transform, "IslandMesh");
                islandMesh.transform.localScale = new Vector3(xzScale, yScale, xzScale);
                ApplyWorldMaterials(islandMesh, matBasalt, matCrystal);
                AddMeshColliders(islandMesh);
            }

            Color primaryColor;
            Color secondaryColor;
            GetBiomeColors(node.biome, out primaryColor, out secondaryColor);

            // Ambient cosmic motes over every island
            AddAmbientVfx(root.transform, "IslandCosmicMotes",
                node.center + Vector3.up * 5.5f, AmbientVfxType.CosmicMotes,
                primaryColor, secondaryColor, node.radius * 0.9f, 0.95f);

            // Role-specific landmarks
            if (node.role == IslandRole.OutpostSpawn)
            {
                BuildOutpostContent(node, links, rng, root.transform);
            }
            else if (node.role == IslandRole.CombatLoot)
            {
                BuildCombatIslandContent(node, rng, root.transform, primaryColor, secondaryColor);
            }
            else if (node.role == IslandRole.BossSanctuary)
            {
                BuildBossSanctuaryContent(node, rng, root.transform);
            }
            else if (node.role == IslandRole.ExtractionOverlook)
            {
                BuildExtractionOverlookContent(node, rng, root.transform);
            }
        }

        private void BuildOutpostContent(IslandNode node, List<IslandLink> links, System.Random rng, Transform root)
        {
            // Entrance direction toward the first connected island (used only to face scenic props)
            Vector3 exitDir = Vector3.forward;
            for (int i = 0; i < links.Count; i++)
            {
                if (links[i].from == node)
                {
                    exitDir = links[i].to.center - node.center;
                    exitDir.y = 0f;
                    if (exitDir.sqrMagnitude > 0.01f) exitDir.Normalize();
                    break;
                }
            }
            Vector3 rightDir = Vector3.Cross(Vector3.up, exitDir).normalized;

            // Dedicated Drop-Pod Landing Pad directly under the Player Spawn Pad, oriented toward the first bridge
            Quaternion startPadRot = exitDir.sqrMagnitude > 0.01f
                ? Quaternion.LookRotation(exitDir, Vector3.up)
                : Quaternion.identity;
            BuildDropshipLandingPad(
                "Outpost_DropPodLandingPad",
                node.center,
                startPadRot,
                new Color(0.14f, 0.90f, 1.0f),
                false,
                root);

            // Subtle glowing floor guide chevrons leading straight from the spawn pad toward the bridge
            for (int g = 0; g < 2; g++)
            {
                Vector3 guidePos = node.center + exitDir * (4.1f + g * 1.9f) + Vector3.up * 0.035f;
                GameObject guide = GameObject.CreatePrimitive(PrimitiveType.Cube);
                guide.name = $"SpawnPathGuide_{g + 1}";
                Collider gc = guide.GetComponent<Collider>();
                if (gc != null) { if (Application.isPlaying) Destroy(gc); else DestroyImmediate(gc); }
                guide.transform.SetParent(root, false);
                guide.transform.position = guidePos;
                guide.transform.rotation = startPadRot;
                guide.transform.localScale = new Vector3(1.5f - g * 0.25f, 0.03f, 0.22f);
                Renderer gr = guide.GetComponent<Renderer>();
                if (gr != null) gr.sharedMaterial = CreateLandingPadMat(new Color(0.08f, 0.65f, 0.95f), new Color(0.18f, 0.94f, 1.0f), 2.1f, 0.2f, 0.85f);
            }

            // Ancient archway: placed strictly OFF the bridge approach / travel lanes in a scenic side
            // zone. (Previously it sat at radius-4.2 straight down the exit lane, right on the bridge
            // entrance, and its pillars pinched the walkway.)
            if (ancientArchwayPrefab != null)
            {
                if (TryPickOffPathPoint(node, node.radius * 0.55f, node.radius - 4.6f, 4.6f, ArchwayFootprintRadius, rng, out Vector3 archPos))
                {
                    Vector3 faceDir = node.center - archPos;
                    faceDir.y = 0f;
                    Quaternion archRot = faceDir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(faceDir.normalized, Vector3.up) : Quaternion.identity;
                    GameObject arch = InstantiatePrefab(ancientArchwayPrefab, archPos, archRot, root, "OutpostEntranceArch");
                    ApplyWorldMaterials(arch, matSpireStone, matCrystal);
                    AddMeshColliders(arch);
                    AddPointLight(arch.transform, "ArchKeystoneLight", new Vector3(0f, 5.8f, 0f), new Color(0.10f, 0.92f, 1.0f), 14f, 2.2f);
                    WorldPropAnimator archAnim = arch.AddComponent<WorldPropAnimator>();
                    archAnim.pulseScaleAmplitude = 0.008f;
                    archAnim.pulseFrequency = 1.6f;
                    RegisterSolidProp(arch, ArchwayFootprintRadius);
                    node.reservedPoints.Add(archPos);
                }
            }

            // Fate Wheel Gambling Terminal on a side of spawn, outside the spawn clear circle
            if (fateTerminalPrefab != null)
            {
                Vector3 fatePos;
                bool haveFate = TryPickOffPathPoint(node, 8.6f, node.radius - 3.5f, 4.0f, FateTerminalFootprintRadius, rng, out fatePos);
                if (!haveFate)
                {
                    fatePos = node.center + rightDir * 6.2f + exitDir * 1.5f;
                    haveFate = !IsOnClearCorridor(fatePos, FateTerminalFootprintRadius);
                }
                if (haveFate)
                {
                    Vector3 face = node.center - fatePos;
                    face.y = 0f;
                    Quaternion fateRot = face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face.normalized, Vector3.up) : Quaternion.identity;
                    GameObject fate = InstantiatePrefab(fateTerminalPrefab, fatePos, fateRot, root, "FateTerminal");
                    ApplyWorldMaterials(fate, matOutpostHex, matGoldAccent);
                    AddBoxCollider(fate, new Vector3(0f, 1.3f, 0f), new Vector3(2.2f, 2.6f, 2.2f));
                    AddPointLight(fate.transform, "FateTerminalLight", new Vector3(0f, 2.4f, 0.3f), new Color(1.0f, 0.76f, 0.22f), 13f, 2.6f);
                    WorldPropAnimator fateAnim = fate.AddComponent<WorldPropAnimator>();
                    fateAnim.pulseScaleAmplitude = 0.015f;
                    fateAnim.pulseFrequency = 2.2f;
                    AddAmbientVfx(fate.transform, "FateTerminalVFX", new Vector3(0f, 0.6f, 0f),
                        AmbientVfxType.FateTerminalAura, new Color(1.0f, 0.78f, 0.22f), new Color(0.14f, 0.94f, 1.0f), 1.4f, 1.0f);
                    RegisterSolidProp(fate, FateTerminalFootprintRadius);
                    node.reservedPoints.Add(fatePos);
                }
            }

            // Walkable Frontier Outpost Building off the spawn pad / paths with an interior ResupplyStation
            Vector3 outpostPos = node.center - rightDir * 8.2f - exitDir * 1.2f;
            bool haveShelterSpot = TryPickOffPathPoint(node, 8.5f, node.radius - 5.6f, 6.0f, BuildingFootprintRadius, rng, out Vector3 shelterPick);
            if (haveShelterSpot) outpostPos = shelterPick;
            else haveShelterSpot = !IsOnClearCorridor(outpostPos, BuildingFootprintRadius) && !OverlapsPlacedObstacle(outpostPos, BuildingFootprintRadius);

            Vector3 shelterFace = node.center - outpostPos;
            shelterFace.y = 0f;
            Quaternion outpostRot = shelterFace.sqrMagnitude > 0.01f ? Quaternion.LookRotation(shelterFace.normalized, Vector3.up) : Quaternion.identity;
            if (outpostBuildingPrefab != null)
            {
                if (haveShelterSpot)
                {
                    GameObject shelter = InstantiatePrefab(outpostBuildingPrefab, outpostPos, outpostRot, root, "OutpostShelterBuilding");
                    AddMeshColliders(shelter);
                    RegisterSolidProp(shelter, BuildingFootprintRadius);
                    node.reservedPoints.Add(outpostPos);

                    // Place Field Resupply Station inside the shelter near the center-back
                    Vector3 stationPos = outpostPos + outpostRot * new Vector3(0f, 0.28f, -1.6f);
                    ResupplyStation.Spawn(stationPos, outpostRot, root, "OutpostFieldResupply");

                    // Decorative stacked SupplyCrate props next to the shelter exterior
                    TrySpawnCrateStackNear(outpostPos, outpostRot, 5.2f, root, rng);
                }
            }
            else if (haveShelterSpot)
            {
                ResupplyStation.Spawn(outpostPos, outpostRot, root, "OutpostFieldResupply");
                RegisterPlacedObstacle(outpostPos, 1.0f);
                node.reservedPoints.Add(outpostPos);
            }

            // Starter InteractiveLootChest tucked on a clear side spot
            Vector3 starterChestPos = node.center + exitDir * (node.radius - 6.8f) - rightDir * 3.8f;
            bool haveStarter = TryPickOffPathPoint(node, 6.0f, node.radius - 4.0f, 3.5f, ChestFootprintRadius, rng, out Vector3 starterPick);
            if (haveStarter) starterChestPos = starterPick;
            else haveStarter = !IsOnClearCorridor(starterChestPos, ChestFootprintRadius);
            if (haveStarter)
            {
                Vector3 chestFace = node.center - starterChestPos;
                chestFace.y = 0f;
                Quaternion starterChestRot = chestFace.sqrMagnitude > 0.01f ? Quaternion.LookRotation(chestFace.normalized, Vector3.up) : Quaternion.identity;
                SpawnInteractiveChest(starterChestPos, starterChestRot, false, root, "StarterSupplyChest");
                RegisterPlacedObstacle(starterChestPos, ChestFootprintRadius);
                node.reservedPoints.Add(starterChestPos);
            }

            // 2-3 Tactical cover barriers & 2-3 Crystal clusters around the outpost perimeter
            ScatterProps(node, coverBarrierPrefab, rng.Next(2, 4), 5.5f, node.radius - 3.5f, 4.2f, 1.0f, 1.0f, true, matOutpostHex, matCrystal, root, rng);
            ScatterCrystals(node, rng.Next(2, 4), 7.0f, node.radius - 2.5f, 4.0f, 0.9f, 1.2f, new Color(0.14f, 0.92f, 1.0f), root, rng);
        }

        private void BuildCombatIslandContent(IslandNode node, System.Random rng, Transform root, Color primaryCol, Color secondaryCol)
        {
            int spireCount = 1;
            int archCount = 0;
            int coverCount = 3;
            int crystalCount = 3;

            switch (node.biome)
            {
                case IslandBiome.ObsidianSpireRuins:
                    spireCount = rng.Next(2, 4);
                    archCount = 1;
                    coverCount = rng.Next(3, 5);
                    crystalCount = rng.Next(2, 4);
                    break;
                case IslandBiome.CyanCrystalShelf:
                    spireCount = rng.Next(0, 2);
                    archCount = 0;
                    coverCount = rng.Next(3, 5);
                    crystalCount = rng.Next(5, 8);
                    break;
                case IslandBiome.GoldenOutpostGarrison:
                    spireCount = rng.Next(1, 2);
                    archCount = 1;
                    coverCount = rng.Next(5, 7);
                    crystalCount = rng.Next(2, 4);
                    break;
                case IslandBiome.AmethystRiftRidge:
                    spireCount = rng.Next(1, 3);
                    archCount = rng.Next(0, 2);
                    coverCount = rng.Next(3, 5);
                    crystalCount = rng.Next(4, 7);
                    break;
            }

            // 1. Place Biome Landmark Structure (RuinedTemple, OutpostBuilding, or Watchtower)
            PlaceBiomeLandmarkAndInteractables(node, rng, root);

            // 2. Place Spires (reduced by 1 if a landmark is present so island stays clean & navigable)
            int adjustedSpires = Mathf.Max(0, spireCount - 1);
            for (int i = 0; i < adjustedSpires; i++)
            {
                if (TryPickOffPathPoint(node, 4.5f, node.radius - 3.5f, 5.5f, SpireFootprintRadius, rng, out Vector3 pt))
                {
                    if (spireTowerPrefab != null)
                    {
                        GameObject spire = InstantiatePrefab(spireTowerPrefab, pt, Quaternion.Euler(0f, Range(rng, 0f, 360f), 0f), root, $"Spire_{i + 1}");
                        float s = Range(rng, 0.72f, 1.05f);
                        spire.transform.localScale = Vector3.one * s;
                        RegisterSolidProp(spire, SpireFootprintRadius * s);
                        ApplyWorldMaterials(spire, matSpireStone, matCrystal);
                        AddMeshColliders(spire);
                        AddPointLight(spire.transform, "SpireLight", new Vector3(0f, 8.0f, 0f), primaryCol, 18f, 2.4f);
                        node.reservedPoints.Add(pt);
                    }
                }
            }

            // Place Ancient Archways
            for (int i = 0; i < archCount; i++)
            {
                if (TryPickOffPathPoint(node, node.radius * 0.5f, node.radius - 4.8f, 5.5f, ArchwayFootprintRadius, rng, out Vector3 pt))
                {
                    if (ancientArchwayPrefab != null)
                    {
                        Vector3 archFace = node.center - pt;
                        archFace.y = 0f;
                        Quaternion archRot = archFace.sqrMagnitude > 0.01f ? Quaternion.LookRotation(archFace.normalized, Vector3.up) : Quaternion.identity;
                        GameObject arch = InstantiatePrefab(ancientArchwayPrefab, pt, archRot, root, $"Archway_{i + 1}");
                        RegisterSolidProp(arch, ArchwayFootprintRadius);
                        ApplyWorldMaterials(arch, matSpireStone, matCrystal);
                        AddMeshColliders(arch);
                        AddPointLight(arch.transform, "ArchLight", new Vector3(0f, 5.2f, 0f), secondaryCol, 12f, 1.9f);
                        node.reservedPoints.Add(pt);
                    }
                }
            }

            // Tactical Cover Barriers & Glowing Crystals
            ScatterProps(node, coverBarrierPrefab, coverCount, 2.5f, node.radius - 3.5f, 4.2f, 0.95f, 1.1f, true, matOutpostHex, matCrystal, root, rng);
            ScatterCrystals(node, crystalCount, 4.0f, node.radius - 2.2f, 3.6f, 0.85f, 1.45f, primaryCol, root, rng);

            // Randomized Crystal Stalker enemy squad (2 to 4, scaling with depth)
            int minEnemies = Mathf.Clamp(2 + node.depth / 3, 2, 3);
            int maxEnemies = Mathf.Clamp(3 + node.depth / 2, 3, 5); // Exclusive upper bound -> 2..4
            int enemyCount = rng.Next(minEnemies, maxEnemies);
            for (int e = 0; e < enemyCount; e++)
            {
                if (TryPickClearPoint(node, 2.0f, node.radius - 4.0f, 3.8f, rng, out Vector3 ePos))
                {
                    BuildCrystalStalker(
                        $"CrystalStalker_{node.id}_{e + 1}",
                        ePos,
                        root,
                        true,
                        125f + node.depth * 18f,
                        Mathf.Min(node.radius * 0.45f, 8.0f)
                    );
                    node.reservedPoints.Add(ePos);
                }
            }
        }

        private void PlaceBiomeLandmarkAndInteractables(IslandNode node, System.Random rng, Transform root)
        {
            // Landmarks (temple / garrison / watchtower) are large solids: keep them on the outer
            // side zones, never on the center lanes, and skip them entirely if no clean spot exists
            // (the old fallback dropped them right next to the island center, on the travel lanes).
            Vector3 landmarkPos;
            bool hasLandmarkSpot = TryPickOffPathPoint(node, node.radius * 0.42f, Mathf.Max(node.radius * 0.5f, node.radius - 5.8f), 6.5f, LandmarkFootprintRadius, rng, out landmarkPos);
            Quaternion landmarkRot = Quaternion.Euler(0f, Range(rng, 0f, 360f), 0f);
            bool placedLandmarkChest = false;
            bool placedIslandShrine = false;

            if (!hasLandmarkSpot)
            {
                // No clean off-path spot for a landmark on this island: leave the lanes open.
            }
            else if (node.biome == IslandBiome.ObsidianSpireRuins || node.biome == IslandBiome.AmethystRiftRidge)
            {
                if (ruinedTemplePrefab != null)
                {
                    GameObject temple = InstantiatePrefab(ruinedTemplePrefab, landmarkPos, landmarkRot, root, $"RuinedTemple_{node.id}");
                    AddMeshColliders(temple);
                    RegisterSolidProp(temple, LandmarkFootprintRadius);
                    node.reservedPoints.Add(landmarkPos);

                    // Central dais gets an AstralBuffShrine (for first 2 shrines) or a High-Tier Loot Cache!
                    Vector3 daisTop = landmarkPos + Vector3.up * 0.92f;
                    if (_shrinesPlacedInWorld < 2)
                    {
                        ShrineBuffType bType = (ShrineBuffType)((node.id + _shrinesPlacedInWorld) % 3);
                        AstralBuffShrine.Spawn(daisTop, bType, root, $"TempleBuffShrine_{node.id}");
                        _shrinesPlacedInWorld++;
                        placedIslandShrine = true;
                    }
                    else
                    {
                        SpawnInteractiveChest(daisTop, landmarkRot, true, root, $"TempleApexCache_{node.id}");
                        placedLandmarkChest = true;
                    }
                }
            }
            else if (node.biome == IslandBiome.GoldenOutpostGarrison)
            {
                if (outpostBuildingPrefab != null)
                {
                    GameObject bldg = InstantiatePrefab(outpostBuildingPrefab, landmarkPos, landmarkRot, root, $"GarrisonOutpost_{node.id}");
                    AddMeshColliders(bldg);
                    RegisterSolidProp(bldg, BuildingFootprintRadius);
                    node.reservedPoints.Add(landmarkPos);

                    // Interior Field Resupply Station + tucked Supply Chest inside the shelter!
                    Vector3 insideResupply = landmarkPos + landmarkRot * new Vector3(-1.4f, 0.28f, -1.6f);
                    ResupplyStation.Spawn(insideResupply, landmarkRot, root, $"GarrisonResupply_{node.id}");

                    Vector3 insideChest = landmarkPos + landmarkRot * new Vector3(1.8f, 0.28f, -1.4f);
                    SpawnInteractiveChest(insideChest, landmarkRot, true, root, $"GarrisonCache_{node.id}");
                    placedLandmarkChest = true;

                    TrySpawnCrateStackNear(landmarkPos, landmarkRot, 5.0f, root, rng);
                }
            }
            else // CyanCrystalShelf -> Watchtower sniper nest!
            {
                if (watchtowerPrefab != null)
                {
                    GameObject tower = InstantiatePrefab(watchtowerPrefab, landmarkPos, landmarkRot, root, $"CommsWatchtower_{node.id}");
                    AddMeshColliders(tower);
                    RegisterSolidProp(tower, LandmarkFootprintRadius);
                    node.reservedPoints.Add(landmarkPos);

                    // High-tier loot chest perched on top of the sniper deck (y + 5.02m) to reward jumping/glaive-vaulting!
                    Vector3 deckChestPos = landmarkPos + landmarkRot * new Vector3(-0.75f, 5.02f, 0.85f);
                    SpawnInteractiveChest(deckChestPos, landmarkRot, true, root, $"WatchtowerApexCache_{node.id}");
                    placedLandmarkChest = true;

                    TrySpawnCrateStackNear(landmarkPos, landmarkRot, 3.4f, root, rng);
                }
            }

            // Guarantee at least 2 AstralBuffShrines across the archipelago even if random biomes didn't roll temples
            if (!placedIslandShrine && _shrinesPlacedInWorld < 2 && node.id >= 2)
            {
                if (TryPickOffPathPoint(node, 4.5f, node.radius - 4.0f, 4.5f, ShrineFootprintRadius, rng, out Vector3 shrinePos))
                {
                    ShrineBuffType bType = (ShrineBuffType)((node.id + _shrinesPlacedInWorld) % 3);
                    AstralBuffShrine.Spawn(shrinePos, bType, root, $"IslandBuffShrine_{node.id}");
                    RegisterPlacedObstacle(shrinePos, ShrineFootprintRadius);
                    _shrinesPlacedInWorld++;
                    node.reservedPoints.Add(shrinePos);
                }
            }

            // Place 1-2 InteractiveLootChests per combat island
            int extraChests = placedLandmarkChest ? rng.Next(0, 2) : rng.Next(1, 3);
            for (int c = 0; c < extraChests; c++)
            {
                if (TryPickOffPathPoint(node, 4.0f, node.radius - 3.8f, 4.0f, ChestFootprintRadius, rng, out Vector3 chestPos))
                {
                    Quaternion cRot = Quaternion.LookRotation((node.center - chestPos).normalized, Vector3.up);
                    SpawnInteractiveChest(chestPos, cRot, c == 0 && !placedLandmarkChest, root, $"IslandChest_{node.id}_{c + 1}");
                    RegisterPlacedObstacle(chestPos, ChestFootprintRadius);
                    node.reservedPoints.Add(chestPos);
                }
            }

            // Place 2-3 ExplosiveBarrels near patrol zones and cover for tactical combat!
            int barrelCount = rng.Next(2, 4);
            for (int b = 0; b < barrelCount; b++)
            {
                if (TryPickOffPathPoint(node, 3.0f, node.radius - 3.5f, 3.2f, BarrelFootprintRadius, rng, out Vector3 barrelPos))
                {
                    ExplosiveBarrel.Spawn(barrelPos, root, $"ExplosiveBarrel_{node.id}_{b + 1}");
                    RegisterPlacedObstacle(barrelPos, BarrelFootprintRadius);
                    node.reservedPoints.Add(barrelPos);
                }
            }

            // Scatter 1-2 grounded decorative cargo crate stacks so islands feel lived-in
            int stackCount = rng.Next(1, 3);
            for (int s = 0; s < stackCount; s++)
            {
                if (TryPickOffPathPoint(node, 4.5f, node.radius - 3.8f, 3.8f, CrateStackFootprintRadius, rng, out Vector3 stackPos))
                {
                    SpawnDecorativeCrateStack(stackPos, Quaternion.Euler(0f, Range(rng, 0f, 360f), 0f), root, rng);
                    RegisterPlacedObstacle(stackPos, CrateStackFootprintRadius);
                    node.reservedPoints.Add(stackPos);
                }
            }
        }

        private void SpawnInteractiveChest(Vector3 pos, Quaternion rot, bool highTier, Transform parent, string chestName)
        {
            GameObject chestGo;
            if (supplyCratePrefab != null)
            {
                chestGo = InstantiatePrefab(supplyCratePrefab, pos, rot, parent, chestName);
                AddBoxCollider(chestGo, new Vector3(0f, 0.44f, 0f), new Vector3(1.42f, 0.88f, 0.92f));
            }
            else
            {
                chestGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                chestGo.name = chestName;
                chestGo.transform.SetParent(parent, false);
                chestGo.transform.position = pos + Vector3.up * 0.42f;
                chestGo.transform.rotation = rot;
                chestGo.transform.localScale = new Vector3(1.35f, 0.84f, 0.88f);
            }

            InteractiveLootChest chest = chestGo.AddComponent<InteractiveLootChest>();
            chest.isHighTierCache = highTier;
        }

        private void SpawnDecorativeCrateStack(Vector3 pos, Quaternion rot, Transform parent, System.Random rng)
        {
            if (supplyCratePrefab == null) return;
            GameObject c1 = InstantiatePrefab(supplyCratePrefab, pos, rot, parent, "CargoCrate_Base");
            c1.transform.localScale = Vector3.one * 0.92f;
            AddBoxCollider(c1, new Vector3(0f, 0.42f, 0f), new Vector3(1.35f, 0.84f, 0.88f));

            Vector3 offset2 = rot * new Vector3(1.38f, 0f, 0.25f);
            GameObject c2 = InstantiatePrefab(supplyCratePrefab, pos + offset2, rot * Quaternion.Euler(0f, Range(rng, -18f, 18f), 0f), parent, "CargoCrate_Side");
            c2.transform.localScale = Vector3.one * 0.85f;
            AddBoxCollider(c2, new Vector3(0f, 0.42f, 0f), new Vector3(1.35f, 0.84f, 0.88f));
        }

        private void BuildBossSanctuaryContent(IslandNode node, System.Random rng, Transform root)
        {
            // Dramatic perimeter spires framing the arena
            int ringSpires = 4;
            for (int i = 0; i < ringSpires; i++)
            {
                float angle = (i * 90f + Range(rng, -15f, 15f)) * Mathf.Deg2Rad;
                Vector3 pt = node.center + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * (node.radius - 4.2f);
                if (IsClearOfReserved(node, pt, 4.5f) && !IsBlockedOrOnPath(pt, SpireFootprintRadius * 1.15f) && spireTowerPrefab != null)
                {
                    GameObject spire = InstantiatePrefab(spireTowerPrefab, pt, Quaternion.Euler(0f, Range(rng, 0f, 360f), 0f), root, $"BossArenaSpire_{i + 1}");
                    spire.transform.localScale = Vector3.one * Range(rng, 0.85f, 1.15f);
                    ApplyWorldMaterials(spire, matSpireStone, matBossCrystal != null ? matBossCrystal : matCrystal);
                    AddMeshColliders(spire);
                    AddPointLight(spire.transform, "ArenaSpireLight", new Vector3(0f, 9f, 0f), new Color(0.76f, 0.22f, 1.0f), 22f, 2.8f);
                    RegisterSolidProp(spire, SpireFootprintRadius * 1.15f);
                    node.reservedPoints.Add(pt);
                }
            }

            // Arena cover ring & glowing crystals
            ScatterProps(node, coverBarrierPrefab, 5, 9.0f, node.radius - 5.0f, 5.0f, 1.0f, 1.1f, true, matOutpostHex, matCrystal, root, rng);
            ScatterCrystals(node, 5, 11.0f, node.radius - 2.5f, 4.5f, 1.15f, 1.65f, new Color(0.74f, 0.22f, 1.0f), root, rng);

            // Crystal Beast Boss with all 4 breakable crystal parts
            if (crystalBeastBossPrefab != null)
            {
                GameObject boss = InstantiatePrefab(crystalBeastBossPrefab, node.center, Quaternion.identity, root, "CrystalBeastBoss");
                ApplyBossMaterials(boss);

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
                        AttachBreakablePart(child.gameObject, BossPartType.CrownHorns, "Crown Horns", 170f, bossComp);
                    else if (child.name == "Part_LeftWingCrystal")
                        AttachBreakablePart(child.gameObject, BossPartType.LeftWingCrystal, "Left Wing Crystal", 190f, bossComp);
                    else if (child.name == "Part_RightWingCrystal")
                        AttachBreakablePart(child.gameObject, BossPartType.RightWingCrystal, "Right Wing Crystal", 190f, bossComp);
                    else if (child.name == "Part_TailCore")
                        AttachBreakablePart(child.gameObject, BossPartType.TailCore, "Tail Reactor Core", 160f, bossComp);
                }

                bossComp.DiscoverParts();
                boss.AddComponent<BossAnimator>();
            }

            // 2 Patrolling Sanctuary Guards
            for (int g = 0; g < 2; g++)
            {
                if (TryPickClearPoint(node, 10.0f, node.radius - 4.5f, 4.5f, rng, out Vector3 gPos))
                {
                    BuildCrystalStalker($"SanctuaryGuard_{g + 1}", gPos, root, true, 155f, 7.5f);
                    node.reservedPoints.Add(gPos);
                }
            }
        }

        private void BuildExtractionOverlookContent(IslandNode node, System.Random rng, Transform root)
        {
            // Defensive cover ring + vista crystals
            ScatterProps(node, coverBarrierPrefab, 4, 6.0f, node.radius - 3.5f, 4.5f, 1.0f, 1.05f, true, matOutpostHex, matGoldAccent, root, rng);
            ScatterCrystals(node, 3, 7.5f, node.radius - 2.5f, 4.0f, 0.95f, 1.3f, new Color(1.0f, 0.78f, 0.22f), root, rng);

            if (spireTowerPrefab != null && TryPickOffPathPoint(node, 8.5f, node.radius - 3.0f, 4.5f, SpireFootprintRadius * 0.78f, rng, out Vector3 spPos))
            {
                GameObject sp = InstantiatePrefab(spireTowerPrefab, spPos, Quaternion.Euler(0f, Range(rng, 0f, 360f), 0f), root, "ExtractionVistaSpire");
                sp.transform.localScale = Vector3.one * 0.78f;
                ApplyWorldMaterials(sp, matSpireStone, matGoldAccent);
                AddMeshColliders(sp);
                RegisterSolidProp(sp, SpireFootprintRadius * 0.78f);
                node.reservedPoints.Add(spPos);
            }

            // Dedicated Extraction Dropship Landing Pad directly under the Extraction Beacon
            BuildDropshipLandingPad(
                "Extraction_DropshipLandingPad",
                node.center,
                Quaternion.identity,
                new Color(1.0f, 0.78f, 0.22f),
                true,
                root);

            // Golden Extraction Beacon
            if (extractionBeaconPrefab != null)
            {
                GameObject beacon = InstantiatePrefab(extractionBeaconPrefab, node.center, Quaternion.identity, root, "ExtractionBeacon");
                ApplyWorldMaterials(beacon, matGoldAccent != null ? matGoldAccent : matOutpostHex, matCrystal);
                AddMeshColliders(beacon);

                WorldPropAnimator bAnim = beacon.AddComponent<WorldPropAnimator>();
                bAnim.rotateSpeed = new Vector3(0f, 16f, 0f);
                bAnim.pulseScaleAmplitude = 0.016f;
                bAnim.pulseFrequency = 2.4f;

                AddAmbientVfx(beacon.transform, "ExtractionEmberVFX", new Vector3(0f, 0.4f, 0f),
                    AmbientVfxType.ExtractionEmbers, new Color(1.0f, 0.80f, 0.22f), new Color(1.0f, 0.46f, 0.12f), 2.2f, 1.0f);

                ExtractionBeacon eb = beacon.AddComponent<ExtractionBeacon>();

                // Golden Sky Beam
                GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                beam.name = "ExtractionSkyBeam";
                Collider beamCol = beam.GetComponent<Collider>();
                if (beamCol != null)
                {
                    if (Application.isPlaying) Destroy(beamCol);
                    else DestroyImmediate(beamCol);
                }
                beam.transform.SetParent(beacon.transform, false);
                beam.transform.localPosition = new Vector3(0f, 25f, 0f);
                beam.transform.localScale = new Vector3(0.45f, 25f, 0.45f);
                if (matSkyBeam != null)
                {
                    beam.GetComponent<Renderer>().sharedMaterial = matSkyBeam;
                }
                beam.SetActive(false);
                eb.skyBeamObject = beam;

                eb.beaconLight = AddPointLight(beacon.transform, "BeaconPointLight", new Vector3(0f, 3.4f, 0f), new Color(1.0f, 0.78f, 0.25f), 18f, 2.8f);

                // Extraction wave stalker template + 3 perimeter spawn points
                GameObject template = BuildCrystalStalker("ExtractionStalker_Template", node.center, root, false, 140f, 7.0f);
                eb.stalkerTemplate = template;
                eb.extractionWaveCount = 0; // GD-31: no ambush wave when extraction starts

                Transform[] waveSpawns = new Transform[3];
                for (int i = 0; i < 3; i++)
                {
                    float ang = (i * 120f + 30f) * Mathf.Deg2Rad;
                    GameObject sp = new GameObject($"ExtractionWaveSpawn_{i + 1}");
                    sp.transform.SetParent(root, false);
                    sp.transform.position = node.center + new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang)) * (node.radius - 4.0f);
                    waveSpawns[i] = sp.transform;
                }
                eb.waveSpawnPoints = waveSpawns;
            }
        }

        // ------------------------------------------------------------------
        // 3. Dynamic Connections (Energy Bridges & Ballistic Jump Pads)
        // ------------------------------------------------------------------

        private void BuildConnection(IslandLink link, System.Random rng, Transform parent)
        {
            IslandNode a = link.from;
            IslandNode b = link.to;
            Vector3 delta = b.center - a.center;
            Vector3 horiz = new Vector3(delta.x, 0f, delta.z);
            float centerDist = horiz.magnitude;
            if (centerDist < 0.01f) return;

            Vector3 dirXZ = horiz / centerDist;
            bool useBridge = link.useBridge;

            if (useBridge && energyBridgePrefab != null)
            {
                Vector3 edgeA = a.center + dirXZ * (a.radius - BridgeEndInset);
                Vector3 edgeB = b.center - dirXZ * (b.radius - BridgeEndInset);
                Vector3 span = edgeB - edgeA;
                float spanLen = span.magnitude;
                Vector3 spanDir = spanLen > 0.01f ? span / spanLen : dirXZ;

                // Extend the deck well onto both islands so there is never a gap at either end.
                float zScale = Mathf.Max(0.45f, (spanLen + BridgeEndOverlap * 2f) / BaseBridgeModelLength);

                // Tilt compensation: the deck collider top sits BridgeDeckColliderTop above the root
                // plane (along the deck normal). Shift the root along the normal so the walkable top
                // meets each island surface flush (+1.5cm bias avoids z-fighting and stays far below
                // the 0.45m CharacterController stepOffset).
                Vector3 deckNormal = Vector3.Cross(Vector3.Cross(spanDir, Vector3.up), spanDir);
                if (deckNormal.sqrMagnitude < 0.0001f) deckNormal = Vector3.up;
                deckNormal.Normalize();
                if (deckNormal.y < 0f) deckNormal = -deckNormal;
                float normalLift = (BridgeDeckFlushBias - BridgeDeckColliderTop) / Mathf.Max(0.5f, deckNormal.y);

                Vector3 mid = (edgeA + edgeB) * 0.5f + deckNormal * normalLift;

                Quaternion rot = Quaternion.LookRotation(spanDir, Vector3.up);
                GameObject bridge = InstantiatePrefab(energyBridgePrefab, mid, rot, parent, $"EnergyBridge_{a.id}_to_{b.id}");
                // Widen the deck so the clear walkable lane between the side rails is >= 4.5m.
                bridge.transform.localScale = new Vector3(BridgeWidthScale, 1.0f, zScale);
                ApplyWorldMaterials(bridge, matEnergyBridge != null ? matEnergyBridge : matOutpostHex, matCrystal);

                BoxCollider deckCol = bridge.AddComponent<BoxCollider>();
                deckCol.center = new Vector3(0f, -0.22f, 0f);
                deckCol.size = new Vector3(4.2f, 0.46f, BaseBridgeModelLength);
                deckCol.isTrigger = false;

                BuildBridgeGuideCurbs(bridge.transform);

                AddPointLight(bridge.transform, "BridgeCyanGlow", new Vector3(0f, 1.4f, 0f), new Color(0.10f, 0.92f, 1.0f), 14f, 2.0f);
            }
            else if (jumpPadPrefab != null)
            {
                // Bidirectional ballistic Jump Pads with exact gravity + air-drag arc math
                Vector3 padAPos = a.center + dirXZ * (a.radius - 3.2f);
                Vector3 landOnB = b.center - dirXZ * (b.radius - 5.5f);
                Vector3 padBPos = b.center - dirXZ * (b.radius - 3.2f);
                Vector3 landOnA = a.center + dirXZ * (a.radius - 5.5f);

                const float playerGravity = 21.0f;
                const float playerAirDrag = 0.85f;

                Vector3 velAtoB = ComputeBallisticLaunchVelocity(padAPos, landOnB, playerGravity, playerAirDrag);
                Vector3 velBtoA = ComputeBallisticLaunchVelocity(padBPos, landOnA, playerGravity, playerAirDrag);

                Quaternion rotA = Quaternion.LookRotation(dirXZ, Vector3.up);
                Quaternion rotB = Quaternion.LookRotation(-dirXZ, Vector3.up);

                BuildJumpPad($"JumpPad_{a.id}_to_{b.id}", padAPos, rotA, velAtoB, $"Launched toward {b.name}!", parent);
                BuildJumpPad($"JumpPad_{b.id}_to_{a.id}", padBPos, rotB, velBtoA, $"Launched back to {a.name}!", parent);
            }
        }

        private static Vector3 ComputeBallisticLaunchVelocity(Vector3 start, Vector3 target, float gravity, float airDrag)
        {
            Vector3 delta = target - start;
            Vector3 horiz = new Vector3(delta.x, 0f, delta.z);
            float dist = horiz.magnitude;

            float apexY = Mathf.Max(start.y, target.y) + Mathf.Clamp(dist * 0.22f, 5.5f, 11.0f);
            float vy = Mathf.Sqrt(2f * gravity * Mathf.Max(1.0f, apexY - start.y));
            float tUp = vy / gravity;
            float tDown = Mathf.Sqrt(2f * Mathf.Max(0.5f, apexY - target.y) / gravity);
            float totalT = Mathf.Max(0.5f, tUp + tDown);

            // Compensate for PlayerController's exponential air drag on _externalVelocity
            float dragMultiplier = airDrag > 0.01f
                ? (airDrag / Mathf.Max(0.05f, 1f - Mathf.Exp(-airDrag * totalT)))
                : (1f / totalT);

            float vHoriz = dist * dragMultiplier;
            Vector3 dir = dist > 0.01f ? (horiz / dist) : Vector3.forward;
            return new Vector3(dir.x * vHoriz, vy, dir.z * vHoriz);
        }

        private void BuildJumpPad(string padName, Vector3 pos, Quaternion rot, Vector3 launchVelocity, string message, Transform parent)
        {
            GameObject pad = InstantiatePrefab(jumpPadPrefab, pos, rot, parent, padName);
            ApplyWorldMaterials(pad, matJumpPad != null ? matJumpPad : matOutpostHex, matCrystal);

            BoxCollider solid = pad.AddComponent<BoxCollider>();
            solid.center = new Vector3(0f, 0.18f, 0f);
            solid.size = new Vector3(2.3f, 0.36f, 2.3f);

            GameObject trigObj = new GameObject("LaunchTrigger");
            trigObj.transform.SetParent(pad.transform, false);
            BoxCollider trig = trigObj.AddComponent<BoxCollider>();
            trig.isTrigger = true;
            trig.center = new Vector3(0f, 0.65f, 0f);
            trig.size = new Vector3(2.2f, 1.0f, 2.2f);

            JumpPad jp = trigObj.AddComponent<JumpPad>();
            jp.launchVelocity = launchVelocity;
            jp.launchMessage = message;
            jp.padLight = AddPointLight(pad.transform, "JumpPadLight", new Vector3(0f, 1.1f, 0f), new Color(0.10f, 0.94f, 1.0f), 9f, 2.2f);

            WorldPropAnimator jpAnim = pad.AddComponent<WorldPropAnimator>();
            jpAnim.pulseScaleAmplitude = 0.024f;
            jpAnim.pulseFrequency = 3.2f;

            AddAmbientVfx(pad.transform, "JumpPadVFX", new Vector3(0f, 0.25f, 0f),
                AmbientVfxType.JumpPadStream, new Color(0.10f, 0.96f, 1.0f), new Color(0.65f, 0.95f, 1.0f), 1.1f, 1.0f);
        }

        // ------------------------------------------------------------------
        // 4. Distant Sky Vista
        // ------------------------------------------------------------------

        private void BuildSkyVista(System.Random rng, List<IslandNode> nodes, Transform vistaRoot)
        {
            // Compute centroid of the archipelago so vista rings surround the playable world
            Vector3 centroid = Vector3.zero;
            for (int i = 0; i < nodes.Count; i++) centroid += nodes[i].center;
            if (nodes.Count > 0) centroid /= nodes.Count;

            // 1 to 2 Ringed Planets on the horizon
            int planetCount = rng.Next(1, 3);
            if (ringedPlanetPrefab != null)
            {
                float startAngle = Range(rng, 0f, 360f);
                for (int p = 0; p < planetCount; p++)
                {
                    float ang = (startAngle + p * Range(rng, 130f, 210f)) * Mathf.Deg2Rad;
                    float dist = Range(rng, 230f, 310f);
                    float y = Range(rng, 70f, 130f);
                    Vector3 pPos = centroid + new Vector3(Mathf.Sin(ang) * dist, y, Mathf.Cos(ang) * dist);
                    Quaternion pRot = Quaternion.Euler(Range(rng, 8f, 22f), Range(rng, 0f, 360f), Range(rng, -18f, 18f));
                    GameObject planet = InstantiatePrefab(ringedPlanetPrefab, pPos, pRot, vistaRoot, $"RingedPlanet_{p + 1}");
                    planet.transform.localScale = Vector3.one * Range(rng, 5.5f, 8.2f);
                    ApplyWorldMaterials(planet, matSpireStone, matCrystal);

                    WorldPropAnimator pAnim = planet.AddComponent<WorldPropAnimator>();
                    pAnim.rotateSpeed = new Vector3(0f, Range(rng, 0.8f, 1.6f), Range(rng, -0.3f, 0.3f));
                }
            }

            // 6 to 9 Distant Floating Vista Islands with Spire silhouettes
            int vistaCount = rng.Next(6, 10);
            if (floatingIslandPrefab != null)
            {
                for (int i = 0; i < vistaCount; i++)
                {
                    float ang = (i * (360f / vistaCount) + Range(rng, -18f, 18f)) * Mathf.Deg2Rad;
                    float dist = Range(rng, 125f, 205f);
                    float y = Range(rng, -26f, 44f);
                    Vector3 vPos = centroid + new Vector3(Mathf.Sin(ang) * dist, y, Mathf.Cos(ang) * dist);
                    float vScale = Range(rng, 0.62f, 1.15f);

                    GameObject vIsl = InstantiatePrefab(floatingIslandPrefab, vPos, Quaternion.Euler(0f, Range(rng, 0f, 360f), 0f), vistaRoot, $"VistaIsland_{i + 1}");
                    vIsl.transform.localScale = Vector3.one * vScale;
                    ApplyWorldMaterials(vIsl, matBasalt, matCrystal);

                    float bobAmp = Range(rng, 1.0f, 2.4f);
                    float bobFreq = Range(rng, 0.28f, 0.55f);
                    float phase = Range(rng, 0f, 6.28f);

                    WorldPropAnimator vIslAnim = vIsl.AddComponent<WorldPropAnimator>();
                    vIslAnim.bobAmplitude = bobAmp;
                    vIslAnim.bobFrequency = bobFreq;
                    vIslAnim.phaseOffset = phase;

                    if (spireTowerPrefab != null && rng.NextDouble() < 0.75)
                    {
                        GameObject vSpire = InstantiatePrefab(spireTowerPrefab, vPos + new Vector3(0f, -0.2f, 0f), Quaternion.Euler(0f, Range(rng, 0f, 360f), 0f), vistaRoot, $"VistaSpire_{i + 1}");
                        vSpire.transform.localScale = Vector3.one * (vScale * 1.15f);
                        ApplyWorldMaterials(vSpire, matSpireStone, matCrystal);

                        WorldPropAnimator vSpAnim = vSpire.AddComponent<WorldPropAnimator>();
                        vSpAnim.bobAmplitude = bobAmp;
                        vSpAnim.bobFrequency = bobFreq;
                        vSpAnim.phaseOffset = phase;
                    }
                }
            }
        }

        // ------------------------------------------------------------------
        // 5. Runtime Player & Scene Re-Binding
        // ------------------------------------------------------------------

        private void ResetPlayerAndSceneRefs()
        {
            PlayerController player = FindPlayer();
            if (player != null)
            {
                player.TeleportToSpawn(SpawnPadPosition, SpawnPadRotation, true);
            }

            PrototypeHUD hud = FindHud();
            if (hud != null)
            {
                hud.ForceRefreshSceneRefs();
            }

            if (Application.isPlaying)
            {
                ExpeditionFlowManager.EnsureInstance().NotifyWorldGenerated(currentSeed);
            }
        }

        private void BuildDropshipLandingPad(
            string padName,
            Vector3 centerPos,
            Quaternion rot,
            Color accentColor,
            bool isExtraction,
            Transform root)
        {
            GameObject padRoot = new GameObject(padName);
            padRoot.transform.SetParent(root, false);
            padRoot.transform.position = centerPos + Vector3.up * 0.02f;
            padRoot.transform.rotation = rot;

            GameObject loadedPrefab = Resources.Load<GameObject>("AstralFrontierModels/Dropship_LandingPad");
            if (loadedPrefab != null)
            {
                GameObject model = Instantiate(loadedPrefab, padRoot.transform, false);
                model.name = "Dropship_LandingPad_Model";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;

                // Strip colliders on the decorative pad mesh so the underlying island floor remains 100% flat & snag-free
                Collider[] cols = model.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++)
                {
                    if (Application.isPlaying) Destroy(cols[i]);
                    else DestroyImmediate(cols[i]);
                }

                // Tint emissive accent materials slightly toward cyan (Start Pad) or gold (Extraction Pad)
                Renderer[] rends = model.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rends.Length; i++)
                {
                    Renderer r = rends[i];
                    if (r == null) continue;
                    Material[] mats = r.materials;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        Material mat = mats[m];
                        if (mat == null) continue;
                        string mn = mat.name.ToLowerInvariant();
                        if (mn.Contains("glow") || mn.Contains("emiss") || mn.Contains("ring") || mn.Contains("accent") || mn.Contains("light"))
                        {
                            mat.EnableKeyword("_EMISSION");
                            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", accentColor * 2.2f);
                            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", accentColor);
                        }
                    }
                }
            }
            else
            {
                // Sleek procedural octagonal Dropship Landing Pad fallback
                Material deckMat = CreateLandingPadMat(new Color(0.11f, 0.14f, 0.20f), Color.black, 0f, 0.72f, 0.62f);
                Material trimMat = CreateLandingPadMat(new Color(0.20f, 0.25f, 0.34f), accentColor * 0.15f, 1f, 0.80f, 0.72f);
                Material glowMat = CreateLandingPadMat(accentColor, accentColor, 2.4f, 0.18f, 0.90f);

                // Two crossed flattened boxes create a crisp beveled octagonal pad deck
                for (int k = 0; k < 2; k++)
                {
                    GameObject slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    slab.name = $"OctaDeck_{k}";
                    StripColliderSafe(slab);
                    slab.transform.SetParent(padRoot.transform, false);
                    slab.transform.localPosition = new Vector3(0f, 0.04f, 0f);
                    slab.transform.localRotation = Quaternion.Euler(0f, k * 45f, 0f);
                    slab.transform.localScale = new Vector3(4.8f, 0.08f, 4.8f);
                    slab.GetComponent<Renderer>().sharedMaterial = deckMat;
                }

                // 8 glowing perimeter segments around the octagonal rim
                for (int i = 0; i < 8; i++)
                {
                    float ang = i * 45f;
                    float rad = ang * Mathf.Deg2Rad;
                    Vector3 segPos = new Vector3(Mathf.Sin(rad) * 2.65f, 0.09f, Mathf.Cos(rad) * 2.65f);
                    GameObject seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    seg.name = $"RimGlow_{i}";
                    StripColliderSafe(seg);
                    seg.transform.SetParent(padRoot.transform, false);
                    seg.transform.localPosition = segPos;
                    seg.transform.localRotation = Quaternion.Euler(0f, ang, 0f);
                    seg.transform.localScale = new Vector3(1.55f, 0.06f, 0.16f);
                    seg.GetComponent<Renderer>().sharedMaterial = glowMat;
                }

                // Inner center ring + forward chevron marking
                GameObject inner = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                inner.name = "InnerPadRing";
                StripColliderSafe(inner);
                inner.transform.SetParent(padRoot.transform, false);
                inner.transform.localPosition = new Vector3(0f, 0.065f, 0f);
                inner.transform.localScale = new Vector3(2.4f, 0.03f, 2.4f);
                inner.GetComponent<Renderer>().sharedMaterial = trimMat;

                // 4 low corner landing pylons outside the central walk lane
                for (int c = 0; c < 4; c++)
                {
                    float cAng = (c * 90f + 45f) * Mathf.Deg2Rad;
                    Vector3 pPos = new Vector3(Mathf.Sin(cAng) * 2.95f, 0.28f, Mathf.Cos(cAng) * 2.95f);
                    GameObject pylon = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    pylon.name = $"CornerBeacon_{c}";
                    StripColliderSafe(pylon);
                    pylon.transform.SetParent(padRoot.transform, false);
                    pylon.transform.localPosition = pPos;
                    pylon.transform.localScale = new Vector3(0.22f, 0.28f, 0.22f);
                    pylon.GetComponent<Renderer>().sharedMaterial = trimMat;

                    GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    cap.name = $"CornerCap_{c}";
                    StripColliderSafe(cap);
                    cap.transform.SetParent(padRoot.transform, false);
                    cap.transform.localPosition = pPos + Vector3.up * 0.30f;
                    cap.transform.localScale = new Vector3(0.20f, 0.12f, 0.20f);
                    cap.GetComponent<Renderer>().sharedMaterial = glowMat;
                }
            }

            // Soft landing pad uplight
            AddPointLight(
                padRoot.transform,
                isExtraction ? "ExtractionPadLight" : "StartPadLight",
                new Vector3(0f, 1.35f, 0f),
                accentColor,
                14f,
                isExtraction ? 2.4f : 2.1f);

            // Subtle tall golden locator beacon on the Extraction Pad so players can spot the LZ across the archipelago
            if (isExtraction)
            {
                GameObject guideBeam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                guideBeam.name = "ExtractionLocatorBeam";
                StripColliderSafe(guideBeam);
                guideBeam.transform.SetParent(padRoot.transform, false);
                guideBeam.transform.localPosition = new Vector3(0f, 28f, 0f);
                guideBeam.transform.localScale = new Vector3(0.18f, 28f, 0.18f);
                Renderer br = guideBeam.GetComponent<Renderer>();
                if (br != null)
                {
                    br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    br.receiveShadows = false;
                    if (matSkyBeam != null)
                    {
                        br.sharedMaterial = matSkyBeam;
                    }
                    else
                    {
                        br.sharedMaterial = CreateLandingPadMat(accentColor, accentColor, 1.8f, 0.1f, 0.8f);
                    }
                }
            }
        }

        private static void StripColliderSafe(GameObject go)
        {
            if (go == null) return;
            Collider c = go.GetComponent<Collider>();
            if (c != null)
            {
                if (Application.isPlaying) Destroy(c);
                else DestroyImmediate(c);
            }
        }

        private static Material CreateLandingPadMat(Color baseColor, Color emission, float emissionIntensity, float metallic, float smoothness)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material m = new Material(sh);
            m.color = baseColor;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            if (emissionIntensity > 0.01f)
            {
                m.EnableKeyword("_EMISSION");
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission * emissionIntensity);
            }
            return m;
        }

        private PlayerController FindPlayer()
        {
#if UNITY_2023_1_OR_NEWER
            return FindFirstObjectByType<PlayerController>();
#else
            return FindObjectOfType<PlayerController>();
#endif
        }

        private PrototypeHUD FindHud()
        {
#if UNITY_2023_1_OR_NEWER
            return FindFirstObjectByType<PrototypeHUD>();
#else
            return FindObjectOfType<PrototypeHUD>();
#endif
        }

        // ------------------------------------------------------------------
        // Helpers: Scattering, Enemies, Colliders, Materials
        // ------------------------------------------------------------------

        private void ScatterProps(
            IslandNode node, GameObject prefab, int count, float minR, float maxR, float minClearance,
            float minScale, float maxScale, bool addColliders, Material mainMat, Material accentMat,
            Transform root, System.Random rng)
        {
            if (prefab == null || maxR <= minR) return;
            for (int i = 0; i < count; i++)
            {
                float sc = Range(rng, minScale, maxScale);
                if (TryPickOffPathPoint(node, minR, maxR, minClearance, CoverFootprintRadius * Mathf.Max(minScale, maxScale), rng, out Vector3 pt))
                {
                    Quaternion rot = Quaternion.Euler(0f, Range(rng, 0f, 360f), 0f);
                    GameObject go = InstantiatePrefab(prefab, pt, rot, root, $"{prefab.name}_{i + 1}");
                    go.transform.localScale = Vector3.one * sc;
                    ApplyWorldMaterials(go, mainMat, accentMat);
                    if (addColliders) AddMeshColliders(go);
                    RegisterSolidProp(go, CoverFootprintRadius * sc);
                    node.reservedPoints.Add(pt);
                }
            }
        }

        private void ScatterCrystals(
            IslandNode node, int count, float minR, float maxR, float minClearance,
            float minScale, float maxScale, Color glowColor, Transform root, System.Random rng)
        {
            if (crystalClusterPrefab == null || maxR <= minR) return;
            for (int i = 0; i < count; i++)
            {
                float sc = Range(rng, minScale, maxScale);
                if (TryPickOffPathPoint(node, minR, maxR, minClearance, CrystalFootprintRadius * Mathf.Max(minScale, maxScale), rng, out Vector3 pt))
                {
                    Quaternion rot = Quaternion.Euler(0f, Range(rng, 0f, 360f), 0f);
                    GameObject c = InstantiatePrefab(crystalClusterPrefab, pt, rot, root, $"CrystalCluster_{i + 1}");
                    c.transform.localScale = Vector3.one * sc;
                    ApplyWorldMaterials(c, matCrystal, matCrystal);
                    AddMeshColliders(c);
                    RegisterSolidProp(c, CrystalFootprintRadius * sc);

                    if (i < 3) // Keep point light count reasonable per island
                    {
                        AddPointLight(c.transform, "CrystalGlow", new Vector3(0f, 1.5f, 0f), glowColor, 10f * sc, 1.6f);
                    }
                    node.reservedPoints.Add(pt);
                }
            }
        }

        private GameObject BuildCrystalStalker(string stalkerName, Vector3 pos, Transform parent, bool active, float hp, float patrolRadius)
        {
            if (crystalBeastBossPrefab == null) return null;
            GameObject stalker = InstantiatePrefab(crystalBeastBossPrefab, pos, Quaternion.identity, parent, stalkerName);
            stalker.transform.localScale = Vector3.one * 0.36f;
            ApplyWorldMaterials(stalker, matStalker != null ? matStalker : matBossArmor, matCrystal);

            BoxCollider col = stalker.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.5f, 0f);
            col.size = new Vector3(2.6f, 3.0f, 4.4f);

            CrystalStalkerEnemy ai = stalker.AddComponent<CrystalStalkerEnemy>();
            ai.enemyName = "Crystal Stalker";
            ai.maxHealth = hp;
            ai.currentHealth = hp;
            ai.patrolRadius = patrolRadius;
            ai.aggroRange = 22f;

            stalker.SetActive(active);
            return stalker;
        }

        private bool TryPickClearPoint(IslandNode node, float minR, float maxR, float minClearance, System.Random rng, out Vector3 result)
        {
            for (int attempt = 0; attempt < 24; attempt++)
            {
                float ang = Range(rng, 0f, 360f) * Mathf.Deg2Rad;
                float r = Range(rng, minR, maxR);
                Vector3 candidate = node.center + new Vector3(Mathf.Sin(ang) * r, 0f, Mathf.Cos(ang) * r);
                if (IsClearOfReserved(node, candidate, minClearance))
                {
                    result = candidate;
                    return true;
                }
            }
            result = node.center;
            return false;
        }

        private bool IsClearOfReserved(IslandNode node, Vector3 candidate, float minClearance)
        {
            float sqMin = minClearance * minClearance;
            for (int i = 0; i < node.reservedPoints.Count; i++)
            {
                Vector3 d = candidate - node.reservedPoints[i];
                d.y = 0f;
                if (d.sqrMagnitude < sqMin) return false;
            }
            return true;
        }

        private void ApplyWorldMaterials(GameObject root, Material primaryMat, Material accentMat)
        {
            if (root == null) return;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int rIdx = 0; rIdx < renderers.Length; rIdx++)
            {
                Renderer r = renderers[rIdx];
                Material[] srcMats = r.sharedMaterials;
                Material[] outMats = new Material[srcMats.Length];

                for (int i = 0; i < srcMats.Length; i++)
                {
                    string n = srcMats[i] != null ? srcMats[i].name.ToLowerInvariant() : "";
                    bool isGlow = n.Contains("glow") || n.Contains("crystal") || n.Contains("emissive")
                        || n.Contains("energy") || n.Contains("beam") || n.Contains("plasma")
                        || n.Contains("core") || n.Contains("orb") || n.Contains("rune") || n.Contains("ring");
                    bool isGold = n.Contains("gold") || n.Contains("brass") || n.Contains("trim") || n.Contains("beacon") || n.Contains("fate");
                    bool isTech = n.Contains("tech") || n.Contains("hex") || n.Contains("metal") || n.Contains("panel") || n.Contains("outpost") || n.Contains("pad");
                    bool isStone = n.Contains("spire") || n.Contains("stone") || n.Contains("pillar") || n.Contains("arch") || n.Contains("ruin");
                    bool isBasalt = n.Contains("basalt") || n.Contains("rock") || n.Contains("island") || n.Contains("cliff") || n.Contains("ground");

                    if (isGlow && accentMat != null) outMats[i] = accentMat;
                    else if (isGold && matGoldAccent != null) outMats[i] = matGoldAccent;
                    else if (isBasalt && matBasalt != null) outMats[i] = matBasalt;
                    else if (isStone && matSpireStone != null) outMats[i] = matSpireStone;
                    else if (isTech && matOutpostHex != null) outMats[i] = matOutpostHex;
                    else if (primaryMat != null) outMats[i] = primaryMat;
                    else outMats[i] = srcMats[i];
                }
                r.sharedMaterials = outMats;
            }
        }

        private void ApplyBossMaterials(GameObject bossRoot)
        {
            if (bossRoot == null) return;
            Renderer[] renderers = bossRoot.GetComponentsInChildren<Renderer>(true);
            for (int rIdx = 0; rIdx < renderers.Length; rIdx++)
            {
                Renderer r = renderers[rIdx];
                bool isPart = r.gameObject.name.StartsWith("Part_");
                Material[] srcMats = r.sharedMaterials;
                Material[] outMats = new Material[srcMats.Length];
                for (int i = 0; i < srcMats.Length; i++)
                {
                    string n = srcMats[i] != null ? srcMats[i].name.ToLowerInvariant() : "";
                    bool isGlow = isPart || n.Contains("crystal") || n.Contains("glow") || n.Contains("core") || n.Contains("energy");
                    if (isGlow && matBossCrystal != null) outMats[i] = matBossCrystal;
                    else if (matBossArmor != null) outMats[i] = matBossArmor;
                    else outMats[i] = srcMats[i];
                }
                r.sharedMaterials = outMats;
            }
        }

        private static GameObject InstantiatePrefab(GameObject prefab, Vector3 pos, Quaternion rot, Transform parent, string objName)
        {
            GameObject go = Instantiate(prefab, pos, rot, parent);
            go.name = objName;
            return go;
        }

        private static Transform CreateContainer(string containerName, Transform parent)
        {
            GameObject go = new GameObject(containerName);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static void AddMeshColliders(GameObject root)
        {
            CollisionUtility.EnsureSolidMeshColliders(root);
        }

        private static void AddBoxCollider(GameObject go, Vector3 center, Vector3 size)
        {
            Collider existing = go.GetComponent<Collider>();
            if (existing == null)
            {
                BoxCollider bc = go.AddComponent<BoxCollider>();
                bc.center = center;
                bc.size = size;
                bc.isTrigger = false;
            }
            else
            {
                existing.isTrigger = false;
                existing.enabled = true;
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

        private static Light AddPointLight(Transform parent, string lightName, Vector3 localPos, Color color, float range, float intensity)
        {
            // Point lights disabled to keep world lighting clean and never blinding
            return null;
        }

        private static AstralAmbientVFX AddAmbientVfx(Transform parent, string vfxName, Vector3 localPos, AmbientVfxType type, Color primary, Color secondary, float radius, float mult)
        {
            GameObject go = new GameObject(vfxName);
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

        private static IslandBiome PickRandomBiome(System.Random rng)
        {
            int idx = rng.Next(0, 4);
            return (IslandBiome)idx;
        }

        private static void GetBiomeColors(IslandBiome biome, out Color primary, out Color secondary)
        {
            switch (biome)
            {
                case IslandBiome.CyanCrystalShelf:
                    primary = new Color(0.10f, 0.94f, 1.0f);
                    secondary = new Color(0.45f, 0.85f, 1.0f);
                    break;
                case IslandBiome.GoldenOutpostGarrison:
                    primary = new Color(1.0f, 0.78f, 0.22f);
                    secondary = new Color(0.16f, 0.92f, 1.0f);
                    break;
                case IslandBiome.AmethystRiftRidge:
                    primary = new Color(0.76f, 0.22f, 1.0f);
                    secondary = new Color(1.0f, 0.30f, 0.72f);
                    break;
                default: // ObsidianSpireRuins
                    primary = new Color(0.55f, 0.26f, 1.0f);
                    secondary = new Color(0.14f, 0.88f, 1.0f);
                    break;
            }
        }

        private static float Range(System.Random rng, float min, float max)
        {
            return min + (float)rng.NextDouble() * (max - min);
        }
    
        // ------------------------------------------------------------------
        // Clear-Corridor & Exclusion-Zone Registry
        // ------------------------------------------------------------------
        // Built once per GenerateWorld BEFORE any island content is placed, so every structure and
        // prop (and every secondary spawner) can reject candidate points that would block a bridge,
        // bridge approach, travel lane, spawn pad, beacon, boss arena, or jump pad.

        private struct ClearSegment
        {
            public Vector3 a;
            public Vector3 b;
            public float halfWidth;
            public bool isBridge;
        }

        private struct ClearCircle
        {
            public Vector3 center;
            public float radius;
        }

        private struct PlacedObstacle
        {
            public Vector3 pos;
            public float radius;
            public float baseY;
        }

        private static readonly List<ClearSegment> s_clearSegments = new List<ClearSegment>();
        private static readonly List<ClearCircle> s_clearCircles = new List<ClearCircle>();
        private static readonly List<PlacedObstacle> s_placedObstacles = new List<PlacedObstacle>();
        private static bool s_registryReady;

        /// <summary>Increments every time a new world starts generating (secondary spawners can detect resets).</summary>
        public static int ClearanceRegistryVersion { get; private set; }
        public static bool ClearanceRegistryReady => s_registryReady;

        public const float BridgeCorridorHalfWidth = 5.0f;
        public const float BridgeApronExtension = 7.5f;
        public const float BridgeLandingPadRadius = 6.0f;
        public const float TravelLaneHalfWidth = 4.2f;
        public const float SpawnClearRadius = 7.5f;
        public const float ExtractionClearRadius = 8.0f;
        public const float BossArenaClearRadius = 12.0f;
        public const float JumpPadClearRadius = 4.5f;
        public const float ObstacleWalkGap = 2.0f;

        private const float BridgeEndInset = 1.8f;
        private const float BridgeEndOverlap = 1.6f;
        private const float BridgeWidthScale = 1.3f;          // rails start ~1.9m from center -> ~2.47m clear half-width (~4.9m lane)
        private const float BridgeDeckColliderTop = 0.01f;    // deck BoxCollider: center.y -0.22 + half height 0.23
        private const float BridgeDeckFlushBias = 0.015f;

        // Conservative XZ footprint radii (model bounds, including off-pivot offsets)
        private const float SpireFootprintRadius = 4.7f;
        private const float ArchwayFootprintRadius = 4.5f;
        private const float BuildingFootprintRadius = 5.0f;
        private const float LandmarkFootprintRadius = 6.2f;   // watchtower bounds are offset from its pivot
        private const float CoverFootprintRadius = 1.6f;
        private const float CrystalFootprintRadius = 1.55f;
        private const float ChestFootprintRadius = 0.9f;
        private const float CrateStackFootprintRadius = 2.2f;
        private const float ShrineFootprintRadius = 1.0f;
        private const float BarrelFootprintRadius = 0.55f;
        private const float FateTerminalFootprintRadius = 1.6f;

        private static void ResetClearanceRegistry()
        {
            s_clearSegments.Clear();
            s_clearCircles.Clear();
            s_placedObstacles.Clear();
            s_registryReady = false;
            ClearanceRegistryVersion++;
        }

        private void PlanConnections(List<IslandLink> links, System.Random rng)
        {
            for (int i = 0; i < links.Count; i++)
            {
                IslandLink link = links[i];
                Vector3 delta = link.to.center - link.from.center;
                float centerDist = new Vector2(delta.x, delta.z).magnitude;
                float gap = Mathf.Max(2f, centerDist - link.from.radius - link.to.radius);
                float dy = Mathf.Abs(delta.y);
                // Same rule (and same RNG consumption order) as the original BuildConnection decision.
                link.useBridge = link.forceBridge || (dy <= 2.4f && gap <= 16.5f && rng.NextDouble() < 0.65);
            }
        }

        private static Vector3 FlatDir(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            d.y = 0f;
            return d.sqrMagnitude > 0.0001f ? d.normalized : Vector3.forward;
        }

        private void BuildClearanceRegistry(List<IslandNode> nodes, List<IslandLink> links)
        {
            for (int i = 0; i < links.Count; i++)
            {
                IslandNode a = links[i].from;
                IslandNode b = links[i].to;
                Vector3 dir = FlatDir(a.center, b.center);

                if (links[i].useBridge && energyBridgePrefab != null)
                {
                    Vector3 edgeA = a.center + dir * (a.radius - BridgeEndInset);
                    Vector3 edgeB = b.center - dir * (b.radius - BridgeEndInset);

                    // Whole bridge deck + approach aprons reaching 7.5m into each island
                    s_clearSegments.Add(new ClearSegment
                    {
                        a = edgeA - dir * BridgeApronExtension,
                        b = edgeB + dir * BridgeApronExtension,
                        halfWidth = BridgeCorridorHalfWidth,
                        isBridge = true
                    });

                    // Bridge landing pads
                    s_clearCircles.Add(new ClearCircle { center = edgeA, radius = BridgeLandingPadRadius });
                    s_clearCircles.Add(new ClearCircle { center = edgeB, radius = BridgeLandingPadRadius });

                    // Internal travel lanes from each landing pad to the island center
                    s_clearSegments.Add(new ClearSegment { a = edgeA, b = a.center, halfWidth = TravelLaneHalfWidth });
                    s_clearSegments.Add(new ClearSegment { a = edgeB, b = b.center, halfWidth = TravelLaneHalfWidth });
                }
                else
                {
                    Vector3 padA = a.center + dir * (a.radius - 3.2f);
                    Vector3 padB = b.center - dir * (b.radius - 3.2f);
                    Vector3 landOnB = b.center - dir * (b.radius - 5.5f);
                    Vector3 landOnA = a.center + dir * (a.radius - 5.5f);

                    s_clearCircles.Add(new ClearCircle { center = padA, radius = JumpPadClearRadius });
                    s_clearCircles.Add(new ClearCircle { center = padB, radius = JumpPadClearRadius });
                    s_clearCircles.Add(new ClearCircle { center = landOnA, radius = JumpPadClearRadius });
                    s_clearCircles.Add(new ClearCircle { center = landOnB, radius = JumpPadClearRadius });

                    s_clearSegments.Add(new ClearSegment { a = padA, b = a.center, halfWidth = TravelLaneHalfWidth });
                    s_clearSegments.Add(new ClearSegment { a = padB, b = b.center, halfWidth = TravelLaneHalfWidth });
                }
            }

            for (int i = 0; i < nodes.Count; i++)
            {
                IslandNode n = nodes[i];
                if (n.role == IslandRole.OutpostSpawn)
                    s_clearCircles.Add(new ClearCircle { center = n.center, radius = SpawnClearRadius });
                else if (n.role == IslandRole.BossSanctuary)
                    s_clearCircles.Add(new ClearCircle { center = n.center, radius = BossArenaClearRadius });
                else if (n.role == IslandRole.ExtractionOverlook)
                    s_clearCircles.Add(new ClearCircle { center = n.center, radius = ExtractionClearRadius });
            }

            s_registryReady = true;
        }

        private static float DistancePointToSegmentXZ(Vector3 p, Vector3 a, Vector3 b)
        {
            float abx = b.x - a.x;
            float abz = b.z - a.z;
            float lenSq = abx * abx + abz * abz;
            float t = 0f;
            if (lenSq > 0.000001f)
            {
                t = ((p.x - a.x) * abx + (p.z - a.z) * abz) / lenSq;
                t = Mathf.Clamp01(t);
            }
            float dx = p.x - (a.x + abx * t);
            float dz = p.z - (a.z + abz * t);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static float DistXZ(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// True if a solid object of the given XZ footprint radius placed at worldPos would intrude into
        /// any bridge deck, bridge approach apron, bridge landing pad, island travel lane, or reserved
        /// clear circle (spawn pad, extraction beacon, boss arena, jump pads / jump-pad landings).
        /// </summary>
        public static bool IsOnClearCorridor(Vector3 worldPos, float objectRadius)
        {
            if (!s_registryReady) return false;
            float r = Mathf.Max(0f, objectRadius);

            for (int i = 0; i < s_clearSegments.Count; i++)
            {
                ClearSegment seg = s_clearSegments[i];
                // Ignore corridors on a very different elevation (stacked islands never overlap in XZ here,
                // but keep a generous vertical tolerance for sloped bridges).
                float segY = (seg.a.y + seg.b.y) * 0.5f;
                if (Mathf.Abs(worldPos.y - segY) > 14f) continue;
                if (DistancePointToSegmentXZ(worldPos, seg.a, seg.b) < seg.halfWidth + r) return true;
            }

            for (int i = 0; i < s_clearCircles.Count; i++)
            {
                ClearCircle c = s_clearCircles[i];
                if (Mathf.Abs(worldPos.y - c.center.y) > 14f) continue;
                if (DistXZ(worldPos, c.center) < c.radius + r) return true;
            }
            return false;
        }

        private static bool OverlapsPlacedObstacle(Vector3 worldPos, float objectRadius)
        {
            return OverlapsPlacedObstacle(worldPos, objectRadius, null);
        }

        private static bool OverlapsPlacedObstacle(Vector3 worldPos, float objectRadius, Vector3? ignoreNear)
        {
            float r = Mathf.Max(0f, objectRadius);
            for (int i = 0; i < s_placedObstacles.Count; i++)
            {
                PlacedObstacle o = s_placedObstacles[i];
                // Skip the obstacle entry that belongs to the prop being relocated.
                if (ignoreNear.HasValue && DistXZ(o.pos, ignoreNear.Value) < 0.05f) continue;
                if (Mathf.Abs(worldPos.y - o.baseY) > 6f) continue; // e.g. chest on top of a watchtower deck
                if (DistXZ(worldPos, o.pos) < o.radius + r + ObstacleWalkGap) return true;
            }
            return false;
        }

        /// <summary>
        /// True if a solid object of objectRadius at worldPos would block a path/bridge/reserved area
        /// OR would overlap an already placed structure (leaving less than a 2m walkable gap).
        /// </summary>
        public static bool IsBlockedOrOnPath(Vector3 worldPos, float objectRadius)
        {
            return IsOnClearCorridor(worldPos, objectRadius) || OverlapsPlacedObstacle(worldPos, objectRadius);
        }

        /// <summary>Registers a placed solid structure/prop footprint so later placements keep a walkable gap.</summary>
        public static void RegisterPlacedObstacle(Vector3 worldPos, float radius)
        {
            s_placedObstacles.Add(new PlacedObstacle { pos = worldPos, radius = Mathf.Max(0.1f, radius), baseY = worldPos.y });
        }

        /// <summary>
        /// Measures the real XZ footprint of a placed object (collider bounds, falling back to renderer
        /// bounds) relative to its pivot, registers it, and returns the radius used.
        /// </summary>
        private static float RegisterSolidProp(GameObject go, float fallbackRadius)
        {
            if (go == null) return fallbackRadius;
            float radius = fallbackRadius;
            Vector3 pivot = go.transform.position;
            Bounds b = new Bounds();
            bool has = false;

            Collider[] cols = go.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                Collider c = cols[i];
                if (c == null || c.isTrigger || !c.enabled) continue;
                if (!has) { b = c.bounds; has = true; }
                else b.Encapsulate(c.bounds);
            }
            if (!has)
            {
                Renderer[] rends = go.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rends.Length; i++)
                {
                    if (rends[i] == null) continue;
                    if (!has) { b = rends[i].bounds; has = true; }
                    else b.Encapsulate(rends[i].bounds);
                }
            }

            if (has)
            {
                float measured = 0f;
                for (int cx = -1; cx <= 1; cx += 2)
                {
                    for (int cz = -1; cz <= 1; cz += 2)
                    {
                        float dx = (cx < 0 ? b.min.x : b.max.x) - pivot.x;
                        float dz = (cz < 0 ? b.min.z : b.max.z) - pivot.z;
                        measured = Mathf.Max(measured, Mathf.Sqrt(dx * dx + dz * dz));
                    }
                }
                if (measured > 0.05f) radius = measured;
            }

            RegisterPlacedObstacle(pivot, radius);
            return radius;
        }

        /// <summary>
        /// Picks a point on the island that is clear of reserved points, clear of every registered
        /// corridor / exclusion circle, and keeps a 2m walkable gap from already placed structures.
        /// Up to 24 attempts, biased toward the outer decorative rim. Returns false (skip the prop)
        /// rather than ever placing on a path.
        /// </summary>
        private bool TryPickOffPathPoint(IslandNode node, float minR, float maxR, float minClearance, float objectRadius, System.Random rng, out Vector3 result)
        {
            result = node.center;
            if (maxR < minR) maxR = minR;
            for (int attempt = 0; attempt < 24; attempt++)
            {
                float ang = Range(rng, 0f, 360f) * Mathf.Deg2Rad;
                float t = (float)rng.NextDouble();
                // First 16 attempts prefer the outer rim; last 8 sample the full band.
                if (attempt < 16) t = Mathf.Lerp(0.5f, 1f, t);
                float r = Mathf.Lerp(minR, maxR, t);
                Vector3 candidate = node.center + new Vector3(Mathf.Sin(ang) * r, 0f, Mathf.Cos(ang) * r);

                // Keep the whole footprint on the walkable island surface.
                float footprintOuter = r + objectRadius * 0.6f;
                if (footprintOuter > node.radius - 0.8f && r > minR) continue;

                if (!IsClearOfReserved(node, candidate, minClearance)) continue;
                if (IsBlockedOrOnPath(candidate, objectRadius)) continue;

                result = candidate;
                return true;
            }
            return false;
        }

        /// <summary>Places a decorative crate stack beside a structure only if the stack footprint is off-path and clear.</summary>
        private void TrySpawnCrateStackNear(Vector3 anchor, Quaternion rot, float sideOffset, Transform parent, System.Random rng)
        {
            if (supplyCratePrefab == null) return;
            Vector3[] offsets =
            {
                new Vector3(sideOffset, 0f, -0.5f),
                new Vector3(-sideOffset, 0f, -0.5f),
                new Vector3(sideOffset, 0f, 1.2f),
                new Vector3(-sideOffset, 0f, 1.2f),
                new Vector3(0f, 0f, -sideOffset),
                new Vector3(0.6f, 0f, sideOffset),
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector3 pos = anchor + rot * offsets[i];
                if (IsBlockedOrOnPath(pos, CrateStackFootprintRadius)) continue;
                SpawnDecorativeCrateStack(pos, rot, parent, rng);
                RegisterPlacedObstacle(pos, CrateStackFootprintRadius);
                return;
            }
        }

        /// <summary>Low-profile side guide curbs along the bridge deck edges (visual only, no colliders).</summary>
        private void BuildBridgeGuideCurbs(Transform bridge)
        {
            Material curbMat = matEnergyBridge != null ? matEnergyBridge : (matGoldAccent != null ? matGoldAccent : matOutpostHex);
            float railX = 2.62f; // just outside the widened walk lane, local units (scaled by BridgeWidthScale)
            for (int side = -1; side <= 1; side += 2)
            {
                GameObject curb = GameObject.CreatePrimitive(PrimitiveType.Cube);
                curb.name = side < 0 ? "BridgeGuideCurb_L" : "BridgeGuideCurb_R";
                Collider col = curb.GetComponent<Collider>();
                if (col != null)
                {
                    if (Application.isPlaying) Destroy(col);
                    else DestroyImmediate(col);
                }
                curb.transform.SetParent(bridge, false);
                curb.transform.localPosition = new Vector3(side * railX, 0.07f, 0f);
                curb.transform.localRotation = Quaternion.identity;
                curb.transform.localScale = new Vector3(0.16f, 0.14f, BaseBridgeModelLength * 0.98f);
                Renderer rend = curb.GetComponent<Renderer>();
                if (rend != null && curbMat != null)
                {
                    rend.sharedMaterial = curbMat;
                    rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
        }

        // ------------------------------------------------------------------
        // Post-generation safety sweep
        // ------------------------------------------------------------------

        private static bool IsSweepCandidateName(string n)
        {
            if (string.IsNullOrEmpty(n)) return false;
            string[] prefixes =
            {
                "Spire_", "BossArenaSpire_", "ExtractionVistaSpire", "Archway_", "OutpostEntranceArch",
                "RuinedTemple_", "GarrisonOutpost_", "CommsWatchtower_", "OutpostShelterBuilding",
                "TacticalCoverBarrier", "CrystalCluster_", "CargoCrate_", "FateTerminal",
                "IslandChest_", "StarterSupplyChest", "IslandBuffShrine_", "ExplosiveBarrel_",
                "TempleBuffShrine_", "TempleApexCache_", "GarrisonCache_", "WatchtowerApexCache_",
                "GarrisonResupply_", "OutpostFieldResupply"
            };
            for (int i = 0; i < prefixes.Length; i++)
            {
                if (n.StartsWith(prefixes[i], System.StringComparison.OrdinalIgnoreCase)) return true;
            }
            // Cover barriers are named after their prefab; accept any name containing CoverBarrier.
            return n.IndexOf("CoverBarrier", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsSweepRoot(Transform tr, Transform worldRoot)
        {
            if (!IsSweepCandidateName(tr.name)) return false;
            // Only consider the top-most matching object (skip child meshes that share names).
            Transform p = tr.parent;
            while (p != null && p != worldRoot)
            {
                if (IsSweepCandidateName(p.name)) return false;
                p = p.parent;
            }
            return true;
        }

        private static bool TryGetSolidBounds(GameObject go, out Bounds bounds)
        {
            bounds = new Bounds();
            bool has = false;
            Collider[] cols = go.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                Collider c = cols[i];
                if (c == null || c.isTrigger) continue;
                if (!has) { bounds = c.bounds; has = true; }
                else bounds.Encapsulate(c.bounds);
            }
            if (!has)
            {
                Renderer[] rends = go.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rends.Length; i++)
                {
                    if (rends[i] == null) continue;
                    if (!has) { bounds = rends[i].bounds; has = true; }
                    else bounds.Encapsulate(rends[i].bounds);
                }
            }
            return has;
        }

        /// <summary>
        /// True if the object's XZ bounds come within 'margin' of any registered corridor/circle.
        /// Uses bounds center + bounds extent so off-pivot meshes are handled correctly.
        /// </summary>
        private static bool BoundsIntrudeOnCorridor(Bounds b, float margin)
        {
            Vector3 c = b.center;
                        // Sample the bounds: center plus corners, each tested with a small radius, plus center with full extent.
            if (IsOnClearCorridor(c, Mathf.Max(b.extents.x, b.extents.z) * 0.85f + margin)) return true;
            for (int cx = -1; cx <= 1; cx += 2)
            {
                for (int cz = -1; cz <= 1; cz += 2)
                {
                    Vector3 corner = new Vector3(cx < 0 ? b.min.x : b.max.x, c.y, cz < 0 ? b.min.z : b.max.z);
                    if (IsOnClearCorridor(corner, margin)) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Removes or relocates any solid decorative prop that overlaps a bridge deck, bridge apron,
        /// landing pad, travel lane, or reserved clear circle. Safe to call repeatedly (e.g. after
        /// secondary spawners run). Returns the number of props relocated or removed.
        /// </summary>
        public static int SweepPropsBlockingPaths(GameObject worldRoot)
        {
            if (worldRoot == null || !s_registryReady) return 0;
            int changed = 0;

            Transform[] all = worldRoot.GetComponentsInChildren<Transform>(true);
            List<Transform> candidates = new List<Transform>();
            for (int i = 0; i < all.Length; i++)
            {
                Transform tr = all[i];
                if (tr == null || tr == worldRoot.transform) continue;
                if (IsInsideVistaHierarchy(tr)) continue;
                if (IsSweepRoot(tr, worldRoot.transform)) candidates.Add(tr);
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                Transform tr = candidates[i];
                if (tr == null) continue;
                GameObject go = tr.gameObject;
                if (!TryGetSolidBounds(go, out Bounds b)) continue;

                // Elevated props (e.g. a cache on top of a watchtower deck) do not block walking.
                float groundY = b.min.y;
                if (groundY > tr.position.y + 2.2f) continue;
                if (b.min.y - NearestCorridorHeight(b.center) > 2.2f) continue;

                if (!BoundsIntrudeOnCorridor(b, 0.25f)) continue;

                // Try to relocate radially outward / around the island; otherwise remove.
                Vector3 originalPos = tr.position;
                if (!TryRelocateSweptProp(tr, b))
                {
                    go.SetActive(false);
                    if (Application.isPlaying) Destroy(go);
                    else DestroyImmediate(go);

                    // Drop the removed prop's obstacle entry so it no longer reserves space.
                    // (A relocated prop keeps its entry, which TryRelocateSweptProp already moved.)
                    Vector3 removedPos = originalPos;
                    for (int oi = s_placedObstacles.Count - 1; oi >= 0; oi--)
                    {
                        if (DistXZ(s_placedObstacles[oi].pos, removedPos) < 0.05f) s_placedObstacles.RemoveAt(oi);
                    }
                }
                changed++;
            }

            Physics.SyncTransforms();
            return changed;
        }

        private static float NearestCorridorHeight(Vector3 p)
        {
            float best = float.MaxValue;
            float bestY = p.y;
            for (int i = 0; i < s_clearSegments.Count; i++)
            {
                float d = DistancePointToSegmentXZ(p, s_clearSegments[i].a, s_clearSegments[i].b);
                if (d < best)
                {
                    best = d;
                    bestY = (s_clearSegments[i].a.y + s_clearSegments[i].b.y) * 0.5f;
                }
            }
            for (int i = 0; i < s_clearCircles.Count; i++)
            {
                float d = DistXZ(p, s_clearCircles[i].center);
                if (d < best)
                {
                    best = d;
                    bestY = s_clearCircles[i].center.y;
                }
            }
            return bestY;
        }

        private static bool IsInsideVistaHierarchy(Transform tr)
        {
            Transform cur = tr;
            while (cur != null)
            {
                if (cur.name.IndexOf("Vista", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    cur.name.IndexOf("CosmicVista", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
                cur = cur.parent;
            }
            return false;
        }

        private static bool TryRelocateSweptProp(Transform tr, Bounds b)
        {
            // Find the owning island root (child of GeneratedWorld/Islands) to know the island center.
            Transform island = tr.parent;
            Transform islandsContainer = null;
            while (island != null)
            {
                if (island.parent != null && island.parent.name == "Islands") { islandsContainer = island.parent; break; }
                island = island.parent;
            }
            if (island == null || islandsContainer == null) return false;

            Transform mesh = island.Find("IslandMesh");
            float islandRadius = mesh != null ? mesh.localScale.x * BaseIslandModelRadiusStatic : 18f;
            Vector3 center = mesh != null ? mesh.position : island.position;

            Vector3 pivot = tr.position;
            float ext = Mathf.Max(b.extents.x, b.extents.z);
            Vector3 offset = b.center - pivot; // bounds center relative to pivot
            offset.y = 0f;

            Vector3 fromCenter = pivot - center;
            fromCenter.y = 0f;
            float baseAng = fromCenter.sqrMagnitude > 0.01f ? Mathf.Atan2(fromCenter.x, fromCenter.z) : 0f;
            float baseR = fromCenter.magnitude;

            float[] angleOffsets = { 0f, 20f, -20f, 40f, -40f, 60f, -60f, 85f, -85f, 110f, -110f, 140f, -140f };
            float[] radii = { Mathf.Max(baseR, islandRadius - ext - 1.2f), islandRadius * 0.72f, islandRadius * 0.6f };

            for (int ri = 0; ri < radii.Length; ri++)
            {
                float r = Mathf.Clamp(radii[ri], 2f, Mathf.Max(2f, islandRadius - ext * 0.6f - 0.8f));
                for (int ai = 0; ai < angleOffsets.Length; ai++)
                {
                    float ang = baseAng + angleOffsets[ai] * Mathf.Deg2Rad;
                    Vector3 cand = center + new Vector3(Mathf.Sin(ang) * r, 0f, Mathf.Cos(ang) * r);
                    cand.y = pivot.y;
                    Vector3 candBoundsCenter = cand + offset;
                    Bounds moved = b;
                    moved.center = new Vector3(candBoundsCenter.x, b.center.y, candBoundsCenter.z);
                    if (BoundsIntrudeOnCorridor(moved, 0.25f)) continue;
                    if (OverlapsPlacedObstacle(cand, ext, pivot)) continue;
                    // Move the prop's own obstacle entry to its new location.
                    for (int oi = 0; oi < s_placedObstacles.Count; oi++)
                    {
                        if (DistXZ(s_placedObstacles[oi].pos, pivot) < 0.05f)
                        {
                            PlacedObstacle movedEntry = s_placedObstacles[oi];
                            movedEntry.pos = cand;
                            movedEntry.baseY = cand.y;
                            s_placedObstacles[oi] = movedEntry;
                        }
                    }
                    tr.position = cand;
                    return true;
                }
            }
            return false;
        }

        private const float BaseIslandModelRadiusStatic = 20.5f;
    
        /// <summary>
        /// For secondary spawners: if the requested ground position is on a bridge/path/reserved circle,
        /// move it to the nearest off-path spot (spiral search up to ~9m). Returns false if no clean spot
        /// exists, in which case the caller should skip spawning rather than block a path.
        /// </summary>
        public static bool TryResolveOffPathSpawn(ref Vector3 position, float objectRadius)
        {
            if (!s_registryReady) return true;
            if (!IsOnClearCorridor(position, objectRadius)) return true;

            float[] radii = { 2.5f, 4.0f, 5.5f, 7.0f, 9.0f };
            for (int ri = 0; ri < radii.Length; ri++)
            {
                for (int k = 0; k < 16; k++)
                {
                    float ang = (k / 16f) * Mathf.PI * 2f + ri * 0.2f;
                    Vector3 cand = position + new Vector3(Mathf.Cos(ang) * radii[ri], 0f, Mathf.Sin(ang) * radii[ri]);
                    if (IsOnClearCorridor(cand, objectRadius)) continue;
                    if (OverlapsPlacedObstacle(cand, objectRadius)) continue;
                    if (!HasWalkableGroundNear(cand, position.y)) continue;
                    position = cand;
                    RegisterPlacedObstacle(cand, objectRadius);
                    return true;
                }
            }
            return false;
        }

        private static bool HasWalkableGroundNear(Vector3 cand, float expectedY)
        {
            if (CollisionUtility.TrySampleGroundY(cand, null, out float groundY))
            {
                return Mathf.Abs(groundY - expectedY) < 1.5f;
            }
            return false;
        }
}
}
