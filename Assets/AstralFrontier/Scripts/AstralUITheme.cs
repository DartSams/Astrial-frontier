using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    /// <summary>
    /// Shared procedural IMGUI theme for Astral Frontier: Destiny-inspired obsidian glass panels,
    /// hairline borders, corner brackets, tracked uppercase headers and responsive safe-area scaling.
    /// All textures are generated lazily once and cached. All GUIStyles are created lazily on first
    /// use from inside OnGUI (never from Awake/Start/static constructors).
    /// </summary>
    public static class AstralUITheme
    {
        // ------------------------------------------------------------------
        // Palette
        // ------------------------------------------------------------------
        public static readonly Color Obsidian = Hex("#070B14");
        public static readonly Color Glass = Hex("#0D1424", 0.84f);
        public static readonly Color ElevatedCard = Hex("#141E33", 0.90f);
        public static readonly Color HairlineCyan = Hex("#22D3EE", 0.28f);
        public static readonly Color HairlineWhite = Hex("#FFFFFF", 0.12f);
        public static readonly Color Cyan = Hex("#22D3EE");
        public static readonly Color Gold = Hex("#F5B841");
        public static readonly Color Violet = Hex("#A855F7");
        public static readonly Color Coral = Hex("#F43F5E");
        public static readonly Color ShieldTeal = Hex("#38BDF8");
        public static readonly Color HealthWhite = Hex("#F1F5F9");
        public static readonly Color Slate = Hex("#8FA3BF");

        public const float RefWidth = 1600f;
        public const float RefHeight = 900f;

        /// <summary>Fraction of the screen cropped on each edge by a centered 1.4x Game View zoom.</summary>
        private const float ZoomCropFraction = (1f - 1f / 1.4f) * 0.5f; // ~0.1429

        public static Color Hex(string hex, float alpha = 1f)
        {
            Color c;
            if (!ColorUtility.TryParseHtmlString(hex, out c)) c = Color.magenta;
            c.a = alpha;
            return c;
        }

        public static Color WithAlpha(Color c, float a)
        {
            c.a = a;
            return c;
        }

        // ------------------------------------------------------------------
        // Cached procedural textures
        // ------------------------------------------------------------------
        private static readonly Dictionary<int, Texture2D> _solidCache = new Dictionary<int, Texture2D>(64);
        private static Texture2D _white;
        private static Texture2D _leftScrim;
        private static Texture2D _topSheen;
        private static Texture2D _glowBar;
        private static Texture2D _diagStripe;
        private static Texture2D _cyanGoldRule;

        private static Texture2D NewTex(int w, int h)
        {
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            return t;
        }

        public static Texture2D White
        {
            get
            {
                if (_white == null)
                {
                    _white = NewTex(1, 1);
                    _white.SetPixel(0, 0, Color.white);
                    _white.Apply(false, false);
                }
                return _white;
            }
        }

        /// <summary>Cached 1x1 solid texture for a color (quantized to 8 bits per channel).</summary>
        public static Texture2D Solid(Color c)
        {
            int key = (Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f) << 24)
                    | (Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f) << 16)
                    | (Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f) << 8)
                    | Mathf.RoundToInt(Mathf.Clamp01(c.a) * 255f);
            Texture2D t;
            if (_solidCache.TryGetValue(key, out t) && t != null) return t;
            t = NewTex(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply(false, false);
            _solidCache[key] = t;
            return t;
        }

        /// <summary>Left-to-right dark scrim: opaque obsidian at the left edge fading to transparent.</summary>
        public static Texture2D LeftScrim
        {
            get
            {
                if (_leftScrim == null)
                {
                    const int w = 256;
                    _leftScrim = NewTex(w, 1);
                    for (int x = 0; x < w; x++)
                    {
                        float t = x / (float)(w - 1);
                        float a = Mathf.Pow(1f - t, 1.35f);
                        // Hold strong darkness through the text column, then fall off smoothly.
                        a = Mathf.Lerp(a, 1f - Mathf.SmoothStep(0f, 1f, t), 0.35f);
                        _leftScrim.SetPixel(x, 0, WithAlpha(Obsidian, Mathf.Clamp01(a)));
                    }
                    _leftScrim.Apply(false, false);
                }
                return _leftScrim;
            }
        }

        /// <summary>Top-to-bottom subtle white glass sheen.</summary>
        public static Texture2D TopSheen
        {
            get
            {
                if (_topSheen == null)
                {
                    const int h = 64;
                    _topSheen = NewTex(1, h);
                    for (int y = 0; y < h; y++)
                    {
                        // y = h-1 is the top in texture space
                        float t = 1f - y / (float)(h - 1);
                        float a = 0.07f * Mathf.Pow(1f - t, 2.2f);
                        _topSheen.SetPixel(0, y, new Color(1f, 1f, 1f, a));
                    }
                    _topSheen.Apply(false, false);
                }
                return _topSheen;
            }
        }

        /// <summary>Soft horizontal glow: transparent edges, bright center (vertical falloff).</summary>
        public static Texture2D GlowBar
        {
            get
            {
                if (_glowBar == null)
                {
                    const int h = 32;
                    _glowBar = NewTex(1, h);
                    for (int y = 0; y < h; y++)
                    {
                        float t = Mathf.Abs((y / (float)(h - 1)) * 2f - 1f);
                        float a = Mathf.Pow(1f - t, 2.5f);
                        _glowBar.SetPixel(0, y, new Color(1f, 1f, 1f, a));
                    }
                    _glowBar.Apply(false, false);
                }
                return _glowBar;
            }
        }

        /// <summary>Subtle diagonal accent stripes (white, low alpha).</summary>
        public static Texture2D DiagonalStripe
        {
            get
            {
                if (_diagStripe == null)
                {
                    const int s = 32;
                    _diagStripe = NewTex(s, s);
                    _diagStripe.wrapMode = TextureWrapMode.Repeat;
                    for (int y = 0; y < s; y++)
                    {
                        for (int x = 0; x < s; x++)
                        {
                            int d = (x + y) % 8;
                            float a = d < 2 ? 0.10f : 0f;
                            _diagStripe.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                        }
                    }
                    _diagStripe.Apply(false, false);
                }
                return _diagStripe;
            }
        }

        /// <summary>Cyan-to-gold horizontal gradient rule.</summary>
        public static Texture2D CyanGoldRule
        {
            get
            {
                if (_cyanGoldRule == null)
                {
                    const int w = 128;
                    _cyanGoldRule = NewTex(w, 1);
                    for (int x = 0; x < w; x++)
                    {
                        float t = x / (float)(w - 1);
                        Color c = Color.Lerp(Cyan, Gold, Mathf.SmoothStep(0f, 1f, t));
                        c.a = Mathf.Lerp(1f, 0.15f, Mathf.Pow(t, 1.6f));
                        _cyanGoldRule.SetPixel(x, 0, c);
                    }
                    _cyanGoldRule.Apply(false, false);
                }
                return _cyanGoldRule;
            }
        }

        // ------------------------------------------------------------------
        // Cached styles (created lazily inside OnGUI only)
        // ------------------------------------------------------------------
        private static bool _stylesReady;
        private static GUIStyle _label;
        private static GUIStyle _invisibleButton;
        private static GUIStyle _invisibleSlider;
        private static GUIStyle _invisibleThumb;

        public static GUIStyle Label
        {
            get { EnsureStyles(); return _label; }
        }

        public static void EnsureStyles()
        {
            if (_stylesReady && _label != null) return;
            _label = new GUIStyle(GUI.skin.label);
            _label.padding = new RectOffset(0, 0, 0, 0);
            _label.margin = new RectOffset(0, 0, 0, 0);
            _label.clipping = TextClipping.Clip;
            _label.wordWrap = false;
            _label.richText = false;

            _invisibleButton = new GUIStyle();
            _invisibleSlider = new GUIStyle();
            _invisibleThumb = new GUIStyle();
            _invisibleThumb.fixedWidth = 10f;
            _invisibleThumb.fixedHeight = 10f;
            _stylesReady = true;
        }

        // ------------------------------------------------------------------
        // Responsive scaling + safe area
        // ------------------------------------------------------------------
        private static Matrix4x4 _prevMatrix;
        private static int _scaleDepth;
        private static float _scale = 1f;

        public static float Scale => _scale;
        public static float VirtualWidth { get; private set; } = RefWidth;
        public static float VirtualHeight { get; private set; } = RefHeight;

        /// <summary>
        /// Scales GUI against a 1600x900 virtual reference. Returns the scale factor.
        /// Always pair with EndScaledGUI().
        /// </summary>
        public static float BeginScaledGUI(out float vw, out float vh)
        {
            EnsureStyles();
            float sw = Mathf.Max(1f, Screen.width);
            float sh = Mathf.Max(1f, Screen.height);
            float s = Mathf.Min(sw / RefWidth, sh / RefHeight);
            // Never let the UI get unreadably tiny, but never let it overflow either.
            s = Mathf.Clamp(s, 0.3f, 4f);
            if (RefWidth * s > sw) s = sw / RefWidth;
            if (RefHeight * s > sh) s = sh / RefHeight;

            if (_scaleDepth == 0) _prevMatrix = GUI.matrix;
            _scaleDepth++;
            _scale = s;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f)) * _prevMatrix;

            vw = sw / s;
            vh = sh / s;
            VirtualWidth = vw;
            VirtualHeight = vh;
            return s;
        }

        public static void EndScaledGUI()
        {
            if (_scaleDepth > 0) _scaleDepth--;
            GUI.matrix = _prevMatrix;
        }

        /// <summary>Horizontal safe inset (virtual px) that survives a centered 1.4x Game View zoom.</summary>
        public static float SafeX(float vw)
        {
            return Mathf.Max(28f, vw * ZoomCropFraction + 12f);
        }

        /// <summary>Vertical safe inset (virtual px) that survives a centered 1.4x Game View zoom.</summary>
        public static float SafeY(float vh)
        {
            return Mathf.Max(20f, vh * ZoomCropFraction + 8f);
        }

        /// <summary>Mouse position in virtual coordinates.</summary>
        public static Vector2 MouseVirtual
        {
            get
            {
                Vector2 m = Event.current != null ? Event.current.mousePosition : Vector2.zero;
                return m;
            }
        }

        public static bool IsHover(Rect r)
        {
            return r.Contains(MouseVirtual);
        }

        /// <summary>Convert a screen-pixel point (origin top-left) into virtual coordinates.</summary>
        public static Vector2 ScreenToVirtual(float sx, float sy)
        {
            float s = Mathf.Max(0.0001f, _scale);
            return new Vector2(sx / s, sy / s);
        }

        // ------------------------------------------------------------------
        // Primitive drawing
        // ------------------------------------------------------------------
        public static void Fill(Rect r, Color c)
        {
            if (r.width <= 0f || r.height <= 0f) return;
            Color prev = GUI.color;
            GUI.color = Tint(prev, c);
            GUI.DrawTexture(r, White);
            GUI.color = prev;
        }

        public static void DrawTex(Rect r, Texture tex, Color tint)
        {
            if (tex == null) return;
            Color prev = GUI.color;
            GUI.color = Tint(prev, tint);
            GUI.DrawTexture(r, tex);
            GUI.color = prev;
        }

        private static Color Tint(Color gui, Color c)
        {
            return new Color(c.r, c.g, c.b, c.a * gui.a);
        }

        public static void DrawBorder(Rect r, Color c, float t = 1f)
        {
            Fill(new Rect(r.x, r.y, r.width, t), c);
            Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
            Fill(new Rect(r.x, r.y + t, t, r.height - 2f * t), c);
            Fill(new Rect(r.xMax - t, r.y + t, t, r.height - 2f * t), c);
        }

        public static void DrawCornerBrackets(Rect r, Color col, float len = 10f, float thick = 1.5f)
        {
            float o = 3f; // sit just outside the panel edge
            float x0 = r.x - o, y0 = r.y - o, x1 = r.xMax + o, y1 = r.yMax + o;
            // Top-left
            Fill(new Rect(x0, y0, len, thick), col);
            Fill(new Rect(x0, y0, thick, len), col);
            // Top-right
            Fill(new Rect(x1 - len, y0, len, thick), col);
            Fill(new Rect(x1 - thick, y0, thick, len), col);
            // Bottom-left
            Fill(new Rect(x0, y1 - thick, len, thick), col);
            Fill(new Rect(x0, y1 - len, thick, len), col);
            // Bottom-right
            Fill(new Rect(x1 - len, y1 - thick, len, thick), col);
            Fill(new Rect(x1 - thick, y1 - len, thick, len), col);
        }

        /// <summary>Soft glow behind/around a horizontal line.</summary>
        public static void DrawGlowLine(Rect line, Color col, float glowPad = 5f)
        {
            DrawTex(new Rect(line.x, line.y - glowPad, line.width, line.height + glowPad * 2f), GlowBar, WithAlpha(col, col.a * 0.55f));
            Fill(line, col);
        }

        // ------------------------------------------------------------------
        // Panels & scrims
        // ------------------------------------------------------------------
        public static void DrawGlassPanel(Rect r, Color? accentTop = null, bool cornerBrackets = true, float alpha = 0.86f)
        {
            // Translucent obsidian base + glass tint
            Fill(r, WithAlpha(Obsidian, Mathf.Clamp01(alpha * 0.55f)));
            Color glass = Glass;
            glass.a = Mathf.Clamp01(alpha);
            Fill(r, glass);

            // Subtle top sheen
            DrawTex(r, TopSheen, Color.white);

            // Hairline borders
            DrawBorder(r, HairlineWhite, 1f);
            DrawBorder(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f), WithAlpha(HairlineCyan, 0.10f), 1f);

            if (accentTop.HasValue)
            {
                Color a = accentTop.Value;
                DrawGlowLine(new Rect(r.x, r.y, r.width, 2f), a, 4f);
            }

            if (cornerBrackets)
            {
                Color bc = accentTop.HasValue ? accentTop.Value : Cyan;
                DrawCornerBrackets(r, WithAlpha(bc, 0.9f), 12f, 1.5f);
                // Secondary gold ticks on the opposite diagonal for the Destiny dual-tone look
                float o = 3f;
                Fill(new Rect(r.xMax + o - 4f, r.y - o, 4f, 1.5f), WithAlpha(Gold, 0.85f));
                Fill(new Rect(r.x - o, r.yMax + o - 1.5f, 4f, 1.5f), WithAlpha(Gold, 0.85f));
            }
        }

        /// <summary>Lighter inset card inside a glass panel.</summary>
        public static void DrawCard(Rect r, Color? accentLeft = null, bool selected = false)
        {
            Fill(r, selected ? WithAlpha(Hex("#1B2A47"), 0.95f) : ElevatedCard);
            DrawBorder(r, selected ? WithAlpha(Cyan, 0.65f) : HairlineWhite, 1f);
            if (accentLeft.HasValue)
            {
                Fill(new Rect(r.x, r.y, 3f, r.height), accentLeft.Value);
            }
        }

        public static void DrawScrim(float alpha = 0.62f)
        {
            Fill(new Rect(0f, 0f, VirtualWidth, VirtualHeight), WithAlpha(Obsidian, alpha));
        }

        public static void DrawLeftGradientScrim(float widthFraction = 0.44f)
        {
            float vw = VirtualWidth;
            float vh = VirtualHeight;
            // Base gentle darkening of the whole frame for cinematic contrast
            Fill(new Rect(0f, 0f, vw, vh), WithAlpha(Obsidian, 0.18f));
            float w = Mathf.Clamp01(widthFraction) * vw + SafeX(vw);
            DrawTex(new Rect(0f, 0f, Mathf.Min(vw, w), vh), LeftScrim, new Color(1f, 1f, 1f, 0.96f));
            // Bottom fade for footer legibility
            Fill(new Rect(0f, vh - 6f, vw, 6f), WithAlpha(Obsidian, 0.0f));
        }

        // ------------------------------------------------------------------
        // Text
        // ------------------------------------------------------------------
        public static void DrawText(Rect r, string text, int size, Color col, TextAnchor anchor = TextAnchor.MiddleLeft, bool bold = false, bool wrap = false)
        {
            EnsureStyles();
            _label.fontSize = size;
            _label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            _label.alignment = anchor;
            _label.wordWrap = wrap;
            _label.normal.textColor = col;
            GUI.Label(r, text ?? string.Empty, _label);
        }

        /// <summary>Width of tracked text (approx; uses GUIStyle measurement per character).</summary>
        public static float MeasureTracked(string text, int size, float tracking, bool bold)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            EnsureStyles();
            _label.fontSize = size;
            _label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            _label.wordWrap = false;
            float w = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                w += CharWidth(text[i]);
                if (i < text.Length - 1) w += tracking;
            }
            return w;
        }

        private static readonly GUIContent _charContent = new GUIContent();
        private static float CharWidth(char ch)
        {
            _charContent.text = ch == ' ' ? " " : ch.ToString();
            return _label.CalcSize(_charContent).x;
        }

        /// <summary>Letter-spaced text. Tracking is in virtual pixels.</summary>
        public static void DrawTracked(Rect r, string text, int size, Color col, float tracking = 2f, TextAnchor anchor = TextAnchor.MiddleLeft, bool bold = true)
        {
            if (string.IsNullOrEmpty(text)) return;
            EnsureStyles();
            _label.fontSize = size;
            _label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            _label.alignment = TextAnchor.MiddleLeft;
            _label.wordWrap = false;
            _label.normal.textColor = col;

            float total = MeasureTracked(text, size, tracking, bold);
            float x = r.x;
            if (anchor == TextAnchor.MiddleCenter || anchor == TextAnchor.UpperCenter || anchor == TextAnchor.LowerCenter)
                x = r.x + (r.width - total) * 0.5f;
            else if (anchor == TextAnchor.MiddleRight || anchor == TextAnchor.UpperRight || anchor == TextAnchor.LowerRight)
                x = r.xMax - total;

            for (int i = 0; i < text.Length; i++)
            {
                float cw = CharWidth(text[i]);
                if (text[i] != ' ')
                {
                    _charContent.text = text[i].ToString();
                    GUI.Label(new Rect(x, r.y, cw + 4f, r.height), _charContent, _label);
                }
                x += cw + tracking;
            }
        }

        public static void DrawSectionHeader(Rect r, string title, Color accent)
        {
            string t = (title ?? string.Empty).ToUpperInvariant();
            float tw = MeasureTracked(t, 13, 2.2f, true);
            Fill(new Rect(r.x, r.y + r.height * 0.5f - 5f, 3f, 10f), accent);
            DrawTracked(new Rect(r.x + 10f, r.y, tw + 6f, r.height), t, 13, HealthWhite, 2.2f, TextAnchor.MiddleLeft, true);
            float lx = r.x + 10f + tw + 12f;
            if (lx < r.xMax)
            {
                Fill(new Rect(lx, r.y + r.height * 0.5f, r.xMax - lx, 1f), WithAlpha(accent, 0.35f));
            }
        }

        // ------------------------------------------------------------------
        // Persona UI Hover Audio Tracking (fires once per newly hovered control)
        // ------------------------------------------------------------------
        private static int _lastHoverRepaintFrame = -1;
        private static int _prevRepaintHoverId;
        private static int _currRepaintHoverId;

        private static void TrackHoverAudio(Rect r, string label, bool hover)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            if (Time.frameCount != _lastHoverRepaintFrame)
            {
                _prevRepaintHoverId = _currRepaintHoverId;
                _currRepaintHoverId = 0;
                _lastHoverRepaintFrame = Time.frameCount;
            }
            if (!hover) return;

            int id = 17;
            unchecked
            {
                id = id * 31 + Mathf.RoundToInt(r.x);
                id = id * 31 + Mathf.RoundToInt(r.y);
                id = id * 31 + Mathf.RoundToInt(r.width);
                id = id * 31 + (label != null ? label.GetHashCode() : 0);
                if (id == 0) id = 1;
            }

            _currRepaintHoverId = id;
            if (id != _prevRepaintHoverId)
            {
                _prevRepaintHoverId = id;
                PersonaAudioDirector.PlayUIHover();
            }
        }

        // ------------------------------------------------------------------
        // Buttons, pills, tabs
        // ------------------------------------------------------------------
        public static bool InvisibleButton(Rect r)
        {
            EnsureStyles();
            return GUI.Button(r, GUIContent.none, _invisibleButton);
        }

        /// <summary>Sleek Destiny-style menu row. Returns true when clicked.</summary>
        public static bool DrawNavButton(Rect r, string label, string sublabel, bool primary, Color accent)
        {
            bool hover = IsHover(r);
            TrackHoverAudio(r, label, hover);
            bool clicked = InvisibleButton(r);
            if (clicked) PersonaAudioDirector.PlayUIConfirm();

            if (primary)
            {
                Fill(r, hover ? WithAlpha(accent, 0.22f) : WithAlpha(accent, 0.10f));
            }
            else
            {
                Fill(r, hover ? WithAlpha(Hex("#FFFFFF"), 0.08f) : WithAlpha(Hex("#0B1220"), 0.35f));
            }
            DrawBorder(r, hover ? WithAlpha(accent, 0.55f) : HairlineWhite, 1f);

            // Left accent bar: always on primary, slides in on hover otherwise
            if (primary)
            {
                DrawGlowLine(new Rect(r.x, r.y, 3f, r.height), accent, 0f);
                Fill(new Rect(r.x - 3f, r.y, 3f, r.height), WithAlpha(accent, 0.35f));
            }
            else if (hover)
            {
                Fill(new Rect(r.x, r.y, 3f, r.height), accent);
            }

            string lab = (label ?? string.Empty).ToUpperInvariant();
            Color textCol = primary ? HealthWhite : (hover ? Color.white : Hex("#D6E0EE"));
            DrawTracked(new Rect(r.x + 20f, r.y, r.width - 40f, r.height), lab, primary ? 17 : 15, textCol, primary ? 2.6f : 2.0f, TextAnchor.MiddleLeft, true);

            if (!string.IsNullOrEmpty(sublabel))
            {
                DrawTracked(new Rect(r.x + 12f, r.y, r.width - 28f, r.height), sublabel.ToUpperInvariant(), 11, hover ? accent : Slate, 1.4f, TextAnchor.MiddleRight, true);
            }

            if (primary)
            {
                // Small chevron on the right
                float cx = r.xMax - 22f;
                float cy = r.center.y;
                Fill(new Rect(cx, cy - 5f, 2f, 6f), accent);
                Fill(new Rect(cx + 3f, cy - 2f, 2f, 5f), accent);
            }
            return clicked;
        }

        /// <summary>Compact action button used inside modals.</summary>
        public static bool DrawActionButton(Rect r, string label, Color accent, bool filled = false, bool enabled = true)
        {
            bool hover = enabled && IsHover(r);
            TrackHoverAudio(r, label, hover);
            bool clicked = InvisibleButton(r) && enabled;
            if (clicked) PersonaAudioDirector.PlayUIConfirm();
            if (filled)
            {
                Fill(r, WithAlpha(accent, enabled ? (hover ? 0.95f : 0.80f) : 0.25f));
                DrawBorder(r, WithAlpha(accent, 0.9f), 1f);
            }
            else
            {
                Fill(r, hover ? WithAlpha(accent, 0.18f) : WithAlpha(Hex("#0B1220"), 0.55f));
                DrawBorder(r, hover ? WithAlpha(accent, 0.8f) : WithAlpha(accent, 0.35f), 1f);
            }
            Color tc = !enabled ? Slate : (filled ? Obsidian : (hover ? Color.white : Hex("#E2E8F0")));
            DrawTracked(r, (label ?? string.Empty).ToUpperInvariant(), 12, tc, 1.6f, TextAnchor.MiddleCenter, true);
            return clicked;
        }

        public static bool DrawCloseButton(Rect r)
        {
            bool hover = IsHover(r);
            bool clicked = InvisibleButton(r);
            if (clicked) PersonaAudioDirector.PlayUIBack();
            Fill(r, hover ? WithAlpha(Coral, 0.25f) : WithAlpha(Hex("#0B1220"), 0.5f));
            DrawBorder(r, hover ? WithAlpha(Coral, 0.8f) : HairlineWhite, 1f);
            Color c = hover ? Color.white : Slate;
            float cx = r.center.x, cy = r.center.y;
            Matrix4x4 prev = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, new Vector2(cx, cy));
            Fill(new Rect(cx - 6f, cy - 1f, 12f, 2f), c);
            Fill(new Rect(cx - 1f, cy - 6f, 2f, 12f), c);
            GUI.matrix = prev;
            return clicked;
        }

        public static bool DrawTab(Rect r, string label, bool active, Color accent)
        {
            bool hover = IsHover(r);
            TrackHoverAudio(r, label, hover);
            bool clicked = InvisibleButton(r);
            if (clicked) PersonaAudioDirector.PlayUITabSwitch();
            Fill(r, active ? WithAlpha(accent, 0.16f) : (hover ? WithAlpha(Color.white, 0.06f) : WithAlpha(Hex("#0B1220"), 0.45f)));
            DrawBorder(r, active ? WithAlpha(accent, 0.55f) : HairlineWhite, 1f);
            if (active) DrawGlowLine(new Rect(r.x, r.yMax - 2f, r.width, 2f), accent, 3f);
            DrawTracked(r, (label ?? string.Empty).ToUpperInvariant(), 12, active ? HealthWhite : (hover ? Color.white : Slate), 1.8f, TextAnchor.MiddleCenter, true);
            return clicked;
        }

        public static void DrawPill(Rect r, string text, Color accent, bool filled = false)
        {
            if (filled)
            {
                Fill(r, WithAlpha(accent, 0.88f));
            }
            else
            {
                Fill(r, WithAlpha(accent, 0.10f));
                DrawBorder(r, WithAlpha(accent, 0.55f), 1f);
            }
            DrawTracked(r, (text ?? string.Empty).ToUpperInvariant(), 11, filled ? Obsidian : accent, 1.5f, TextAnchor.MiddleCenter, true);
        }

        public static float PillWidth(string text, float pad = 22f)
        {
            return MeasureTracked((text ?? string.Empty).ToUpperInvariant(), 11, 1.5f, true) + pad;
        }

        public static void DrawKeycap(Rect r, string key, Color accent)
        {
            Fill(r, WithAlpha(Hex("#0A1120"), 0.9f));
            DrawBorder(r, WithAlpha(accent, 0.6f), 1f);
            Fill(new Rect(r.x + 1f, r.yMax - 2f, r.width - 2f, 1f), WithAlpha(accent, 0.35f));
            DrawTracked(r, (key ?? string.Empty).ToUpperInvariant(), 11, HealthWhite, 1f, TextAnchor.MiddleCenter, true);
        }

        // ------------------------------------------------------------------
        // Bars & sliders
        // ------------------------------------------------------------------
        public static void DrawSegmentedBar(Rect r, float fill01, Color fillCol, Color bgCol, int segments = 10, bool showGlowEdge = true)
        {
            fill01 = Mathf.Clamp01(fill01);
            Fill(r, bgCol);
            DrawBorder(r, HairlineWhite, 1f);

            float innerX = r.x + 1f;
            float innerW = r.width - 2f;
            float fillW = innerW * fill01;
            if (fillW > 0f)
            {
                Fill(new Rect(innerX, r.y + 1f, fillW, r.height - 2f), fillCol);
                // subtle top highlight
                Fill(new Rect(innerX, r.y + 1f, fillW, Mathf.Max(1f, (r.height - 2f) * 0.28f)), WithAlpha(Color.white, 0.18f));
            }

            if (segments > 1)
            {
                float segW = innerW / segments;
                for (int i = 1; i < segments; i++)
                {
                    float sx = innerX + segW * i;
                    Fill(new Rect(sx - 1f, r.y + 1f, 2f, r.height - 2f), WithAlpha(Obsidian, 0.85f));
                }
            }

            if (showGlowEdge && fill01 > 0.001f && fill01 < 0.999f)
            {
                float ex = innerX + fillW;
                DrawTex(new Rect(ex - 6f, r.y - 4f, 12f, r.height + 8f), GlowBar, WithAlpha(fillCol, 0.0f));
                Fill(new Rect(ex - 1.5f, r.y - 2f, 3f, r.height + 4f), Color.white);
            }
            else if (showGlowEdge && fill01 >= 0.999f)
            {
                Fill(new Rect(r.xMax - 3f, r.y - 1f, 2f, r.height + 2f), WithAlpha(Color.white, 0.7f));
            }
        }

        /// <summary>Clean horizontal slider with glowing accent track fill. Returns the new value.</summary>
        public static float DrawSlider(Rect r, float value, float min, float max, Color accent)
        {
            EnsureStyles();
            float trackH = 4f;
            Rect track = new Rect(r.x, r.center.y - trackH * 0.5f, r.width, trackH);
            float t = Mathf.InverseLerp(min, max, value);

            Fill(track, WithAlpha(Hex("#1E293B"), 0.95f));
            DrawGlowLine(new Rect(track.x, track.y, track.width * t, trackH), accent, 3f);

            // tick marks
            for (int i = 0; i <= 10; i++)
            {
                float tx = track.x + track.width * (i / 10f);
                Fill(new Rect(tx, track.yMax + 4f, 1f, i % 5 == 0 ? 5f : 3f), WithAlpha(Slate, 0.45f));
            }

            float hx = track.x + track.width * t;
            Rect handle = new Rect(hx - 5f, r.center.y - 9f, 10f, 18f);
            bool hover = IsHover(r);
            Fill(handle, hover ? Color.white : HealthWhite);
            DrawBorder(handle, accent, 1f);

            // Invisible IMGUI slider handles input (including drag).
            Rect hit = new Rect(r.x - 5f, r.y, r.width + 10f, r.height);
            float v = GUI.HorizontalSlider(hit, value, min, max, _invisibleSlider, _invisibleThumb);
            return Mathf.Clamp(v, min, max);
        }

        public static bool DrawToggle(Rect r, bool value, string label, Color accent)
        {
            bool hover = IsHover(r);
            bool clicked = InvisibleButton(r);
            Rect box = new Rect(r.x, r.center.y - 9f, 18f, 18f);
            Fill(box, value ? WithAlpha(accent, 0.85f) : WithAlpha(Hex("#0B1220"), 0.8f));
            DrawBorder(box, value ? accent : (hover ? WithAlpha(accent, 0.7f) : WithAlpha(Slate, 0.6f)), 1f);
            if (value)
            {
                Fill(new Rect(box.x + 5f, box.y + 5f, 8f, 8f), Obsidian);
            }
            DrawTracked(new Rect(r.x + 28f, r.y, r.width - 28f, r.height), (label ?? string.Empty).ToUpperInvariant(), 12, hover ? Color.white : Hex("#D6E0EE"), 1.6f, TextAnchor.MiddleLeft, true);
            return clicked ? !value : value;
        }

        /// <summary>Ability tile with vertical cooldown fill and keycap badge.</summary>
        public static void DrawAbilityTile(Rect r, string key, string name, float cooldownRemaining, float cooldownTotal, Color accent, bool active = false, string activeLabel = null)
        {
            bool ready = cooldownRemaining <= 0.001f;
            Fill(r, WithAlpha(Hex("#0A1120"), 0.82f));

            if (!ready && cooldownTotal > 0f)
            {
                float frac = Mathf.Clamp01(cooldownRemaining / cooldownTotal);
                float fh = r.height * frac;
                Fill(new Rect(r.x, r.y, r.width, fh), WithAlpha(accent, 0.16f));
                Fill(new Rect(r.x, r.y + fh - 1f, r.width, 1f), WithAlpha(accent, 0.6f));
            }
            else if (ready)
            {
                Fill(new Rect(r.x, r.yMax - 2f, r.width, 2f), WithAlpha(accent, active ? 1f : 0.75f));
            }

            if (active)
            {
                DrawBorder(r, accent, 1.5f);
                DrawTex(new Rect(r.x, r.yMax - 10f, r.width, 14f), GlowBar, WithAlpha(accent, 0.5f));
            }
            else
            {
                DrawBorder(r, ready ? WithAlpha(accent, 0.45f) : HairlineWhite, 1f);
            }

            // keycap
            Rect kc = new Rect(r.x + 5f, r.y + 5f, Mathf.Min(r.width - 10f, 34f), 16f);
            DrawKeycap(kc, key, ready || active ? accent : Slate);

            if (!ready)
            {
                DrawText(new Rect(r.x, r.y + 22f, r.width, r.height - 36f), cooldownRemaining.ToString("F1"), 16, HealthWhite, TextAnchor.MiddleCenter, true);
            }
            else
            {
                DrawTracked(new Rect(r.x, r.y + 22f, r.width, r.height - 36f), active && !string.IsNullOrEmpty(activeLabel) ? activeLabel : "READY", 9, active ? accent : WithAlpha(accent, 0.9f), 1.2f, TextAnchor.MiddleCenter, true);
            }
            DrawTracked(new Rect(r.x + 2f, r.yMax - 16f, r.width - 4f, 14f), (name ?? string.Empty).ToUpperInvariant(), 8, ready ? Slate : WithAlpha(Slate, 0.7f), 0.8f, TextAnchor.MiddleCenter, true);
        }
    }
}
