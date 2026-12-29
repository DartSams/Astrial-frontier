using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    /// <summary>
    /// Sleek dark-glass Destiny/Division-inspired Inventory overlay toggled with [Tab] or [I].
    /// </summary>
    public class InventoryUI : MonoBehaviour
    {
        public static InventoryUI Instance { get; private set; }
        public static bool IsOpen { get; private set; }
        public static int LastClosedFrame { get; private set; } = -10;

        private enum InventoryTab { Carried, Stash }

        private InventoryTab _activeTab = InventoryTab.Carried;
        private InventoryItem _selectedItem;
        private Vector2 _scrollPos;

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

            ControlsMenuUI.Close(false);
            CloseOtherGameplayOverlays();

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

        private static void CloseOtherGameplayOverlays()
        {
#if UNITY_2023_1_OR_NEWER
            SkillTreeManager st = FindFirstObjectByType<SkillTreeManager>();
            FateWheelGambling fw = FindFirstObjectByType<FateWheelGambling>();
#else
            SkillTreeManager st = FindObjectOfType<SkillTreeManager>();
            FateWheelGambling fw = FindObjectOfType<FateWheelGambling>();
#endif
            if (st != null) st.isOpen = false;
            if (fw != null) fw.isOpen = false;
        }

        private static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void Update()
        {
            // Victory modal owns the screen: close the inventory beneath it (cursor stays free)
            if (IsOpen && ExpeditionFlowManager.IsVictoryModalOpen)
            {
                Close(false);
                return;
            }

            // Only toggle Inventory while in Playing state
            if (GameMenuManager.Instance != null && GameMenuManager.Instance.CurrentState != GameState.Playing)
            {
                if (IsOpen) Close(false);
                return;
            }

            if (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.I))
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

            InventoryManager inv = InventoryManager.EnsureInstance();
            GUI.depth = -10;

            float vw, vh;
            AstralUITheme.BeginScaledGUI(out vw, out vh);
            float safeX = AstralUITheme.SafeX(vw);
            float safeY = AstralUITheme.SafeY(vh);

            AstralUITheme.DrawScrim(0.70f);

            float w = Mathf.Min(980f, vw - safeX * 2f);
            float h = Mathf.Min(640f, vh - safeY * 2f);
            float x = (vw - w) * 0.5f;
            float y = (vh - h) * 0.5f;
            Rect panel = new Rect(x, y, w, h);

            AstralUITheme.DrawGlassPanel(panel, AstralUITheme.Cyan, true, 0.93f);

            // Header
            AstralUITheme.DrawTracked(new Rect(x + 28f, y + 18f, 600f, 16f), "LOOT & LOADOUT  //  EXTRACT AT THE GOLDEN BEACON [X] TO SECURE ITEMS", 11, AstralUITheme.Cyan, 2.6f, TextAnchor.MiddleLeft, true);
            AstralUITheme.DrawTracked(new Rect(x + 27f, y + 34f, 600f, 38f), "FIELD INVENTORY", 30, AstralUITheme.HealthWhite, 5f, TextAnchor.MiddleLeft, true);

            if (AstralUITheme.DrawCloseButton(new Rect(x + w - 52f, y + 22f, 28f, 28f)))
            {
                Close(true);
                AstralUITheme.EndScaledGUI();
                return;
            }
            AstralUITheme.DrawTracked(new Rect(x + w - 170f, y + 22f, 110f, 28f), "[TAB] / [ESC]", 10, AstralUITheme.Slate, 1.4f, TextAnchor.MiddleRight, true);

            // Equipped Weapon Mod Banner
            Rect modRect = new Rect(x + 28f, y + 84f, w - 56f, 46f);
            if (inv.equippedWeaponMod != null)
            {
                Color mc = inv.equippedWeaponMod.GetRarityColor();
                AstralUITheme.DrawCard(modRect, mc, false);
                AstralUITheme.DrawTracked(new Rect(modRect.x + 16f, modRect.y + 5f, 240f, 16f), "EQUIPPED WEAPON MOD", 9, AstralUITheme.Slate, 1.8f, TextAnchor.MiddleLeft, true);
                AstralUITheme.DrawText(new Rect(modRect.x + 16f, modRect.y + 21f, 420f, 20f),
                    $"[{inv.equippedWeaponMod.GetRarityTag()}]  {inv.equippedWeaponMod.itemName}", 14, mc, TextAnchor.MiddleLeft, true);
                AstralUITheme.DrawText(new Rect(modRect.x + modRect.width - 320f, modRect.y, 304f, modRect.height),
                    inv.equippedWeaponMod.shortStat, 13, AstralUITheme.HealthWhite, TextAnchor.MiddleRight, true);
            }
            else
            {
                AstralUITheme.DrawCard(modRect, AstralUITheme.WithAlpha(AstralUITheme.Slate, 0.6f), false);
                AstralUITheme.DrawText(new Rect(modRect.x + 16f, modRect.y, modRect.width - 32f, modRect.height),
                    "EQUIPPED WEAPON MOD:   None \u2014 Defeat Crystal Stalkers or the Titan to find Weapon Mods.", 12, AstralUITheme.Slate, TextAnchor.MiddleLeft);
            }

            // Tabs
            float tabY = y + 142f;
            float tabW = 260f;
            int carriedCount = inv.GetTotalCarriedCount();
            int stashedCount = inv.GetTotalStashedCount();

            if (AstralUITheme.DrawTab(new Rect(x + 28f, tabY, tabW, 34f), $"Carried  [{carriedCount}]   AT RISK", _activeTab == InventoryTab.Carried, AstralUITheme.Gold))
            {
                _activeTab = InventoryTab.Carried;
                _selectedItem = inv.carriedItems.Count > 0 ? inv.carriedItems[0] : null;
                _scrollPos = Vector2.zero;
            }

            if (AstralUITheme.DrawTab(new Rect(x + 36f + tabW, tabY, tabW, 34f), $"Stash  [{stashedCount}]   SAFE", _activeTab == InventoryTab.Stash, AstralUITheme.Cyan))
            {
                _activeTab = InventoryTab.Stash;
                _selectedItem = inv.extractedStash.Count > 0 ? inv.extractedStash[0] : null;
                _scrollPos = Vector2.zero;
            }

            // Split body: Left item list, Right inspector
            float bodyY = tabY + 46f;
            float bodyH = h - (bodyY - y) - 44f;
            float listW = (w - 68f) * 0.56f;
            float inspX = x + 40f + listW;
            float inspW = w - 68f - listW;

            List<InventoryItem> activeList = _activeTab == InventoryTab.Carried ? inv.carriedItems : inv.extractedStash;
            if (_selectedItem != null && !activeList.Contains(_selectedItem))
            {
                _selectedItem = activeList.Count > 0 ? activeList[0] : null;
            }
            if (_selectedItem == null && activeList.Count > 0)
            {
                _selectedItem = activeList[0];
            }

            DrawItemList(new Rect(x + 28f, bodyY, listW, bodyH), activeList, inv);
            DrawInspector(new Rect(inspX, bodyY, inspW, bodyH), _selectedItem, inv, _activeTab == InventoryTab.Carried);

            // Footer
            string footer = _activeTab == InventoryTab.Carried
                ? "WARNING: CARRIED ITEMS ARE LOST IF YOU DIE  //  EXTRACT AT THE GOLDEN BEACON [X] TO MOVE THEM TO SAFE STASH"
                : "SAFE STASH: EXTRACTED ITEMS ARE PERMANENTLY SECURED ACROSS DEATHS";
            AstralUITheme.Fill(new Rect(x + 28f, y + h - 36f, w - 56f, 1f), AstralUITheme.HairlineWhite);
            AstralUITheme.DrawTracked(new Rect(x + 28f, y + h - 32f, w - 56f, 22f), footer, 9,
                _activeTab == InventoryTab.Carried ? AstralUITheme.WithAlpha(AstralUITheme.Gold, 0.9f) : AstralUITheme.Slate, 1.2f, TextAnchor.MiddleLeft, true);

            AstralUITheme.EndScaledGUI();
        }

        private void DrawItemList(Rect area, List<InventoryItem> items, InventoryManager inv)
        {
            AstralUITheme.DrawCard(area, null, false);

            if (items == null || items.Count == 0)
            {
                string emptyMsg = _activeTab == InventoryTab.Carried
                    ? "Your field pack is empty.\n\nDefeat Crystal Stalkers or the Crystal Beast and press [E] near dropped loot to pick it up."
                    : "No extracted items in your Safe Stash yet.\n\nCarry loot to the Golden Beacon and hold [X] to extract.";
                AstralUITheme.DrawText(new Rect(area.x + 18f, area.y + 24f, area.width - 36f, 120f), emptyMsg, 12, AstralUITheme.Slate, TextAnchor.UpperLeft, false, true);
                return;
            }

            float rowH = 56f;
            float contentH = items.Count * (rowH + 6f) + 8f;
            Rect viewRect = new Rect(0f, 0f, area.width - 26f, Mathf.Max(area.height - 12f, contentH));
            _scrollPos = GUI.BeginScrollView(new Rect(area.x + 6f, area.y + 6f, area.width - 12f, area.height - 12f), _scrollPos, viewRect);

            for (int i = 0; i < items.Count; i++)
            {
                InventoryItem item = items[i];
                if (item == null) continue;

                Rect row = new Rect(2f, 2f + i * (rowH + 6f), viewRect.width - 4f, rowH);
                bool isSel = _selectedItem == item;
                bool hover = AstralUITheme.IsHover(row);

                if (AstralUITheme.InvisibleButton(row))
                {
                    _selectedItem = item;
                }

                Color rc = item.GetRarityColor();
                AstralUITheme.DrawCard(row, rc, isSel);
                if (!isSel && hover)
                {
                    AstralUITheme.Fill(row, AstralUITheme.WithAlpha(Color.white, 0.04f));
                }
                if (isSel)
                {
                    AstralUITheme.Fill(new Rect(row.xMax - 3f, row.y, 3f, row.height), AstralUITheme.Cyan);
                }

                string qtyStr = item.quantity > 1 ? $"   x{item.quantity}" : "";
                AstralUITheme.DrawTracked(new Rect(row.x + 14f, row.y + 5f, row.width - 110f, 16f), item.GetRarityTag(), 9, rc, 1.6f, TextAnchor.MiddleLeft, true);
                AstralUITheme.DrawText(new Rect(row.x + 14f, row.y + 19f, row.width - 28f, 20f), $"{item.itemName}{qtyStr}", 14, AstralUITheme.HealthWhite, TextAnchor.MiddleLeft, true);
                AstralUITheme.DrawText(new Rect(row.x + 14f, row.y + 37f, row.width - 28f, 16f), item.shortStat, 11, AstralUITheme.Slate, TextAnchor.MiddleLeft);

                if (inv.equippedWeaponMod == item)
                {
                    AstralUITheme.DrawPill(new Rect(row.xMax - 92f, row.y + 6f, 82f, 18f), "EQUIPPED", AstralUITheme.Cyan, false);
                }
            }

            GUI.EndScrollView();
        }

        private void DrawInspector(Rect area, InventoryItem item, InventoryManager inv, bool isCarried)
        {
            AstralUITheme.DrawCard(area, null, false);

            if (item == null)
            {
                AstralUITheme.DrawText(new Rect(area.x + 18f, area.y + 24f, area.width - 36f, 60f),
                    "Select an item to inspect its stats, rarity, and actions.", 12, AstralUITheme.Slate, TextAnchor.UpperLeft, false, true);
                return;
            }

            Color rc = item.GetRarityColor();
            AstralUITheme.DrawGlowLine(new Rect(area.x, area.y, area.width, 2f), rc, 4f);

            AstralUITheme.DrawPill(new Rect(area.x + 16f, area.y + 16f, AstralUITheme.PillWidth(item.GetRarityTag(), 20f), 20f), item.GetRarityTag(), rc, false);
            AstralUITheme.DrawTracked(new Rect(area.x + 16f, area.y + 16f, area.width - 32f, 20f), item.GetCategoryLabel().ToUpperInvariant(), 9, AstralUITheme.Slate, 1.6f, TextAnchor.MiddleRight, true);

            AstralUITheme.DrawText(new Rect(area.x + 16f, area.y + 44f, area.width - 32f, 54f), item.itemName, 22, AstralUITheme.HealthWhite, TextAnchor.UpperLeft, true, true);

            // Stat highlight card
            Rect statRect = new Rect(area.x + 16f, area.y + 104f, area.width - 32f, 34f);
            AstralUITheme.DrawCard(statRect, rc, false);
            AstralUITheme.DrawText(new Rect(statRect.x + 14f, statRect.y, statRect.width - 24f, statRect.height), item.shortStat, 13, AstralUITheme.HealthWhite, TextAnchor.MiddleLeft, true);

            AstralUITheme.DrawTracked(new Rect(area.x + 16f, area.y + 146f, area.width - 32f, 18f),
                $"QUANTITY  {item.quantity}      //      {(isCarried ? "AT RISK (CARRIED)" : "SAFE (EXTRACTED)")}", 10,
                isCarried ? AstralUITheme.Gold : AstralUITheme.Cyan, 1.2f, TextAnchor.MiddleLeft, true);

            float descBottom = area.y + area.height - 100f;
            AstralUITheme.DrawText(new Rect(area.x + 16f, area.y + 172f, area.width - 32f, Mathf.Max(40f, descBottom - (area.y + 172f))), item.description, 12, AstralUITheme.Slate, TextAnchor.UpperLeft, false, true);

            // Action Buttons at bottom
            float btnY = area.y + area.height - 92f;
            float btnW = area.width - 32f;

            if (item.category == ItemCategory.Consumable)
            {
                if (AstralUITheme.DrawActionButton(new Rect(area.x + 16f, btnY, btnW, 36f), $"Use   ({item.shortStat})", AstralUITheme.Cyan, true))
                {
                    inv.UseConsumable(item);
                }
            }
            else if (item.category == ItemCategory.WeaponMod)
            {
                bool alreadyEquipped = inv.equippedWeaponMod == item;
                string btnLabel = alreadyEquipped ? "Equipped on Pulse Rifle" : "Equip Weapon Mod";
                if (AstralUITheme.DrawActionButton(new Rect(area.x + 16f, btnY, btnW, 36f), btnLabel, alreadyEquipped ? AstralUITheme.Slate : AstralUITheme.Cyan, !alreadyEquipped, !alreadyEquipped))
                {
                    if (!alreadyEquipped) inv.EquipWeaponMod(item);
                }
            }

            if (isCarried)
            {
                if (AstralUITheme.DrawActionButton(new Rect(area.x + 16f, btnY + 44f, btnW, 34f), "Drop on Ground", AstralUITheme.Coral, false))
                {
                    inv.DropItem(item);
                }
            }
        }
    }
}
