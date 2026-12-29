using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    /// <summary>
    /// Manages carried (at-risk) loot, permanently extracted stash items, and the equipped Weapon Mod.
    /// Auto-initializes at runtime if missing from the scene.
    /// </summary>
    public class InventoryManager : MonoBehaviour
    {
        public static InventoryManager Instance { get; private set; }

        [Header("Loot Storage")]
        public List<InventoryItem> carriedItems = new List<InventoryItem>();
        public List<InventoryItem> extractedStash = new List<InventoryItem>();

        [Header("Equipped Loadout")]
        public InventoryItem equippedWeaponMod;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrapRuntimeSystems()
        {
            EnsureRuntimeSystems();
        }

        public static InventoryManager EnsureInstance()
        {
            EnsureRuntimeSystems();
            return Instance;
        }

        public static void EnsureRuntimeSystems()
        {
            if (Instance == null)
            {
#if UNITY_2023_1_OR_NEWER
                Instance = FindFirstObjectByType<InventoryManager>();
#else
                Instance = FindObjectOfType<InventoryManager>();
#endif
            }

            GameObject host = null;
            if (Instance != null)
            {
                host = Instance.gameObject;
            }
            else
            {
#if UNITY_2023_1_OR_NEWER
                PlayerController pc = FindFirstObjectByType<PlayerController>();
#else
                PlayerController pc = FindObjectOfType<PlayerController>();
#endif
                if (pc != null)
                {
                    host = pc.gameObject;
                }
                else
                {
                    host = new GameObject("AstralFrontierSystems");
                }
                Instance = host.AddComponent<InventoryManager>();
            }

            if (InventoryUI.Instance == null)
            {
#if UNITY_2023_1_OR_NEWER
                InventoryUI existingUi = FindFirstObjectByType<InventoryUI>();
#else
                InventoryUI existingUi = FindObjectOfType<InventoryUI>();
#endif
                if (existingUi == null) host.AddComponent<InventoryUI>();
            }

            if (ControlsMenuUI.Instance == null)
            {
#if UNITY_2023_1_OR_NEWER
                ControlsMenuUI existingCtrl = FindFirstObjectByType<ControlsMenuUI>();
#else
                ControlsMenuUI existingCtrl = FindObjectOfType<ControlsMenuUI>();
#endif
                if (existingCtrl == null) host.AddComponent<ControlsMenuUI>();
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private PlayerController FindPlayer()
        {
#if UNITY_2023_1_OR_NEWER
            return FindFirstObjectByType<PlayerController>();
#else
            return FindObjectOfType<PlayerController>();
#endif
        }

        public void AddCarriedItem(InventoryItem item)
        {
            if (item == null) return;
            for (int i = 0; i < carriedItems.Count; i++)
            {
                if (carriedItems[i].CanStackWith(item))
                {
                    carriedItems[i].quantity += Mathf.Max(1, item.quantity);
                    return;
                }
            }
            carriedItems.Add(item);
        }

        public int ExtractAllCarriedLoot()
        {
            if (carriedItems.Count == 0) return 0;

            int movedUnits = 0;
            for (int i = 0; i < carriedItems.Count; i++)
            {
                InventoryItem item = carriedItems[i];
                if (item == null) continue;
                movedUnits += Mathf.Max(1, item.quantity);

                bool merged = false;
                for (int j = 0; j < extractedStash.Count; j++)
                {
                    if (extractedStash[j].CanStackWith(item))
                    {
                        extractedStash[j].quantity += Mathf.Max(1, item.quantity);
                        merged = true;
                        break;
                    }
                }
                if (!merged)
                {
                    extractedStash.Add(item);
                }
            }

            carriedItems.Clear();
            return movedUnits;
        }

        public int LoseCarriedLoot()
        {
            int lost = GetTotalCarriedCount();
            if (equippedWeaponMod != null && carriedItems.Contains(equippedWeaponMod))
            {
                equippedWeaponMod = null;
            }
            carriedItems.Clear();
            return lost;
        }

        public bool UseConsumable(InventoryItem item)
        {
            if (item == null || item.category != ItemCategory.Consumable) return false;

            List<InventoryItem> list = carriedItems.Contains(item) ? carriedItems
                : (extractedStash.Contains(item) ? extractedStash : null);
            if (list == null) return false;

            PlayerController player = FindPlayer();
            if (player != null)
            {
                float healAmt = item.bonusValue > 0f ? item.bonusValue : 40f;
                player.Heal(healAmt);
                player.ShowNotification($"Used {item.itemName} (+{Mathf.RoundToInt(healAmt)} HP)");
                AstralVFX.SpawnGlaiveVaultBurst(player.transform.position + Vector3.up * 0.9f);
            }

            AudioManager.PlayLootPickup();

            item.quantity--;
            if (item.quantity <= 0)
            {
                list.Remove(item);
            }
            return true;
        }

        public bool EquipWeaponMod(InventoryItem item)
        {
            if (item == null || item.category != ItemCategory.WeaponMod) return false;
            equippedWeaponMod = item;
            AudioManager.PlayLootPickup();

            PlayerController player = FindPlayer();
            if (player != null)
            {
                player.ShowNotification($"Equipped Mod: {item.itemName} ({item.shortStat})");
            }
            return true;
        }

        public bool DropItem(InventoryItem item)
        {
            if (item == null || !carriedItems.Contains(item)) return false;

            PlayerController player = FindPlayer();
            if (player == null) return false;

            InventoryItem dropped = item.CloneSingle();
            if (equippedWeaponMod == item && item.quantity <= 1)
            {
                equippedWeaponMod = null;
            }

            item.quantity--;
            if (item.quantity <= 0)
            {
                carriedItems.Remove(item);
            }

            Vector3 dropOrigin = player.transform.position + player.transform.forward * 1.4f + Vector3.up * 1.0f;
            LootDropPickup.SpawnDrop(dropOrigin, dropped, true);
            player.ShowNotification($"Dropped {dropped.itemName}.");
            return true;
        }

        public float GetWeaponDamageMultiplier()
        {
            if (equippedWeaponMod == null || equippedWeaponMod.category != ItemCategory.WeaponMod)
                return 1f;
            if (!equippedWeaponMod.isCritMod)
                return 1f + Mathf.Max(0f, equippedWeaponMod.bonusValue);
            // Crit mods also add a modest baseline boost
            return 1f + Mathf.Max(0f, equippedWeaponMod.bonusValue * 0.35f);
        }

        public float GetWeaponCritMultiplier()
        {
            if (equippedWeaponMod == null || equippedWeaponMod.category != ItemCategory.WeaponMod)
                return 1f;
            if (equippedWeaponMod.isCritMod)
                return 1f + Mathf.Max(0f, equippedWeaponMod.bonusValue);
            return 1f;
        }

        public int GetTotalCarriedCount()
        {
            int total = 0;
            for (int i = 0; i < carriedItems.Count; i++)
            {
                if (carriedItems[i] != null) total += Mathf.Max(1, carriedItems[i].quantity);
            }
            return total;
        }

        public int GetTotalStashedCount()
        {
            int total = 0;
            for (int i = 0; i < extractedStash.Count; i++)
            {
                if (extractedStash[i] != null) total += Mathf.Max(1, extractedStash[i].quantity);
            }
            return total;
        }
    }
}
