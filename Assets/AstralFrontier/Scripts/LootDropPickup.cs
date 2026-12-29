using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    /// <summary>
    /// Physical world loot drop with Destiny/Division-style rarity light pillar,
    /// parabolic pop arc, minimal proximity preview card, and [E] to pick up.
    /// </summary>
    public class LootDropPickup : MonoBehaviour
    {
        public const float PreviewRange = 4.5f;

        public static LootDropPickup CurrentHighlighted { get; private set; }
        public static bool HasHighlightedLoot => CurrentHighlighted != null || HarvestedPartPickup.CurrentHighlighted != null;

        private static readonly List<LootDropPickup> ActiveDrops = new List<LootDropPickup>();
        private static int _lastSelectionFrame = -1;
        private static int _lastPickupFrame = -1;

        public InventoryItem item;

        private Vector3 _launchVel;
        private float _groundY;
        private bool _landed;
        private float _bobStartTime;
        private Transform _visualRoot;
        private Transform _outerRing;
        private PlayerController _player;

        // Shared minimal preview card GUI resources
        private static bool _guiReady;
        private static Texture2D _texCardBg;
        private static Texture2D _texWhite;
        private static Texture2D _texPillBg;
        private static GUIStyle _titleStyle;
        private static GUIStyle _statStyle;
        private static GUIStyle _pillStyle;

        public static LootDropPickup SpawnDrop(Vector3 origin, InventoryItem item, bool gentleDrop = false)
        {
            if (item == null) return null;

            GameObject root = new GameObject($"LootDrop_{item.itemName}");
            root.transform.position = origin;

            LootDropPickup pickup = root.AddComponent<LootDropPickup>();
            pickup.item = item;
            pickup.InitializeVisualsAndArc(origin, gentleDrop);
            return pickup;
        }

        private void OnEnable()
        {
            if (!ActiveDrops.Contains(this)) ActiveDrops.Add(this);
        }

        private void OnDisable()
        {
            ActiveDrops.Remove(this);
            if (CurrentHighlighted == this) CurrentHighlighted = null;
        }

        private void OnDestroy()
        {
            ActiveDrops.Remove(this);
            if (CurrentHighlighted == this) CurrentHighlighted = null;
        }

        private void InitializeVisualsAndArc(Vector3 origin, bool gentleDrop)
        {
            Color col = item.GetRarityColor();
            Shader litShader = Shader.Find("AstralFrontier/AstralCelShader")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard");

            // 1. Stylized spinning crystal/orb visual root
            GameObject vis = new GameObject("CrystalVisual");
            vis.transform.SetParent(transform, false);
            _visualRoot = vis.transform;

            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Cube);
            core.name = "CrystalCore";
            Destroy(core.GetComponent<Collider>());
            core.transform.SetParent(_visualRoot, false);
            core.transform.localScale = new Vector3(0.32f, 0.46f, 0.32f);
            core.transform.localRotation = Quaternion.Euler(45f, 35f, 45f);
            ApplyEmissiveMaterial(core.GetComponent<Renderer>(), litShader, col, 2.2f);

            // Outer glowing ring
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "HaloRing";
            Destroy(ring.GetComponent<Collider>());
            ring.transform.SetParent(_visualRoot, false);
            ring.transform.localScale = new Vector3(0.68f, 0.025f, 0.68f);
            ring.transform.localRotation = Quaternion.Euler(24f, 0f, 18f);
            ApplyEmissiveMaterial(ring.GetComponent<Renderer>(), litShader, col * 1.15f, 1.8f);
            _outerRing = ring.transform;

            // 2. Vertical Rarity Light Pillar / Beam
            float beamHeight = item.rarity >= LootRarity.Exotic ? 5.2f : (item.rarity == LootRarity.Rare ? 4.0f : 3.0f);
            GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beam.name = "RarityBeam";
            Destroy(beam.GetComponent<Collider>());
            beam.transform.SetParent(transform, false);
            beam.transform.localPosition = new Vector3(0f, beamHeight * 0.5f, 0f);
            beam.transform.localScale = new Vector3(0.11f, beamHeight * 0.5f, 0.11f);
            ApplyBeamMaterial(beam.GetComponent<Renderer>(), col);

            // 3. Subtle rarity point light
            Light pt = rootLight(gameObject, col, item.rarity >= LootRarity.Exotic ? 2.6f : 1.7f);
            pt.range = 4.8f;

            // 4. Parabolic pop arc
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float horizSpeed = gentleDrop ? Random.Range(0.8f, 1.5f) : Random.Range(1.8f, 3.6f);
            float upSpeed = gentleDrop ? 3.2f : Random.Range(4.8f, 6.8f);
            _launchVel = new Vector3(Mathf.Cos(angle) * horizSpeed, upSpeed, Mathf.Sin(angle) * horizSpeed);

            _groundY = SampleGroundY(origin);
            _landed = false;
        }

        private static Light rootLight(GameObject go, Color col, float intensity)
        {
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.intensity = intensity;
            return l;
        }

        private static void ApplyEmissiveMaterial(Renderer r, Shader sh, Color col, float emissionIntensity)
        {
            if (r == null || sh == null) return;
            Material m = new Material(sh);
            m.color = col;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", col * emissionIntensity);
            r.material = m;
        }

        private static void ApplyBeamMaterial(Renderer r, Color col)
        {
            if (r == null) return;
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Particles/Standard Unlit")
                ?? Shader.Find("Unlit/Color")
                ?? Shader.Find("Standard");
            Material m = new Material(unlit);
            Color beamCol = new Color(col.r, col.g, col.b, 0.38f);
            m.color = beamCol;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", beamCol);
            // Configure transparent rendering when supported
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_SrcBlend")) m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            if (m.HasProperty("_ZWrite")) m.SetInt("_ZWrite", 0);
            m.renderQueue = 3000;
            r.material = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private float SampleGroundY(Vector3 pos)
        {
            if (Physics.Raycast(pos + Vector3.up * 3.0f, Vector3.down, out RaycastHit hit, 25f))
            {
                return hit.point.y + 0.55f;
            }
            return Mathf.Max(0.55f, pos.y);
        }

        private PlayerController FindPlayer()
        {
#if UNITY_2023_1_OR_NEWER
            return FindFirstObjectByType<PlayerController>();
#else
            return FindObjectOfType<PlayerController>();
#endif
        }

        private void Update()
        {
            if (_player == null) _player = FindPlayer();

            // Parabolic pop arc until landing
            if (!_landed)
            {
                _launchVel.y -= 16f * Time.deltaTime;
                transform.position += _launchVel * Time.deltaTime;
                _groundY = SampleGroundY(transform.position);

                if (transform.position.y <= _groundY && _launchVel.y <= 0f)
                {
                    transform.position = new Vector3(transform.position.x, _groundY, transform.position.z);
                    _landed = true;
                    _bobStartTime = Time.time;
                }
            }
            else
            {
                float bob = Mathf.Sin((Time.time - _bobStartTime) * 3.0f) * 0.16f;
                transform.position = new Vector3(transform.position.x, _groundY + bob, transform.position.z);
            }

            if (_visualRoot != null)
            {
                _visualRoot.Rotate(Vector3.up, 110f * Time.deltaTime, Space.World);
            }
            if (_outerRing != null)
            {
                _outerRing.Rotate(Vector3.forward, 85f * Time.deltaTime, Space.Self);
            }

            // Update single nearest highlighted pickup once per frame
            UpdateNearestHighlight(_player);

            // Handle [E] pickup for the highlighted item
            if (CurrentHighlighted == this
                && _player != null
                && !_player.isDead
                && GameMenuManager.IsGameplayActive
                && !_player.IsAnyOverlayOpen()
                && _lastPickupFrame != Time.frameCount
                && Input.GetKeyDown(KeyCode.E))
            {
                Collect();
            }
        }

        private static void UpdateNearestHighlight(PlayerController player)
        {
            if (_lastSelectionFrame == Time.frameCount) return;
            _lastSelectionFrame = Time.frameCount;

            if (player == null || player.isDead)
            {
                CurrentHighlighted = null;
                return;
            }

            Vector3 pPos = player.transform.position;
            LootDropPickup best = null;
            float bestDist = PreviewRange;

            for (int i = ActiveDrops.Count - 1; i >= 0; i--)
            {
                LootDropPickup d = ActiveDrops[i];
                if (d == null)
                {
                    ActiveDrops.RemoveAt(i);
                    continue;
                }
                float dist = Vector3.Distance(d.transform.position, pPos);
                if (dist <= bestDist)
                {
                    bestDist = dist;
                    best = d;
                }
            }

            CurrentHighlighted = best;
        }

        private void Collect()
        {
            _lastPickupFrame = Time.frameCount;
            InventoryManager inv = InventoryManager.EnsureInstance();
            inv.AddCarriedItem(item);
            PersonaAudioDirector.PlayLootPickup();
            AstralVFX.SpawnImpactSparks(transform.position, Vector3.up, true, item.rarity >= LootRarity.Exotic);

            if (_player != null)
            {
                _player.ShowNotification($"Picked up [{item.GetRarityTag()}] {item.itemName}!");
            }

            if (CurrentHighlighted == this) CurrentHighlighted = null;
            Destroy(gameObject);
        }

        private void OnGUI()
        {
            if (CurrentHighlighted != this) return;
            if (item == null || _player == null || _player.isDead) return;
            if (!GameMenuManager.IsGameplayActive || _player.IsAnyOverlayOpen()) return;

            Camera cam = _player.playerCamera != null ? _player.playerCamera : Camera.main;
            DrawMinimalLootCard(
                cam,
                transform.position + Vector3.up * 1.15f,
                item.GetRarityTag(),
                item.itemName,
                item.shortStat,
                item.GetRarityColor(),
                "[E] Pick Up"
            );
        }

        public static void DrawMinimalLootCard(
            Camera cam,
            Vector3 worldPos,
            string rarityTag,
            string itemName,
            string shortStat,
            Color rarityColor,
            string promptText)
        {
            EnsureCardStyles();

            float cardW = 258f;
            float cardH = 68f;
            float sx;
            float sy;

            if (cam != null)
            {
                Vector3 sp = cam.WorldToScreenPoint(worldPos);
                if (sp.z > 0.1f)
                {
                    sx = sp.x - cardW * 0.5f;
                    sy = (Screen.height - sp.y) - cardH - 10f;
                }
                else
                {
                    sx = (Screen.width - cardW) * 0.5f;
                    sy = Screen.height * 0.64f;
                }
            }
            else
            {
                sx = (Screen.width - cardW) * 0.5f;
                sy = Screen.height * 0.64f;
            }

            // Clamp so it never clips off-screen
            sx = Mathf.Clamp(sx, 14f, Screen.width - cardW - 14f);
            sy = Mathf.Clamp(sy, 14f, Screen.height - cardH - 14f);

            Rect card = new Rect(sx, sy, cardW, cardH);

            // Obsidian glass card with hairline border and small corner ticks
            AstralUITheme.Fill(card, AstralUITheme.WithAlpha(AstralUITheme.Obsidian, 0.55f));
            AstralUITheme.Fill(card, AstralUITheme.Glass);
            AstralUITheme.DrawTex(card, AstralUITheme.TopSheen, Color.white);
            AstralUITheme.DrawBorder(card, AstralUITheme.HairlineWhite, 1f);
            AstralUITheme.DrawCornerBrackets(card, AstralUITheme.WithAlpha(rarityColor, 0.85f), 7f, 1.5f);

            // Rarity accent stripe on the left + thin rarity rule along the top
            AstralUITheme.Fill(new Rect(card.x, card.y, 3f, card.height), rarityColor);
            AstralUITheme.Fill(new Rect(card.x, card.y, card.width, 1f), AstralUITheme.WithAlpha(rarityColor, 0.45f));

            // Top line: rarity tag (tracked) + item name
            string tag = $"[{rarityTag}]";
            AstralUITheme.DrawTracked(new Rect(card.x + 12f, card.y + 6f, 110f, 20f), tag.ToUpperInvariant(), 10, rarityColor, 1.2f, TextAnchor.MiddleLeft, true);
            float tagW = AstralUITheme.MeasureTracked(tag.ToUpperInvariant(), 10, 1.2f, true);
            AstralUITheme.DrawText(new Rect(card.x + 16f + tagW, card.y + 6f, card.width - 24f - tagW, 20f),
                itemName, 13, AstralUITheme.HealthWhite, TextAnchor.MiddleLeft, true);

            // Second line: concise stat/type note
            AstralUITheme.DrawText(new Rect(card.x + 12f, card.y + 26f, card.width - 20f, 16f), shortStat, 11, AstralUITheme.Slate, TextAnchor.MiddleLeft);

            // Bottom-right keybind pill
            float pillW = Mathf.Max(86f, AstralUITheme.PillWidth(promptText, 18f));
            float pillH = 18f;
            Rect pill = new Rect(card.x + card.width - pillW - 8f, card.y + card.height - pillH - 6f, pillW, pillH);
            AstralUITheme.DrawPill(pill, promptText, AstralUITheme.Cyan, false);
        }

        private static void EnsureCardStyles()
        {
            if (_guiReady) return;

            _texCardBg = MakeTex(new Color(0.04f, 0.06f, 0.13f, 0.88f));
            _texWhite = MakeTex(Color.white);
            _texPillBg = MakeTex(new Color(0.10f, 0.68f, 0.86f, 0.94f));

            _titleStyle = new GUIStyle(GUI.skin.label);
            _titleStyle.fontSize = 13;
            _titleStyle.fontStyle = FontStyle.Bold;
            _titleStyle.normal.textColor = Color.white;
            _titleStyle.clipping = TextClipping.Clip;

            _statStyle = new GUIStyle(GUI.skin.label);
            _statStyle.fontSize = 11;
            _statStyle.normal.textColor = new Color(0.78f, 0.86f, 0.95f);
            _statStyle.clipping = TextClipping.Clip;

            _pillStyle = new GUIStyle(GUI.skin.label);
            _pillStyle.fontSize = 11;
            _pillStyle.fontStyle = FontStyle.Bold;
            _pillStyle.alignment = TextAnchor.MiddleCenter;
            _pillStyle.normal.textColor = new Color(0.02f, 0.06f, 0.10f);

            _guiReady = true;
        }

        private static Texture2D MakeTex(Color col)
        {
            Texture2D tex = new Texture2D(1, 1);
            tex.SetPixel(0, 0, col);
            tex.Apply();
            return tex;
        }
    }
}
