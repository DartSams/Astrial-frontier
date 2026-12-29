using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    public class PrototypeHUD : MonoBehaviour
    {
        private PlayerController _player;
        private ExoticWeaponController _weapon;
        private SkillTreeManager _skillTree;
        private FateWheelGambling _fateWheel;
        private CrystalBeastBoss _boss;
        private CrystalStalkerEnemy[] _stalkers;
        private float _nextStalkerScanTime;

        private struct DamageNumber
        {
            public Vector3 worldPos;
            public float amount;
            public bool isCrit;
            public float spawnTime;
            public float driftX;
            public float tiltDeg;
        }
        private static readonly List<DamageNumber> _damageNumbers = new List<DamageNumber>(40);

        // Hitmarker & Part-Break banner state
        private static float _manualHitTime = -10f;
        private static bool _manualHitCrit;
        private static string _partBreakTitle = string.Empty;
        private static float _partBreakTime = -10f;

        public static void SpawnDamageNumber(Vector3 worldPos, float amount, bool isCrit)
        {
            if (_damageNumbers.Count > 44) _damageNumbers.RemoveAt(0);
            _damageNumbers.Add(new DamageNumber
            {
                worldPos = worldPos + Vector3.up * 0.25f,
                amount = amount,
                isCrit = isCrit,
                spawnTime = Time.time,
                driftX = Random.Range(-22f, 22f),
                tiltDeg = isCrit ? Random.Range(-9f, -4f) : Random.Range(-5f, 5f)
            });
            NotifyHit(isCrit);
            PersonaAudioDirector.NotifyCombatAction();
        }

        public static void NotifyHit(bool isCrit)
        {
            _manualHitTime = Time.time;
            _manualHitCrit = isCrit;
        }

        public static void TriggerPartBreakBanner(string partName)
        {
            _partBreakTitle = string.IsNullOrEmpty(partName) ? "MONSTER PART SHATTERED" : partName.ToUpperInvariant();
            _partBreakTime = Time.time;
        }

        private ExtractionBeacon _beacon;

        private float _vw = 1600f;
        private float _vh = 900f;
        private float _scale = 1f;

        // Animated delayed damage-drain trails (AAA combat feel)
        private float _playerTrailRatio = 1f;
        private float _playerLastRatio = 1f;
        private float _playerTrailHoldUntil;

        private float _bossTrailRatio = 1f;
        private float _bossLastRatio = 1f;
        private float _bossTrailHoldUntil;
        private bool _bossWasDead;
        private float _bossDeathTime = -100f;
        private readonly Dictionary<BreakableBossPart, bool> _seenBrokenParts = new Dictionary<BreakableBossPart, bool>();

        // Fate wheel spin animation state (visual only)
        private string _lastSeenResult;
        private float _spinStartTime = -10f;
        private int _lastWheelTickStep = -1;
        private bool _wheelOutcomePlayed = true;
        private Vector2 _fateScroll;

        private void Awake()
        {
            _player = GetComponent<PlayerController>();
            _weapon = GetComponent<ExoticWeaponController>();
            _skillTree = GetComponent<SkillTreeManager>();
            _fateWheel = GetComponent<FateWheelGambling>();
        }

        private void Start()
        {
            RefreshSceneRefs();
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            float now = Time.time;

            // Player delayed damage-drain trail
            if (_player != null && _player.maxHealth > 0f)
            {
                float hpRatio = Mathf.Clamp01(_player.currentHealth / _player.maxHealth);
                if (hpRatio < _playerLastRatio - 0.001f)
                {
                    _playerTrailHoldUntil = now + 0.38f;
                }
                else if (hpRatio > _playerTrailRatio)
                {
                    _playerTrailRatio = hpRatio;
                }
                _playerLastRatio = hpRatio;

                if (now >= _playerTrailHoldUntil && _playerTrailRatio > hpRatio)
                {
                    _playerTrailRatio = Mathf.MoveTowards(_playerTrailRatio, hpRatio, dt * 0.58f);
                }
            }

            // Boss delayed damage-drain trail & part-break detection
            if (_boss != null && _boss.maxHealth > 0f)
            {
                float bRatio = _boss.isDead ? 0f : Mathf.Clamp01(_boss.currentHealth / _boss.maxHealth);
                if (bRatio < _bossLastRatio - 0.001f)
                {
                    _bossTrailHoldUntil = now + 0.42f;
                }
                else if (bRatio > _bossTrailRatio)
                {
                    _bossTrailRatio = bRatio;
                }
                _bossLastRatio = bRatio;

                if (now >= _bossTrailHoldUntil && _bossTrailRatio > bRatio)
                {
                    _bossTrailRatio = Mathf.MoveTowards(_bossTrailRatio, bRatio, dt * 0.48f);
                }

                if (_boss.isDead && !_bossWasDead)
                {
                    _bossWasDead = true;
                    _bossDeathTime = now;
                }
                else if (!_boss.isDead && _bossWasDead)
                {
                    _bossWasDead = false;
                }

                if (_boss.breakableParts != null)
                {
                    for (int i = 0; i < _boss.breakableParts.Count; i++)
                    {
                        BreakableBossPart p = _boss.breakableParts[i];
                        if (p == null) continue;
                        bool prev;
                        if (!_seenBrokenParts.TryGetValue(p, out prev))
                        {
                            _seenBrokenParts[p] = p.isBroken;
                        }
                        else if (!prev && p.isBroken)
                        {
                            _seenBrokenParts[p] = true;
                            TriggerPartBreakBanner(p.partDisplayName);
                        }
                        else if (prev && !p.isBroken)
                        {
                            _seenBrokenParts[p] = false;
                        }
                    }
                }
            }
        }

        public void ForceRefreshSceneRefs()
        {
            _boss = null;
            _beacon = null;
            _stalkers = null;
            _nextStalkerScanTime = 0f;
            _seenBrokenParts.Clear();
            _bossWasDead = false;
            _bossTrailRatio = 1f;
            _bossLastRatio = 1f;
            RefreshSceneRefs();
        }

        private void RefreshSceneRefs()
        {
#if UNITY_2023_1_OR_NEWER
            if (_boss == null) _boss = FindFirstObjectByType<CrystalBeastBoss>();
            if (_beacon == null) _beacon = FindFirstObjectByType<ExtractionBeacon>();
#else
            if (_boss == null) _boss = FindObjectOfType<CrystalBeastBoss>();
            if (_beacon == null) _beacon = FindObjectOfType<ExtractionBeacon>();
#endif
        }

        // ==================================================================
        // IN-GAME HUD — Destiny 2-inspired anchor layout (screen-pixel space)
        //
        // One scale factor drives every size:
        //   s   = clamp(min(Screen.width / 1920, Screen.height / 1080), 0.65, 1.35)
        //   pad = 28 * s
        //
        //   TOP-LEFT      Objective tracker
        //   TOP-CENTER    Boss bar; message stack (part break / extraction / notices) below it,
        //                 always clear of the mission banner drawn by ExpeditionFlowManager
        //   BOTTOM-LEFT   Shield + health, super bar, 3 ability tiles
        //   BOTTOM-RIGHT  Weapon name, mag / reserve, [1]-[4] selector
        //   MID-RIGHT     Loot pickup feed (above the weapon block)
        //   BOTTOM-CENTER One-line controls hint (auto-hides when narrow or crowded)
        //   CENTER        Crosshair, hitmarker, damage numbers, waypoint
        // ==================================================================

        private float _s = 1f;
        private float _sw = 1920f;
        private float _sh = 1080f;
        private float _pad = 28f;

        // Recorded zone rectangles (screen px) used to keep floating elements from colliding.
        private Rect _zoneObjective;
        private Rect _zoneBoss;
        private Rect _zoneMessages;
        private Rect _zoneBottomLeft;
        private Rect _zoneBottomRight;
        private Rect _zoneLoot;
        private Rect _zoneControls;

        private struct LootToast
        {
            public string title;
            public string sub;
            public Color accent;
            public float time;
        }
        private readonly List<LootToast> _lootToasts = new List<LootToast>(6);
        private string _seenNotification;
        private float _seenNotificationExpire = -1f;
        private string _centerNotice;
        private float _centerNoticeExpire = -1f;

        private static readonly Color SlateBacking = new Color(10f / 255f, 14f / 255f, 22f / 255f, 0.58f);
        private static readonly Color MutedGold = new Color(0.86f, 0.72f, 0.44f, 1f);
        private static readonly Color Silver = new Color(0.74f, 0.78f, 0.84f, 1f);

        private float U(float v) { return v * _s; }
        private static int FS(float v, float s) { return Mathf.Max(7, Mathf.RoundToInt(v * s)); }
        private int F(float v) { return FS(v, _s); }

        private void BeginHudSpace()
        {
            _sw = Mathf.Max(1f, Screen.width);
            _sh = Mathf.Max(1f, Screen.height);
            _s = Mathf.Clamp(Mathf.Min(_sw / 1920f, _sh / 1080f), 0.65f, 1.35f);
            _pad = 28f * _s;
            _arrowScale = _s;
            _zoneObjective = _zoneBoss = _zoneMessages = _zoneBottomLeft = _zoneBottomRight = _zoneLoot = _zoneControls = Rect.zero;
        }

        /// <summary>Top edge (screen px) of the mission banner drawn by ExpeditionFlowManager (its own 1600x900 scaled space).</summary>
        private static float MissionBannerTopScreen(out float themeScale)
        {
            float sw = Mathf.Max(1f, Screen.width);
            float sh = Mathf.Max(1f, Screen.height);
            float st = Mathf.Min(sw / AstralUITheme.RefWidth, sh / 900f);
            st = Mathf.Clamp(st, 0.3f, 4f);
            if (AstralUITheme.RefWidth * st > sw) st = sw / AstralUITheme.RefWidth;
            if (900f * st > sh) st = sh / 900f;
            themeScale = st;
            float vh = sh / st;
            return (AstralUITheme.SafeY(vh) + 86f) * st;
        }

        private static bool IsLootNotification(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return false;
            return msg.StartsWith("Picked up", System.StringComparison.OrdinalIgnoreCase)
                || msg.StartsWith("Harvested", System.StringComparison.OrdinalIgnoreCase);
        }

        private void TrackNotifications()
        {
            if (_player == null) return;
            string msg = _player.ActiveNotification;
            float exp = _player.NotificationExpireTime;
            if (msg == _seenNotification && Mathf.Approximately(exp, _seenNotificationExpire)) return;
            _seenNotification = msg;
            _seenNotificationExpire = exp;

            if (string.IsNullOrEmpty(msg)) return;
            if (IsLootNotification(msg))
            {
                LootToast t = new LootToast { time = Time.unscaledTime, accent = AstralUITheme.Gold };
                string body = msg.TrimEnd('!');
                if (body.StartsWith("Picked up", System.StringComparison.OrdinalIgnoreCase))
                {
                    body = body.Substring("Picked up".Length).Trim();
                    string rarity = string.Empty;
                    if (body.StartsWith("["))
                    {
                        int close = body.IndexOf(']');
                        if (close > 0)
                        {
                            rarity = body.Substring(1, close - 1).Trim();
                            body = body.Substring(close + 1).Trim();
                        }
                    }
                    t.title = body.ToUpperInvariant();
                    t.sub = string.IsNullOrEmpty(rarity) ? "LOOT ACQUIRED" : rarity.ToUpperInvariant() + "  //  LOOT ACQUIRED";
                    t.accent = RarityColor(rarity);
                }
                else
                {
                    int bang = body.IndexOf('!');
                    string head = bang > 0 ? body.Substring(0, bang) : body;
                    if (head.StartsWith("Harvested", System.StringComparison.OrdinalIgnoreCase)) head = head.Substring("Harvested".Length).Trim();
                    t.title = head.ToUpperInvariant();
                    t.sub = "MONSTER PART  //  CARRIED";
                    t.accent = AstralUITheme.Violet;
                }
                if (_lootToasts.Count >= 4) _lootToasts.RemoveAt(0);
                _lootToasts.Add(t);
            }
            else
            {
                _centerNotice = msg;
                _centerNoticeExpire = exp;
            }
        }

        private static Color RarityColor(string rarity)
        {
            switch ((rarity ?? string.Empty).ToUpperInvariant())
            {
                case "UNCOMMON": return InventoryItem.GetRarityColor(LootRarity.Uncommon);
                case "RARE": return InventoryItem.GetRarityColor(LootRarity.Rare);
                case "EXOTIC": return InventoryItem.GetRarityColor(LootRarity.Exotic);
                case "ASTRAL": return InventoryItem.GetRarityColor(LootRarity.Astral);
                case "COMMON": return InventoryItem.GetRarityColor(LootRarity.Common);
                default: return AstralUITheme.Gold;
            }
        }

        private void OnGUI()
        {
            if (GameMenuManager.Instance != null && GameMenuManager.Instance.CurrentState == GameState.MainMenu)
            {
                return;
            }

            if (_player == null) return;
            if (_boss == null || _beacon == null) RefreshSceneRefs();

            TrackNotifications();

            bool isPaused = GameMenuManager.Instance != null && GameMenuManager.Instance.CurrentState == GameState.Paused;
            bool fateOpen = _fateWheel != null && _fateWheel.isOpen;
            bool skillOpen = _skillTree != null && _skillTree.isOpen;
            bool menuOpen = isPaused
                || fateOpen
                || skillOpen
                || InventoryUI.IsOpen
                || ControlsMenuUI.IsOpen
                || ExpeditionFlowManager.IsVictoryModalOpen
                || _player.IsAnyOverlayOpen();

            // Every in-game HUD element hides completely while any menu / overlay / modal is open.
            if (!menuOpen)
            {
                Matrix4x4 prevMatrix = GUI.matrix;
                GUI.matrix = Matrix4x4.identity;
                Color prevColor = GUI.color;
                GUI.color = Color.white;

                BeginHudSpace();

                DrawWorldEnemyHealthBars();
                DrawFloatingDamageNumbers();
                DrawDamageVignette();

                DrawObjectiveTracker();
                DrawBossBar();
                DrawTopCenterMessages();

                DrawPlayerStatus();
                DrawWeaponCluster();
                DrawLootFeed();
                DrawControlsStrip();

                DrawObjectiveWaypoint();

                if (!_player.isDead) DrawCrosshair();
                if (_player.isDead) DrawDeathBanner();

                GUI.color = prevColor;
                GUI.matrix = prevMatrix;
            }

            // Full-screen overlays are drawn by this component, in the shared 1600x900 theme space.
            if (fateOpen || skillOpen)
            {
                _scale = AstralUITheme.BeginScaledGUI(out _vw, out _vh);
                if (fateOpen) DrawFateWheelOverlay();
                else DrawSkillTreeOverlay();
                AstralUITheme.EndScaledGUI();
            }
        }

        /// <summary>World point -> screen GUI coordinates (origin top-left). Returns false if behind camera.</summary>
        private bool WorldToVirtual(Camera cam, Vector3 world, out float vx, out float vy)
        {
            Vector3 sp = cam.WorldToScreenPoint(world);
            vx = 0f; vy = 0f;
            if (sp.z <= 0.2f) return false;
            vx = sp.x; vy = Screen.height - sp.y;
            return true;
        }

        private static void DrawShadowedText(Rect rect, string text, int size, Color color, TextAnchor align, bool bold = true)
        {
            Color shadow = new Color(0f, 0f, 0f, color.a * 0.78f);
            AstralUITheme.DrawText(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), text, size, shadow, align, bold);
            AstralUITheme.DrawText(rect, text, size, color, align, bold);
        }

        private static void DrawShadowedTracked(Rect rect, string text, int size, Color color, float spacing, TextAnchor align, bool bold = true)
        {
            Color shadow = new Color(0f, 0f, 0f, color.a * 0.75f);
            AstralUITheme.DrawTracked(new Rect(rect.x + 1.2f, rect.y + 1.2f, rect.width, rect.height), text, size, shadow, spacing, align, bold);
            AstralUITheme.DrawTracked(rect, text, size, color, spacing, align, bold);
        }

        private static void DrawDiamond(Vector2 center, float size, Color fill, Color border, bool hollow)
        {
            Matrix4x4 prev = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, center);
            Rect r = new Rect(center.x - size * 0.5f, center.y - size * 0.5f, size, size);
            if (!hollow)
            {
                AstralUITheme.Fill(r, fill);
            }
            else
            {
                AstralUITheme.Fill(r, AstralUITheme.WithAlpha(AstralUITheme.Obsidian, 0.55f));
            }
            AstralUITheme.DrawBorder(r, border, hollow ? 1.5f : 1.2f);
            GUI.matrix = prev;
        }

        /// <summary>Largest font size &lt;= size whose (tracked) width fits maxWidth.</summary>
        private static int FitTracked(string text, int size, float tracking, float maxWidth, bool bold)
        {
            int s = size;
            while (s > 7 && AstralUITheme.MeasureTracked(text, s, tracking, bold) > maxWidth) s--;
            return s;
        }

        private static int FitText(string text, int size, float maxWidth, bool bold)
        {
            if (string.IsNullOrEmpty(text)) return size;
            AstralUITheme.EnsureStyles();
            GUIStyle st = AstralUITheme.Label;
            int s = size;
            while (s > 7)
            {
                st.fontSize = s;
                st.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
                if (st.CalcSize(new GUIContent(text)).x <= maxWidth) break;
                s--;
            }
            return s;
        }

        private static float TextWidth(string text, int size, bool bold)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            AstralUITheme.EnsureStyles();
            GUIStyle st = AstralUITheme.Label;
            st.fontSize = size;
            st.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            return st.CalcSize(new GUIContent(text)).x;
        }

        private void DrawDamageVignette()
        {
            float a = Mathf.Clamp01(_player.hurtFlashAlpha);
            if (_player.isDead) a = Mathf.Max(a, 0.55f);
            if (a <= 0.001f) return;

            float w = _sw;
            float h = _sh;
            float edge = Mathf.Lerp(40f, 130f, a) * _s;
            int steps = 10;
            for (int i = 0; i < steps; i++)
            {
                float f = 1f - (i / (float)steps);
                float alpha = a * 0.16f * f * f * steps * 0.35f;
                Color c = new Color(0.88f, 0.06f, 0.10f, Mathf.Clamp01(alpha));
                float inset = (edge / steps) * i;
                float thick = edge / steps + 1f;
                AstralUITheme.Fill(new Rect(0f, inset, w, thick), c);
                AstralUITheme.Fill(new Rect(0f, h - inset - thick, w, thick), c);
                AstralUITheme.Fill(new Rect(inset, 0f, thick, h), c);
                AstralUITheme.Fill(new Rect(w - inset - thick, 0f, thick, h), c);
            }
        }

        private void DrawDeathBanner()
        {
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_player.DeathElapsed / 0.6f));
            float w = Mathf.Min(U(600f), _sw - _pad * 2f);
            float h = U(110f);
            float x = (_sw - w) * 0.5f;
            float y = _sh * 0.38f;

            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, fade);
            AstralUITheme.Fill(new Rect(x, y, w, h), new Color(10f / 255f, 14f / 255f, 22f / 255f, 0.86f));
            AstralUITheme.Fill(new Rect(x, y, w, U(2f)), AstralUITheme.Coral);
            AstralUITheme.DrawBorder(new Rect(x, y, w, h), new Color(1f, 1f, 1f, 0.12f), 1f);
            AstralUITheme.DrawTracked(new Rect(x, y + U(14f), w, U(16f)), "GUARDIAN DOWN", F(11), AstralUITheme.Coral, U(3f), TextAnchor.MiddleCenter, true);
            string lost = "SIGNAL LOST  —  CARRIED LOOT LOST";
            AstralUITheme.DrawTracked(new Rect(x, y + U(32f), w, U(34f)), lost, FitTracked(lost, F(22), U(3f), w - U(24f), true), AstralUITheme.HealthWhite, U(3f), TextAnchor.MiddleCenter, true);

            float remain = Mathf.Max(0f, _player.DeathDuration - _player.DeathElapsed);
            AstralUITheme.DrawText(new Rect(x, y + U(72f), w, U(24f)), $"Respawning at the Landing Outpost in {remain:F1}s", F(13), AstralUITheme.Slate, TextAnchor.MiddleCenter);
            GUI.color = prev;
        }

        // ------------------------------------------------------------------
        // Center Reticle & Hitmarker
        // ------------------------------------------------------------------
        private void DrawCrosshair()
        {
            float cx = _sw * 0.5f;
            float cy = _sh * 0.5f;
            float s = _s;

            float moveSpeed = _player.CurrentHorizontalVelocity.magnitude;
            float moveExpand = Mathf.Clamp(moveSpeed * 1.05f, 0f, 11f) * s;
            float bloomExpand = (_weapon != null ? _weapon.RecoilBloom * 14f : 0f) * s;
            float baseGap = (_player.IsADS ? 4.5f : 8.5f) * s;
            float gap = baseGap + (_player.IsADS ? (moveExpand * 0.25f + bloomExpand * 0.4f) : (moveExpand + bloomExpand));
            float len = (_player.IsADS ? 7f : 9f) * s;

            Color col = (_weapon != null && _weapon.isOvercharged) ? AstralUITheme.Gold : new Color(0.95f, 0.99f, 1f, 0.92f);
            Color shadow = new Color(0f, 0f, 0f, 0.55f);
            float t1 = Mathf.Max(1.5f, 1.7f * s);
            float o = 1f * s;

            AstralUITheme.Fill(new Rect(cx - 2f * s, cy - 2f * s, 4f * s, 4f * s), shadow);
            AstralUITheme.Fill(new Rect(cx - gap - len - o, cy - t1 * 0.5f - o, len + 2f * o, t1 + 2f * o), shadow);
            AstralUITheme.Fill(new Rect(cx + gap - o, cy - t1 * 0.5f - o, len + 2f * o, t1 + 2f * o), shadow);
            AstralUITheme.Fill(new Rect(cx - t1 * 0.5f - o, cy - gap - len - o, t1 + 2f * o, len + 2f * o), shadow);
            AstralUITheme.Fill(new Rect(cx - t1 * 0.5f - o, cy + gap - o, t1 + 2f * o, len + 2f * o), shadow);

            float dot = 2.5f * s;
            AstralUITheme.Fill(new Rect(cx - dot * 0.5f, cy - dot * 0.5f, dot, dot), col);
            AstralUITheme.Fill(new Rect(cx - gap - len, cy - t1 * 0.5f, len, t1), col);
            AstralUITheme.Fill(new Rect(cx + gap, cy - t1 * 0.5f, len, t1), col);
            AstralUITheme.Fill(new Rect(cx - t1 * 0.5f, cy - gap - len, t1, len), col);
            AstralUITheme.Fill(new Rect(cx - t1 * 0.5f, cy + gap, t1, len), col);

            // Brief hitmarker ticks: white on a normal hit, gold on a crit / weak point.
            float wHitTime = _weapon != null ? _weapon.LastHitMarkerTime : -10f;
            bool useWeaponHit = wHitTime >= _manualHitTime;
            float hitTime = useWeaponHit ? wHitTime : _manualHitTime;
            bool isCrit = useWeaponHit ? (_weapon != null && _weapon.LastHitWasCrit) : _manualHitCrit;

            const float hmDuration = 0.22f;
            float elapsed = Time.time - hitTime;
            if (elapsed >= 0f && elapsed < hmDuration)
            {
                float t = elapsed / hmDuration;
                float alpha = 1f - (t * t);
                float pop = Mathf.Lerp(1.32f, 1.0f, Mathf.Clamp01(t * 4f));

                Color hmCol = isCrit
                    ? new Color(1f, 0.84f, 0.16f, alpha)
                    : new Color(1f, 1f, 1f, alpha);
                Color hmShadow = new Color(0f, 0f, 0f, alpha * 0.65f);

                float hmGap = (isCrit ? 6.5f : 5f) * pop * s;
                float hmLen = (isCrit ? 12.5f : 9f) * pop * s;
                float thick = Mathf.Max(1.5f, (isCrit ? 2.6f : 2.1f) * s);

                Matrix4x4 prevMat = GUI.matrix;
                GUIUtility.RotateAroundPivot(45f, new Vector2(cx, cy));

                AstralUITheme.Fill(new Rect(cx - hmGap - hmLen - o, cy - thick * 0.5f - o, hmLen + 2f * o, thick + 2f * o), hmShadow);
                AstralUITheme.Fill(new Rect(cx + hmGap - o, cy - thick * 0.5f - o, hmLen + 2f * o, thick + 2f * o), hmShadow);
                AstralUITheme.Fill(new Rect(cx - thick * 0.5f - o, cy - hmGap - hmLen - o, thick + 2f * o, hmLen + 2f * o), hmShadow);
                AstralUITheme.Fill(new Rect(cx - thick * 0.5f - o, cy + hmGap - o, thick + 2f * o, hmLen + 2f * o), hmShadow);

                AstralUITheme.Fill(new Rect(cx - hmGap - hmLen, cy - thick * 0.5f, hmLen, thick), hmCol);
                AstralUITheme.Fill(new Rect(cx + hmGap, cy - thick * 0.5f, hmLen, thick), hmCol);
                AstralUITheme.Fill(new Rect(cx - thick * 0.5f, cy - hmGap - hmLen, thick, hmLen), hmCol);
                AstralUITheme.Fill(new Rect(cx - thick * 0.5f, cy + hmGap, thick, hmLen), hmCol);

                if (isCrit)
                {
                    float g2 = hmGap + hmLen + 4.5f * s;
                    float l2 = 6.5f * pop * s;
                    float e = 1.8f * s;
                    Color c2 = new Color(1f, 0.94f, 0.55f, alpha * 0.85f);
                    AstralUITheme.Fill(new Rect(cx - g2 - l2, cy - e * 0.5f, l2, e), c2);
                    AstralUITheme.Fill(new Rect(cx + g2, cy - e * 0.5f, l2, e), c2);
                    AstralUITheme.Fill(new Rect(cx - e * 0.5f, cy - g2 - l2, e, l2), c2);
                    AstralUITheme.Fill(new Rect(cx - e * 0.5f, cy + g2, e, l2), c2);
                }

                GUI.matrix = prevMat;
            }
        }

        // ------------------------------------------------------------------
        // 3D Objective Waypoint (floating diamond + distance, edge-clamped arrow)
        // ------------------------------------------------------------------
        private void DrawObjectiveWaypoint()
        {
            if (_player == null || _player.isDead) return;
            Camera cam = Camera.main != null ? Camera.main : _player.playerCamera;
            if (cam == null) return;

            Vector3 targetWorld = Vector3.zero;
            string label = string.Empty;
            Color accent = AstralUITheme.Cyan;
            bool hasObjective = false;

            if (ExpeditionFlowManager.Instance != null)
            {
                hasObjective = ExpeditionFlowManager.Instance.TryGetObjectiveWorldPosition(out targetWorld, out label, out accent);
            }
            else if (_boss != null && !_boss.isDead)
            {
                targetWorld = _boss.transform.position + Vector3.up * 4.6f;
                label = "ASCENDANT KNIGHT";
                accent = AstralUITheme.Cyan;
                hasObjective = true;
            }
            else if (_beacon != null)
            {
                targetWorld = _beacon.transform.position + Vector3.up * 3.6f;
                label = _beacon.IsExtracting ? "HOLD ZONE" : "EXTRACT";
                accent = AstralUITheme.Gold;
                hasObjective = true;
            }

            if (!hasObjective) return;

            Vector3 pp = _player.transform.position;
            int distInt = Mathf.Max(0, Mathf.RoundToInt(Vector2.Distance(new Vector2(pp.x, pp.z), new Vector2(targetWorld.x, targetWorld.z))));

            Vector3 sp = cam.WorldToScreenPoint(targetWorld);
            bool behind = sp.z <= 0.1f;

            Vector2 center = new Vector2(_sw * 0.5f, _sh * 0.5f);
            float vx;
            float vy;
            if (!behind)
            {
                vx = sp.x;
                vy = Screen.height - sp.y;
            }
            else
            {
                Vector2 v = new Vector2(Screen.width - sp.x, sp.y);
                Vector2 dir = v - center;
                if (dir.sqrMagnitude < 0.001f) dir = Vector2.down;
                dir.Normalize();
                vx = center.x + dir.x * _sw;
                vy = center.y + dir.y * _sh;
            }

            // Safe rectangle for the marker centre: leaves room for the diamond, arrow and labels,
            // and stays above the bottom combat clusters.
            float sideRoom = U(104f);
            float topRoom = U(40f);
            float bottomRoom = U(64f);
            float left = _pad + sideRoom;
            float right = _sw - _pad - sideRoom;
            float top = _pad + topRoom;
            float clusterTop = _sh;
            if (_zoneBottomLeft.height > 0f) clusterTop = Mathf.Min(clusterTop, _zoneBottomLeft.y);
            if (_zoneBottomRight.height > 0f) clusterTop = Mathf.Min(clusterTop, _zoneBottomRight.y);
            float bottom = Mathf.Min(_sh - _pad - bottomRoom, clusterTop - bottomRoom);
            if (right < left) { left = right = _sw * 0.5f; }
            if (bottom < top) bottom = top;

            bool clamped = behind || vx < left || vx > right || vy < top || vy > bottom;

            Vector2 raw = new Vector2(vx, vy);
            Vector2 pos;
            Vector2 dirToTarget;
            if (clamped)
            {
                dirToTarget = raw - center;
                if (behind && Mathf.Abs(dirToTarget.x) < 1f && dirToTarget.y <= 0f) dirToTarget = new Vector2(dirToTarget.x, Mathf.Max(1f, _sh));
                if (dirToTarget.sqrMagnitude < 0.001f) dirToTarget = Vector2.down;

                // Intersect the ray from screen centre with the safe rectangle.
                float tBest = float.MaxValue;
                if (dirToTarget.x > 0.0001f) tBest = Mathf.Min(tBest, (right - center.x) / dirToTarget.x);
                if (dirToTarget.x < -0.0001f) tBest = Mathf.Min(tBest, (left - center.x) / dirToTarget.x);
                if (dirToTarget.y > 0.0001f) tBest = Mathf.Min(tBest, (bottom - center.y) / dirToTarget.y);
                if (dirToTarget.y < -0.0001f) tBest = Mathf.Min(tBest, (top - center.y) / dirToTarget.y);
                if (tBest == float.MaxValue || tBest < 0f) tBest = 0f;
                pos = center + dirToTarget * tBest;
                pos.x = Mathf.Clamp(pos.x, left, right);
                pos.y = Mathf.Clamp(pos.y, top, bottom);
                dirToTarget.Normalize();
            }
            else
            {
                pos = new Vector2(Mathf.Clamp(raw.x, left, right), Mathf.Clamp(raw.y, top, bottom));
                dirToTarget = Vector2.zero;
            }

            // Keep clear of the top-left tracker and the top-center stack when the marker floats over them.
            pos = PushOutOfZone(pos, _zoneObjective, U(30f));
            pos = PushOutOfZone(pos, _zoneBoss, U(30f));
            pos = PushOutOfZone(pos, _zoneMessages, U(30f));
            if (_zoneLoot.width > 0f)
            {
                Rect lz = new Rect(_zoneLoot.x - U(30f), _zoneLoot.y - U(30f), _zoneLoot.width + U(60f), _zoneLoot.height + U(60f));
                if (lz.Contains(pos)) pos.x = lz.x;
            }
            pos.x = Mathf.Clamp(pos.x, left, right);
            pos.y = Mathf.Clamp(pos.y, top, bottom);

            float pulse = 0.88f + Mathf.Sin(Time.unscaledTime * 4.5f) * 0.12f;

            DrawDiamond(pos, U(24f) * pulse, Color.clear, new Color(0f, 0f, 0f, 0.45f), true);
            DrawDiamond(pos, U(18f) * pulse, Color.clear, AstralUITheme.WithAlpha(accent, 0.95f), true);
            DrawDiamond(pos, U(8f), accent, AstralUITheme.HealthWhite, false);

            if (clamped)
            {
                Vector2 arrowPos = pos + dirToTarget * U(22f);
                DrawDirectionArrow(arrowPos, dirToTarget, accent);
            }

            float labelY = pos.y + U(14f);
            float distY = pos.y + U(29f);
            if (clamped && dirToTarget.y > 0.5f)
            {
                labelY = pos.y - U(45f);
                distY = pos.y - U(30f);
            }

            string up = (label ?? string.Empty).ToUpperInvariant();
            DrawShadowedTracked(new Rect(pos.x - U(100f), labelY, U(200f), U(16f)), up, F(10), accent, U(1.8f), TextAnchor.MiddleCenter, true);
            DrawShadowedText(new Rect(pos.x - U(50f), distY, U(100f), U(16f)), $"{distInt}m", F(12), AstralUITheme.HealthWhite, TextAnchor.MiddleCenter, true);
        }

        /// <summary>If p is inside zone (expanded by margin), push it straight down below the zone.</summary>
        private static Vector2 PushOutOfZone(Vector2 p, Rect zone, float margin)
        {
            if (zone.width <= 0f || zone.height <= 0f) return p;
            Rect z = new Rect(zone.x - margin, zone.y - margin, zone.width + margin * 2f, zone.height + margin * 2f);
            if (z.Contains(p)) p.y = z.yMax;
            return p;
        }

        /// <summary>Solid triangle arrow pointing along dir (GUI space, +y down).</summary>
        private void DrawDirectionArrow(Vector2 at, Vector2 dir, Color color)
        {
            float angle = Mathf.Atan2(dir.x, -dir.y) * Mathf.Rad2Deg;
            Matrix4x4 prev = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, at);
            const int rows = 9;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < rows; i++)
                {
                    float halfW = (i + 1) * 0.95f * _arrowScale;
                    float yy = at.y - 7f * _arrowScale + i * 1.6f * _arrowScale;
                    if (pass == 0)
                        AstralUITheme.Fill(new Rect(at.x - halfW - 1f, yy, halfW * 2f + 2f, 1.8f * _arrowScale), new Color(0f, 0f, 0f, color.a * 0.55f));
                    else
                        AstralUITheme.Fill(new Rect(at.x - halfW, yy, halfW * 2f, 1.6f * _arrowScale), color);
                }
            }
            GUI.matrix = prev;
        }
        private float _arrowScale = 1f;

        // ------------------------------------------------------------------
        // TOP-LEFT: Destiny 2 Objective Tracker
        // ------------------------------------------------------------------
        private void DrawObjectiveTracker()
        {
            if (_player == null) return;

            string header, instruction, hint;
            Color accent;
            bool hasDist;
            float dist;
            ExpeditionFlowManager efm = ExpeditionFlowManager.Instance;
            if (efm != null)
            {
                efm.GetObjectiveTrackerInfo(out header, out instruction, out hint, out accent, out hasDist, out dist);
            }
            else
            {
                hasDist = false;
                dist = 0f;
                accent = AstralUITheme.Cyan;
                hint = string.Empty;
                if (_beacon != null && _beacon.IsExtracting) { header = "OBJECTIVE 3 / 3"; instruction = "Hold Inside the Extraction Beacon"; accent = AstralUITheme.Gold; }
                else if (_boss != null && !_boss.isDead) { header = "OBJECTIVE 2 / 3"; instruction = "Hunt & Defeat the Ascendant Knight"; }
                else { header = "OBJECTIVE 3 / 3"; instruction = "Reach the Extraction Beacon"; accent = AstralUITheme.Gold; }
            }
            header = (header ?? string.Empty).ToUpperInvariant();
            instruction = instruction ?? string.Empty;
            hint = hint ?? string.Empty;

            float x = _pad;
            float y = _pad;
            float w = Mathf.Min(U(372f), _sw * 0.36f);
            w = Mathf.Max(w, U(230f));
            w = Mathf.Min(w, _sw - _pad * 2f);

            float innerX = x + U(16f);
            float innerR = x + w - U(12f);
            bool showHint = !string.IsNullOrEmpty(hint) && _sh >= 520f;

            float prog = -1f;
            if (efm != null)
            {
                int step = efm.ObjectiveStep;
                if (step == 0 && efm.PatrolGoal > 0) prog = Mathf.Clamp01(efm.PatrolsDefeated / (float)efm.PatrolGoal);
                else if (step == 2 && _beacon != null && _beacon.IsExtracting) prog = Mathf.Clamp01(_beacon.ExtractionProgress);
            }

            float headerH = U(16f);
            float instrH = U(24f);
            float progH = prog >= 0f ? U(9f) : 0f;
            float hintH = showHint ? U(17f) : 0f;
            float h = U(9f) + headerH + U(2f) + instrH + progH + hintH + U(8f);

            Rect panel = new Rect(x, y, w, h);
            _zoneObjective = panel;
            AstralUITheme.Fill(panel, SlateBacking);
            AstralUITheme.Fill(new Rect(x, y, Mathf.Max(2f, U(2f)), h), accent);
            AstralUITheme.Fill(new Rect(x, y, w, 1f), new Color(1f, 1f, 1f, 0.08f));

            float cy = y + U(9f);
            // Header: small white diamond + uppercase phase label, carried loot count on the right.
            DrawDiamond(new Vector2(innerX + U(5f), cy + headerH * 0.5f), U(7f), AstralUITheme.HealthWhite, new Color(0f, 0f, 0f, 0.6f), false);
            int carried = (InventoryManager.Instance != null ? InventoryManager.Instance.GetTotalCarriedCount() : 0) + (_player.carriedParts != null ? _player.carriedParts.Count : 0);
            string carriedText = carried > 0 ? $"LOOT {carried}" : string.Empty;
            float carriedW = carried > 0 ? AstralUITheme.MeasureTracked(carriedText, F(10), U(1.4f), true) + U(10f) : 0f;
            DrawShadowedTracked(new Rect(innerX + U(16f), cy, w - U(32f) - carriedW, headerH), header, F(11), AstralUITheme.WithAlpha(accent, 0.98f), U(2.4f), TextAnchor.MiddleLeft, true);
            if (carried > 0)
            {
                DrawShadowedTracked(new Rect(innerR - carriedW, cy, carriedW, headerH), carriedText, F(10), MutedGold, U(1.4f), TextAnchor.MiddleRight, true);
            }
            cy += headerH + U(2f);

            // Instruction + muted gold distance on the same row.
            string distText = hasDist ? $"{Mathf.RoundToInt(dist)}m" : string.Empty;
            float distW = hasDist ? TextWidth(distText, F(13), true) + U(12f) : 0f;
            float instrW = innerR - innerX - distW;
            int instrSize = FitText(instruction, F(16), instrW, true);
            DrawShadowedText(new Rect(innerX, cy, instrW, instrH), instruction, instrSize, AstralUITheme.HealthWhite, TextAnchor.MiddleLeft, true);
            if (hasDist)
            {
                DrawShadowedText(new Rect(innerR - distW, cy, distW, instrH), distText, F(13), MutedGold, TextAnchor.MiddleRight, true);
            }
            cy += instrH;

            if (prog >= 0f)
            {
                Rect pb = new Rect(innerX, cy + U(3f), innerR - innerX, Mathf.Max(2f, U(3f)));
                AstralUITheme.Fill(pb, new Color(1f, 1f, 1f, 0.16f));
                AstralUITheme.Fill(new Rect(pb.x, pb.y, pb.width * prog, pb.height), accent);
                cy += progH;
            }

            if (showHint)
            {
                int hintSize = FitText(hint, F(11), innerR - innerX, false);
                DrawShadowedText(new Rect(innerX, cy, innerR - innerX, hintH), hint, hintSize, AstralUITheme.WithAlpha(AstralUITheme.HealthWhite, 0.72f), TextAnchor.MiddleLeft, false);
            }
        }

        // ------------------------------------------------------------------
        // BOTTOM-CENTER: minimal one-line controls hint
        // ------------------------------------------------------------------
        private float _controlsStripStart = -1f;

        private void DrawControlsStrip()
        {
            if (_player == null || _player.isDead) return;
            if (_sw < 1100f) return;
            if (_controlsStripStart < 0f) _controlsStripStart = Time.unscaledTime;
            float age = Time.unscaledTime - _controlsStripStart;
            float alpha = age < 20f ? 0.80f : Mathf.Lerp(0.80f, 0.45f, Mathf.Clamp01((age - 20f) / 3f));

            string text = "[WASD] MOVE     [LMB] SHOOT     [1-4] WEAPONS     [Q / E / F / C] POWERS     [V] VIEW     [TAB] BAG     [K] SKILLS     [ESC] PAUSE";
            int size = F(10);
            float tracking = U(1.2f);
            float w = AstralUITheme.MeasureTracked(text, size, tracking, true);
            float h = U(16f);
            Rect r = new Rect((_sw - w) * 0.5f, _sh - U(22f), w, h);

            // Never touch the bottom-left or bottom-right clusters.
            float gap = U(18f);
            if (_zoneBottomLeft.width > 0f && r.x < _zoneBottomLeft.xMax + gap) return;
            if (_zoneBottomRight.width > 0f && r.xMax > _zoneBottomRight.x - gap) return;
            if (r.y < 0f) return;

            _zoneControls = r;
            DrawShadowedTracked(r, text, size, AstralUITheme.WithAlpha(AstralUITheme.HealthWhite, alpha), tracking, TextAnchor.MiddleCenter, true);
        }

        // ------------------------------------------------------------------
        // World Enemy Health Bars
        // ------------------------------------------------------------------
        private void DrawWorldEnemyHealthBars()
        {
            Camera cam = _player.playerCamera != null ? _player.playerCamera : Camera.main;
            if (cam == null) return;

            if (_stalkers == null || Time.time >= _nextStalkerScanTime)
            {
                _nextStalkerScanTime = Time.time + 1.5f;
#if UNITY_2023_1_OR_NEWER
                _stalkers = FindObjectsByType<CrystalStalkerEnemy>(FindObjectsSortMode.None);
#else
                _stalkers = FindObjectsOfType<CrystalStalkerEnemy>();
#endif
            }
            if (_stalkers == null) return;

            for (int i = 0; i < _stalkers.Length; i++)
            {
                CrystalStalkerEnemy s = _stalkers[i];
                if (s == null || s.isDead) continue;

                float dist = Vector3.Distance(cam.transform.position, s.transform.position);
                if (dist > 45f) continue;
                bool damaged = s.currentHealth < s.maxHealth - 0.5f;
                if (!damaged && dist > 26f) continue;

                float sx, sy;
                if (!WorldToVirtual(cam, s.transform.position + Vector3.up * 2.35f, out sx, out sy)) continue;

                float bw = U(82f);
                float bh = Mathf.Max(3f, U(5f));
                float ratio = Mathf.Clamp01(s.currentHealth / Mathf.Max(1f, s.maxHealth));
                DrawShadowedTracked(new Rect(sx - U(70f), sy - U(20f), U(140f), U(16f)), (s.enemyName ?? string.Empty).ToUpperInvariant(), F(9), AstralUITheme.HealthWhite, U(1.2f), TextAnchor.MiddleCenter, true);
                Rect bar = new Rect(sx - bw * 0.5f, sy - U(2f), bw, bh);
                AstralUITheme.Fill(new Rect(bar.x - 1f, bar.y - 1f, bar.width + 2f, bar.height + 2f), new Color(0f, 0f, 0f, 0.55f));
                AstralUITheme.Fill(bar, new Color(0.05f, 0.05f, 0.08f, 0.7f));
                AstralUITheme.Fill(new Rect(bar.x, bar.y, bar.width * ratio, bar.height), AstralUITheme.Coral);
            }
        }

        // ------------------------------------------------------------------
        // Floating Damage Numbers
        // ------------------------------------------------------------------
        private void DrawFloatingDamageNumbers()
        {
            if (_damageNumbers.Count == 0) return;
            Camera cam = _player.playerCamera != null ? _player.playerCamera : Camera.main;
            if (cam == null) return;

            const float lifetime = 0.90f;
            for (int i = _damageNumbers.Count - 1; i >= 0; i--)
            {
                DamageNumber dn = _damageNumbers[i];
                float age = Time.time - dn.spawnTime;
                if (age >= lifetime)
                {
                    _damageNumbers.RemoveAt(i);
                    continue;
                }

                float p = age / lifetime;
                float sx, sy;
                float rise = Mathf.Lerp(0f, 1.35f, 1f - Mathf.Pow(1f - p, 2f));
                if (!WorldToVirtual(cam, dn.worldPos + Vector3.up * rise, out sx, out sy)) continue;
                sx += dn.driftX * p * _s;

                float popScale = age < 0.12f
                    ? Mathf.Lerp(1.55f, 1.0f, age / 0.12f)
                    : (dn.isCrit && age < 0.22f ? Mathf.Lerp(1.08f, 1.0f, (age - 0.12f) / 0.10f) : 1.0f);

                float alpha = p < 0.68f ? 1f : 1f - ((p - 0.68f) / 0.32f);
                int fontSize = Mathf.RoundToInt((dn.isCrit ? 26 : 19) * popScale * _s);

                Color col = dn.isCrit
                    ? new Color(1f, 0.85f, 0.16f, alpha)
                    : new Color(0.98f, 0.99f, 1f, alpha);
                Color outline = new Color(0.03f, 0.03f, 0.06f, alpha * 0.92f);
                string label = $"{Mathf.RoundToInt(dn.amount)}";
                float o = 1.5f * _s;

                Matrix4x4 prev = GUI.matrix;
                GUIUtility.RotateAroundPivot(dn.tiltDeg, new Vector2(sx, sy));

                Rect r = new Rect(sx - U(56f), sy - U(18f), U(112f), U(36f));
                AstralUITheme.DrawText(new Rect(r.x - o, r.y, r.width, r.height), label, fontSize, outline, TextAnchor.MiddleCenter, true);
                AstralUITheme.DrawText(new Rect(r.x + o, r.y, r.width, r.height), label, fontSize, outline, TextAnchor.MiddleCenter, true);
                AstralUITheme.DrawText(new Rect(r.x, r.y - o, r.width, r.height), label, fontSize, outline, TextAnchor.MiddleCenter, true);
                AstralUITheme.DrawText(new Rect(r.x, r.y + o * 1.2f, r.width, r.height), label, fontSize, outline, TextAnchor.MiddleCenter, true);
                AstralUITheme.DrawText(r, label, fontSize, col, TextAnchor.MiddleCenter, true);

                if (dn.isCrit)
                {
                    Rect weakR = new Rect(sx - U(44f), sy - U(33f), U(88f), U(16f));
                    AstralUITheme.DrawTracked(new Rect(weakR.x + 1.2f, weakR.y + 1.2f, weakR.width, weakR.height), "WEAK!", F(10), outline, U(2.2f), TextAnchor.MiddleCenter, true);
                    AstralUITheme.DrawTracked(weakR, "WEAK!", F(10), new Color(1f, 0.94f, 0.45f, alpha), U(2.2f), TextAnchor.MiddleCenter, true);
                }

                GUI.matrix = prev;
            }
        }

        // ------------------------------------------------------------------
        // TOP-CENTER: Boss Bar
        // ------------------------------------------------------------------
        private bool BossBarVisible
        {
            get
            {
                if (_boss == null || !_boss.gameObject.activeInHierarchy) return false;
                if (_boss.isDead) return (Time.time - _bossDeathTime) < 3.8f;
                bool damaged = _boss.currentHealth < _boss.maxHealth * 0.999f;
                if (damaged) return true;
                return _player != null && Vector3.Distance(_boss.transform.position, _player.transform.position) <= 70f;
            }
        }

        private void DrawBossBar()
        {
            _zoneBoss = Rect.zero;
            if (!BossBarVisible) return;

            float alpha = 1f;
            if (_boss.isDead)
            {
                float deadAge = Time.time - _bossDeathTime;
                if (deadAge > 2.6f) alpha = Mathf.Clamp01(1f - (deadAge - 2.6f) / 1.2f);
            }

            Color prevCol = GUI.color;
            GUI.color = new Color(prevCol.r, prevCol.g, prevCol.b, prevCol.a * alpha);

            // Horizontal placement: centered, but never overlapping the top-left objective tracker.
            // (the frame extends 10 units past the bar on each side, so limits include that)
            float leftLimit = (_zoneObjective.width > 0f ? _zoneObjective.xMax + U(20f) : _pad) + U(10f);
            float rightLimit = _sw - _pad - U(10f);
            float avail = Mathf.Max(U(120f), rightLimit - leftLimit);
            float w = Mathf.Min(U(520f), avail);
            float x = (_sw - w) * 0.5f;
            if (x + w > rightLimit) x = rightLimit - w;
            if (x < leftLimit) x = leftLimit;

            float y = _pad;
            int parts = _boss.breakableParts != null ? Mathf.Min(4, _boss.breakableParts.Count) : 0;

            // Vertical budget: stay above the mission banner (drawn by ExpeditionFlowManager).
            float themeScale;
            float bannerTop = MissionBannerTopScreen(out themeScale);
            float budget = bannerTop - U(10f) - y;
            bool showParts = parts > 0 && budget >= U(66f);

            float labelH = U(20f);
            float barH = Mathf.Max(6f, U(12f));
            float partsH = showParts ? U(26f) : 0f;
            float framePad = U(6f);
            float h = framePad + labelH + U(4f) + barH + (showParts ? U(4f) + partsH : 0f) + framePad;
            if (h > budget && budget > U(30f))
            {
                showParts = false;
                partsH = 0f;
                h = framePad + labelH + U(4f) + barH + framePad;
            }

            Rect frame = new Rect(x - U(10f), y, w + U(20f), h);
            _zoneBoss = frame;
            AstralUITheme.Fill(frame, new Color(6f / 255f, 8f / 255f, 14f / 255f, 0.62f));
            AstralUITheme.DrawBorder(frame, new Color(1f, 1f, 1f, 0.14f), 1f);
            AstralUITheme.Fill(new Rect(frame.x, frame.y, frame.width, Mathf.Max(1f, U(1.5f))), AstralUITheme.WithAlpha(AstralUITheme.Gold, 0.75f));

            float ly = y + framePad;
            string bossTitle = _boss.isDead ? "ASCENDANT KNIGHT  —  DEFEATED" : "ASCENDANT KNIGHT";
            Color titleCol = _boss.isDead ? AstralUITheme.Gold : AstralUITheme.HealthWhite;

            // Right-side readout: telegraph or HP.
            string rightText = string.Empty;
            Color rightCol = AstralUITheme.WithAlpha(AstralUITheme.HealthWhite, 0.85f);
            if (!_boss.isDead && !string.IsNullOrEmpty(_boss.CurrentTelegraph))
            {
                rightText = _boss.CurrentTelegraph.ToUpperInvariant();
                rightCol = AstralUITheme.Hex("#FDE047");
            }
            else if (!_boss.isDead)
            {
                rightText = $"{Mathf.CeilToInt(_boss.currentHealth)} / {Mathf.CeilToInt(_boss.maxHealth)}";
            }
            float rightW = string.IsNullOrEmpty(rightText) ? 0f : Mathf.Min(w * 0.42f, AstralUITheme.MeasureTracked(rightText, F(11), U(1.4f), true) + U(6f));

            // Centered title flanked by small diamond emblems.
            float titleAvail = w - rightW * 2f - U(40f);
            int titleSize = FitTracked(bossTitle, F(14), U(3f), Mathf.Max(U(80f), titleAvail), true);
            float titleW = AstralUITheme.MeasureTracked(bossTitle, titleSize, U(3f), true);
            float tcx = x + w * 0.5f;
            DrawShadowedTracked(new Rect(x, ly, w, labelH), bossTitle, titleSize, titleCol, U(3f), TextAnchor.MiddleCenter, true);
            float dOff = titleW * 0.5f + U(12f);
            DrawDiamond(new Vector2(tcx - dOff, ly + labelH * 0.5f), U(6f), AstralUITheme.Gold, AstralUITheme.WithAlpha(AstralUITheme.Gold, 0.9f), false);
            DrawDiamond(new Vector2(tcx + dOff, ly + labelH * 0.5f), U(6f), AstralUITheme.Gold, AstralUITheme.WithAlpha(AstralUITheme.Gold, 0.9f), false);

            if (!string.IsNullOrEmpty(rightText))
            {
                DrawShadowedTracked(new Rect(x + w - rightW, ly, rightW, labelH), rightText, F(11), rightCol, U(1.4f), TextAnchor.MiddleRight, true);
            }

            // Bar: dark track, gold damage trail, deep crimson fill.
            Rect bar = new Rect(x, ly + labelH + U(4f), w, barH);
            AstralUITheme.Fill(new Rect(bar.x - U(2f), bar.y - U(2f), bar.width + U(4f), bar.height + U(4f)), new Color(0f, 0f, 0f, 0.75f));
            AstralUITheme.Fill(bar, new Color(0.08f, 0.05f, 0.07f, 0.9f));

            float ratio = (_boss.isDead || _boss.maxHealth <= 0f) ? 0f : Mathf.Clamp01(_boss.currentHealth / _boss.maxHealth);
            if (_bossTrailRatio > ratio)
            {
                AstralUITheme.Fill(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(_bossTrailRatio), bar.height), new Color(0.95f, 0.76f, 0.30f, 0.9f));
            }
            if (ratio > 0f)
            {
                AstralUITheme.Fill(new Rect(bar.x, bar.y, bar.width * ratio, bar.height), new Color(0.70f, 0.07f, 0.13f, 1f));
                AstralUITheme.Fill(new Rect(bar.x, bar.y, bar.width * ratio, Mathf.Max(1f, barH * 0.28f)), new Color(1f, 0.55f, 0.45f, 0.45f));
            }
            AstralUITheme.DrawBorder(new Rect(bar.x - U(2f), bar.y - U(2f), bar.width + U(4f), bar.height + U(4f)), new Color(1f, 1f, 1f, 0.28f), 1f);

            if (showParts)
            {
                float slotW = w / parts;
                float py = bar.yMax + U(4f) + U(7f);
                for (int i = 0; i < parts; i++)
                {
                    BreakableBossPart p = _boss.breakableParts[i];
                    if (p == null) continue;
                    bool broken = p.isBroken;
                    float px = x + slotW * (i + 0.5f);
                    DrawDiamond(new Vector2(px - slotW * 0.5f + U(10f), py), U(7f),
                        broken ? Color.clear : AstralUITheme.Gold,
                        broken ? AstralUITheme.WithAlpha(AstralUITheme.Slate, 0.55f) : new Color(1f, 0.95f, 0.65f, 1f), broken);
                    string shortName = broken ? "BROKEN" : (p.partDisplayName ?? $"PART {i + 1}").ToUpperInvariant();
                    float tx = px - slotW * 0.5f + U(20f);
                    int ps = FitTracked(shortName, F(9), U(1.1f), slotW - U(24f), true);
                    DrawShadowedTracked(new Rect(tx, py - U(7f), slotW - U(24f), U(14f)), shortName, ps,
                        broken ? AstralUITheme.WithAlpha(AstralUITheme.Slate, 0.6f) : AstralUITheme.WithAlpha(AstralUITheme.HealthWhite, 0.88f),
                        U(1.1f), TextAnchor.MiddleLeft, true);
                }
            }

            GUI.color = prevCol;
        }

        // ------------------------------------------------------------------
        // TOP-CENTER: message stack under the boss bar (part break, extraction, notices)
        // ------------------------------------------------------------------
        private void DrawTopCenterMessages()
        {
            _zoneMessages = Rect.zero;
            float themeScale;
            float bannerTop = MissionBannerTopScreen(out themeScale);
            float bannerBottom = bannerTop + 104f * themeScale; // tallest (spawn briefing) variant

            // Height the stack will occupy this frame, so it can be kept clear of the mission banner.
            float need = 0f;
            if (Time.time - _partBreakTime >= 0f && Time.time - _partBreakTime < 2.2f && !string.IsNullOrEmpty(_partBreakTitle)) need += U(58f);
            if (_beacon != null && _beacon.IsExtracting) need += U(54f);
            else if (_beacon != null && _beacon.PlayerInRange) need += U(36f);
            if (!string.IsNullOrEmpty(_centerNotice) && Time.time <= _centerNoticeExpire) need += U(36f);
            need = Mathf.Max(need, U(28f));

            float belowBoss = _zoneBoss.height > 0f ? _zoneBoss.yMax + U(10f) : _pad + U(84f);
            float stackTop;
            bool belowBanner;
            if (belowBoss + need <= bannerTop - U(8f))
            {
                stackTop = belowBoss;
                belowBanner = false;
            }
            else
            {
                // Not enough room between the boss bar and the mission banner: go below the banner instead.
                stackTop = bannerBottom + U(10f);
                belowBanner = true;
            }
            float stackLimit = belowBanner ? _sh * 0.5f - U(40f) : bannerTop - U(8f);

            float maxW = Mathf.Min(U(560f), _sw - _pad * 2f);
            float cx = _sw * 0.5f;

            // Narrow views: if the centered stack would run into the top-left objective tracker,
            // start it below the tracker (and below the mission banner if that pushes into it).
            if (_zoneObjective.width > 0f && cx - maxW * 0.5f < _zoneObjective.xMax + U(12f)
                && stackTop < _zoneObjective.yMax + U(10f))
            {
                stackTop = _zoneObjective.yMax + U(10f);
                if (!belowBanner && stackTop + need > bannerTop - U(8f))
                {
                    stackTop = Mathf.Max(bannerBottom + U(10f), stackTop);
                    belowBanner = true;
                    stackLimit = _sh * 0.5f - U(40f);
                }
                else if (belowBanner)
                {
                    stackLimit = _sh * 0.5f - U(40f);
                }
            }
            // Never run the stack down into the bottom combat clusters.
            float clusterTop = _sh - _pad;
            {
                float bottom = _sh - _pad;
                float tileY = bottom - U(48f);
                float superLabelY = tileY - U(8f) - U(12f) - U(15f);
                float shieldY = superLabelY - U(9f) - U(14f) - U(3f) - Mathf.Max(3f, U(4f));
                float leftTop = shieldY - U(18f) - U(1f) - U(4f);
                float rightTop = bottom - U(22f) - U(6f) - U(54f) - U(18f) - U(14f) - U(6f);
                clusterTop = Mathf.Min(leftTop, rightTop);
            }
            stackLimit = Mathf.Min(stackLimit, clusterTop - U(10f));

            float y = stackTop;
            float top = y;

            // 1) Part break toast
            const float pbDuration = 2.2f;
            float pbAge = Time.time - _partBreakTime;
            if (pbAge >= 0f && pbAge < pbDuration && !string.IsNullOrEmpty(_partBreakTitle))
            {
                float a = pbAge < 0.14f ? (pbAge / 0.14f) : (pbAge > pbDuration - 0.45f ? (pbDuration - pbAge) / 0.45f : 1f);
                float w = Mathf.Min(U(400f), maxW);
                float h = U(50f);
                if (y + h <= stackLimit)
                {
                    Rect bar = new Rect(cx - w * 0.5f, y, w, h);
                    AstralUITheme.Fill(bar, new Color(0.06f, 0.04f, 0.08f, a * 0.84f));
                    AstralUITheme.Fill(new Rect(bar.x, bar.y, w, U(2f)), new Color(1f, 0.82f, 0.18f, a));
                    AstralUITheme.Fill(new Rect(bar.x, bar.y, U(3f), h), new Color(1f, 0.82f, 0.18f, a));
                    DrawShadowedTracked(new Rect(bar.x, bar.y + U(4f), w, U(26f)), "PART BREAK!", F(20), new Color(1f, 0.86f, 0.22f, a), U(4.5f), TextAnchor.MiddleCenter, true);
                    DrawShadowedTracked(new Rect(bar.x, bar.y + U(29f), w, U(18f)), _partBreakTitle, F(10), new Color(1f, 1f, 1f, a * 0.92f), U(2.4f), TextAnchor.MiddleCenter, true);
                    y += h + U(8f);
                }
            }

            // 2) Extraction status
            if (_beacon != null && (_beacon.IsExtracting || _beacon.PlayerInRange) && y + U(28f) <= stackLimit)
            {
                float w = Mathf.Min(U(440f), maxW);
                float x = cx - w * 0.5f;
                if (_beacon.IsExtracting)
                {
                    float h = U(48f);
                    float remain = Mathf.Max(0f, (1f - _beacon.ExtractionProgress) * _beacon.extractionDuration);
                    Rect box = new Rect(x, y, w, h);
                    AstralUITheme.Fill(box, SlateBacking);
                    AstralUITheme.Fill(new Rect(x, y, U(2f), h), AstralUITheme.Gold);
                    string head = "HOLD THE EXTRACTION ZONE";
                    DrawShadowedTracked(new Rect(x + U(12f), y + U(4f), w - U(90f), U(18f)), head, F(11), AstralUITheme.Gold, U(2.2f), TextAnchor.MiddleLeft, true);
                    DrawShadowedText(new Rect(x + w - U(76f), y + U(4f), U(64f), U(18f)), $"{remain:F1}s", F(13), AstralUITheme.HealthWhite, TextAnchor.MiddleRight, true);
                    Rect bar = new Rect(x + U(12f), y + U(24f), w - U(24f), Mathf.Max(3f, U(4f)));
                    AstralUITheme.Fill(bar, new Color(1f, 1f, 1f, 0.14f));
                    AstralUITheme.Fill(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(_beacon.ExtractionProgress), bar.height), AstralUITheme.Gold);
                    int waves = Mathf.Max(0, _beacon.extractionWaveCount);
                    string defendText = waves > 0 ? $"DEFEND THE BEACON  //  {waves} WAVE{(waves == 1 ? "" : "S")}" : "STAY INSIDE THE GOLDEN BEAM";
                    DrawShadowedTracked(new Rect(x + U(12f), y + U(31f), w - U(24f), U(14f)), defendText, F(9),
                        AstralUITheme.WithAlpha(AstralUITheme.HealthWhite, 0.78f), U(1.4f), TextAnchor.MiddleCenter, true);
                    y += h + U(8f);
                }
                else
                {
                    float h = U(28f);
                    int carried = (InventoryManager.Instance != null ? InventoryManager.Instance.GetTotalCarriedCount() : 0) + (_player.carriedParts != null ? _player.carriedParts.Count : 0);
                    string msg = carried > 0
                        ? $"HOLD [X] TO EXTRACT {carried} CARRIED ITEM{(carried == 1 ? "" : "S")}"
                        : "EXTRACTION BEACON  //  NO CARRIED LOOT TO EXTRACT";
                    Rect pill = new Rect(x, y, w, h);
                    AstralUITheme.Fill(pill, SlateBacking);
                    AstralUITheme.Fill(new Rect(x, y, U(2f), h), AstralUITheme.Gold);
                    int ms = FitTracked(msg, F(11), U(1.8f), w - U(24f), true);
                    DrawShadowedTracked(pill, msg, ms, AstralUITheme.Gold, U(1.8f), TextAnchor.MiddleCenter, true);
                    y += h + U(8f);
                }
            }

            // 3) General notification (loot pickups go to the mid-right loot feed instead)
            if (!string.IsNullOrEmpty(_centerNotice) && Time.time <= _centerNoticeExpire && y + U(28f) <= stackLimit)
            {
                float remaining = _centerNoticeExpire - Time.time;
                float a = Mathf.Clamp01(remaining / 0.4f);
                float w = maxW;
                float h = U(28f);
                Rect r = new Rect(cx - w * 0.5f, y, w, h);
                AstralUITheme.Fill(r, new Color(10f / 255f, 14f / 255f, 22f / 255f, 0.66f * a));
                AstralUITheme.Fill(new Rect(r.x, r.y, U(2f), h), AstralUITheme.WithAlpha(AstralUITheme.Cyan, a));
                int ns = FitText(_centerNotice, F(12), w - U(28f), true);
                DrawShadowedText(new Rect(r.x + U(14f), r.y, w - U(28f), h), _centerNotice, ns, AstralUITheme.WithAlpha(AstralUITheme.HealthWhite, a), TextAnchor.MiddleCenter, true);
                y += h + U(8f);
            }

            if (y > top) _zoneMessages = new Rect(cx - maxW * 0.5f, top, maxW, y - top);
        }

        // ------------------------------------------------------------------
        // BOTTOM-LEFT: Guardian combat cluster (shield + health, super, abilities)
        // ------------------------------------------------------------------
        private void DrawPlayerStatus()
        {
            float x = _pad;
            float bottom = _sh - _pad;
            float w = Mathf.Min(U(300f), _sw * 0.42f);

            float tile = U(48f);
            float tileGap = U(8f);
            float tileY = bottom - tile;

            float superH = U(12f);
            float superLabelH = U(15f);
            float superY = tileY - U(8f) - superH;
            float superLabelY = superY - superLabelH;

            float hpH = U(14f);
            float hpY = superLabelY - U(9f) - hpH;
            float shieldH = Mathf.Max(3f, U(4f));
            float shieldY = hpY - U(3f) - shieldH;
            float hpLabelH = U(18f);
            float hpLabelY = shieldY - hpLabelH - U(1f);

            _zoneBottomLeft = new Rect(x - U(6f), hpLabelY - U(4f), w + U(12f), bottom - hpLabelY + U(4f));
            AstralUITheme.Fill(_zoneBottomLeft, new Color(10f / 255f, 14f / 255f, 22f / 255f, 0.34f));

            float hpRatio = _player.maxHealth > 0f ? Mathf.Clamp01(_player.currentHealth / _player.maxHealth) : 0f;
            bool lowHp = hpRatio <= 0.30f;
            float hurt = Mathf.Clamp01(_player.hurtFlashAlpha);
            bool aegis = _player.GetShrineIncomingDamageMultiplier() < 0.999f;

            // Label row: class tag left, numeric HP right.
            DrawShadowedTracked(new Rect(x, hpLabelY, w * 0.5f, hpLabelH), aegis ? "AEGIS WARD" : "GUARDIAN", F(10),
                aegis ? AstralUITheme.ShieldTeal : AstralUITheme.WithAlpha(Silver, 0.9f), U(2f), TextAnchor.MiddleLeft, true);
            string hpNum = $"{Mathf.CeilToInt(Mathf.Max(0f, _player.currentHealth))} / {Mathf.CeilToInt(_player.maxHealth)}";
            DrawShadowedText(new Rect(x + w * 0.4f, hpLabelY, w * 0.6f, hpLabelH), hpNum, F(15),
                lowHp ? AstralUITheme.Coral : AstralUITheme.HealthWhite, TextAnchor.MiddleRight, true);

            // Shield segment (thin, cyan) — lit while the Aegis Ward shield is active.
            Rect shieldR = new Rect(x, shieldY, w, shieldH);
            AstralUITheme.Fill(shieldR, new Color(1f, 1f, 1f, 0.12f));
            if (aegis)
            {
                AstralUITheme.Fill(shieldR, AstralUITheme.ShieldTeal);
                AstralUITheme.Fill(new Rect(shieldR.x, shieldR.y, shieldR.width, 1f), new Color(1f, 1f, 1f, 0.55f));
            }

            // Health segment
            float pulse = lowHp ? (0.72f + 0.28f * Mathf.Sin(Time.unscaledTime * 8f)) : 1f;
            Color hpFill = lowHp ? new Color(1f * pulse, 0.22f, 0.26f, 1f) : new Color(0.97f, 0.98f, 1f, 0.96f);
            if (hurt > 0.01f) hpFill = Color.Lerp(hpFill, new Color(1f, 0.35f, 0.32f, 1f), hurt);

            Rect hpRect = new Rect(x, hpY, w, hpH);
            AstralUITheme.Fill(new Rect(hpRect.x - 1f, hpRect.y - 1f, hpRect.width + 2f, hpRect.height + 2f), new Color(0f, 0f, 0f, 0.55f));
            AstralUITheme.Fill(hpRect, new Color(0.03f, 0.04f, 0.07f, 0.72f));
            if (_playerTrailRatio > hpRatio)
            {
                AstralUITheme.Fill(new Rect(hpRect.x, hpRect.y, hpRect.width * Mathf.Clamp01(_playerTrailRatio), hpRect.height), new Color(1f, 0.36f, 0.28f, 0.88f));
            }
            if (hpRatio > 0f)
            {
                AstralUITheme.Fill(new Rect(hpRect.x, hpRect.y, hpRect.width * hpRatio, hpRect.height), hpFill);
            }
            if (hurt > 0.01f)
            {
                AstralUITheme.DrawBorder(new Rect(hpRect.x - 1f, hpRect.y - 1f, hpRect.width + 2f, hpRect.height + 2f), new Color(1f, 0.25f, 0.25f, hurt), Mathf.Max(1f, U(2f)));
            }
            else
            {
                AstralUITheme.DrawBorder(hpRect, new Color(1f, 1f, 1f, 0.22f), 1f);
            }

            // Super bar [F] Nova Bomb
            float novaCd = _player.NovaCooldownRemaining;
            float novaMax = Mathf.Max(0.1f, _player.NovaEffectiveCooldown);
            bool superReady = novaCd <= 0.05f;
            float charge = superReady ? 1f : Mathf.Clamp01(1f - novaCd / novaMax);
            Color voidPurple = AstralUITheme.Hex("#A78BFA");
            Color superGold = AstralUITheme.Gold;
            float glow = superReady ? 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 5f) : 1f;

            DrawShadowedTracked(new Rect(x, superLabelY, w * 0.6f, superLabelH), "[F]  NOVA BOMB", F(10),
                superReady ? AstralUITheme.WithAlpha(superGold, glow) : AstralUITheme.WithAlpha(Silver, 0.85f), U(1.6f), TextAnchor.MiddleLeft, true);
            string superState = superReady ? "READY" : $"{Mathf.FloorToInt(charge * 100f)}%";
            DrawShadowedTracked(new Rect(x + w * 0.5f, superLabelY, w * 0.5f, superLabelH), superState, F(10),
                superReady ? AstralUITheme.WithAlpha(superGold, glow) : AstralUITheme.WithAlpha(voidPurple, 0.95f), U(1.6f), TextAnchor.MiddleRight, true);

            Rect superR = new Rect(x, superY, w, superH);
            if (superReady)
            {
                AstralUITheme.Fill(new Rect(superR.x - U(3f), superR.y - U(3f), superR.width + U(6f), superR.height + U(6f)), AstralUITheme.WithAlpha(superGold, 0.18f * glow));
            }
            AstralUITheme.Fill(superR, new Color(0.04f, 0.03f, 0.08f, 0.78f));
            const int segs = 10;
            float segGap = Mathf.Max(1f, U(2f));
            float segW = (w - segGap * (segs - 1)) / segs;
            for (int i = 0; i < segs; i++)
            {
                float sx = x + i * (segW + segGap);
                float segFill = Mathf.Clamp01(charge * segs - i);
                AstralUITheme.Fill(new Rect(sx, superY, segW, superH), new Color(1f, 1f, 1f, 0.08f));
                if (segFill > 0f)
                {
                    Color c = superReady ? AstralUITheme.WithAlpha(superGold, glow) : Color.Lerp(voidPurple, superGold, 0.25f);
                    AstralUITheme.Fill(new Rect(sx, superY, segW * segFill, superH), c);
                }
            }
            AstralUITheme.DrawBorder(superR, superReady ? AstralUITheme.WithAlpha(superGold, glow) : new Color(1f, 1f, 1f, 0.18f), superReady ? Mathf.Max(1f, U(1.5f)) : 1f);

            // 3 compact ability tiles
            DrawAbilityTile(new Rect(x, tileY, tile, tile), "Q", "GRENADE",
                _player.GrenadeCooldownRemaining, Mathf.Max(0.01f, _player.grenadeCooldown), AstralUITheme.Hex("#FB923C"), false);

            bool surgeActive = _player.IsOverclockActive;
            DrawAbilityTile(new Rect(x + tile + tileGap, tileY, tile, tile), "E", "SURGE",
                surgeActive ? 0f : _player.OverclockCooldownRemaining, Mathf.Max(0.01f, _player.overclockCooldown), AstralUITheme.Cyan, surgeActive);

            bool cloaked = _player.IsStealthed;
            DrawAbilityTile(new Rect(x + (tile + tileGap) * 2f, tileY, tile, tile), "C", "BLINK",
                cloaked ? 0f : _player.StealthCooldownRemaining, Mathf.Max(0.01f, _player.stealthBaseCooldown), AstralUITheme.Violet, cloaked);
        }

        private void DrawAbilityTile(Rect r, string key, string label, float cooldownRemaining, float cooldownMax, Color accent, bool activeHighlight)
        {
            bool ready = cooldownRemaining <= 0.05f;
            float cdFrac = (ready || cooldownMax <= 0.001f) ? 0f : Mathf.Clamp01(cooldownRemaining / cooldownMax);

            // Dark frosted glass fill
            AstralUITheme.Fill(r, new Color(0.05f, 0.07f, 0.11f, 0.70f));
            AstralUITheme.Fill(new Rect(r.x, r.y, r.width, r.height * 0.45f), new Color(1f, 1f, 1f, 0.035f));

            if (activeHighlight)
            {
                AstralUITheme.Fill(r, AstralUITheme.WithAlpha(accent, 0.26f));
            }

            // Cooldown sweep: dark veil drains downward as the ability recharges, with a bright leading edge.
            if (!ready && cdFrac > 0f)
            {
                float sweepH = r.height * cdFrac;
                AstralUITheme.Fill(new Rect(r.x, r.y, r.width, sweepH), new Color(0.01f, 0.02f, 0.04f, 0.62f));
                AstralUITheme.Fill(new Rect(r.x, r.y + sweepH - Mathf.Max(1f, U(1.5f)), r.width, Mathf.Max(1f, U(1.5f))), AstralUITheme.WithAlpha(accent, 0.75f));
            }

            Color borderCol = ready ? AstralUITheme.WithAlpha(accent, 0.90f) : new Color(1f, 1f, 1f, 0.18f);
            AstralUITheme.DrawBorder(r, borderCol, ready ? Mathf.Max(1f, U(1.5f)) : 1f);
            if (ready)
            {
                AstralUITheme.Fill(new Rect(r.x, r.y, r.width, Mathf.Max(1.5f, U(2f))), accent);
            }

            // Icon area: seconds while cooling down, ability name when ready.
            if (!ready)
            {
                DrawShadowedText(new Rect(r.x, r.y + U(4f), r.width, r.height - U(16f)), $"{cooldownRemaining:F1}", F(15), AstralUITheme.HealthWhite, TextAnchor.MiddleCenter, true);
            }
            else
            {
                int ls = FitTracked(label, F(9), U(0.8f), r.width - U(6f), true);
                DrawShadowedTracked(new Rect(r.x + U(2f), r.y + U(4f), r.width - U(4f), r.height - U(16f)), label, ls,
                    activeHighlight ? AstralUITheme.HealthWhite : AstralUITheme.WithAlpha(accent, 0.98f), U(0.8f), TextAnchor.MiddleCenter, true);
            }

            // Keycap badge bottom-right
            float kw = U(15f);
            float kh = U(13f);
            Rect key_ = new Rect(r.xMax - kw - U(3f), r.yMax - kh - U(3f), kw, kh);
            AstralUITheme.Fill(key_, new Color(0f, 0f, 0f, 0.62f));
            AstralUITheme.DrawBorder(key_, ready ? AstralUITheme.WithAlpha(AstralUITheme.HealthWhite, 0.55f) : new Color(1f, 1f, 1f, 0.22f), 1f);
            AstralUITheme.DrawText(key_, key, F(9), ready ? AstralUITheme.HealthWhite : AstralUITheme.WithAlpha(Silver, 0.8f), TextAnchor.MiddleCenter, true);

            // Small label under the seconds so the ability stays identifiable while cooling down
            if (!ready)
            {
                int ls = FitTracked(label, F(7), U(0.6f), r.width - kw - U(8f), true);
                DrawShadowedTracked(new Rect(r.x + U(3f), r.yMax - kh - U(3f), r.width - kw - U(8f), kh), label, ls, AstralUITheme.WithAlpha(accent, 0.8f), U(0.6f), TextAnchor.MiddleLeft, true);
            }
        }

        // ------------------------------------------------------------------
        // BOTTOM-RIGHT: Weapon & ammo block
        // ------------------------------------------------------------------
        private void DrawWeaponCluster()
        {
            float right = _sw - _pad;
            float bottom = _sh - _pad;
            float blockW = Mathf.Min(U(300f), _sw * 0.42f);
            float x = right - blockW;

            ExoticWeaponController.WeaponConfig cfg = _weapon != null
                ? _weapon.ActiveConfig
                : ExoticWeaponController.GetConfig(WeaponType.PulseRifle);

            bool overcharged = _weapon != null && _weapon.isOvercharged;
            bool surge = _player != null && _player.IsOverclockActive;
            Color accent = overcharged ? AstralUITheme.Gold : cfg.accentColor;

            float selH = U(22f);
            float selY = bottom - selH;
            float ammoH = U(54f);
            float ammoY = selY - U(6f) - ammoH;
            float nameH = U(18f);
            float nameY = ammoY - nameH;
            float statusH = U(14f);

            _zoneBottomRight = new Rect(x - U(8f), nameY - statusH - U(6f), blockW + U(14f), bottom - (nameY - statusH) + U(4f));
            AstralUITheme.Fill(_zoneBottomRight, new Color(10f / 255f, 14f / 255f, 22f / 255f, 0.34f));

            // Status tag (resonance / overcharge / surge) above the weapon name, right aligned.
            if (_weapon != null)
            {
                Rect sr = new Rect(x, nameY - statusH, blockW, statusH);
                if (overcharged)
                    DrawShadowedTracked(sr, "OVERCHARGED", F(9), AstralUITheme.Gold, U(1.8f), TextAnchor.MiddleRight, true);
                else if (surge)
                    DrawShadowedTracked(sr, $"SURGE  {_player.OverclockTimeRemaining:F1}s", F(9), AstralUITheme.Cyan, U(1.4f), TextAnchor.MiddleRight, true);
                else if (_weapon.resonanceStacks > 0)
                    DrawShadowedTracked(sr, $"RESONANCE  {_weapon.resonanceStacks}/3", F(9), AstralUITheme.WithAlpha(accent, 0.9f), U(1.4f), TextAnchor.MiddleRight, true);
            }

            // Weapon name & element tag
            string name = (cfg.displayName ?? string.Empty).ToUpperInvariant();
            int nameSize = FitTracked(name, F(12), U(2.4f), blockW, true);
            DrawShadowedTracked(new Rect(x, nameY, blockW, nameH), name, nameSize, AstralUITheme.WithAlpha(accent, 0.98f), U(2.4f), TextAnchor.MiddleRight, true);
            AstralUITheme.Fill(new Rect(right - U(64f), nameY + nameH - U(1f), U(64f), Mathf.Max(1f, U(1.5f))), AstralUITheme.WithAlpha(accent, 0.8f));

            // Ammo: big magazine count + muted reserve
            if (_weapon != null)
            {
                bool reloading = _weapon.IsReloading;
                int mag = Mathf.Max(0, _weapon.currentAmmo);
                bool low = mag <= Mathf.Max(1, Mathf.CeilToInt(_weapon.maxMagazine * 0.25f));
                Color magCol = (mag <= 0 || low) ? AstralUITheme.Coral : (overcharged ? AstralUITheme.Gold : AstralUITheme.HealthWhite);

                string magText = mag.ToString();
                string resText = reloading ? "RELOADING..." : "/  ∞";
                int magSize = F(46);
                int resSize = reloading ? F(13) : F(18);
                float magW = TextWidth(magText, magSize, true);
                float resW = reloading ? AstralUITheme.MeasureTracked(resText, resSize, U(1.2f), true) : TextWidth(resText, resSize, true);
                float gap = U(8f);
                float total = magW + gap + resW;
                float startX = right - total;

                DrawShadowedText(new Rect(startX, ammoY, magW + U(4f), ammoH), magText, magSize, magCol, TextAnchor.MiddleLeft, true);
                if (reloading)
                {
                    float blink = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 9f);
                    DrawShadowedTracked(new Rect(startX + magW + gap, ammoY + ammoH * 0.5f - U(4f), resW + U(4f), U(22f)), resText, resSize,
                        AstralUITheme.WithAlpha(AstralUITheme.Gold, blink), U(1.2f), TextAnchor.MiddleLeft, true);
                }
                else
                {
                    DrawShadowedText(new Rect(startX + magW + gap, ammoY + ammoH * 0.5f - U(2f), resW + U(4f), U(26f)), resText, resSize,
                        AstralUITheme.WithAlpha(Silver, 0.9f), TextAnchor.MiddleLeft, true);
                }
            }

            // Compact [1] [2] [3] [4] selector strip
            float selGap = U(5f);
            float cellW = (blockW - selGap * 3f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                WeaponType wt = (WeaponType)i;
                bool active = _weapon != null && _weapon.ActiveWeapon == wt;
                Rect pr = new Rect(x + i * (cellW + selGap), selY, cellW, selH);
                AstralUITheme.Fill(pr, active ? AstralUITheme.WithAlpha(AstralUITheme.Gold, 0.22f) : new Color(0.03f, 0.04f, 0.08f, 0.58f));
                AstralUITheme.DrawBorder(pr, active ? AstralUITheme.Gold : new Color(1f, 1f, 1f, 0.16f), active ? Mathf.Max(1f, U(1.5f)) : 1f);
                if (active) AstralUITheme.Fill(new Rect(pr.x, pr.yMax - Mathf.Max(1.5f, U(2f)), pr.width, Mathf.Max(1.5f, U(2f))), AstralUITheme.Gold);

                ExoticWeaponController.WeaponConfig wcfg = ExoticWeaponController.GetConfig(wt);
                string shortName = (wcfg.shortName ?? string.Empty).ToUpperInvariant();
                string full = $"[{i + 1}] {shortName}";
                float fullW = AstralUITheme.MeasureTracked(full, F(9), U(0.8f), true);
                string txt = fullW <= cellW - U(6f) ? full : $"[{i + 1}]";
                DrawShadowedTracked(pr, txt, F(9),
                    active ? AstralUITheme.Gold : AstralUITheme.WithAlpha(Silver, 0.78f),
                    U(0.8f), TextAnchor.MiddleCenter, true);
            }
        }

        // ------------------------------------------------------------------
        // MID-RIGHT: Loot pickup feed
        // ------------------------------------------------------------------
        private void DrawLootFeed()
        {
            _zoneLoot = Rect.zero;
            const float life = 3.6f;
            float now = Time.unscaledTime;
            for (int i = _lootToasts.Count - 1; i >= 0; i--)
            {
                if (now - _lootToasts[i].time >= life) _lootToasts.RemoveAt(i);
            }
            if (_lootToasts.Count == 0) return;

            float w = Mathf.Min(U(260f), _sw * 0.4f);
            float h = U(40f);
            float gap = U(6f);
            float baseX = _sw - _pad - w;
            float bottomAnchor = (_zoneBottomRight.height > 0f ? _zoneBottomRight.y : _sh - _pad) - U(16f);

            // Keep the feed below the mission banner and clear of the top-center message stack on short views.
            float themeScale;
            float bannerTop = MissionBannerTopScreen(out themeScale);
            float topLimit = _pad;
            float bannerBottom = bannerTop + 104f * themeScale;
            if (bannerBottom + U(8f) > topLimit && _sh < bannerBottom + U(8f) + 4f * (h + gap) + (_sh - bottomAnchor))
            {
                // Only relevant when the banner band horizontally overlaps the feed.
                topLimit = bannerBottom + U(8f);
            }
            if (_zoneMessages.height > 0f && baseX < _zoneMessages.xMax + U(8f) && baseX + w > _zoneMessages.x - U(8f))
            {
                topLimit = Mathf.Max(topLimit, _zoneMessages.yMax + U(8f));
            }
            if (_zoneBoss.height > 0f && baseX < _zoneBoss.xMax + U(8f))
            {
                topLimit = Mathf.Max(topLimit, _zoneBoss.yMax + U(8f));
            }

            int n = _lootToasts.Count;
            int fit = Mathf.FloorToInt((bottomAnchor - topLimit + gap) / (h + gap));
            n = Mathf.Min(n, fit);
            if (n <= 0) return;
            float top = bottomAnchor;
            for (int k = 0; k < n; k++)
            {
                LootToast t = _lootToasts[_lootToasts.Count - 1 - k]; // newest at the bottom
                float age = now - t.time;
                float slideIn = Mathf.Clamp01(age / 0.22f);
                float fadeOut = Mathf.Clamp01((life - age) / 0.5f);
                float a = Mathf.Min(slideIn, fadeOut);
                float slide = (1f - slideIn) * U(30f) + (1f - fadeOut) * U(20f);

                float y = bottomAnchor - (k + 1) * h - k * gap;
                top = y;
                Rect r = new Rect(baseX + slide, y, w, h);
                AstralUITheme.Fill(r, new Color(10f / 255f, 14f / 255f, 22f / 255f, 0.66f * a));
                AstralUITheme.Fill(new Rect(r.x, r.y, U(3f), h), AstralUITheme.WithAlpha(t.accent, a));
                DrawDiamond(new Vector2(r.x + U(18f), r.y + h * 0.5f), U(9f), AstralUITheme.WithAlpha(t.accent, a), AstralUITheme.WithAlpha(t.accent, a), false);

                float tx = r.x + U(32f);
                float tw = w - U(40f);
                int ts = FitTracked(t.title, F(12), U(1.2f), tw, true);
                DrawShadowedTracked(new Rect(tx, r.y + U(4f), tw, U(18f)), t.title, ts, AstralUITheme.WithAlpha(AstralUITheme.HealthWhite, a), U(1.2f), TextAnchor.MiddleLeft, true);
                DrawShadowedTracked(new Rect(tx, r.y + U(21f), tw, U(15f)), t.sub, F(9), AstralUITheme.WithAlpha(t.accent, 0.95f * a), U(1.4f), TextAnchor.MiddleLeft, true);
            }
            _zoneLoot = new Rect(baseX, top, w, bottomAnchor - top);
        }

        // ------------------------------------------------------------------
        // Fate Wheel overlay (high-stakes exotic engram terminal)
        // ------------------------------------------------------------------
        private void DrawFateWheelOverlay()
        {
            AstralUITheme.DrawScrim(0.70f);

            float w = 860f;
            float h = 540f;
            float x = (_vw - w) * 0.5f;
            float y = (_vh - h) * 0.5f;
            Rect panel = new Rect(x, y, w, h);
            AstralUITheme.DrawGlassPanel(panel, AstralUITheme.Gold, true, 0.93f);
            // Dual-tone brackets: violet secondary accent
            AstralUITheme.DrawCornerBrackets(new Rect(panel.x - 6f, panel.y - 6f, panel.width + 12f, panel.height + 12f), AstralUITheme.WithAlpha(AstralUITheme.Cyan, 0.45f), 8f, 1f);

            AstralUITheme.DrawTracked(new Rect(x + 28f, y + 18f, 500f, 16f), "EXOTIC ENGRAM TERMINAL  //  HIGH-STAKES WAGER", 11, AstralUITheme.Gold, 3f, TextAnchor.MiddleLeft, true);
            AstralUITheme.DrawTracked(new Rect(x + 27f, y + 34f, 500f, 38f), "FATE WHEEL", 30, AstralUITheme.HealthWhite, 5f, TextAnchor.MiddleLeft, true);

            if (AstralUITheme.DrawCloseButton(new Rect(x + w - 52f, y + 22f, 28f, 28f)))
            {
                CloseFateWheel();
                return;
            }
            AstralUITheme.DrawTracked(new Rect(x + w - 150f, y + 22f, 90f, 28f), "[G] CLOSE", 10, AstralUITheme.Slate, 1.4f, TextAnchor.MiddleRight, true);

            // Odds pills
            float oy = y + 82f;
            float ox = x + 28f;
            string[] odds = { "50%  ASCENDED  1.55X", "15%  CORRUPTED MYTHIC  2.2X", "35%  BUST  PART LOST" };
            Color[] oddsCols = { AstralUITheme.Cyan, AstralUITheme.Violet, AstralUITheme.Coral };
            for (int i = 0; i < odds.Length; i++)
            {
                float pw = AstralUITheme.PillWidth(odds[i], 24f);
                AstralUITheme.DrawPill(new Rect(ox, oy, pw, 22f), odds[i], oddsCols[i], false);
                ox += pw + 8f;
            }

            // Detect a new result to trigger the spin animation & Persona wheel audio
            if (_lastSeenResult == null) _lastSeenResult = _fateWheel.lastResultMessage;
            if (_fateWheel.lastResultMessage != _lastSeenResult)
            {
                _lastSeenResult = _fateWheel.lastResultMessage;
                _spinStartTime = Time.unscaledTime;
                _lastWheelTickStep = -1;
                _wheelOutcomePlayed = false;
            }
            float spinT = Mathf.Clamp01((Time.unscaledTime - _spinStartTime) / 1.1f);
            if (spinT < 1f)
            {
                float easeAudio = 1f - Mathf.Pow(1f - spinT, 3f);
                int tickStep = Mathf.FloorToInt(easeAudio * 22f);
                if (tickStep > _lastWheelTickStep)
                {
                    _lastWheelTickStep = tickStep;
                    PersonaAudioDirector.PlayUIFateWheelTick();
                }
            }
            else if (!_wheelOutcomePlayed)
            {
                _wheelOutcomePlayed = true;
                string upperRes = (_fateWheel.lastResultMessage ?? string.Empty).ToUpperInvariant();
                if (upperRes.Contains("BUST") || upperRes.Contains("LOST") || upperRes.Contains("SHATTER"))
                {
                    PersonaAudioDirector.PlayUIBack();
                }
                else
                {
                    PersonaAudioDirector.PlayUIFateWheelWin();
                }
            }

            // Left: wagerable parts list
            float bodyY = y + 120f;
            float listW = 440f;
            float bodyH = h - 120f - 64f;
            Rect listRect = new Rect(x + 28f, bodyY, listW, bodyH);
            AstralUITheme.DrawCard(listRect, null, false);
            AstralUITheme.DrawSectionHeader(new Rect(listRect.x + 12f, listRect.y + 8f, listRect.width - 24f, 20f), "Select Wager", AstralUITheme.Gold);

            List<HarvestedPart> parts = _fateWheel.GetWagerableParts();
            if (parts.Count == 0)
            {
                AstralUITheme.DrawText(new Rect(listRect.x + 16f, listRect.y + 44f, listRect.width - 32f, 60f),
                    "No unslotted parts available. Break parts off the Crystal Beast first!", 13, AstralUITheme.Slate, TextAnchor.UpperLeft, false, true);
            }
            else
            {
                float rowH = 44f;
                Rect view = new Rect(listRect.x + 8f, listRect.y + 36f, listRect.width - 16f, listRect.height - 44f);
                Rect content = new Rect(0f, 0f, view.width - 18f, Mathf.Max(view.height, parts.Count * (rowH + 6f)));
                _fateScroll = GUI.BeginScrollView(view, _fateScroll, content);
                for (int i = 0; i < parts.Count; i++)
                {
                    HarvestedPart p = parts[i];
                    if (p == null) continue;
                    Rect row = new Rect(2f, i * (rowH + 6f), content.width - 4f, rowH);
                    bool selected = _fateWheel.selectedPartId == p.id;
                    Color rc = p.GetRarityColor();
                    if (AstralUITheme.InvisibleButton(row))
                    {
                        _fateWheel.selectedPartId = p.id;
                    }
                    AstralUITheme.DrawCard(row, rc, selected || AstralUITheme.IsHover(row));
                    AstralUITheme.DrawTracked(new Rect(row.x + 14f, row.y + 4f, row.width - 24f, 18f), p.GetRarityTag(), 9, rc, 1.6f, TextAnchor.MiddleLeft, true);
                    AstralUITheme.DrawText(new Rect(row.x + 14f, row.y + 20f, row.width - 24f, 20f), $"{p.displayName}  \u2022  {p.perkName}", 13, AstralUITheme.HealthWhite, TextAnchor.MiddleLeft, true);
                    if (selected)
                    {
                        AstralUITheme.DrawTracked(new Rect(row.x, row.y, row.width - 12f, row.height), "WAGERED", 9, AstralUITheme.Gold, 1.6f, TextAnchor.MiddleRight, true);
                    }
                }
                GUI.EndScrollView();
            }

            // Right: spinning reward display
            float rx = x + 28f + listW + 16f;
            float rw = w - 28f - (rx - x);
            Rect wheel = new Rect(rx, bodyY, rw, bodyH);
            AstralUITheme.DrawCard(wheel, null, false);
            AstralUITheme.DrawSectionHeader(new Rect(wheel.x + 12f, wheel.y + 8f, wheel.width - 24f, 20f), "Outcome", AstralUITheme.Cyan);

            Vector2 c = new Vector2(wheel.center.x, wheel.y + 36f + (wheel.height - 110f) * 0.5f + 10f);
            float radius = Mathf.Min(wheel.width * 0.36f, (wheel.height - 120f) * 0.5f);
            DrawFateDial(c, radius, spinT);

            Color resCol = _fateWheel.lastResultColor;
            string resMsg = spinT < 1f ? "Resolving quantum outcome..." : _fateWheel.lastResultMessage;
            AstralUITheme.DrawText(new Rect(wheel.x + 12f, wheel.yMax - 70f, wheel.width - 24f, 60f), resMsg, 13, spinT < 1f ? AstralUITheme.Slate : resCol, TextAnchor.UpperCenter, true, true);

            // Spin button
            bool canSpin = !string.IsNullOrEmpty(_fateWheel.selectedPartId) && parts.Count > 0;
            if (AstralUITheme.DrawActionButton(new Rect(x + (w - 300f) * 0.5f, y + h - 52f, 300f, 38f), "Spin the Fate Wheel", AstralUITheme.Gold, true, canSpin))
            {
                _fateWheel.SpinSelectedPart();
            }
            AstralUITheme.DrawTracked(new Rect(x + 28f, y + h - 52f, 200f, 38f), "[G] / [ESC] CLOSE", 10, AstralUITheme.Slate, 1.4f, TextAnchor.MiddleLeft, true);
        }

        private void DrawFateDial(Vector2 c, float radius, float spinT)
        {
            if (radius < 20f) return;
            // Ease-out rotation
            float ease = 1f - Mathf.Pow(1f - spinT, 3f);
            float rot = spinT < 1f ? ease * 1080f : 0f;
            float idle = spinT >= 1f ? Time.unscaledTime * 12f : 0f;

            // Segment ticks around the dial: 20 ticks -> 10 cyan (ascended), 3 violet (mythic), 7 coral (bust)
            const int ticks = 40;
            for (int i = 0; i < ticks; i++)
            {
                float a = (i / (float)ticks) * Mathf.PI * 2f + (rot + idle) * Mathf.Deg2Rad;
                float frac = i / (float)ticks;
                Color col = frac < 0.50f ? AstralUITheme.Cyan : (frac < 0.65f ? AstralUITheme.Violet : AstralUITheme.Coral);
                Vector2 dir = new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
                Vector2 p0 = c + dir * (radius - 12f);
                // Draw tick as small axis-aligned squares along the radius (cheap, no rotation needed)
                for (int k = 0; k < 4; k++)
                {
                    Vector2 pp = p0 + dir * (k * 3f);
                    AstralUITheme.Fill(new Rect(pp.x - 1.5f, pp.y - 1.5f, 3f, 3f), AstralUITheme.WithAlpha(col, spinT < 1f ? 0.95f : 0.75f));
                }
            }

            // Outer ring
            const int ring = 72;
            for (int i = 0; i < ring; i++)
            {
                float a = (i / (float)ring) * Mathf.PI * 2f;
                Vector2 pp = c + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * (radius + 4f);
                AstralUITheme.Fill(new Rect(pp.x - 1f, pp.y - 1f, 2f, 2f), AstralUITheme.WithAlpha(AstralUITheme.Gold, 0.55f));
            }

            // Pointer at top
            AstralUITheme.Fill(new Rect(c.x - 2f, c.y - radius - 16f, 4f, 14f), AstralUITheme.Gold);

            // Inner hub
            float hub = radius * 0.52f;
            Rect hubR = new Rect(c.x - hub, c.y - hub, hub * 2f, hub * 2f);
            AstralUITheme.Fill(hubR, AstralUITheme.WithAlpha(AstralUITheme.Obsidian, 0.9f));
            AstralUITheme.DrawBorder(hubR, AstralUITheme.WithAlpha(AstralUITheme.Gold, 0.6f), 1f);
            string hubText = spinT < 1f ? "..." : "FATE";
            AstralUITheme.DrawTracked(hubR, hubText, 16, AstralUITheme.Gold, 3f, TextAnchor.MiddleCenter, true);
        }

        private void CloseFateWheel()
        {
            _fateWheel.isOpen = false;
            PersonaAudioDirector.PlayUIBack();
            if (ExpeditionFlowManager.IsVictoryModalOpen)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        // ------------------------------------------------------------------
        // Skill Tree overlay (sci-fi subclass screen)
        // ------------------------------------------------------------------
        private void DrawSkillTreeOverlay()
        {
            AstralUITheme.DrawScrim(0.70f);

            float w = 1040f;
            float h = 624f;
            float x = (_vw - w) * 0.5f;
            float y = (_vh - h) * 0.5f;
            Rect panel = new Rect(x, y, w, h);
            AstralUITheme.DrawGlassPanel(panel, AstralUITheme.Violet, true, 0.93f);

            AstralUITheme.DrawTracked(new Rect(x + 28f, y + 18f, 600f, 16f), "SUBCLASS  //  SLOT EXTRACTED BOSS PARTS", 11, AstralUITheme.Violet, 3f, TextAnchor.MiddleLeft, true);
            AstralUITheme.DrawTracked(new Rect(x + 27f, y + 34f, 600f, 38f), "ASTRAL SKILL TREE", 30, AstralUITheme.HealthWhite, 5f, TextAnchor.MiddleLeft, true);

            if (AstralUITheme.DrawCloseButton(new Rect(x + w - 52f, y + 22f, 28f, 28f)))
            {
                CloseSkillTree();
                return;
            }
            AstralUITheme.DrawTracked(new Rect(x + w - 150f, y + 22f, 90f, 28f), "[K] CLOSE", 10, AstralUITheme.Slate, 1.4f, TextAnchor.MiddleRight, true);

            // Live stat summary strip
            Rect stats = new Rect(x + 28f, y + 84f, w - 56f, 34f);
            AstralUITheme.DrawCard(stats, AstralUITheme.Cyan, false);
            string statLine =
                $"WEAPON DMG x{_skillTree.GetWeaponDamageMultiplier():F2}     PART BREAK x{_skillTree.GetPartBreakMultiplier():F2}     " +
                $"AERIAL GLAIVE x{_skillTree.GetGlaiveAerialMultiplier():F2}     STEALTH CD x{_skillTree.GetStealthCooldownMultiplier():F2}     " +
                $"NOVA DMG x{_skillTree.GetNovaDamageMultiplier():F2}     NOVA RADIUS x{_skillTree.GetNovaRadiusMultiplier():F2}";
            AstralUITheme.DrawTracked(stats, statLine, 10, AstralUITheme.Hex("#D6E0EE"), 1.1f, TextAnchor.MiddleCenter, true);

            // 3 Branch Columns: Hunter / Assassin / Mage
            SkillBranch[] branches = { SkillBranch.Hunter, SkillBranch.Assassin, SkillBranch.Mage };
            Color[] branchCols = { AstralUITheme.Gold, AstralUITheme.Violet, AstralUITheme.Cyan };
            float colGap = 16f;
            float colW = (w - 56f - colGap * 2f) / 3f;
            float colTop = y + 132f;

            for (int b = 0; b < branches.Length; b++)
            {
                float cx = x + 28f + b * (colW + colGap);
                AstralUITheme.DrawSectionHeader(new Rect(cx, colTop, colW, 22f), $"{branches[b]} Branch", branchCols[b]);

                int row = 0;
                for (int i = 0; i < _skillTree.nodes.Count; i++)
                {
                    SkillNode node = _skillTree.nodes[i];
                    if (node.branch != branches[b]) continue;

                    float ny = colTop + 32f + row * 146f;
                    Rect card = new Rect(cx, ny, colW, 136f);
                    bool unlocked = node.IsUnlocked;
                    bool selected = _skillTree.selectedNodeId == node.nodeId && !unlocked;

                    AstralUITheme.Fill(card, unlocked ? AstralUITheme.WithAlpha(AstralUITheme.Hex("#16243D"), 0.95f) : AstralUITheme.ElevatedCard);
                    if (unlocked)
                    {
                        AstralUITheme.DrawBorder(card, AstralUITheme.WithAlpha(branchCols[b], 0.9f), 1.5f);
                        AstralUITheme.DrawGlowLine(new Rect(card.x, card.y, card.width, 2f), branchCols[b], 4f);
                        AstralUITheme.DrawCornerBrackets(card, AstralUITheme.WithAlpha(branchCols[b], 0.9f), 8f, 1.5f);
                    }
                    else
                    {
                        AstralUITheme.DrawBorder(card, selected ? AstralUITheme.Gold : AstralUITheme.HairlineWhite, selected ? 1.5f : 1f);
                    }
                    AstralUITheme.Fill(new Rect(card.x, card.y, 3f, card.height), unlocked ? branchCols[b] : AstralUITheme.WithAlpha(AstralUITheme.Slate, 0.5f));

                    AstralUITheme.DrawTracked(new Rect(card.x + 14f, card.y + 8f, card.width - 28f, 20f), (node.title ?? string.Empty).ToUpperInvariant(), 13, AstralUITheme.HealthWhite, 1.6f, TextAnchor.MiddleLeft, true);
                    AstralUITheme.DrawTracked(new Rect(card.x + 14f, card.y + 8f, card.width - 26f, 20f), unlocked ? "ACTIVE" : "EMPTY", 9, unlocked ? branchCols[b] : AstralUITheme.Slate, 1.4f, TextAnchor.MiddleRight, true);
                    AstralUITheme.DrawText(new Rect(card.x + 14f, card.y + 30f, card.width - 28f, 36f), node.description, 12, AstralUITheme.Slate, TextAnchor.UpperLeft, false, true);

                    if (unlocked)
                    {
                        Color pc = node.slottedPart != null ? node.slottedPart.GetRarityColor() : branchCols[b];
                        string slotted = node.slottedPart != null ? node.slottedPart.displayName : "";
                        AstralUITheme.DrawText(new Rect(card.x + 14f, card.y + 66f, card.width - 28f, 18f), slotted, 12, pc, TextAnchor.MiddleLeft, true);
                        AstralUITheme.DrawText(new Rect(card.x + 14f, card.y + 66f, card.width - 28f, 18f), $"+{node.GetEffectiveBonus() * 100f:F0}%", 13, branchCols[b], TextAnchor.MiddleRight, true);
                        if (AstralUITheme.DrawActionButton(new Rect(card.x + 14f, card.y + 96f, card.width - 28f, 28f), "Unslot Part", AstralUITheme.Coral, false))
                        {
                            _skillTree.UnslotNode(node.nodeId);
                        }
                    }
                    else
                    {
                        string btnLabel = selected ? "Selected \u2014 Pick Part Below" : "Select Node to Slot Part";
                        if (AstralUITheme.DrawActionButton(new Rect(card.x + 14f, card.y + 96f, card.width - 28f, 28f), btnLabel, selected ? AstralUITheme.Gold : AstralUITheme.Cyan, selected))
                        {
                            _skillTree.selectedNodeId = node.nodeId;
                        }
                    }
                    row++;
                }
            }

            // Bottom tray: Available Stashed (Extracted) Parts to slot
            float trayY = y + h - 150f;
            AstralUITheme.DrawSectionHeader(new Rect(x + 28f, trayY, w - 56f, 20f), "Extracted Stashed Parts", AstralUITheme.Gold);
            AstralUITheme.DrawTracked(new Rect(x + 28f, trayY + 20f, w - 56f, 16f), "CLICK A NODE, THEN CLICK A PART TO SLOT IT  //  EXTRACT CARRIED PARTS AT THE GOLDEN BEACON FIRST", 9, AstralUITheme.Slate, 1.2f, TextAnchor.MiddleLeft, true);

            int shown = 0;
            float chipGap = 10f;
            float chipW = (w - 56f - chipGap * 3f) / 4f;
            for (int i = 0; i < _player.stashedParts.Count && shown < 4; i++)
            {
                HarvestedPart p = _player.stashedParts[i];
                if (p == null || p.isSlotted) continue;

                Rect chip = new Rect(x + 28f + shown * (chipW + chipGap), trayY + 44f, chipW, 56f);
                Color rc = p.GetRarityColor();
                bool hover = AstralUITheme.IsHover(chip);
                if (AstralUITheme.InvisibleButton(chip))
                {
                    if (!string.IsNullOrEmpty(_skillTree.selectedNodeId))
                    {
                        if (_skillTree.SlotPartIntoNode(_skillTree.selectedNodeId, p))
                        {
                            PersonaAudioDirector.PlayUISkillUnlock();
                        }
                    }
                    else
                    {
                        _player.ShowNotification("Click a Skill Tree node above first, then click a part to slot it!");
                    }
                }
                AstralUITheme.DrawCard(chip, rc, hover);
                AstralUITheme.DrawTracked(new Rect(chip.x + 12f, chip.y + 6f, chip.width - 20f, 16f), p.GetRarityTag(), 9, rc, 1.4f, TextAnchor.MiddleLeft, true);
                AstralUITheme.DrawText(new Rect(chip.x + 12f, chip.y + 22f, chip.width - 20f, 18f), p.displayName, 12, AstralUITheme.HealthWhite, TextAnchor.MiddleLeft, true);
                AstralUITheme.DrawText(new Rect(chip.x + 12f, chip.y + 38f, chip.width - 20f, 14f), p.perkName, 10, AstralUITheme.Slate, TextAnchor.MiddleLeft);
                shown++;
            }

            if (shown == 0)
            {
                AstralUITheme.DrawText(new Rect(x + 28f, trayY + 50f, w - 56f, 24f),
                    "No unslotted stashed parts yet. Break boss parts and extract them at the Golden Beacon!", 13, AstralUITheme.Slate);
            }

            AstralUITheme.DrawTracked(new Rect(x + 28f, y + h - 30f, w - 56f, 18f), "[K] / [ESC] CLOSE", 10, AstralUITheme.Slate, 1.4f, TextAnchor.MiddleRight, true);
        }

        private void CloseSkillTree()
        {
            _skillTree.isOpen = false;
            PersonaAudioDirector.PlayUIBack();
            if (ExpeditionFlowManager.IsVictoryModalOpen)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }
}
