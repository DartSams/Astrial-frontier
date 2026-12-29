using UnityEngine;

namespace AstralFrontier
{
    /// <summary>
    /// Dedicated Controls Menu overlay toggleable anytime with [H] or [F1],
    /// and openable from both Main Menu and Pause Menu.
    /// </summary>
    public class ControlsMenuUI : MonoBehaviour
    {
        public static ControlsMenuUI Instance { get; private set; }
        public static bool IsOpen { get; private set; }
        public static int LastClosedFrame { get; private set; } = -10;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            IsOpen = false;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                IsOpen = false;
            }
        }

        public static void Open()
        {
            if (Instance == null) InventoryManager.EnsureRuntimeSystems();
            if (IsOpen) return;
            if (ExpeditionFlowManager.IsVictoryModalOpen) return;

            InventoryUI.Close(false);
            IsOpen = true;
            SetCursorLocked(false);
            PersonaAudioDirector.PlayUITabSwitch();
        }

        public static void Close(bool relockIfPlaying = true)
        {
            if (!IsOpen) return;
            IsOpen = false;
            LastClosedFrame = Time.frameCount;

            if (relockIfPlaying)
            {
                PersonaAudioDirector.PlayUIBack();
                if (GameMenuManager.IsGameplayActive && !ExpeditionFlowManager.IsVictoryModalOpen)
                {
                    SetCursorLocked(true);
                }
            }
        }

        public static void Toggle()
        {
            if (IsOpen) Close(true);
            else Open();
        }

        private static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void Update()
        {
            if (IsOpen && ExpeditionFlowManager.IsVictoryModalOpen)
            {
                Close(false);
                return;
            }

            if (Input.GetKeyDown(KeyCode.H) || Input.GetKeyDown(KeyCode.F1))
            {
                Toggle();
                return;
            }

            if (IsOpen && Input.GetKeyDown(KeyCode.Escape))
            {
                Close(true);
            }
        }

        private void OnGUI()
        {
            if (!IsOpen) return;

            GUI.depth = -20;

            float vw, vh;
            AstralUITheme.BeginScaledGUI(out vw, out vh);
            float safeX = AstralUITheme.SafeX(vw);
            float safeY = AstralUITheme.SafeY(vh);

            AstralUITheme.DrawScrim(0.74f);

            float w = Mathf.Min(960f, vw - safeX * 2f);
            float h = Mathf.Min(610f, vh - safeY * 2f);
            float x = (vw - w) * 0.5f;
            float y = (vh - h) * 0.5f;
            Rect panel = new Rect(x, y, w, h);

            AstralUITheme.DrawGlassPanel(panel, AstralUITheme.Cyan, true, 0.94f);

            AstralUITheme.DrawTracked(new Rect(x + 28f, y + 18f, 640f, 16f), "ASTRAL FRONTIER  //  PRESS [H] OR [F1] ANYTIME TO TOGGLE THIS REFERENCE", 11, AstralUITheme.Cyan, 2.6f, TextAnchor.MiddleLeft, true);
            AstralUITheme.DrawTracked(new Rect(x + 27f, y + 34f, 640f, 38f), "CONTROLS & KEYBINDS", 30, AstralUITheme.HealthWhite, 5f, TextAnchor.MiddleLeft, true);

            if (AstralUITheme.DrawCloseButton(new Rect(x + w - 52f, y + 22f, 28f, 28f)))
            {
                Close(true);
                AstralUITheme.EndScaledGUI();
                return;
            }

            float colGap = 18f;
            float colW = (w - 56f - colGap) * 0.5f;
            float leftX = x + 28f;
            float rightX = leftX + colW + colGap;
            float topY = y + 88f;
            float avail = h - 88f - 62f;

            // Left Column: Movement + Combat & Weapons
            float moveH = avail * 0.44f;
            DrawCategory(new Rect(leftX, topY, colW, moveH), "Movement & Camera", AstralUITheme.Cyan, new (string, string)[]
            {
                ("WASD", "Move"),
                ("Left Shift", "Sprint"),
                ("Space x2", "Jump / Double Jump"),
                ("V", "Toggle 1st / 3rd Person"),
                ("C", "Stealth Blink (Void Rift + Cloak + Crit)")
            });

            DrawCategory(new Rect(leftX, topY + moveH + 12f, colW, avail - moveH - 12f), "Combat & Weapons", AstralUITheme.Gold, new (string, string)[]
            {
                ("Left Click", "Fire Active Weapon"),
                ("Right Click", "Aim Down Sights (ADS)"),
                ("R", "Reload Magazine"),
                ("1-4 / Scroll", "Switch Guns (Pulse, Hand Cannon, Auto, Shotgun)"),
                ("Q", "Solar Grenade (Molten Orb + 4s Sunspot)"),
                ("E", "Overclock Surge (Arc Shockwave + Weapon Charge)"),
                ("F", "Nova Bomb Super (Homing Black Hole)")
            });

            // Right Column: Loot & World + Menus
            float lootH = avail * 0.58f;
            DrawCategory(new Rect(rightX, topY, colW, lootH), "Loot & World", AstralUITheme.Violet, new (string, string)[]
            {
                ("E", "Pick Up Loot / Interact"),
                ("Tab / I", "Open Inventory"),
                ("K", "Skill Tree"),
                ("G", "Fate Wheel (Wager Loot)"),
                ("Hold X", "Extract at Golden Beacon"),
                ("F5", "Generate New Random World")
            });

            DrawCategory(new Rect(rightX, topY + lootH + 12f, colW, avail - lootH - 12f), "Menus", AstralUITheme.ShieldTeal, new (string, string)[]
            {
                ("H / F1", "Controls Menu"),
                ("Esc", "Pause / Close Overlay")
            });

            // Bottom close button + footer hint
            float btnW = 220f;
            if (AstralUITheme.DrawActionButton(new Rect(x + (w - btnW) * 0.5f, y + h - 50f, btnW, 34f), "Close   [H / ESC]", AstralUITheme.Cyan, true))
            {
                Close(true);
            }

            AstralUITheme.EndScaledGUI();
        }

        private void DrawCategory(Rect rect, string title, Color accent, (string, string)[] rows)
        {
            AstralUITheme.DrawCard(rect, null, false);
            AstralUITheme.DrawSectionHeader(new Rect(rect.x + 14f, rect.y + 8f, rect.width - 28f, 22f), title, accent);

            float rowTop = rect.y + 38f;
            float rowStep = Mathf.Min(31f, (rect.height - 44f) / Mathf.Max(1, rows.Length));
            float rowH = Mathf.Min(24f, rowStep - 4f);
            for (int i = 0; i < rows.Length; i++)
            {
                float ry = rowTop + i * rowStep;
                if (i % 2 == 0)
                {
                    AstralUITheme.Fill(new Rect(rect.x + 8f, ry - 2f, rect.width - 16f, rowH + 4f), AstralUITheme.WithAlpha(Color.white, 0.025f));
                }
                AstralUITheme.DrawKeycap(new Rect(rect.x + 14f, ry, 108f, rowH), rows[i].Item1, accent);
                AstralUITheme.DrawText(new Rect(rect.x + 132f, ry, rect.width - 146f, rowH), rows[i].Item2, 13, AstralUITheme.Hex("#E2E8F0"), TextAnchor.MiddleLeft);
            }
        }
    }
}
