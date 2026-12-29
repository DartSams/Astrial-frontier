using System;
using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    public enum PauseHubTab
    {
        Character = 0,
        Inventory = 1,
        Skills = 2,
        Settings = 3,
        Controls = 4
    }

    /// <summary>
    /// Destiny 2-inspired Character & Pause Hub for Astral Frontier.
    /// Features a burnt-orange striated top banner bar with [A]/[D] tab switching,
    /// a live 3D RenderTexture Exo-Hunter preview rig isolated at (0, -500, 0),
    /// rotated 45-degree Subclass diamond crest, 4 clickable Weapon tiles,
    /// dynamic POWER & Rank badge with 6 live stat rows, 5 Gear/Relic tiles,
    /// and crisp Destiny-style interactive hover cards.
    /// </summary>
    public class DestinyPauseCharacterUI : MonoBehaviour
    {
        private struct HoverCardData
        {
            public bool active;
            public Rect anchorRect;
            public string title;
            public string subtitle;
            public Color headerColor;
            public Color accentColor;
            public string body;
            public string noteText;
            public Color noteColor;
            public string footerHint;
            public string[] statLabels;
            public float[] statValues01;
            public string[] statValueTexts;
        }

        private struct DisciplineInfo
        {
            public string name;
            public string tag;
            public string keyHint;
            public string description;
            public Color primary;
            public Color secondary;
        }

        private static readonly string[] TabNames =
        {
            "CHARACTER",
            "INVENTORY",
            "SKILLS",
            "SETTINGS",
            "CONTROLS"
        };

        private static readonly string[] RankTitles =
        {
            "INITIATE",
            "EXPLORER",
            "SCOUT",
            "STRIDER",
            "VANGUARD",
            "WARDEN",
            "PARAGON",
            "JUSTICIAR",
            "VANQUISHER",
            "ASTRAL LEGEND"
        };

        private static readonly DisciplineInfo[] Disciplines =
        {
            new DisciplineInfo
            {
                name = "SOLAR  //  DAWNBREAKER",
                tag = "SOLAR",
                keyHint = "[Q] Solar Grenade",
                description = "Channel molten starlight into a 5.5m Solar Grenade that scorches clusters and melts armor plating.",
                primary = new Color(0.95f, 0.44f, 0.12f),
                secondary = new Color(0.98f, 0.78f, 0.22f)
            },
            new DisciplineInfo
            {
                name = "VOID  //  ABYSSWALKER",
                tag = "VOID",
                keyHint = "[F] Void Nova Bomb  ·  [C] Stealth Blink",
                description = "Condense a singularity in your palm and hurl an explosive Void Nova while slipping through shadow.",
                primary = new Color(0.55f, 0.22f, 0.92f),
                secondary = new Color(0.80f, 0.52f, 1.00f)
            },
            new DisciplineInfo
            {
                name = "ARC  //  TEMPEST",
                tag = "ARC",
                keyHint = "[E] Overclock Surge",
                description = "Overcharge weapon capacitors for instant reload, blistering fire rate, and crackling kinetic velocity.",
                primary = new Color(0.16f, 0.72f, 0.96f),
                secondary = new Color(0.58f, 0.94f, 1.00f)
            }
        };

        // Palette tuned to Destiny 2 Character screen + Elden Ring antique bronze
        private static readonly Color BannerOrangeLeft = new Color(0.76f, 0.34f, 0.12f, 1f);
        private static readonly Color BannerOrangeMid = new Color(0.68f, 0.29f, 0.10f, 1f);
        private static readonly Color BannerBronzeRight = new Color(0.48f, 0.24f, 0.11f, 1f);
        private static readonly Color PowerGold = new Color(0.93f, 0.84f, 0.35f, 1f);
        private static readonly Color ExoticGold = new Color(0.83f, 0.68f, 0.24f, 1f);
        private static readonly Color ExoticHeader = new Color(0.68f, 0.52f, 0.16f, 1f);
        private static readonly Color LegendaryPurple = new Color(0.52f, 0.30f, 0.72f, 1f);
        private static readonly Color LegendaryHeader = new Color(0.35f, 0.18f, 0.48f, 1f);
        private static readonly Color AstralTeal = new Color(0.18f, 0.84f, 0.94f, 1f);
        private static readonly Color CardBg = new Color(0.063f, 0.071f, 0.086f, 0.95f);

        public PauseHubTab ActiveTab { get; private set; } = PauseHubTab.Character;

        private GameMenuManager _menu;
        private PlayerController _player;
        private ExoticWeaponController _weaponCtrl;
        private SkillTreeManager _skillTree;
        private HunterAnimator _hunterAnim;

        private int _activeDisciplineIndex;
        private string _lastHoverId = string.Empty;
        private Vector2 _invScroll;

        // 3D Preview Rig (isolated far below world so gameplay is untouched)
        private static readonly Vector3 PreviewRigOrigin = new Vector3(0f, -500f, 0f);
        private GameObject _previewRigRoot;
        private GameObject _previewModelPivot;
        private GameObject _previewClonedBody;
        private Transform _previewWeaponMount;
        private GameObject _previewWeaponInstance;
        private WeaponType _previewEquippedWeapon = (WeaponType)(-1);
        private Camera _previewCam;
        private RenderTexture _previewRT;
        private float _previewYaw = 188f;
        private float _previewBreathTime;
        private bool _draggingPreview;
        private float _lastDragMouseX;

        // Cached procedural UI textures
        private Texture2D _bannerTex;
        private Texture2D _backdropTex;
        private Texture2D _emblemTex;
        private Texture2D _rankRingTex;
        private Texture2D _diamondSolarTex;
        private Texture2D _diamondVoidTex;
        private Texture2D _diamondArcTex;
        private Texture2D _floorShadowTex;
        private Texture2D[] _weaponIconTex;
        private Texture2D[] _gearIconTex;
        private Texture2D[] _statIconTex;

        public void Initialize(GameMenuManager menu, PlayerController player, SkillTreeManager skillTree)
        {
            _menu = menu;
            _player = player;
            _skillTree = skillTree;
            RefreshReferences();
        }

        public void OnPauseOpened()
        {
            ActiveTab = PauseHubTab.Character;
            _draggingPreview = false;
            _lastHoverId = string.Empty;
            RefreshReferences();
            EnsurePreviewRig();
            SyncPreviewWeapon();
            SetPreviewRigActive(true);
        }

        public void OnPauseClosed()
        {
            _draggingPreview = false;
            _lastHoverId = string.Empty;
            SetPreviewRigActive(false);
        }

        private void RefreshReferences()
        {
            if (_player == null)
            {
#if UNITY_2023_1_OR_NEWER
                _player = FindFirstObjectByType<PlayerController>();
#else
                _player = FindObjectOfType<PlayerController>();
#endif
            }
            if (_player != null)
            {
                if (_weaponCtrl == null) _weaponCtrl = _player.GetComponent<ExoticWeaponController>();
                if (_skillTree == null) _skillTree = _player.GetComponent<SkillTreeManager>();
                if (_hunterAnim == null) _hunterAnim = _player.GetComponent<HunterAnimator>();
            }
        }

        private void Update()
        {
            if (_menu == null || !_menu.IsPaused)
            {
                if (_previewRigRoot != null && _previewRigRoot.activeSelf)
                {
                    SetPreviewRigActive(false);
                }
                return;
            }

            // Tab switching with [A] / [D] or Left/Right arrow keys
            if (Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow))
            {
                int prev = ((int)ActiveTab - 1 + TabNames.Length) % TabNames.Length;
                SetTab((PauseHubTab)prev);
            }
            else if (Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow))
            {
                int next = ((int)ActiveTab + 1) % TabNames.Length;
                SetTab((PauseHubTab)next);
            }

            // Keep 3D preview alive only while on CHARACTER tab
            bool showPreview = ActiveTab == PauseHubTab.Character;
            if (showPreview)
            {
                EnsurePreviewRig();
                SetPreviewRigActive(true);
                SyncPreviewWeapon();
                UpdatePreviewAnimationAndRender();
            }
            else
            {
                SetPreviewRigActive(false);
            }
        }

        private void OnDestroy()
        {
            if (_previewCam != null) _previewCam.targetTexture = null;
            if (_previewRT != null)
            {
                _previewRT.Release();
                Destroy(_previewRT);
                _previewRT = null;
            }
            if (_previewRigRoot != null)
            {
                Destroy(_previewRigRoot);
                _previewRigRoot = null;
            }
            DestroyTex(ref _bannerTex);
            DestroyTex(ref _backdropTex);
            DestroyTex(ref _emblemTex);
            DestroyTex(ref _rankRingTex);
            DestroyTex(ref _diamondSolarTex);
            DestroyTex(ref _diamondVoidTex);
            DestroyTex(ref _diamondArcTex);
            DestroyTex(ref _floorShadowTex);
            DestroyTexArray(ref _weaponIconTex);
            DestroyTexArray(ref _gearIconTex);
            DestroyTexArray(ref _statIconTex);
        }

        private static void DestroyTex(ref Texture2D tex)
        {
            if (tex != null)
            {
                Destroy(tex);
                tex = null;
            }
        }

        private static void DestroyTexArray(ref Texture2D[] arr)
        {
            if (arr == null) return;
            for (int i = 0; i < arr.Length; i++)
            {
                if (arr[i] != null) Destroy(arr[i]);
            }
            arr = null;
        }

        private void SetTab(PauseHubTab tab)
        {
            if (ActiveTab == tab) return;
            ActiveTab = tab;
            _draggingPreview = false;
            PersonaAudioDirector.PlayUITabSwitch();
        }

        // ------------------------------------------------------------------
        // Main Draw Entrypoint (called inside AstralUITheme.BeginScaledGUI)
        // ------------------------------------------------------------------
        public void DrawPauseHub(float vw, float vh)
        {
            EnsureTextures();

            // 1. Dark atmospheric charcoal/slate radial spotlight backdrop
            AstralUITheme.DrawTex(new Rect(0f, 0f, vw, vh), _backdropTex, Color.white);

            // Track hover card across the current frame
            HoverCardData hoverCard = default(HoverCardData);
            string currentHoverId = string.Empty;

            // 2. Active Tab Body
            switch (ActiveTab)
            {
                case PauseHubTab.Character:
                    DrawCharacterTab(vw, vh, ref hoverCard, ref currentHoverId);
                    break;
                case PauseHubTab.Inventory:
                    DrawInventoryTab(vw, vh);
                    break;
                case PauseHubTab.Skills:
                    DrawSkillsTab(vw, vh);
                    break;
                case PauseHubTab.Settings:
                    DrawSettingsTab(vw, vh);
                    break;
                case PauseHubTab.Controls:
                    DrawControlsTab(vw, vh);
                    break;
            }

            // 3. Top Horizontal Burnt-Orange Banner Bar
            DrawTopBanner(vw);

            // 4. Minimal Destiny Bottom Footer Bar
            DrawBottomFooter(vw, vh);

            // 5. Hover SFX on target change
            if (!string.IsNullOrEmpty(currentHoverId) && currentHoverId != _lastHoverId)
            {
                PersonaAudioDirector.PlayUIHover();
            }
            _lastHoverId = currentHoverId;

            // 6. Destiny-Style Hover Tooltip Card (drawn LAST so it floats above everything)
            if (hoverCard.active)
            {
                DrawHoverCard(vw, vh, hoverCard);
            }
        }

        // ------------------------------------------------------------------
        // 1. Top Horizontal Banner Bar
        // ------------------------------------------------------------------
        private void DrawTopBanner(float vw)
        {
            const float bannerH = 74f;
            Rect bannerRect = new Rect(0f, 0f, vw, bannerH);

            // Textured warm burnt-orange / antique-amber header strip
            AstralUITheme.DrawTex(bannerRect, _bannerTex, Color.white);
            // Subtle top highlight & bottom dark seam
            AstralUITheme.Fill(new Rect(0f, 0f, vw, 1f), new Color(1f, 0.85f, 0.62f, 0.25f));
            AstralUITheme.Fill(new Rect(0f, bannerH - 1f, vw, 2f), new Color(0.05f, 0.06f, 0.08f, 0.90f));

            // Thin cyan XP progress line beneath emblem (matching Destiny 2 screenshot)
            float xpFrac = ComputeRankProgress01();
            float xpBarX = 116f;
            float xpBarW = 240f;
            AstralUITheme.Fill(new Rect(xpBarX, bannerH + 2f, xpBarW, 5f), new Color(0.08f, 0.10f, 0.14f, 0.85f));
            AstralUITheme.Fill(new Rect(xpBarX, bannerH + 2f, xpBarW * xpFrac, 5f), new Color(0.24f, 0.88f, 0.92f, 0.95f));

            // Left: Circular Hunter Emblem
            Rect emblemR = new Rect(34f, 9f, 56f, 56f);
            AstralUITheme.DrawTex(emblemR, _emblemTex, Color.white);

            // Callsign + subtitle
            int power = ComputePowerLevel();
            int rank = ComputeGuardianRank();
            int shards = ComputeShardsCount();

            AstralUITheme.DrawText(new Rect(106f, 10f, 290f, 28f), "ASTRAL VANGUARD", 22, Color.white, TextAnchor.MiddleLeft, true);
            AstralUITheme.DrawTracked(new Rect(330f, 16f, 110f, 18f), "EXO-HUNTER", 10, new Color(1f, 0.92f, 0.78f, 0.82f), 1.8f, TextAnchor.MiddleLeft, true);

            string sub = $"// EXPEDITION RANK {rank}  ·  ✦ {power}  ·  ◆ {shards:N0}";
            AstralUITheme.DrawTracked(new Rect(106f, 42f, 420f, 20f), sub, 11, new Color(1f, 0.95f, 0.88f, 0.85f), 1.4f, TextAnchor.MiddleLeft, true);

            // Center-Right Navigation Tabs flanked by [A] and [D]
            float tabW = 118f;
            float tabGap = 6f;
            float totalTabsW = TabNames.Length * tabW + (TabNames.Length - 1) * tabGap;
            float keycapW = 24f;
            float navTotalW = keycapW + 12f + totalTabsW + 12f + keycapW;
            float navStartX = Mathf.Max(540f, vw * 0.50f - 40f);
            if (navStartX + navTotalW > vw - 30f)
            {
                navStartX = vw - 30f - navTotalW;
            }

            // [A] keycap
            DrawBannerKeycap(new Rect(navStartX, 25f, keycapW, 24f), "A");

            float tx = navStartX + keycapW + 12f;
            for (int i = 0; i < TabNames.Length; i++)
            {
                Rect tr = new Rect(tx, 10f, tabW, bannerH - 10f);
                bool active = (int)ActiveTab == i;
                bool hover = AstralUITheme.IsHover(tr);

                if (hover && !active)
                {
                    AstralUITheme.Fill(new Rect(tr.x, tr.y + 8f, tr.width, tr.height - 14f), new Color(1f, 1f, 1f, 0.10f));
                }

                Color textCol = active
                    ? Color.white
                    : (hover ? new Color(1f, 0.98f, 0.94f, 0.96f) : new Color(1f, 0.94f, 0.88f, 0.72f));

                AstralUITheme.DrawTracked(new Rect(tr.x, tr.y + 10f, tr.width, 36f), TabNames[i], 13, textCol, 2.0f, TextAnchor.MiddleCenter, true);

                // Crisp white active underline at bottom of banner
                if (active)
                {
                    AstralUITheme.Fill(new Rect(tr.x + 8f, bannerH - 4f, tr.width - 16f, 4f), Color.white);
                }

                if (AstralUITheme.InvisibleButton(tr))
                {
                    SetTab((PauseHubTab)i);
                }

                tx += tabW + tabGap;
            }

            // [D] keycap
            DrawBannerKeycap(new Rect(tx + 6f, 25f, keycapW, 24f), "D");
        }

        private void DrawBannerKeycap(Rect r, string key)
        {
            AstralUITheme.Fill(r, new Color(0.10f, 0.08f, 0.07f, 0.42f));
            AstralUITheme.DrawBorder(r, new Color(1f, 0.95f, 0.88f, 0.72f), 1.2f);
            AstralUITheme.DrawText(r, key, 11, Color.white, TextAnchor.MiddleCenter, true);
        }

        // ------------------------------------------------------------------
        // 2. CHARACTER TAB (Exact Destiny 2 Layout)
        // ------------------------------------------------------------------
        private void DrawCharacterTab(float vw, float vh, ref HoverCardData hoverCard, ref string hoverId)
        {
            float cx = vw * 0.50f;
            float contentTop = 86f;
            float contentBottom = vh - 54f;
            float contentH = contentBottom - contentTop;

            // --- Center: Live 3D Exo-Hunter Character Preview ---
            Rect previewRect = new Rect(cx - 280f, contentTop + 4f, 560f, contentH - 8f);
            // Grounding studio floor shadow beneath feet
            Rect floorR = new Rect(cx - 170f, contentBottom - 84f, 340f, 64f);
            AstralUITheme.DrawTex(floorR, _floorShadowTex, new Color(0f, 0f, 0f, 0.55f));

            if (_previewRT != null)
            {
                GUI.DrawTexture(previewRect, _previewRT, ScaleMode.ScaleToFit, true);
            }
            HandlePreviewDrag(previewRect);

            if (AstralUITheme.IsHover(new Rect(cx - 150f, contentTop + 60f, 300f, contentH - 100f)) || _draggingPreview)
            {
                AstralUITheme.DrawTracked(new Rect(cx - 120f, contentBottom - 26f, 240f, 18f),
                    _draggingPreview ? "ROTATING EXO-HUNTER" : "DRAG TO ROTATE",
                    10, new Color(0.75f, 0.80f, 0.88f, 0.65f), 2.2f, TextAnchor.MiddleCenter, true);
            }

            // --- Left Column: Subclass 45-deg Diamond + 4 Weapon Tiles ---
            float leftColX = cx - 372f;
            DrawSubclassDiamond(leftColX, contentTop + 34f, ref hoverCard, ref hoverId);
            DrawWeaponColumn(leftColX, contentTop + 186f, ref hoverCard, ref hoverId);

            // --- Right Column: POWER + Rank Circle + 6 Stat Rows ---
            float statsColX = cx + 196f;
            DrawPowerAndStatsColumn(statsColX, contentTop + 56f, ref hoverCard, ref hoverId);

            // --- Far-Right Column: 5 Gear / Relic Tiles ---
            float gearColX = cx + 320f;
            DrawGearColumn(gearColX, contentTop + 64f, ref hoverCard, ref hoverId);
        }

        private void HandlePreviewDrag(Rect previewRect)
        {
            Event ev = Event.current;
            if (ev == null) return;
            Vector2 mv = AstralUITheme.MouseVirtual;
            // Restrict drag zone to center character strip so left/right tiles still click cleanly
            Rect dragZone = new Rect(previewRect.x + 120f, previewRect.y + 20f, previewRect.width - 240f, previewRect.height - 40f);

            if (ev.type == EventType.MouseDown && ev.button == 0 && dragZone.Contains(mv))
            {
                _draggingPreview = true;
                _lastDragMouseX = mv.x;
                ev.Use();
            }
            else if (ev.type == EventType.MouseDrag && _draggingPreview)
            {
                float dx = mv.x - _lastDragMouseX;
                _lastDragMouseX = mv.x;
                _previewYaw -= dx * 0.65f;
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && ev.button == 0 && _draggingPreview)
            {
                _draggingPreview = false;
                ev.Use();
            }
        }

        private void DrawSubclassDiamond(float colX, float topY, ref HoverCardData hoverCard, ref string hoverId)
        {
            DisciplineInfo disc = Disciplines[_activeDisciplineIndex];
            const float size = 122f;
            Rect diamondRect = new Rect(colX - 18f, topY, size, size);

            Texture2D tex = _activeDisciplineIndex == 0
                ? _diamondSolarTex
                : (_activeDisciplineIndex == 1 ? _diamondVoidTex : _diamondArcTex);

            bool hover = AstralUITheme.IsHover(diamondRect);
            AstralUITheme.DrawTex(diamondRect, tex, hover ? Color.white : new Color(0.95f, 0.95f, 0.95f, 0.96f));

            // Small decorative node indicator to the left (matching Destiny 2 diamond pip)
            Rect pipR = new Rect(colX - 36f, topY + size * 0.5f - 4f, 8f, 8f);
            AstralUITheme.Fill(pipR, new Color(0.85f, 0.88f, 0.92f, 0.35f));

            // Subtle discipline tag underneath
            AstralUITheme.DrawTracked(new Rect(colX - 24f, topY + size - 6f, size + 12f, 16f),
                disc.tag, 9, disc.secondary, 2.4f, TextAnchor.MiddleCenter, true);

            if (hover)
            {
                hoverId = "subclass_diamond";
                float grenCd = _player != null ? _player.grenadeCooldown : 7f;
                float novaCd = _player != null ? _player.novaBaseCooldown : 14f;
                float ocCd = _player != null ? _player.overclockCooldown : 10f;
                float novaDmg = _player != null ? _player.novaBaseDamage * (_skillTree != null ? _skillTree.GetNovaDamageMultiplier() : 1f) : 85f;

                hoverCard = new HoverCardData
                {
                    active = true,
                    anchorRect = diamondRect,
                    title = disc.name,
                    subtitle = "Astral Subclass Discipline",
                    headerColor = Color.Lerp(disc.primary, Color.black, 0.28f),
                    accentColor = disc.secondary,
                    body = disc.description + "\n\n" +
                           $"[Q] Solar Grenade  —  {grenCd:F1}s CD\n" +
                           $"[E] Arc Overclock  —  {ocCd:F1}s CD\n" +
                           $"[F] Void Nova Bomb  —  {novaDmg:F0} AoE ({novaCd:F1}s CD)\n" +
                           $"[C] Stealth Blink  —  Cloak + 2.5x Crit",
                    noteText = $"Active Focus: {disc.keyHint}",
                    noteColor = disc.secondary,
                    footerHint = "[LMB] Cycle Element Focus"
                };
            }

            if (AstralUITheme.InvisibleButton(diamondRect))
            {
                _activeDisciplineIndex = (_activeDisciplineIndex + 1) % Disciplines.Length;
                PersonaAudioDirector.PlayUIConfirm();
            }
        }

        private void DrawWeaponColumn(float colX, float startY, ref HoverCardData hoverCard, ref string hoverId)
        {
            const float tileSize = 86f;
            const float gap = 14f;
            WeaponType equipped = _weaponCtrl != null ? _weaponCtrl.ActiveWeapon : WeaponType.PulseRifle;

            string[] elemTags = { "ASTRAL", "VOID", "SOLAR", "ARC" };
            string[] rarities = { "Exotic Pulse Rifle", "Legendary Hand Cannon", "Legendary Auto Rifle", "Legendary Scatter Shotgun" };
            string[] flavors =
            {
                "Three-round resonant burst engineered to shatter crystalline armor plates at medium-to-long range.",
                "High-impact Void revolver with lethal precision crits that tear through shielded Marksmen.",
                "Sustained Solar full-auto frame built for aggressive suppressive fire and rapid add clear.",
                "Close-quarters 8-pellet Arc blast that staggers charging Brutes in a single trigger pull."
            };
            Color[] borderColors = { ExoticGold, LegendaryPurple, LegendaryPurple, LegendaryPurple };
            Color[] headerColors = { ExoticHeader, LegendaryHeader, LegendaryHeader, LegendaryHeader };
            Color[] elemColors = { AstralTeal, new Color(0.72f, 0.36f, 1.0f), new Color(1.0f, 0.56f, 0.16f), new Color(0.32f, 0.82f, 1.0f) };

            for (int i = 0; i < 4; i++)
            {
                WeaponType wt = (WeaponType)i;
                ExoticWeaponController.WeaponConfig cfg = ExoticWeaponController.GetConfig(wt);
                bool isEquipped = equipped == wt;
                Rect r = new Rect(colX, startY + i * (tileSize + gap), tileSize, tileSize);
                bool hover = AstralUITheme.IsHover(r);

                // Tile background
                Color bg = i == 0
                    ? new Color(0.24f, 0.19f, 0.08f, 0.94f)
                    : new Color(0.15f, 0.12f, 0.21f, 0.92f);
                AstralUITheme.Fill(r, bg);
                AstralUITheme.DrawTex(new Rect(r.x, r.y, r.width, r.height * 0.45f), AstralUITheme.TopSheen, new Color(1f, 1f, 1f, 0.12f));

                // Weapon silhouette icon
                if (_weaponIconTex != null && i < _weaponIconTex.Length && _weaponIconTex[i] != null)
                {
                    AstralUITheme.DrawTex(new Rect(r.x + 8f, r.y + 14f, r.width - 16f, r.height - 28f), _weaponIconTex[i], Color.white);
                }

                // Top-left slot keycap [1]-[4]
                Rect keyR = new Rect(r.x + 4f, r.y + 4f, 18f, 16f);
                AstralUITheme.Fill(keyR, new Color(0.05f, 0.06f, 0.08f, 0.78f));
                AstralUITheme.DrawText(keyR, (i + 1).ToString(), 10, isEquipped ? Color.white : AstralUITheme.Slate, TextAnchor.MiddleCenter, true);

                // Bottom-right element pip
                Rect elemPip = new Rect(r.xMax - 18f, r.yMax - 18f, 14f, 14f);
                AstralUITheme.Fill(elemPip, new Color(0.06f, 0.07f, 0.09f, 0.85f));
                AstralUITheme.Fill(new Rect(elemPip.x + 3f, elemPip.y + 3f, 8f, 8f), elemColors[i]);

                // Bottom-left short ammo/equipped indicator
                if (isEquipped)
                {
                    AstralUITheme.Fill(new Rect(r.x + 3f, r.yMax - 5f, r.width - 24f, 2.5f), elemColors[i]);
                }

                // Rarity border + active/hover highlight
                Color bCol = isEquipped ? Color.Lerp(borderColors[i], Color.white, 0.35f) : borderColors[i];
                AstralUITheme.DrawBorder(r, hover ? Color.white : bCol, isEquipped || hover ? 2.2f : 1.6f);
                if (isEquipped)
                {
                    AstralUITheme.DrawCornerBrackets(new Rect(r.x - 3f, r.y - 3f, r.width + 6f, r.height + 6f), Color.white, 8f, 1.5f);
                }

                // Subtle Destiny-style small side pips beside first 3 weapons
                if (i < 3)
                {
                    Rect sidePip = new Rect(r.xMax + 14f, r.y + 6f, 22f, 22f);
                    AstralUITheme.Fill(sidePip, new Color(0.16f, 0.18f, 0.22f, 0.72f));
                    AstralUITheme.DrawBorder(sidePip, new Color(1f, 1f, 1f, 0.18f), 1f);
                    AstralUITheme.Fill(new Rect(sidePip.x + 6f, sidePip.y + 6f, 10f, 10f), AstralUITheme.WithAlpha(elemColors[i], isEquipped ? 0.95f : 0.45f));
                }

                if (hover)
                {
                    hoverId = "weapon_" + i;
                    float dmgMult = (_skillTree != null ? _skillTree.GetWeaponDamageMultiplier() : 1f)
                                  * (InventoryManager.Instance != null ? InventoryManager.Instance.GetWeaponDamageMultiplier() : 1f);
                    float effDmg = cfg.baseDamage * dmgMult * Mathf.Max(1, cfg.pellets);
                    float impact01 = Mathf.Clamp01(effDmg / 150f);
                    float range01 = Mathf.Clamp01(cfg.maxRange / 100f);
                    float rpm01 = Mathf.Clamp01((1f / Mathf.Max(0.08f, cfg.fireInterval)) / 11f);
                    float reload01 = Mathf.Clamp01(1f - (cfg.reloadDuration - 1.0f) / 1.4f);

                    hoverCard = new HoverCardData
                    {
                        active = true,
                        anchorRect = r,
                        title = cfg.displayName,
                        subtitle = $"{rarities[i]}  ·  {elemTags[i]}",
                        headerColor = headerColors[i],
                        accentColor = elemColors[i],
                        body = flavors[i],
                        statLabels = new[] { "DAMAGE", "RANGE", "FIRE RATE", "RELOAD" },
                        statValues01 = new[] { impact01, range01, rpm01, reload01 },
                        statValueTexts = new[]
                        {
                            cfg.pellets > 1 ? $"{cfg.baseDamage * dmgMult:F0}x{cfg.pellets}" : $"{effDmg:F0}",
                            $"{cfg.maxRange:F0}m",
                            cfg.burstCount > 1 ? $"{cfg.burstCount}-Burst" : (cfg.fullAuto ? "Auto" : "Semi"),
                            $"{cfg.reloadDuration:F2}s"
                        },
                        noteText = $"Magazine: {cfg.maxMagazine}  ·  Precision Crit: {cfg.critMultiplier:F2}x",
                        noteColor = PowerGold,
                        footerHint = isEquipped ? "CURRENTLY EQUIPPED" : "[LMB] Equip Weapon"
                    };
                }

                if (AstralUITheme.InvisibleButton(r))
                {
                    if (_weaponCtrl != null)
                    {
                        _weaponCtrl.SwitchWeapon(wt);
                        SyncPreviewWeapon();
                        PersonaAudioDirector.PlayUIConfirm();
                    }
                }
            }
        }

        private void DrawPowerAndStatsColumn(float colX, float topY, ref HoverCardData hoverCard, ref string hoverId)
        {
            const float colW = 104f;
            int power = ComputePowerLevel();
            int rank = ComputeGuardianRank();
            string rankTitle = RankTitles[Mathf.Clamp(rank - 1, 0, RankTitles.Length - 1)];

            // POWER header + large yellow-gold number (exact Destiny 2 styling)
            AstralUITheme.DrawTracked(new Rect(colX - 8f, topY, colW + 8f, 18f), "POWER", 12, new Color(0.84f, 0.87f, 0.91f, 0.92f), 2.4f, TextAnchor.MiddleRight, true);
            AstralUITheme.DrawText(new Rect(colX - 38f, topY + 14f, colW + 38f, 46f), $"✦ {power}", 38, PowerGold, TextAnchor.MiddleRight, true);

            // Circular Guardian Rank Badge with side wing brackets
            Rect rankR = new Rect(colX + colW - 76f, topY + 76f, 76f, 76f);
            bool rankHover = AstralUITheme.IsHover(rankR);
            AstralUITheme.DrawTex(rankR, _rankRingTex, rankHover ? Color.white : new Color(0.92f, 0.94f, 0.96f, 0.95f));
            AstralUITheme.DrawText(new Rect(rankR.x, rankR.y - 1f, rankR.width, rankR.height), rank.ToString(), 28, Color.white, TextAnchor.MiddleCenter, true);

            if (rankHover)
            {
                hoverId = "guardian_rank";
                int kills = ExpeditionFlowManager.Instance != null ? ExpeditionFlowManager.Instance.EnemiesDefeated : 0;
                int parts = ExpeditionFlowManager.Instance != null ? ExpeditionFlowManager.Instance.BossPartsBroken : 0;
                int unlocked = CountUnlockedSkills();
                hoverCard = new HoverCardData
                {
                    active = true,
                    anchorRect = rankR,
                    title = $"RANK {rank}: {rankTitle}",
                    subtitle = "Expedition Guardian Rank",
                    headerColor = new Color(0.18f, 0.20f, 0.24f, 1f),
                    accentColor = PowerGold,
                    body = "Challenge yourself by facing the strongest combatants on the Astral Frontier in hunts, boss breaks, and extractions.\n\n" +
                           $"Combatants Defeated: {kills}\n" +
                           $"Apex Parts Shattered: {parts}\n" +
                           $"Skill Nodes Unlocked: {unlocked}",
                    noteText = "Ranks scale with unlocked skills, boss parts broken, and extracted stash.",
                    noteColor = AstralTeal,
                    footerHint = "Progress saved across expeditions"
                };
            }

            // 6 Compact Vertical Stat Rows (Mobility, Resilience, Recovery, Discipline, Intellect, Strength)
            int mobility, resilience, recovery, discipline, intellect, strength;
            ComputeSixStats(out mobility, out resilience, out recovery, out discipline, out intellect, out strength);

            string[] statNames = { "MOBILITY", "RESILIENCE", "RECOVERY", "DISCIPLINE", "INTELLECT", "STRENGTH" };
            int[] statVals = { mobility, resilience, recovery, discipline, intellect, strength };
            string[] statDescs =
            {
                "Governs sprint speed, jump height, and strafing responsiveness during firefights.",
                "Increases maximum health pool and hardens armor against incoming enemy fire.",
                "Boosts energy shield capacity and speeds up shield regeneration out of combat.",
                "Reduces Solar Grenade cooldown and amplifies explosive AoE damage.",
                "Reduces Void Nova Bomb cooldown and empowers singularity detonation radius.",
                "Accelerates Overclock Surge and Stealth Blink recharge for relentless aggression."
            };

            float statStartY = topY + 174f;
            const float rowStep = 38f;
            for (int i = 0; i < 6; i++)
            {
                Rect rowR = new Rect(colX + 6f, statStartY + i * rowStep, colW - 4f, 30f);
                bool hover = AstralUITheme.IsHover(rowR);

                if (hover)
                {
                    AstralUITheme.Fill(rowR, new Color(1f, 1f, 1f, 0.09f));
                    AstralUITheme.Fill(new Rect(rowR.xMax - 2f, rowR.y, 2f, rowR.height), PowerGold);
                }

                // Bold stat number
                Color numCol = statVals[i] >= 100 ? PowerGold : Color.white;
                AstralUITheme.DrawText(new Rect(rowR.x, rowR.y, rowR.width - 36f, rowR.height),
                    statVals[i].ToString(), 20, numCol, TextAnchor.MiddleRight, true);

                // Crisp stat icon
                if (_statIconTex != null && i < _statIconTex.Length && _statIconTex[i] != null)
                {
                    AstralUITheme.DrawTex(new Rect(rowR.xMax - 28f, rowR.y + 4f, 22f, 22f), _statIconTex[i],
                        hover ? PowerGold : new Color(0.86f, 0.89f, 0.94f, 0.88f));
                }

                if (hover)
                {
                    hoverId = "stat_" + i;
                    int tier = Mathf.Clamp(statVals[i] / 10, 1, 10);
                    hoverCard = new HoverCardData
                    {
                        active = true,
                        anchorRect = rowR,
                        title = $"{statNames[i]}  —  TIER {tier}",
                        subtitle = $"Rating {statVals[i]} / 100",
                        headerColor = new Color(0.16f, 0.19f, 0.24f, 1f),
                        accentColor = numCol,
                        body = statDescs[i],
                        statLabels = new[] { statNames[i] },
                        statValues01 = new[] { Mathf.Clamp01(statVals[i] / 100f) },
                        statValueTexts = new[] { $"{statVals[i]}" },
                        footerHint = "Unlock Skill Tree nodes to raise stat tiers"
                    };
                }
            }
        }

        private void DrawGearColumn(float colX, float startY, ref HoverCardData hoverCard, ref string hoverId)
        {
            const float tileSize = 86f;
            const float gap = 14f;

            InventoryManager inv = InventoryManager.Instance;
            InventoryItem mod = inv != null ? inv.equippedWeaponMod : null;
            int stashCount = inv != null ? inv.extractedStash.Count : 0;
            int carriedCount = inv != null ? inv.carriedItems.Count : 0;
            int power = ComputePowerLevel();

            string relicTitle = mod != null ? mod.itemName.ToUpperInvariant() : "APEX RELIC VAULT";
            string relicSub = mod != null ? $"{mod.GetRarityTag()} Weapon Mod" : $"Stash: {stashCount}  ·  Carried: {carriedCount}";
            string relicBody = mod != null
                ? $"{mod.description}\n\nActive Bonus: {mod.shortStat}"
                : $"Permanent Vault holds {stashCount} extracted item(s) and {carriedCount} carried item(s) at risk in this run.";
            Color relicBorder = mod != null ? GetRarityBorderColor(mod.rarity) : (stashCount > 0 ? ExoticGold : LegendaryPurple);
            Color relicHeader = mod != null ? Color.Lerp(relicBorder, Color.black, 0.35f) : LegendaryHeader;

            string[] titles = { "AEGIS EXO-COWL", "VANGUARD GRIP-PLATES", "SOVEREIGN MANTLE", "STRIDER GREAVES", relicTitle };
            string[] subs = { "Exotic Helmet", "Legendary Gauntlets", "Legendary Chest Armor", "Legendary Leg Armor", relicSub };
            string[] slotTags = { "HELM", "ARMS", "CHEST", "LEGS", "RELIC" };
            string[] bodies =
            {
                "Tarnished bronze Exo-visor inscribed with Astral rangefinding runes. Enhances precision target acquisition.",
                "Articulated iron gauntlets lined with glintstone conduits for faster weapon handling and reload speed.",
                "Layered dark-fantasy plate and woven Vanguard cloak forged to weather Apex Guardian strikes.",
                "Lightweight kinetic greaves tuned for double-jump stabilization and rapid sprint recovery.",
                relicBody
            };
            Color[] borders = { ExoticGold, LegendaryPurple, LegendaryPurple, LegendaryPurple, relicBorder };
            Color[] headers = { ExoticHeader, LegendaryHeader, LegendaryHeader, LegendaryHeader, relicHeader };

            for (int i = 0; i < 5; i++)
            {
                Rect r = new Rect(colX, startY + i * (tileSize + gap), tileSize, tileSize);
                bool hover = AstralUITheme.IsHover(r);

                Color bg = i == 0
                    ? new Color(0.24f, 0.19f, 0.08f, 0.94f)
                    : new Color(0.14f, 0.12f, 0.19f, 0.92f);
                AstralUITheme.Fill(r, bg);
                AstralUITheme.DrawTex(new Rect(r.x, r.y, r.width, r.height * 0.45f), AstralUITheme.TopSheen, new Color(1f, 1f, 1f, 0.10f));

                if (_gearIconTex != null && i < _gearIconTex.Length && _gearIconTex[i] != null)
                {
                    AstralUITheme.DrawTex(new Rect(r.x + 12f, r.y + 10f, r.width - 24f, r.height - 26f), _gearIconTex[i], Color.white);
                }

                // Bottom subtle slot label
                AstralUITheme.DrawTracked(new Rect(r.x + 2f, r.yMax - 18f, r.width - 4f, 15f),
                    slotTags[i], 8, new Color(0.88f, 0.90f, 0.95f, 0.78f), 1.4f, TextAnchor.MiddleCenter, true);

                AstralUITheme.DrawBorder(r, hover ? Color.white : borders[i], hover ? 2.2f : 1.6f);

                // Subtle 3-pip mod squares to the right (matching Destiny 2 armor socket squares)
                for (int p = 0; p < 3; p++)
                {
                    Rect pip = new Rect(r.xMax + 8f + p * 12f, r.y + 4f, 9f, 9f);
                    AstralUITheme.Fill(pip, new Color(0.26f, 0.28f, 0.33f, 0.65f));
                }

                if (hover)
                {
                    hoverId = "gear_" + i;
                    hoverCard = new HoverCardData
                    {
                        active = true,
                        anchorRect = r,
                        title = titles[i],
                        subtitle = subs[i],
                        headerColor = headers[i],
                        accentColor = borders[i],
                        body = bodies[i],
                        noteText = i == 4
                            ? $"Carried: {carriedCount}  ·  Extracted Stash: {stashCount}"
                            : $"Defense Power: ✦ {power - (i * 2)}",
                        noteColor = PowerGold,
                        footerHint = i == 4 ? "[LMB] Open Inventory Tab" : "Masterworked Exo-Hunter Armor"
                    };
                }

                if (i == 4 && AstralUITheme.InvisibleButton(r))
                {
                    SetTab(PauseHubTab.Inventory);
                }
            }
        }

        // ------------------------------------------------------------------
        // Interactive Destiny-Style Hover Tooltip Card
        // ------------------------------------------------------------------
        private void DrawHoverCard(float vw, float vh, HoverCardData card)
        {
            const float cardW = 340f;
            float headerH = 58f;
            float bodyH = 88f;
            if (!string.IsNullOrEmpty(card.body) && card.body.Length > 120) bodyH = 122f;
            float statsH = (card.statLabels != null && card.statLabels.Length > 0) ? (card.statLabels.Length * 24f + 14f) : 0f;
            float noteH = !string.IsNullOrEmpty(card.noteText) ? 30f : 0f;
            float footerH = !string.IsNullOrEmpty(card.footerHint) ? 30f : 0f;
            float cardH = headerH + bodyH + statsH + noteH + footerH + 14f;

            // Smart placement: right of left-side tiles, left of right-side tiles, clamped to viewport
            float x = card.anchorRect.center.x < vw * 0.5f
                ? card.anchorRect.xMax + 18f
                : card.anchorRect.x - cardW - 18f;
            float y = card.anchorRect.y - 6f;

            x = Mathf.Clamp(x, 20f, vw - cardW - 20f);
            y = Mathf.Clamp(y, 84f, vh - cardH - 54f);

            Rect r = new Rect(x, y, cardW, cardH);

            // Drop shadow
            AstralUITheme.Fill(new Rect(r.x + 6f, r.y + 8f, r.width, r.height), new Color(0f, 0f, 0f, 0.55f));
            // Dark obsidian body
            AstralUITheme.Fill(r, CardBg);

            // Colored header banner
            Rect hr = new Rect(r.x, r.y, r.width, headerH);
            AstralUITheme.Fill(hr, card.headerColor);
            AstralUITheme.DrawTex(new Rect(hr.x, hr.y, hr.width, hr.height * 0.5f), AstralUITheme.TopSheen, new Color(1f, 1f, 1f, 0.14f));
            AstralUITheme.Fill(new Rect(hr.x, hr.yMax - 2f, hr.width, 2f), card.accentColor);

            AstralUITheme.DrawTracked(new Rect(hr.x + 14f, hr.y + 8f, hr.width - 28f, 24f), card.title, 14, Color.white, 1.4f, TextAnchor.MiddleLeft, true);
            AstralUITheme.DrawText(new Rect(hr.x + 14f, hr.y + 32f, hr.width - 28f, 18f), card.subtitle, 11, new Color(1f, 1f, 1f, 0.78f), TextAnchor.MiddleLeft, false);

            // Body text
            float curY = hr.yMax + 10f;
            AstralUITheme.DrawText(new Rect(r.x + 14f, curY, r.width - 28f, bodyH), card.body ?? string.Empty, 12, new Color(0.86f, 0.89f, 0.94f, 0.95f), TextAnchor.UpperLeft, false, true);
            curY += bodyH;

            // Optional stat bars
            if (card.statLabels != null && card.statLabels.Length > 0)
            {
                AstralUITheme.Fill(new Rect(r.x + 14f, curY, r.width - 28f, 1f), new Color(1f, 1f, 1f, 0.10f));
                curY += 8f;
                for (int i = 0; i < card.statLabels.Length; i++)
                {
                    AstralUITheme.DrawTracked(new Rect(r.x + 14f, curY, 96f, 18f), card.statLabels[i], 9, AstralUITheme.Slate, 1.2f, TextAnchor.MiddleLeft, true);
                    Rect barBg = new Rect(r.x + 114f, curY + 5f, r.width - 188f, 8f);
                    AstralUITheme.Fill(barBg, new Color(1f, 1f, 1f, 0.12f));
                    AstralUITheme.Fill(new Rect(barBg.x, barBg.y, barBg.width * Mathf.Clamp01(card.statValues01[i]), barBg.height), Color.white);
                    string valText = (card.statValueTexts != null && i < card.statValueTexts.Length) ? card.statValueTexts[i] : string.Empty;
                    AstralUITheme.DrawText(new Rect(r.xMax - 68f, curY, 54f, 18f), valText, 11, Color.white, TextAnchor.MiddleRight, true);
                    curY += 24f;
                }
                curY += 6f;
            }

            // Optional note line
            if (!string.IsNullOrEmpty(card.noteText))
            {
                AstralUITheme.Fill(new Rect(r.x + 14f, curY, r.width - 28f, 1f), new Color(1f, 1f, 1f, 0.10f));
                curY += 6f;
                AstralUITheme.DrawText(new Rect(r.x + 14f, curY, r.width - 28f, 22f), card.noteText, 11, card.noteColor, TextAnchor.MiddleLeft, true);
                curY += 24f;
            }

            // Bottom action hint strip
            if (!string.IsNullOrEmpty(card.footerHint))
            {
                Rect fr = new Rect(r.x, r.yMax - footerH, r.width, footerH);
                AstralUITheme.Fill(fr, new Color(0.03f, 0.04f, 0.05f, 0.96f));
                AstralUITheme.Fill(new Rect(fr.x, fr.y, fr.width, 1f), new Color(1f, 1f, 1f, 0.10f));
                AstralUITheme.DrawTracked(new Rect(fr.x + 14f, fr.y, fr.width - 28f, fr.height), card.footerHint.ToUpperInvariant(), 10, new Color(0.85f, 0.88f, 0.93f, 0.90f), 1.4f, TextAnchor.MiddleRight, true);
            }

            // Outer crisp hairline border
            AstralUITheme.DrawBorder(r, new Color(1f, 1f, 1f, 0.22f), 1f);
        }

        // ------------------------------------------------------------------
        // 3. INVENTORY TAB
        // ------------------------------------------------------------------
        private void DrawInventoryTab(float vw, float vh)
        {
            float padX = Mathf.Max(80f, vw * 0.07f);
            float topY = 104f;
            float panelW = vw - padX * 2f;
            float panelH = vh - topY - 64f;

            InventoryManager inv = InventoryManager.EnsureInstance();

            // Top bar inside tab: Equipped Weapon Mod + Open Full Bag button
            Rect modBar = new Rect(padX, topY, panelW, 54f);
            AstralUITheme.Fill(modBar, new Color(0.09f, 0.11f, 0.15f, 0.88f));
            AstralUITheme.DrawBorder(modBar, new Color(1f, 1f, 1f, 0.14f), 1f);

            string modLabel = inv.equippedWeaponMod != null
                ? $"EQUIPPED WEAPON MOD:  {inv.equippedWeaponMod.itemName.ToUpperInvariant()}  ({inv.equippedWeaponMod.shortStat})"
                : "EQUIPPED WEAPON MOD:  NONE  —  Extract or loot Weapon Mods to boost damage & crits";
            AstralUITheme.DrawTracked(new Rect(modBar.x + 18f, modBar.y, modBar.width - 240f, modBar.height),
                modLabel, 11, inv.equippedWeaponMod != null ? PowerGold : AstralUITheme.Slate, 1.4f, TextAnchor.MiddleLeft, true);

            if (AstralUITheme.DrawActionButton(new Rect(modBar.xMax - 208f, modBar.y + 10f, 192f, 34f), "Open Full Bag [TAB]", AstralUITheme.Cyan, false))
            {
                if (_menu != null) _menu.ResumeGame();
                InventoryUI.Open();
                return;
            }

            // Two columns: Carried Loot (At Risk) & Permanent Extracted Stash
            float colsY = topY + 68f;
            float colsH = panelH - 68f;
            float colGap = 22f;
            float colW = (panelW - colGap) * 0.5f;

            DrawLootColumn(new Rect(padX, colsY, colW, colsH),
                $"CARRIED LOOT  (AT RISK)  ·  {inv.carriedItems.Count}",
                AstralUITheme.Coral, inv.carriedItems, inv, true);

            DrawLootColumn(new Rect(padX + colW + colGap, colsY, colW, colsH),
                $"PERMANENT STASH  (EXTRACTED)  ·  {inv.extractedStash.Count}",
                PowerGold, inv.extractedStash, inv, false);
        }

        private void DrawLootColumn(Rect r, string title, Color accent, List<InventoryItem> items, InventoryManager inv, bool isCarried)
        {
            AstralUITheme.Fill(r, new Color(0.08f, 0.09f, 0.12f, 0.88f));
            AstralUITheme.Fill(new Rect(r.x, r.y, r.width, 3f), accent);
            AstralUITheme.DrawBorder(r, new Color(1f, 1f, 1f, 0.12f), 1f);
            AstralUITheme.DrawTracked(new Rect(r.x + 18f, r.y + 14f, r.width - 36f, 22f), title, 12, accent, 1.8f, TextAnchor.MiddleLeft, true);
            AstralUITheme.Fill(new Rect(r.x + 18f, r.y + 42f, r.width - 36f, 1f), new Color(1f, 1f, 1f, 0.10f));

            if (items == null || items.Count == 0)
            {
                string emptyMsg = isCarried
                    ? "No carried loot yet. Defeat enemies or shatter Apex Guardian parts in the field."
                    : "Your permanent vault is empty. Hold [X] at the Golden Extraction Beacon to bank carried loot.";
                AstralUITheme.DrawText(new Rect(r.x + 24f, r.y + 72f, r.width - 48f, 60f), emptyMsg, 13, AstralUITheme.Slate, TextAnchor.UpperLeft, false, true);
                return;
            }

            float rowH = 56f;
            float viewH = r.height - 56f;
            float contentH = items.Count * (rowH + 8f);
            Rect scrollArea = new Rect(r.x + 14f, r.y + 50f, r.width - 28f, viewH);
            Rect viewRect = new Rect(0f, 0f, scrollArea.width - 16f, Mathf.Max(viewH, contentH));

            if (isCarried) _invScroll = GUI.BeginScrollView(scrollArea, _invScroll, viewRect);
            else GUI.BeginScrollView(scrollArea, Vector2.zero, viewRect);

            for (int i = 0; i < items.Count; i++)
            {
                InventoryItem item = items[i];
                if (item == null) continue;
                Rect row = new Rect(0f, i * (rowH + 8f), viewRect.width, rowH);
                Color rCol = GetRarityBorderColor(item.rarity);

                AstralUITheme.Fill(row, new Color(0.12f, 0.13f, 0.17f, 0.92f));
                AstralUITheme.Fill(new Rect(row.x, row.y, 4f, row.height), rCol);
                AstralUITheme.DrawBorder(row, new Color(1f, 1f, 1f, 0.10f), 1f);

                string qty = item.quantity > 1 ? $" x{item.quantity}" : string.Empty;
                AstralUITheme.DrawText(new Rect(row.x + 14f, row.y + 6f, row.width - 150f, 22f), item.itemName + qty, 14, Color.white, TextAnchor.MiddleLeft, true);
                AstralUITheme.DrawTracked(new Rect(row.x + 14f, row.y + 30f, row.width - 150f, 18f),
                    $"{item.GetRarityTag()}  ·  {item.shortStat}", 10, rCol, 1.2f, TextAnchor.MiddleLeft, true);

                if (item.category == ItemCategory.WeaponMod)
                {
                    bool eq = inv.equippedWeaponMod == item;
                    if (AstralUITheme.DrawActionButton(new Rect(row.xMax - 114f, row.y + 12f, 102f, 30f), eq ? "Equipped" : "Equip", PowerGold, eq, !eq))
                    {
                        inv.EquipWeaponMod(item);
                        PersonaAudioDirector.PlayUIConfirm();
                    }
                }
                else if (item.category == ItemCategory.Consumable)
                {
                    if (AstralUITheme.DrawActionButton(new Rect(row.xMax - 114f, row.y + 12f, 102f, 30f), "Use", AstralUITheme.Cyan, false))
                    {
                        inv.UseConsumable(item);
                        PersonaAudioDirector.PlayUIConfirm();
                    }
                }
            }

            GUI.EndScrollView();
        }

        // ------------------------------------------------------------------
        // 4. SKILLS TAB
        // ------------------------------------------------------------------
        private void DrawSkillsTab(float vw, float vh)
        {
            float padX = Mathf.Max(80f, vw * 0.07f);
            float topY = 104f;
            float panelW = vw - padX * 2f;
            float panelH = vh - topY - 64f;

            // Header bar with available stashed parts & Open Full Skill Tree button
            int stashedParts = (_player != null && _player.stashedParts != null) ? _player.stashedParts.Count : 0;
            Rect headerR = new Rect(padX, topY, panelW, 54f);
            AstralUITheme.Fill(headerR, new Color(0.09f, 0.11f, 0.15f, 0.88f));
            AstralUITheme.DrawBorder(headerR, new Color(1f, 1f, 1f, 0.14f), 1f);

            AstralUITheme.DrawTracked(new Rect(headerR.x + 18f, headerR.y, headerR.width - 250f, headerR.height),
                $"ASTRAL SKILL MATRIX  ·  STASHED APEX PARTS AVAILABLE:  {stashedParts}  ·  UNLOCKED NODES:  {CountUnlockedSkills()}",
                11, PowerGold, 1.5f, TextAnchor.MiddleLeft, true);

            if (AstralUITheme.DrawActionButton(new Rect(headerR.xMax - 222f, headerR.y + 10f, 206f, 34f), "Open Full Tree [K]", AstralUITheme.Violet, false))
            {
                if (_menu != null) _menu.ResumeGame();
                if (_skillTree != null)
                {
                    _skillTree.isOpen = true;
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                return;
            }

            if (_skillTree == null || _skillTree.nodes == null || _skillTree.nodes.Count == 0)
            {
                AstralUITheme.DrawText(new Rect(padX, topY + 90f, panelW, 40f), "SkillTreeManager not initialized.", 14, AstralUITheme.Slate, TextAnchor.MiddleCenter);
                return;
            }

            float colsY = topY + 68f;
            float colsH = panelH - 68f;
            float gap = 18f;
            float colW = (panelW - gap * 2f) / 3f;

            SkillBranch[] branches = { SkillBranch.Hunter, SkillBranch.Assassin, SkillBranch.Mage };
            string[] branchTitles = { "HUNTER  //  BALLISTICS", "ASSASSIN  //  SHADOW", "MAGE  //  SPACE-MAGIC" };
            Color[] branchCols = { PowerGold, AstralUITheme.Cyan, AstralUITheme.Violet };

            for (int b = 0; b < 3; b++)
            {
                Rect br = new Rect(padX + b * (colW + gap), colsY, colW, colsH);
                AstralUITheme.Fill(br, new Color(0.08f, 0.09f, 0.12f, 0.88f));
                AstralUITheme.Fill(new Rect(br.x, br.y, br.width, 3f), branchCols[b]);
                AstralUITheme.DrawBorder(br, new Color(1f, 1f, 1f, 0.12f), 1f);
                AstralUITheme.DrawTracked(new Rect(br.x + 16f, br.y + 14f, br.width - 32f, 22f), branchTitles[b], 12, branchCols[b], 1.8f, TextAnchor.MiddleLeft, true);
                AstralUITheme.Fill(new Rect(br.x + 16f, br.y + 42f, br.width - 32f, 1f), new Color(1f, 1f, 1f, 0.10f));

                float ny = br.y + 54f;
                for (int i = 0; i < _skillTree.nodes.Count; i++)
                {
                    SkillNode node = _skillTree.nodes[i];
                    if (node == null || node.branch != branches[b]) continue;

                    Rect nr = new Rect(br.x + 14f, ny, br.width - 28f, 108f);
                    bool unlocked = node.IsUnlocked;
                    AstralUITheme.Fill(nr, unlocked ? new Color(0.14f, 0.15f, 0.21f, 0.96f) : new Color(0.10f, 0.11f, 0.14f, 0.88f));
                    AstralUITheme.DrawBorder(nr, unlocked ? branchCols[b] : new Color(1f, 1f, 1f, 0.12f), unlocked ? 1.8f : 1f);

                    AstralUITheme.DrawText(new Rect(nr.x + 12f, nr.y + 8f, nr.width - 110f, 22f), node.title, 14, Color.white, TextAnchor.MiddleLeft, true);
                    AstralUITheme.DrawTracked(new Rect(nr.xMax - 96f, nr.y + 10f, 84f, 18f),
                        unlocked ? "ACTIVE" : "LOCKED", 9, unlocked ? branchCols[b] : AstralUITheme.Slate, 1.4f, TextAnchor.MiddleRight, true);

                    AstralUITheme.DrawText(new Rect(nr.x + 12f, nr.y + 32f, nr.width - 24f, 38f), node.description, 11, new Color(0.80f, 0.84f, 0.90f, 0.90f), TextAnchor.UpperLeft, false, true);

                    if (unlocked)
                    {
                        AstralUITheme.DrawTracked(new Rect(nr.x + 12f, nr.yMax - 28f, nr.width - 112f, 20f),
                            $"BONUS: +{node.GetEffectiveBonus() * 100f:F0}%", 10, PowerGold, 1.2f, TextAnchor.MiddleLeft, true);
                        if (AstralUITheme.DrawActionButton(new Rect(nr.xMax - 96f, nr.yMax - 32f, 84f, 24f), "Unslot", AstralUITheme.Slate, false))
                        {
                            _skillTree.UnslotNode(node.nodeId);
                            PersonaAudioDirector.PlayUIBack();
                        }
                    }
                    else
                    {
                        bool canSlot = _player != null && _player.stashedParts != null && _player.stashedParts.Count > 0;
                        if (AstralUITheme.DrawActionButton(new Rect(nr.xMax - 122f, nr.yMax - 32f, 110f, 24f), canSlot ? "Slot Part" : "Need Part", branchCols[b], canSlot, canSlot))
                        {
                            if (canSlot && _skillTree.SlotPartIntoNode(node.nodeId, _player.stashedParts[0]))
                            {
                                PersonaAudioDirector.PlayUISkillUnlock();
                            }
                        }
                    }

                    ny += 118f;
                }
            }
        }

        // ------------------------------------------------------------------
        // 5. SETTINGS TAB (embeds existing GameMenuManager Settings Panel!)
        // ------------------------------------------------------------------
        private void DrawSettingsTab(float vw, float vh)
        {
            if (_menu == null) return;
            const float panelW = 540f;
            const float panelH = 612f;
            float px = (vw - panelW) * 0.5f;
            float py = Mathf.Clamp(98f + (vh - 156f - panelH) * 0.5f, 92f, vh - panelH - 54f);
            _menu.DrawSettingsPanelEmbedded(new Rect(px, py, panelW, panelH));
        }

        // ------------------------------------------------------------------
        // 6. CONTROLS TAB (clean Destiny-style keybind table)
        // ------------------------------------------------------------------
        private void DrawControlsTab(float vw, float vh)
        {
            float padX = Mathf.Max(110f, vw * 0.09f);
            float topY = 104f;
            float panelW = vw - padX * 2f;
            float panelH = vh - topY - 64f;
            float colGap = 24f;
            float colW = (panelW - colGap) * 0.5f;
            float leftX = padX;
            float rightX = padX + colW + colGap;

            float topH = panelH * 0.48f;
            float botH = panelH - topH - 18f;

            DrawControlsCard(new Rect(leftX, topY, colW, topH), "MOVEMENT & CAMERA", AstralTeal, new (string, string)[]
            {
                ("WASD", "Move"),
                ("Left Shift", "Sprint"),
                ("Space x2", "Jump / Double Jump"),
                ("V", "Toggle 1st / 3rd Person"),
                ("C", "Stealth Blink (Cloak + Crit)")
            });

            DrawControlsCard(new Rect(leftX, topY + topH + 18f, colW, botH), "COMBAT & POWERS", PowerGold, new (string, string)[]
            {
                ("Left Click", "Fire Active Weapon"),
                ("Right Click", "Aim Down Sights (ADS)"),
                ("R", "Reload Magazine"),
                ("1-4 / Scroll", "Switch Guns (Pulse, Hand Cannon, Auto, Shotgun)"),
                ("Q / E / F", "Solar Grenade / Arc Overclock / Void Nova")
            });

            DrawControlsCard(new Rect(rightX, topY, colW, topH), "LOOT & EXPEDITION", AstralUITheme.Violet, new (string, string)[]
            {
                ("E", "Pick Up Loot / Interact"),
                ("Tab / I", "Open Full Inventory Bag"),
                ("K", "Open 3-Branch Skill Tree"),
                ("G", "Fate Wheel (Wager Loot)"),
                ("Hold X", "Extract at Golden Beacon")
            });

            DrawControlsCard(new Rect(rightX, topY + topH + 18f, colW, botH), "MENUS & NAVIGATION", new Color(0.92f, 0.56f, 0.24f), new (string, string)[]
            {
                ("A / D", "Switch Character Screen Tabs"),
                ("Esc", "Open / Dismiss Character Pause Hub"),
                ("H / F1", "Quick Controls Overlay"),
                ("F5", "Generate New Random World Seed")
            });
        }

        private void DrawControlsCard(Rect r, string title, Color accent, (string, string)[] rows)
        {
            AstralUITheme.Fill(r, new Color(0.08f, 0.09f, 0.12f, 0.88f));
            AstralUITheme.Fill(new Rect(r.x, r.y, r.width, 3f), accent);
            AstralUITheme.DrawBorder(r, new Color(1f, 1f, 1f, 0.12f), 1f);
            AstralUITheme.DrawTracked(new Rect(r.x + 18f, r.y + 12f, r.width - 36f, 22f), title, 12, accent, 2.0f, TextAnchor.MiddleLeft, true);
            AstralUITheme.Fill(new Rect(r.x + 18f, r.y + 38f, r.width - 36f, 1f), new Color(1f, 1f, 1f, 0.10f));

            float rowTop = r.y + 48f;
            float rowStep = Mathf.Min(38f, (r.height - 58f) / Mathf.Max(1, rows.Length));
            for (int i = 0; i < rows.Length; i++)
            {
                float ry = rowTop + i * rowStep;
                if (i % 2 == 0)
                {
                    AstralUITheme.Fill(new Rect(r.x + 12f, ry - 2f, r.width - 24f, rowStep - 4f), new Color(1f, 1f, 1f, 0.03f));
                }
                AstralUITheme.DrawKeycap(new Rect(r.x + 18f, ry + 2f, 118f, 24f), rows[i].Item1, accent);
                AstralUITheme.DrawText(new Rect(r.x + 148f, ry + 2f, r.width - 166f, 24f), rows[i].Item2, 13, Color.white, TextAnchor.MiddleLeft);
            }
        }

        // ------------------------------------------------------------------
        // Bottom Minimal Destiny Footer Bar
        // ------------------------------------------------------------------
        private void DrawBottomFooter(float vw, float vh)
        {
            const float footerH = 44f;
            Rect fr = new Rect(0f, vh - footerH, vw, footerH);
            AstralUITheme.Fill(fr, new Color(0.05f, 0.06f, 0.08f, 0.88f));
            AstralUITheme.Fill(new Rect(0f, fr.y, vw, 1f), new Color(1f, 1f, 1f, 0.10f));

            // Left: subtle world seed & phase readout
            string seed = ProceduralWorldGenerator.Instance != null
                ? $"WORLD SEED #{ProceduralWorldGenerator.Instance.currentSeed}"
                : "WORLD SEED #------";
            string phase = ExpeditionFlowManager.Instance != null
                ? ExpeditionFlowManager.Instance.CurrentPhase.ToString().ToUpperInvariant()
                : "ACTIVE";
            AstralUITheme.DrawTracked(new Rect(28f, fr.y, 440f, footerH), $"{seed}   ·   {phase}", 10, AstralUITheme.Slate, 1.8f, TextAnchor.MiddleLeft, true);

            // Right: minimal inline actions ([ESC] Dismiss, New World Seed, Main Menu)
            float rx = vw - 28f;

            // [ESC] Dismiss
            Rect dismissR = new Rect(rx - 142f, fr.y + 8f, 142f, 28f);
            if (DrawFooterAction(dismissR, "ESC", "Dismiss", Color.white))
            {
                if (_menu != null) _menu.ResumeGame();
            }
            rx -= 156f;

            // Main Menu
            Rect menuR = new Rect(rx - 118f, fr.y + 8f, 118f, 28f);
            if (DrawFooterAction(menuR, null, "Main Menu", new Color(0.84f, 0.87f, 0.92f)))
            {
                if (_menu != null) _menu.EnterMainMenu();
            }
            rx -= 130f;

            // New World Seed
            Rect seedR = new Rect(rx - 154f, fr.y + 8f, 154f, 28f);
            if (DrawFooterAction(seedR, "F5", "New World Seed", PowerGold))
            {
                if (ProceduralWorldGenerator.Instance != null)
                {
                    ProceduralWorldGenerator.Instance.GenerateNewRandomWorld();
                }
                if (_menu != null) _menu.ResumeGame();
            }
        }

        private bool DrawFooterAction(Rect r, string key, string label, Color tint)
        {
            bool hover = AstralUITheme.IsHover(r);
            if (hover)
            {
                AstralUITheme.Fill(r, new Color(1f, 1f, 1f, 0.10f));
                AstralUITheme.DrawBorder(r, AstralUITheme.WithAlpha(tint, 0.45f), 1f);
            }

            float lx = r.x + 8f;
            if (!string.IsNullOrEmpty(key))
            {
                Rect kr = new Rect(lx, r.y + 5f, 34f, 18f);
                AstralUITheme.Fill(kr, new Color(0.14f, 0.16f, 0.20f, 0.95f));
                AstralUITheme.DrawBorder(kr, new Color(1f, 1f, 1f, 0.40f), 1f);
                AstralUITheme.DrawText(kr, key, 9, Color.white, TextAnchor.MiddleCenter, true);
                lx += 42f;
            }
            AstralUITheme.DrawText(new Rect(lx, r.y, r.xMax - lx - 6f, r.height), label, 12, hover ? Color.white : tint, TextAnchor.MiddleLeft, true);
            return AstralUITheme.InvisibleButton(r);
        }

        // ------------------------------------------------------------------
        // Dynamic Stats, Power, Rank Calculations
        // ------------------------------------------------------------------
        private int CountUnlockedSkills()
        {
            if (_skillTree == null || _skillTree.nodes == null) return 0;
            int count = 0;
            for (int i = 0; i < _skillTree.nodes.Count; i++)
            {
                if (_skillTree.nodes[i] != null && _skillTree.nodes[i].IsUnlocked) count++;
            }
            return count;
        }

        private int ComputePowerLevel()
        {
            int p = 1796;
            p += CountUnlockedSkills() * 18;
            if (InventoryManager.Instance != null)
            {
                p += InventoryManager.Instance.extractedStash.Count * 6;
                p += InventoryManager.Instance.carriedItems.Count * 4;
                if (InventoryManager.Instance.equippedWeaponMod != null) p += 20;
            }
            if (ExpeditionFlowManager.Instance != null)
            {
                p += ExpeditionFlowManager.Instance.EnemiesDefeated * 2;
                p += ExpeditionFlowManager.Instance.BossPartsBroken * 12;
            }
            return p;
        }

        private int ComputeGuardianRank()
        {
            int score = 0;
            score += CountUnlockedSkills() * 2;
            if (ExpeditionFlowManager.Instance != null)
            {
                score += ExpeditionFlowManager.Instance.EnemiesDefeated / 3;
                score += ExpeditionFlowManager.Instance.BossPartsBroken * 2;
            }
            if (InventoryManager.Instance != null)
            {
                score += InventoryManager.Instance.extractedStash.Count;
            }
            // Start at Rank 6 (or climb to 10) so the badge feels heroic like Destiny 2's Rank 8
            return Mathf.Clamp(6 + score / 3, 1, 10);
        }

        private float ComputeRankProgress01()
        {
            int kills = ExpeditionFlowManager.Instance != null ? ExpeditionFlowManager.Instance.EnemiesDefeated : 0;
            int parts = ExpeditionFlowManager.Instance != null ? ExpeditionFlowManager.Instance.BossPartsBroken : 0;
            float raw = 0.28f + ((kills * 0.08f + parts * 0.22f + CountUnlockedSkills() * 0.15f) % 0.72f);
            return Mathf.Clamp01(raw);
        }

        private int ComputeShardsCount()
        {
            int baseShards = 1240;
            if (InventoryManager.Instance != null)
            {
                baseShards += InventoryManager.Instance.extractedStash.Count * 150;
                baseShards += InventoryManager.Instance.carriedItems.Count * 75;
            }
            if (ExpeditionFlowManager.Instance != null)
            {
                baseShards += ExpeditionFlowManager.Instance.EnemiesDefeated * 45;
                baseShards += ExpeditionFlowManager.Instance.BossPartsBroken * 320;
            }
            return baseShards;
        }

        private void ComputeSixStats(out int mob, out int res, out int rec, out int dis, out int intel, out int str)
        {
            float dmgRed = _skillTree != null ? (1f - _skillTree.GetIncomingDamageMultiplier()) : 0f;
            float novaMult = _skillTree != null ? _skillTree.GetNovaDamageMultiplier() : 1f;
            float stealthMult = _skillTree != null ? (1f / Mathf.Max(0.4f, _skillTree.GetStealthCooldownMultiplier())) : 1f;
            float weaponMult = _skillTree != null ? _skillTree.GetWeaponDamageMultiplier() : 1f;

            mob = Mathf.Clamp(Mathf.RoundToInt(48f + (weaponMult - 1f) * 80f), 10, 100);
            res = Mathf.Clamp(Mathf.RoundToInt(54f + dmgRed * 140f), 10, 100);
            rec = Mathf.Clamp(Mathf.RoundToInt(72f + CountUnlockedSkills() * 6f), 10, 100);
            dis = Mathf.Clamp(Mathf.RoundToInt(46f + (_player != null ? (10f - Mathf.Min(9f, _player.grenadeCooldown)) * 6f : 12f)), 10, 100);
            intel = Mathf.Clamp(Mathf.RoundToInt(52f + (novaMult - 1f) * 90f), 10, 100);
            str = Mathf.Clamp(Mathf.RoundToInt(44f + (stealthMult - 1f) * 60f), 10, 100);
        }

        private static Color GetRarityBorderColor(LootRarity r)
        {
            switch (r)
            {
                case LootRarity.Astral: return AstralTeal;
                case LootRarity.Exotic: return ExoticGold;
                case LootRarity.Rare: return LegendaryPurple;
                case LootRarity.Uncommon: return new Color(0.24f, 0.76f, 0.45f, 1f);
                default: return AstralUITheme.Slate;
            }
        }

        // ------------------------------------------------------------------
        // Live 3D Character Preview Rig (isolated at y = -500)
        // ------------------------------------------------------------------
        private void EnsurePreviewRig()
        {
            if (_previewRT == null)
            {
                _previewRT = new RenderTexture(768, 1024, 24, RenderTextureFormat.ARGB32);
                _previewRT.antiAliasing = 2;
                _previewRT.hideFlags = HideFlags.HideAndDontSave;
                _previewRT.Create();
            }

            if (_previewRigRoot != null) return;

            _previewRigRoot = new GameObject("DestinyPausePreviewRig");
            _previewRigRoot.hideFlags = HideFlags.HideAndDontSave;
            _previewRigRoot.transform.position = PreviewRigOrigin;

            // Dedicated Studio Camera
            GameObject camGo = new GameObject("PreviewCamera");
            camGo.transform.SetParent(_previewRigRoot.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.16f, -2.85f);
            camGo.transform.localRotation = Quaternion.Euler(4f, 0f, 0f);

            _previewCam = camGo.AddComponent<Camera>();
            _previewCam.clearFlags = CameraClearFlags.SolidColor;
            _previewCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _previewCam.fieldOfView = 34f;
            _previewCam.nearClipPlane = 0.1f;
            _previewCam.farClipPlane = 20f;
            _previewCam.targetTexture = _previewRT;
            _previewCam.enabled = false; // rendered manually while paused

            // Golden-hour studio key light (front-left warm bronze/gold)
            CreatePreviewLight("KeyLight", new Vector3(-2.0f, 2.6f, -2.2f), new Color(1.0f, 0.88f, 0.68f), 3.4f, 10f);
            // Cool slate-cyan rim light (back-right)
            CreatePreviewLight("RimLight", new Vector3(2.2f, 2.3f, 2.0f), new Color(0.55f, 0.80f, 1.0f), 2.8f, 10f);
            // Subtle warm fill light (low front-right)
            CreatePreviewLight("FillLight", new Vector3(1.5f, 0.7f, -2.1f), new Color(0.90f, 0.72f, 0.56f), 1.4f, 8f);

            // Pivot for rotating & breathing the Exo-Hunter
            _previewModelPivot = new GameObject("PreviewModelPivot");
            _previewModelPivot.transform.SetParent(_previewRigRoot.transform, false);
            _previewModelPivot.transform.localPosition = Vector3.zero;
            _previewModelPivot.transform.localRotation = Quaternion.Euler(0f, _previewYaw, 0f);

            BuildPreviewCharacterClone();
        }

        private void CreatePreviewLight(string name, Vector3 localPos, Color col, float intensity, float range)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(_previewRigRoot.transform, false);
            go.transform.localPosition = localPos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
        }

        private void BuildPreviewCharacterClone()
        {
            Transform sourceVisual = null;
            if (_hunterAnim != null)
            {
                if (_hunterAnim.visualRoot == null) _hunterAnim.AutoFindRig();
                sourceVisual = _hunterAnim.visualRoot;
            }
            if (sourceVisual == null && _player != null)
            {
                sourceVisual = _player.transform.Find("HunterVisual");
            }

            if (sourceVisual != null)
            {
                _previewClonedBody = Instantiate(sourceVisual.gameObject, _previewModelPivot.transform);
                _previewClonedBody.name = "ClonedExoHunter";
                _previewClonedBody.transform.localPosition = Vector3.zero;
                _previewClonedBody.transform.localRotation = Quaternion.identity;
                _previewClonedBody.transform.localScale = Vector3.one;

                // Strip any gameplay MonoBehaviours / Colliders / Rigidbodies / AudioSources
                MonoBehaviour[] behaviours = _previewClonedBody.GetComponentsInChildren<MonoBehaviour>(true);
                for (int i = 0; i < behaviours.Length; i++) Destroy(behaviours[i]);
                Collider[] cols = _previewClonedBody.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++) Destroy(cols[i]);
                AudioSource[] auds = _previewClonedBody.GetComponentsInChildren<AudioSource>(true);
                for (int i = 0; i < auds.Length; i++) Destroy(auds[i]);

                // Ensure every renderer is visible even if player was in 1st-person mode
                Renderer[] rends = _previewClonedBody.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rends.Length; i++)
                {
                    if (rends[i] != null)
                    {
                        rends[i].gameObject.SetActive(true);
                        rends[i].enabled = true;
                    }
                }

                // Drive idle animation on unscaled time so the character breathes while paused!
                Animator anim = _previewClonedBody.GetComponentInChildren<Animator>(true);
                if (anim != null)
                {
                    anim.updateMode = AnimatorUpdateMode.UnscaledTime;
                    anim.applyRootMotion = false;
                    anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }

                // Locate right hand bone for mounting the active gun
                string[] handNames = { "Weapon", "Hand.R", "RightHand", "mixamorig:RightHand", "hand_r", "R_Hand" };
                for (int i = 0; i < handNames.Length; i++)
                {
                    _previewWeaponMount = FindChildRecursive(_previewClonedBody.transform, handNames[i]);
                    if (_previewWeaponMount != null) break;
                }
            }
            else
            {
                BuildFallbackHunterSilhouette();
            }

            if (_previewWeaponMount == null)
            {
                GameObject mountGo = new GameObject("FallbackWeaponMount");
                mountGo.transform.SetParent(_previewModelPivot.transform, false);
                mountGo.transform.localPosition = new Vector3(0.32f, 1.08f, 0.24f);
                mountGo.transform.localRotation = Quaternion.Euler(14f, -18f, 8f);
                _previewWeaponMount = mountGo.transform;
            }
        }

        private void BuildFallbackHunterSilhouette()
        {
            _previewClonedBody = new GameObject("FallbackExoHunter");
            _previewClonedBody.transform.SetParent(_previewModelPivot.transform, false);
            _previewClonedBody.transform.localPosition = Vector3.zero;

            Shader sh = Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Sprites/Default");
            Material armorMat = new Material(sh);
            armorMat.color = new Color(0.24f, 0.28f, 0.32f);
            Material trimMat = new Material(sh);
            trimMat.color = new Color(0.72f, 0.56f, 0.26f);

            CreatePreviewPrimitive(PrimitiveType.Capsule, "Torso", new Vector3(0f, 1.15f, 0f), new Vector3(0.46f, 0.52f, 0.32f), armorMat);
            CreatePreviewPrimitive(PrimitiveType.Sphere, "Helmet", new Vector3(0f, 1.72f, 0f), new Vector3(0.28f, 0.30f, 0.30f), trimMat);
            CreatePreviewPrimitive(PrimitiveType.Cube, "LeftPauldron", new Vector3(-0.32f, 1.44f, 0f), new Vector3(0.22f, 0.20f, 0.26f), trimMat);
            CreatePreviewPrimitive(PrimitiveType.Cube, "RightPauldron", new Vector3(0.32f, 1.44f, 0f), new Vector3(0.22f, 0.20f, 0.26f), trimMat);
            CreatePreviewPrimitive(PrimitiveType.Capsule, "LeftLeg", new Vector3(-0.14f, 0.45f, 0f), new Vector3(0.18f, 0.45f, 0.18f), armorMat);
            CreatePreviewPrimitive(PrimitiveType.Capsule, "RightLeg", new Vector3(0.14f, 0.45f, 0f), new Vector3(0.18f, 0.45f, 0.18f), armorMat);
        }

        private void CreatePreviewPrimitive(PrimitiveType pt, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(pt);
            go.name = name;
            go.transform.SetParent(_previewClonedBody.transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            Collider c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
        }

        private void SyncPreviewWeapon()
        {
            if (_previewWeaponMount == null) return;
            WeaponType active = _weaponCtrl != null ? _weaponCtrl.ActiveWeapon : WeaponType.PulseRifle;
            if (active == _previewEquippedWeapon && _previewWeaponInstance != null) return;

            _previewEquippedWeapon = active;
            if (_previewWeaponInstance != null)
            {
                Destroy(_previewWeaponInstance);
                _previewWeaponInstance = null;
            }

            string resPath;
            switch (active)
            {
                case WeaponType.HandCannon: resPath = "AstralFrontierModels/Gun_HandCannon"; break;
                case WeaponType.AutoRifle: resPath = "AstralFrontierModels/Gun_SolarAutoRifle"; break;
                case WeaponType.ScatterShotgun: resPath = "AstralFrontierModels/Gun_ArcShotgun"; break;
                default: resPath = "AstralFrontierModels/Gun_PulseRifle"; break;
            }

            GameObject prefab = Resources.Load<GameObject>(resPath);
            if (prefab != null)
            {
                _previewWeaponInstance = Instantiate(prefab, _previewWeaponMount);
                _previewWeaponInstance.name = "PreviewWeapon_" + active;
                _previewWeaponInstance.transform.localPosition = new Vector3(0.02f, 0.14f, 0.06f);
                _previewWeaponInstance.transform.localRotation = Quaternion.Euler(85f, 0f, -90f);
                _previewWeaponInstance.transform.localScale = Vector3.one * 0.95f;

                Collider[] cols = _previewWeaponInstance.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++) Destroy(cols[i]);
            }
        }

        private void SetPreviewRigActive(bool active)
        {
            if (_previewRigRoot != null && _previewRigRoot.activeSelf != active)
            {
                _previewRigRoot.SetActive(active);
            }
        }

        private void UpdatePreviewAnimationAndRender()
        {
            if (_previewModelPivot == null || _previewCam == null) return;

            _previewBreathTime += Time.unscaledDeltaTime;
            float gentleSway = _draggingPreview ? 0f : Mathf.Sin(_previewBreathTime * 0.75f) * 4.5f;
            float breathY = Mathf.Sin(_previewBreathTime * 1.8f) * 0.014f;

            _previewModelPivot.transform.localPosition = new Vector3(0f, breathY, 0f);
            _previewModelPivot.transform.localRotation = Quaternion.Euler(0f, _previewYaw + gentleSway, 0f);

            _previewCam.Render();
        }

        private static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (root == null) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform c = root.GetChild(i);
                if (c.name == targetName) return c;
                Transform found = FindChildRecursive(c, targetName);
                if (found != null) return found;
            }
            return null;
        }

        // ------------------------------------------------------------------
        // Procedural Cached Textures (generated once lazily)
        // ------------------------------------------------------------------
        private void EnsureTextures()
        {
            if (_bannerTex == null) _bannerTex = BuildBannerTexture();
            if (_backdropTex == null) _backdropTex = BuildBackdropTexture();
            if (_emblemTex == null) _emblemTex = BuildEmblemTexture();
            if (_rankRingTex == null) _rankRingTex = BuildRankRingTexture();
            if (_diamondSolarTex == null) _diamondSolarTex = BuildDiamondTexture(Disciplines[0].primary, Disciplines[0].secondary, 0);
            if (_diamondVoidTex == null) _diamondVoidTex = BuildDiamondTexture(Disciplines[1].primary, Disciplines[1].secondary, 1);
            if (_diamondArcTex == null) _diamondArcTex = BuildDiamondTexture(Disciplines[2].primary, Disciplines[2].secondary, 2);
            if (_floorShadowTex == null) _floorShadowTex = BuildRadialGlowTexture(128, 64, Color.white);
            if (_weaponIconTex == null) _weaponIconTex = BuildWeaponIcons();
            if (_gearIconTex == null) _gearIconTex = BuildGearIcons();
            if (_statIconTex == null) _statIconTex = BuildStatIcons();
        }

        private static Texture2D MakeTex(int w, int h)
        {
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            return t;
        }

        private static Texture2D BuildBannerTexture()
        {
            const int w = 512;
            const int h = 64;
            Texture2D t = MakeTex(w, h);
            for (int y = 0; y < h; y++)
            {
                float ty = y / (float)(h - 1);
                for (int x = 0; x < w; x++)
                {
                    float tx = x / (float)(w - 1);
                    Color baseCol = tx < 0.35f
                        ? Color.Lerp(new Color(0.28f, 0.27f, 0.25f), BannerOrangeLeft, Mathf.SmoothStep(0.16f, 0.35f, tx))
                        : Color.Lerp(BannerOrangeMid, BannerBronzeRight, (tx - 0.35f) / 0.65f);

                    // Fine vertical striated weave (matching Destiny 2 emblem banner texture)
                    float stripe = Mathf.Sin(x * 1.45f) * 0.045f + Mathf.Sin(x * 0.37f + y * 0.05f) * 0.025f;
                    float vertShade = Mathf.Lerp(0.88f, 1.08f, ty);
                    Color c = new Color(
                        Mathf.Clamp01(baseCol.r * vertShade + stripe),
                        Mathf.Clamp01(baseCol.g * vertShade + stripe * 0.7f),
                        Mathf.Clamp01(baseCol.b * vertShade + stripe * 0.5f),
                        1f);
                    t.SetPixel(x, y, c);
                }
            }
            t.Apply(false, false);
            return t;
        }

        private static Texture2D BuildBackdropTexture()
        {
            const int w = 256;
            const int h = 144;
            Texture2D t = MakeTex(w, h);
            Color edge = new Color(0.078f, 0.086f, 0.106f, 0.96f);   // #14161B
            Color spot = new Color(0.255f, 0.275f, 0.315f, 0.94f);   // subtle warm-slate spotlight behind character
            Color warm = new Color(0.32f, 0.27f, 0.22f, 0.94f);

            for (int y = 0; y < h; y++)
            {
                float ny = (y / (float)(h - 1) - 0.54f) * 1.55f;
                for (int x = 0; x < w; x++)
                {
                    float nx = (x / (float)(w - 1) - 0.50f) * 1.75f;
                    float d = Mathf.Sqrt(nx * nx + ny * ny);
                    float glow = Mathf.Exp(-d * d * 2.1f);
                    Color centerCol = Color.Lerp(spot, warm, 0.22f);
                    Color c = Color.Lerp(edge, centerCol, glow);
                    t.SetPixel(x, y, c);
                }
            }
            t.Apply(false, false);
            return t;
        }

        private static Texture2D BuildEmblemTexture()
        {
            const int s = 96;
            Texture2D t = MakeTex(s, s);
            float half = (s - 1) * 0.5f;
            Color bg = new Color(0.18f, 0.19f, 0.21f, 1f);
            Color ivory = new Color(0.92f, 0.90f, 0.85f, 1f);
            Color gold = new Color(0.84f, 0.68f, 0.30f, 1f);

            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > 1.0f)
                    {
                        t.SetPixel(x, y, Color.clear);
                        continue;
                    }
                    Color c = bg;
                    // Outer gold-ivory ring
                    if (r > 0.88f) c = Color.Lerp(gold, ivory, 0.5f);
                    // Stylized Hunter chevron / crest inside
                    float ax = Mathf.Abs(dx);
                    bool crest = (ax < 0.42f && dy > -0.35f && dy < 0.55f && Mathf.Abs(dy - (0.35f - ax * 1.2f)) < 0.13f);
                    bool stem = (ax < 0.08f && dy > -0.62f && dy < 0.25f);
                    bool orb = (Mathf.Sqrt(dx * dx + (dy - 0.18f) * (dy - 0.18f)) < 0.22f);
                    if (crest || stem || orb) c = ivory;
                    t.SetPixel(x, y, c);
                }
            }
            t.Apply(false, false);
            return t;
        }

        private static Texture2D BuildRankRingTexture()
        {
            const int s = 128;
            Texture2D t = MakeTex(s, s);
            float half = (s - 1) * 0.5f;

            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    Color c = Color.clear;

                    if (r < 0.66f)
                    {
                        c = new Color(0.28f, 0.30f, 0.34f, 0.82f);
                        if (r > 0.58f) c = new Color(0.86f, 0.88f, 0.92f, 0.92f);
                    }
                    else
                    {
                        // Destiny-style left/right wing brackets around the circle
                        float ax = Mathf.Abs(dx);
                        float ay = Mathf.Abs(dy);
                        if (ax > 0.70f && ax < 0.96f && ay < 0.34f && (ax - ay * 0.65f) > 0.68f)
                        {
                            c = new Color(0.86f, 0.88f, 0.92f, 0.88f);
                        }
                    }
                    t.SetPixel(x, y, c);
                }
            }
            t.Apply(false, false);
            return t;
        }

        private static Texture2D BuildDiamondTexture(Color primary, Color secondary, int sigilType)
        {
            const int s = 160;
            Texture2D t = MakeTex(s, s);
            float half = (s - 1) * 0.5f;

            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float manhattan = Mathf.Abs(dx) + Mathf.Abs(dy);

                    if (manhattan > 0.98f)
                    {
                        t.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    // Outer metallic border
                    if (manhattan > 0.90f)
                    {
                        t.SetPixel(x, y, Color.Lerp(secondary, Color.white, 0.45f));
                        continue;
                    }
                    if (manhattan > 0.85f)
                    {
                        t.SetPixel(x, y, new Color(0.08f, 0.08f, 0.10f, 0.95f));
                        continue;
                    }

                    // Gradient fiery/void/arc fill
                    float grad = Mathf.Clamp01((dy + 0.85f) / 1.7f);
                    Color fill = Color.Lerp(primary, secondary, grad);
                    float edgeDark = Mathf.SmoothStep(0.45f, 0.85f, manhattan) * 0.28f;
                    fill = Color.Lerp(fill, Color.black, edgeDark);

                    // Center elemental sigil
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    bool sigil = false;
                    if (sigilType == 0)
                    {
                        // Solar flame teardrop
                        float flame = Mathf.Sqrt(dx * dx * 1.9f + (dy + 0.08f) * (dy + 0.08f));
                        sigil = (flame < 0.34f && dy > -0.38f) || (Mathf.Abs(dx) < (0.32f - dy * 0.55f) && dy >= 0f && dy < 0.46f);
                        if (Mathf.Sqrt(dx * dx * 2.2f + (dy + 0.12f) * (dy + 0.12f)) < 0.14f) sigil = false;
                    }
                    else if (sigilType == 1)
                    {
                        // Void singularity ring + core
                        sigil = (r > 0.20f && r < 0.34f) || (r < 0.11f);
                    }
                    else
                    {
                        // Arc lightning bolt
                        sigil = (Mathf.Abs(dx - dy * 0.45f) < 0.10f && Mathf.Abs(dy) < 0.42f)
                             || (Mathf.Abs(dx + dy * 0.35f) < 0.08f && Mathf.Abs(dy) < 0.28f);
                    }

                    if (sigil) fill = Color.Lerp(fill, Color.white, 0.88f);
                    t.SetPixel(x, y, fill);
                }
            }
            t.Apply(false, false);
            return t;
        }

        private static Texture2D BuildRadialGlowTexture(int w, int h, Color col)
        {
            Texture2D t = MakeTex(w, h);
            for (int y = 0; y < h; y++)
            {
                float dy = (y / (float)(h - 1) - 0.5f) * 2f;
                for (int x = 0; x < w; x++)
                {
                    float dx = (x / (float)(w - 1) - 0.5f) * 2f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a;
                    t.SetPixel(x, y, new Color(col.r, col.g, col.b, a));
                }
            }
            t.Apply(false, false);
            return t;
        }

        private static Texture2D[] BuildWeaponIcons()
        {
            Texture2D[] arr = new Texture2D[4];
            Color[] accents = { AstralTeal, new Color(0.75f, 0.40f, 1.0f), new Color(1.0f, 0.62f, 0.18f), new Color(0.36f, 0.84f, 1.0f) };
            for (int i = 0; i < 4; i++)
            {
                arr[i] = BuildGunSilhouette(i, accents[i]);
            }
            return arr;
        }

        private static Texture2D BuildGunSilhouette(int kind, Color accent)
        {
            const int w = 96;
            const int h = 64;
            Texture2D t = MakeTex(w, h);
            Color body = new Color(0.84f, 0.86f, 0.90f, 0.96f);
            Color dark = new Color(0.26f, 0.28f, 0.34f, 0.95f);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    // Rotate coordinate slightly (-22 deg) for classic Destiny angled weapon tile look
                    float cx = x - w * 0.5f;
                    float cy = y - h * 0.5f;
                    float rx = cx * 0.92f + cy * 0.38f + w * 0.5f;
                    float ry = -cx * 0.38f + cy * 0.92f + h * 0.5f;

                    Color c = Color.clear;
                    if (kind == 0) // Pulse Rifle
                    {
                        if (rx > 12 && rx < 86 && ry > 28 && ry < 40) c = body;
                        if (rx > 28 && rx < 56 && ry > 40 && ry < 46) c = accent; // scope
                        if (rx > 24 && rx < 34 && ry > 14 && ry < 28) c = dark;   // grip
                        if (rx > 50 && rx < 60 && ry > 16 && ry < 28) c = dark;   // mag
                    }
                    else if (kind == 1) // Hand Cannon
                    {
                        if (rx > 22 && rx < 80 && ry > 30 && ry < 43) c = body;
                        if (rx > 36 && rx < 54 && ry > 28 && ry < 41) c = accent; // void cylinder
                        if (rx > 22 && rx < 34 && ry > 12 && ry < 30) c = dark;   // grip
                    }
                    else if (kind == 2) // Solar Auto Rifle
                    {
                        if (rx > 10 && rx < 88 && ry > 29 && ry < 41) c = body;
                        if (rx > 54 && rx < 76 && ry > 34 && ry < 38) c = accent; // barrel vent
                        if (rx > 24 && rx < 34 && ry > 14 && ry < 29) c = dark;
                        if (rx > 46 && rx < 58 && ry > 12 && ry < 29) c = dark;   // curved mag
                    }
                    else // Arc Scatter Shotgun
                    {
                        if (rx > 12 && rx < 86 && ry > 31 && ry < 43) c = body;
                        if (rx > 42 && rx < 80 && ry > 25 && ry < 31) c = accent; // underbarrel pump
                        if (rx > 16 && rx < 30 && ry > 18 && ry < 31) c = dark;   // stock
                    }
                    t.SetPixel(x, y, c);
                }
            }
            t.Apply(false, false);
            return t;
        }

        private static Texture2D[] BuildGearIcons()
        {
            Texture2D[] arr = new Texture2D[5];
            Color[] accents = { ExoticGold, LegendaryPurple, LegendaryPurple, LegendaryPurple, AstralTeal };
            for (int i = 0; i < 5; i++)
            {
                arr[i] = BuildGearSilhouette(i, accents[i]);
            }
            return arr;
        }

        private static Texture2D BuildGearSilhouette(int slot, Color accent)
        {
            const int s = 72;
            Texture2D t = MakeTex(s, s);
            float half = (s - 1) * 0.5f;
            Color metal = new Color(0.82f, 0.84f, 0.88f, 0.95f);

            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float ax = Mathf.Abs(dx);
                    Color c = Color.clear;

                    if (slot == 0) // Helmet
                    {
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        if (r < 0.62f && dy > -0.52f) c = metal;
                        if (ax < 0.42f && dy > -0.10f && dy < 0.16f) c = accent; // visor
                    }
                    else if (slot == 1) // Gauntlets
                    {
                        if (ax > 0.14f && ax < 0.56f && dy > -0.55f && dy < 0.55f) c = metal;
                        if (ax > 0.20f && ax < 0.50f && dy > 0.10f && dy < 0.28f) c = accent;
                    }
                    else if (slot == 2) // Chest
                    {
                        if (ax < 0.58f && dy > -0.58f && dy < 0.54f && (ax < 0.42f || dy > 0.10f)) c = metal;
                        if (ax < 0.16f && dy > -0.10f && dy < 0.34f) c = accent;
                    }
                    else if (slot == 3) // Boots
                    {
                        if (ax > 0.10f && ax < 0.48f && dy > -0.58f && dy < 0.56f) c = metal;
                        if (ax > 0.10f && ax < 0.58f && dy > -0.58f && dy < -0.34f) c = accent;
                    }
                    else // Apex Relic / Vault diamond
                    {
                        float m = ax + Mathf.Abs(dy);
                        if (m < 0.66f) c = metal;
                        if (m < 0.34f) c = accent;
                    }
                    t.SetPixel(x, y, c);
                }
            }
            t.Apply(false, false);
            return t;
        }

        private static Texture2D[] BuildStatIcons()
        {
            Texture2D[] arr = new Texture2D[6];
            for (int i = 0; i < 6; i++)
            {
                const int s = 32;
                Texture2D t = MakeTex(s, s);
                float half = (s - 1) * 0.5f;
                for (int y = 0; y < s; y++)
                {
                    for (int x = 0; x < s; x++)
                    {
                        float dx = (x - half) / half;
                        float dy = (y - half) / half;
                        float ax = Mathf.Abs(dx);
                        float ay = Mathf.Abs(dy);
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        bool on = false;

                        if (i == 0) on = Mathf.Abs(dy - (0.35f - ax * 1.1f)) < 0.22f && ax < 0.68f; // Mobility chevron
                        else if (i == 1) on = (ax < 0.62f && dy > -0.68f && dy < 0.62f) && (ax > 0.40f || dy > 0.42f || dy < -0.42f || r < 0.24f); // Resilience shield
                        else if (i == 2) on = (ax < 0.22f && ay < 0.66f) || (ay < 0.22f && ax < 0.66f); // Recovery cross
                        else if (i == 3) on = (r < 0.54f && r > 0.26f) || (ax < 0.14f && dy > 0.38f && dy < 0.78f); // Discipline grenade
                        else if (i == 4) on = (r < 0.66f && r > 0.46f) || r < 0.22f; // Intellect orb
                        else on = (ax < 0.52f && ay < 0.46f) && (dy > -0.20f || ax < 0.32f); // Strength fist

                        t.SetPixel(x, y, on ? Color.white : Color.clear);
                    }
                }
                t.Apply(false, false);
                arr[i] = t;
            }
            return arr;
        }
    }
}
