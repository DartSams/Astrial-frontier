using UnityEngine;
using UnityEngine.SceneManagement;

namespace AstralFrontier
{
    public enum GameState
    {
        MainMenu,
        Playing,
        Paused
    }

    public class GameMenuManager : MonoBehaviour
    {
        public static GameMenuManager Instance { get; private set; }
        public static bool IsGameplayActive => (Instance == null || Instance.CurrentState == GameState.Playing) && !InventoryUI.IsOpen && !ControlsMenuUI.IsOpen;

        public GameState CurrentState { get; private set; } = GameState.MainMenu;

        public bool IsMainMenuOpen => CurrentState == GameState.MainMenu;
        public bool IsPaused => CurrentState == GameState.Paused;
        public bool IsAnyMenuOpen => CurrentState != GameState.Playing || InventoryUI.IsOpen || ControlsMenuUI.IsOpen;

        [Header("Main Menu Live Camera")]
        public float orbitRadius = 4.6f;
        public float orbitHeight = 1.85f;
        public float orbitSpeed = 9.5f;

        private PlayerController _player;
        private SkillTreeManager _skillTree;
        private FateWheelGambling _fateWheel;
        private Camera _mainCam;
        private DestinyPauseCharacterUI _destinyPauseUI;

        private bool _showSettingsPanel;
        private float _orbitAngle = -28f;

        private void Awake()
        {
            Instance = this;
            _player = GetComponent<PlayerController>();
            InventoryManager.EnsureRuntimeSystems();
            _skillTree = GetComponent<SkillTreeManager>();
            _fateWheel = GetComponent<FateWheelGambling>();
        }

        private void Start()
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
                _skillTree = _player.GetComponent<SkillTreeManager>();
                _fateWheel = _player.GetComponent<FateWheelGambling>();
                _mainCam = _player.playerCamera != null ? _player.playerCamera : Camera.main;
            }
            else
            {
                _mainCam = Camera.main;
            }

            EnsureDestinyPauseUI();
            EnterMainMenu();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Time.timeScale = 1f;
        }

        private void Update()
        {
            if (CurrentState == GameState.MainMenu)
            {
                UpdateMainMenuCamera();
                if (!ControlsMenuUI.IsOpen && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space)))
                {
                    StartGameplay();
                }
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                // The Expedition Complete modal owns the screen: ignore ESC so Pause never stacks
                // on top of it and the cursor is never re-locked while its buttons are showing.
                if (ExpeditionFlowManager.IsVictoryModalOpen)
                {
                    return;
                }

                // Close dedicated Controls or Inventory overlays first without toggling Pause Menu
                if (ControlsMenuUI.IsOpen || ControlsMenuUI.LastClosedFrame == Time.frameCount)
                {
                    ControlsMenuUI.Close(CurrentState == GameState.Playing);
                    return;
                }
                if (InventoryUI.IsOpen || InventoryUI.LastClosedFrame == Time.frameCount)
                {
                    InventoryUI.Close(CurrentState == GameState.Playing);
                    return;
                }

                if (CurrentState == GameState.Playing)
                {
                    // Close Fate Wheel or Skill Tree first if open; otherwise open Pause Menu
                    if (_player != null && _player.IsAnyOverlayOpen())
                    {
                        if (_fateWheel != null) _fateWheel.isOpen = false;
                        if (_skillTree != null) _skillTree.isOpen = false;
                        SetCursorLocked(true);
                    }
                    else
                    {
                        PauseGame();
                    }
                }
                else if (CurrentState == GameState.Paused)
                {
                    ResumeGame();
                }
            }
        }

        private void UpdateMainMenuCamera()
        {
            if (_mainCam == null) _mainCam = Camera.main;
            if (_mainCam == null || _player == null) return;

            _orbitAngle += Time.unscaledDeltaTime * orbitSpeed;
            // Gentle cinematic arc behind & beside the cloaked Hunter looking toward the Spire Plaza & Ringed Planet
            float rad = Mathf.Sin(_orbitAngle * Mathf.Deg2Rad) * 0.58f;
            Transform pt = _player.transform;
            Vector3 backDir = -pt.forward;
            Vector3 rightDir = pt.right;

            Vector3 offset = (backDir * Mathf.Cos(rad) + rightDir * Mathf.Sin(rad)) * orbitRadius;
            offset.y = orbitHeight + Mathf.Sin(_orbitAngle * 0.05f) * 0.22f;

            Vector3 targetPos = pt.position + offset;
            Vector3 lookTarget = pt.position + Vector3.up * 1.38f + pt.forward * 6.5f;

            _mainCam.transform.position = Vector3.Lerp(_mainCam.transform.position, targetPos, Time.unscaledDeltaTime * 3.5f);
            Quaternion targetRot = Quaternion.LookRotation((lookTarget - _mainCam.transform.position).normalized, Vector3.up);
            _mainCam.transform.rotation = Quaternion.Slerp(_mainCam.transform.rotation, targetRot, Time.unscaledDeltaTime * 4.0f);
            _mainCam.fieldOfView = Mathf.Lerp(_mainCam.fieldOfView, _player.baseFov, Time.unscaledDeltaTime * 4.0f);
        }

        public void EnterMainMenu()
        {
            if (CurrentState != GameState.MainMenu) PersonaAudioDirector.PlayUIBack();
            CurrentState = GameState.MainMenu;
            Time.timeScale = 1f;
            _showSettingsPanel = false;
            if (_destinyPauseUI != null) _destinyPauseUI.OnPauseClosed();
            if (_fateWheel != null) _fateWheel.isOpen = false;
            if (_skillTree != null) _skillTree.isOpen = false;
            InventoryUI.Close(false);
            ControlsMenuUI.Close(false);
            SetCursorLocked(false);
        }

        public void StartGameplay()
        {
            CurrentState = GameState.Playing;
            Time.timeScale = 1f;
            _showSettingsPanel = false;
            InventoryUI.Close(false);
            ControlsMenuUI.Close(false);
            SetCursorLocked(true);
            if (_player != null)
            {
                _player.ShowNotification("DEPLOYED! Hunt the Crystal Beast, break its glowing parts, and extract at the Golden Beacon!");
            }
        }

        public void PauseGame()
        {
            CurrentState = GameState.Paused;
            PersonaAudioDirector.PlayUIPauseOpen();
            Time.timeScale = 0f;
            _showSettingsPanel = false;
            EnsureDestinyPauseUI();
            if (_destinyPauseUI != null) _destinyPauseUI.OnPauseOpened();
            SetCursorLocked(false);
        }

        public void ResumeGame()
        {
            CurrentState = GameState.Playing;
            PersonaAudioDirector.PlayUIBack();
            Time.timeScale = 1f;
            _showSettingsPanel = false;
            if (_destinyPauseUI != null) _destinyPauseUI.OnPauseClosed();
            SetCursorLocked(true);
        }

        public void RestartExpedition()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        public void QuitGame()
        {
            Time.timeScale = 1f;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        // ------------------------------------------------------------------
        // GUI
        // ------------------------------------------------------------------
        private void OnGUI()
        {
            if (CurrentState == GameState.Playing) return;

            float vw, vh;
            AstralUITheme.BeginScaledGUI(out vw, out vh);
            GUI.depth = -5;

            if (CurrentState == GameState.MainMenu)
            {
                DrawMainMenu(vw, vh);
            }
            else if (CurrentState == GameState.Paused)
            {
                DrawPauseMenu(vw, vh);
            }

            AstralUITheme.EndScaledGUI();
        }

        private string SeedText()
        {
            return ProceduralWorldGenerator.Instance != null
                ? $"WORLD SEED  #{ProceduralWorldGenerator.Instance.currentSeed}"
                : "WORLD SEED  ------";
        }

        private void DrawMainMenu(float vw, float vh)
        {
            AstralUITheme.DrawLeftGradientScrim(0.46f);

            float safeX = AstralUITheme.SafeX(vw);
            float safeY = AstralUITheme.SafeY(vh);
            float left = Mathf.Max(72f, safeX);

            const float colW = 440f;
            const float blockH = 600f;
            float top = Mathf.Clamp((vh - blockH) * 0.5f, safeY, Mathf.Max(safeY, vh - safeY - blockH));

            // Eyebrow
            AstralUITheme.Fill(new Rect(left, top + 8f, 26f, 2f), AstralUITheme.Cyan);
            AstralUITheme.DrawTracked(new Rect(left + 36f, top, colW - 36f, 18f), "PVE SCI-FI LOOTER-EXTRACTION", 12, AstralUITheme.Cyan, 3.2f, TextAnchor.MiddleLeft, true);

            // Title (two stacked lines keep it bold and never clipped)
            AstralUITheme.DrawTracked(new Rect(left - 2f, top + 26f, colW + 80f, 70f), "ASTRAL", 62, AstralUITheme.HealthWhite, 8f, TextAnchor.MiddleLeft, true);
            AstralUITheme.DrawTracked(new Rect(left - 2f, top + 94f, colW + 80f, 70f), "FRONTIER", 62, AstralUITheme.HealthWhite, 8f, TextAnchor.MiddleLeft, true);

            // Cyan-to-gold gradient rule
            AstralUITheme.DrawTex(new Rect(left, top + 172f, 330f, 2f), AstralUITheme.CyanGoldRule, Color.white);

            // Mission brief
            AstralUITheme.DrawText(new Rect(left, top + 184f, colW, 40f),
                "Hunt the Astral Crystal Beast, shatter its glowing parts, wager loot on the Fate Wheel, and extract alive.",
                14, AstralUITheme.Slate, TextAnchor.UpperLeft, false, true);

            // World seed pill
            string seed = SeedText();
            float pillW = AstralUITheme.PillWidth(seed, 28f);
            AstralUITheme.DrawPill(new Rect(left, top + 230f, pillW, 24f), seed, AstralUITheme.Gold, false);

            // Nav buttons
            float btnY = top + 276f;
            const float btnW = 380f;
            const float btnH = 46f;
            const float step = 54f;

            if (AstralUITheme.DrawNavButton(new Rect(left, btnY, btnW, btnH + 4f), "Deploy to Frontier", "ENTER", true, AstralUITheme.Cyan))
            {
                StartGameplay();
            }
            if (AstralUITheme.DrawNavButton(new Rect(left, btnY + step + 4f, btnW, btnH - 4f), "New Random World", "F5", false, AstralUITheme.Cyan))
            {
                if (ProceduralWorldGenerator.Instance != null)
                {
                    ProceduralWorldGenerator.Instance.GenerateNewRandomWorld();
                }
            }
            if (AstralUITheme.DrawNavButton(new Rect(left, btnY + step * 2f + 4f, btnW, btnH - 4f), "Controls & Abilities", "H", false, AstralUITheme.Cyan))
            {
                _showSettingsPanel = false;
                ControlsMenuUI.Toggle();
            }
            if (AstralUITheme.DrawNavButton(new Rect(left, btnY + step * 3f + 4f, btnW, btnH - 4f), "Settings", _showSettingsPanel ? "OPEN" : "", false, AstralUITheme.Cyan))
            {
                _showSettingsPanel = !_showSettingsPanel;
            }
            if (AstralUITheme.DrawNavButton(new Rect(left, btnY + step * 4f + 4f, btnW, btnH - 4f), "Quit", "", false, AstralUITheme.Coral))
            {
                QuitGame();
            }

            // Settings glass panel to the right of the nav column (kept inside the safe area)
            if (_showSettingsPanel && !ControlsMenuUI.IsOpen)
            {
                float sx = left + btnW + 48f;
                float sw = 420f;
                if (sx + sw > vw - safeX)
                {
                    // Not enough room beside the column: place it centered-right but still safe
                    sx = Mathf.Max(left, vw - safeX - sw);
                }
                float sh = SettingsPanelHeight;
                float sy = Mathf.Clamp(btnY - 40f, safeY, Mathf.Max(safeY, vh - safeY - sh));
                DrawSettingsPanel(new Rect(sx, sy, sw, sh), true);
            }

            // Bottom-left keybind footer
            float fy = vh - safeY - 18f;
            AstralUITheme.DrawTracked(new Rect(left, fy, 600f, 18f), "[ENTER] DEPLOY      [ESC] PAUSE      [H] CONTROLS", 11, AstralUITheme.WithAlpha(AstralUITheme.Slate, 0.9f), 1.8f, TextAnchor.MiddleLeft, true);

            // Subtle top-right build tag
            AstralUITheme.DrawTracked(new Rect(vw - safeX - 300f, safeY, 300f, 18f), "ASTRAL FRONTIER  //  PROTOTYPE", 10, AstralUITheme.WithAlpha(AstralUITheme.Slate, 0.7f), 1.8f, TextAnchor.MiddleRight, true);
        }

        private void EnsureDestinyPauseUI()
        {
            if (_destinyPauseUI == null)
            {
                _destinyPauseUI = GetComponent<DestinyPauseCharacterUI>();
                if (_destinyPauseUI == null)
                {
                    _destinyPauseUI = gameObject.AddComponent<DestinyPauseCharacterUI>();
                }
            }
            if (_destinyPauseUI != null)
            {
                _destinyPauseUI.Initialize(this, _player, _skillTree);
            }
        }

        private void DrawPauseMenu(float vw, float vh)
        {
            EnsureDestinyPauseUI();
            if (_destinyPauseUI != null)
            {
                _destinyPauseUI.DrawPauseHub(vw, vh);
            }
        }

        internal void DrawSettingsPanelEmbedded(Rect r)
        {
            DrawSettingsPanel(r, false, false);
        }

        private const float SettingsPanelHeight = 612f;
        private static readonly int[] FpsLimitOptions = { 60, 120, -1 };
        private static readonly string[] FpsLimitLabels = { "60", "120", "MAX" };

        // Cached readout strings so the Settings panel allocates nothing per repaint.
        private int _fpsBadgeValue = -1;
        private string _fpsBadgeText = "-- FPS";
        private int _renderDistLabelValue = -1;
        private string _renderDistLabelText = "155m";

        private void DrawSettingsPanel(Rect r, bool showBack, bool showCloseButton = true)
        {
            AstralUITheme.DrawGlassPanel(r, AstralUITheme.Gold, true, 0.92f);

            float x = r.x + 28f;
            float w = r.width - 56f;

            AstralUITheme.DrawTracked(new Rect(x, r.y + 18f, w, 16f), "SYSTEM  //  LIVE", 11, AstralUITheme.Gold, 3f, TextAnchor.MiddleLeft, true);
            AstralUITheme.DrawTracked(new Rect(x - 1f, r.y + 34f, w, 34f), "SETTINGS", 26, AstralUITheme.HealthWhite, 4f, TextAnchor.MiddleLeft, true);

            PerformanceQualityManager perf = PerformanceQualityManager.EnsureInstance();

            // Subtle live FPS badge (left of the close button) so tuning render distance shows its effect immediately
            int fpsNow = Mathf.RoundToInt(perf.CurrentFps);
            if (fpsNow != _fpsBadgeValue)
            {
                _fpsBadgeValue = fpsNow;
                _fpsBadgeText = fpsNow > 0 ? $"{fpsNow} FPS" : "-- FPS";
            }
            Color fpsCol = fpsNow >= 55 ? AstralUITheme.Cyan : (fpsNow >= 30 ? AstralUITheme.Gold : AstralUITheme.Coral);
            float fpsX = showCloseButton ? (r.xMax - 50f - 78f) : (r.xMax - 28f - 78f);
            AstralUITheme.DrawPill(new Rect(fpsX, r.y + 21f, 78f, 24f), _fpsBadgeText, fpsCol, false);

            if (showCloseButton && AstralUITheme.DrawCloseButton(new Rect(r.xMax - 44f, r.y + 20f, 26f, 26f)))
            {
                _showSettingsPanel = false;
                return;
            }

            if (_player == null)
            {
                AstralUITheme.DrawText(new Rect(x, r.y + 90f, w, 30f), "PlayerController not found.", 13, AstralUITheme.Slate);
                return;
            }

            float y = r.y + 82f;

            // Master Volume
            float vol = AudioListener.volume;
            DrawSettingLabel(x, y, w, "Master Volume", $"{Mathf.RoundToInt(vol * 100f)}%");
            AudioListener.volume = AstralUITheme.DrawSlider(new Rect(x, y + 22f, w, 20f), vol, 0f, 1f, AstralUITheme.Cyan);

            y += 52f;
            DrawSettingLabel(x, y, w, "Mouse Sensitivity", $"{_player.mouseSensitivity:F2}");
            _player.mouseSensitivity = AstralUITheme.DrawSlider(new Rect(x, y + 22f, w, 20f), _player.mouseSensitivity, 0.5f, 6.0f, AstralUITheme.Cyan);

            y += 52f;
            DrawSettingLabel(x, y, w, "Field of View (FOV)", $"{_player.baseFov:F0}");
            _player.baseFov = AstralUITheme.DrawSlider(new Rect(x, y + 22f, w, 20f), _player.baseFov, 55f, 95f, AstralUITheme.Cyan);

            y += 48f;
            _player.invertY = AstralUITheme.DrawToggle(new Rect(x, y, w, 26f), _player.invertY, "Invert Mouse Y-Axis", AstralUITheme.Cyan);

            y += 34f;
            AstralUITheme.Fill(new Rect(x, y, w, 1f), AstralUITheme.HairlineWhite);
            y += 10f;
            AstralUITheme.DrawTracked(new Rect(x, y, w, 16f), "GRAPHICS  //  PERFORMANCE", 10, AstralUITheme.Gold, 2.6f, TextAnchor.MiddleLeft, true);
            y += 22f;

            // Graphics Preset pills
            DrawSettingLabel(x, y, w, "Graphics Preset", PresetName(perf.Preset));
            y += 24f;
            const float pillGap = 8f;
            float pillW = (w - pillGap * 3f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                GraphicsQualityPreset p = (GraphicsQualityPreset)i;
                Rect pr = new Rect(x + i * (pillW + pillGap), y, pillW, 28f);
                if (AstralUITheme.DrawTab(pr, PresetPillName(p), perf.Preset == p, AstralUITheme.Gold) && perf.Preset != p)
                {
                    perf.SetPreset(p);
                }
            }

            y += 38f;
            // Render Distance slider (60m - 350m) with live meter readout
            int rdNow = Mathf.RoundToInt(perf.RenderDistance);
            if (rdNow != _renderDistLabelValue)
            {
                _renderDistLabelValue = rdNow;
                _renderDistLabelText = $"{rdNow}m";
            }
            DrawSettingLabel(x, y, w, "Render Distance", _renderDistLabelText);
            float newRd = AstralUITheme.DrawSlider(new Rect(x, y + 22f, w, 20f), perf.RenderDistance,
                PerformanceQualityManager.MinRenderDistance, PerformanceQualityManager.MaxRenderDistance, AstralUITheme.Cyan);
            if (Mathf.Abs(newRd - perf.RenderDistance) > 0.05f)
            {
                perf.SetRenderDistance(newRd);
            }

            y += 52f;
            // FPS Limit selector
            DrawSettingLabel(x, y, w, "FPS Limit", perf.TargetFps < 0 ? "MAX" : perf.TargetFps.ToString());
            y += 24f;
            float fpsW = (w - pillGap * 2f) / 3f;
            int[] fpsOptions = FpsLimitOptions;
            string[] fpsLabels = FpsLimitLabels;
            for (int i = 0; i < 3; i++)
            {
                Rect fr = new Rect(x + i * (fpsW + pillGap), y, fpsW, 28f);
                bool active = perf.TargetFps == fpsOptions[i];
                if (AstralUITheme.DrawTab(fr, fpsLabels[i], active, AstralUITheme.Cyan) && !active)
                {
                    perf.SetTargetFps(fpsOptions[i]);
                }
            }

            y += 42f;
            if (AstralUITheme.DrawActionButton(new Rect(x, y, 170f, 34f), "Reset Defaults", AstralUITheme.Slate, false))
            {
                _player.mouseSensitivity = 2.6f;
                _player.baseFov = 62f;
                _player.invertY = false;
                AudioListener.volume = 1f;
                perf.ResetToDefaults();
            }
            if (showBack)
            {
                if (AstralUITheme.DrawActionButton(new Rect(x + w - 120f, y, 120f, 34f), "Back", AstralUITheme.Cyan, false))
                {
                    _showSettingsPanel = false;
                }
            }
        }

        private static string PresetName(GraphicsQualityPreset p)
        {
            switch (p)
            {
                case GraphicsQualityPreset.Low: return "LOW";
                case GraphicsQualityPreset.High: return "HIGH";
                case GraphicsQualityPreset.Ultra: return "ULTRA";
                default: return "MEDIUM";
            }
        }

        private static string PresetPillName(GraphicsQualityPreset p)
        {
            return p == GraphicsQualityPreset.Medium ? "MED" : PresetName(p);
        }

        private void DrawSettingLabel(float x, float y, float w, string label, string value)
        {
            AstralUITheme.DrawTracked(new Rect(x, y, w * 0.7f, 22f), label.ToUpperInvariant(), 12, AstralUITheme.Hex("#D6E0EE"), 1.8f, TextAnchor.MiddleLeft, true);
            AstralUITheme.DrawText(new Rect(x + w * 0.5f, y, w * 0.5f, 22f), value, 14, AstralUITheme.Cyan, TextAnchor.MiddleRight, true);
        }

        // Legacy side panel kept for API/back-compat; the dedicated ControlsMenuUI overlay is used instead.
        private void DrawControlsSidePanel(Rect r)
        {
            AstralUITheme.DrawGlassPanel(r, AstralUITheme.Cyan, true, 0.92f);
            AstralUITheme.DrawSectionHeader(new Rect(r.x + 20f, r.y + 16f, r.width - 40f, 24f), "Controls & Abilities", AstralUITheme.Gold);

            string controlsText =
                "MOVEMENT & WEAPONS\n" +
                "  WASD / Space  —  Move & Double-Jump\n" +
                "  Left Ctrl  —  Sprint\n" +
                "  LMB / RMB  —  3-Round Exotic Pulse Rifle / ADS\n" +
                "  R  —  Reload Pulse Rifle\n" +
                "  1 / 2  —  Switch Pulse Rifle / Energy Glaive\n\n" +
                "CLASS ABILITIES\n" +
                "  Q  —  Energy Glaive Aerial Vault (Hunter)\n" +
                "  E  —  3-Hit Glaive Slash Combo (+60% Airborne Part Break)\n" +
                "  Shift / C  —  Assassin Stealth Blink (4s Cloak + 2.5x Crit)\n" +
                "  F  —  Wizard Space-Magic Nova (AoE + Boss Stagger)\n\n" +
                "EXTRACTION & PROGRESSION\n" +
                "  Hold X at Golden Beacon  —  Extract Carried Parts (10s)\n" +
                "  G  —  Open Fate Wheel Gambling Terminal\n" +
                "  K  —  Open 3-Branch Skill Tree\n" +
                "  Esc  —  Close Menu / Pause Expedition";

            AstralUITheme.DrawText(new Rect(r.x + 20f, r.y + 52f, r.width - 40f, r.height - 68f), controlsText, 13, AstralUITheme.HealthWhite, TextAnchor.UpperLeft, false, true);
        }
    }
}
