using System;
using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    public enum BossPartType
    {
        CrownHorns,
        LeftWingCrystal,
        RightWingCrystal,
        TailCore
    }

    public enum PartRarity
    {
        Standard,
        Ascended,
        CorruptedMythic
    }

    public enum SkillBranch
    {
        Hunter,
        Assassin,
        Mage
    }

    public enum LootRarity
    {
        Common,
        Uncommon,
        Rare,
        Exotic,
        Astral
    }

    public enum ItemCategory
    {
        MonsterPart,
        WeaponMod,
        Consumable,
        CoreMaterial
    }

    [Serializable]
    public class InventoryItem
    {
        public string id;
        public string itemName;
        public LootRarity rarity;
        public ItemCategory category;
        public string shortStat;
        public string description;
        public int quantity;
        public float bonusValue;
        public bool isCritMod;

        public InventoryItem(
            string name,
            LootRarity rarity,
            ItemCategory category,
            string shortStat,
            string description,
            int quantity = 1,
            float bonusValue = 0f,
            bool isCritMod = false)
        {
            this.id = Guid.NewGuid().ToString("N").Substring(0, 8);
            this.itemName = name;
            this.rarity = rarity;
            this.category = category;
            this.shortStat = shortStat;
            this.description = description;
            this.quantity = Mathf.Max(1, quantity);
            this.bonusValue = bonusValue;
            this.isCritMod = isCritMod;
        }

        public InventoryItem CloneSingle()
        {
            return new InventoryItem(
                itemName,
                rarity,
                category,
                shortStat,
                description,
                1,
                bonusValue,
                isCritMod
            );
        }

        public string GetRarityTag()
        {
            return GetRarityTag(rarity);
        }

        public static string GetRarityTag(LootRarity r)
        {
            switch (r)
            {
                case LootRarity.Uncommon: return "UNCOMMON";
                case LootRarity.Rare: return "RARE";
                case LootRarity.Exotic: return "EXOTIC";
                case LootRarity.Astral: return "ASTRAL";
                default: return "COMMON";
            }
        }

        public Color GetRarityColor()
        {
            return GetRarityColor(rarity);
        }

        public static Color GetRarityColor(LootRarity r)
        {
            switch (r)
            {
                case LootRarity.Uncommon: return new Color(0.22f, 0.90f, 0.46f); // Emerald
                case LootRarity.Rare:     return new Color(0.20f, 0.86f, 1.00f); // Cyan
                case LootRarity.Exotic:   return new Color(1.00f, 0.78f, 0.18f); // Gold
                case LootRarity.Astral:   return new Color(0.94f, 0.30f, 1.00f); // Magenta
                default:                  return new Color(0.78f, 0.82f, 0.88f); // Silver
            }
        }

        public string GetCategoryLabel()
        {
            switch (category)
            {
                case ItemCategory.MonsterPart:  return "Monster Part";
                case ItemCategory.WeaponMod:    return "Weapon Mod";
                case ItemCategory.Consumable:   return "Consumable";
                case ItemCategory.CoreMaterial: return "Core Material";
                default:                        return "Item";
            }
        }

        public bool CanStackWith(InventoryItem other)
        {
            if (other == null) return false;
            if (category == ItemCategory.WeaponMod) return false;
            return itemName == other.itemName && rarity == other.rarity && category == other.category;
        }
    }

    public static class LootTables
    {
        public static List<InventoryItem> RollStalkerDrops()
        {
            List<InventoryItem> drops = new List<InventoryItem>();
            int count = UnityEngine.Random.value < 0.55f ? 2 : 1;

            for (int i = 0; i < count; i++)
            {
                float r = UnityEngine.Random.value;
                if (r < 0.28f)
                {
                    bool rare = UnityEngine.Random.value < 0.30f;
                    drops.Add(new InventoryItem(
                        "Prism Stalker Fang",
                        rare ? LootRarity.Rare : LootRarity.Uncommon,
                        ItemCategory.MonsterPart,
                        "Crafting Part • Stalker",
                        "Razor-sharp crystalline fang pried from a Crystal Stalker. Prized by frontier armorsmiths.",
                        1,
                        0f
                    ));
                }
                else if (r < 0.54f)
                {
                    bool uncommon = UnityEngine.Random.value < 0.45f;
                    drops.Add(new InventoryItem(
                        "Void Crystal Shard",
                        uncommon ? LootRarity.Uncommon : LootRarity.Common,
                        ItemCategory.CoreMaterial,
                        "Core Material • Crystal",
                        "Resonant shard humming with dormant astral energy. Used to stabilize frontier gear.",
                        1,
                        0f
                    ));
                }
                else if (r < 0.74f)
                {
                    drops.Add(new InventoryItem(
                        "Nano-Medkit",
                        LootRarity.Uncommon,
                        ItemCategory.Consumable,
                        "+45 HP • Consumable",
                        "Compact field injector that knits suit plating and restores 45 Health immediately.",
                        1,
                        45f
                    ));
                }
                else if (r < 0.88f)
                {
                    drops.Add(new InventoryItem(
                        "Shield Capacitor Cell",
                        LootRarity.Uncommon,
                        ItemCategory.Consumable,
                        "+65 HP • Consumable",
                        "High-output capacitor burst that restores 65 Health and stabilizes kinetic shielding.",
                        1,
                        65f
                    ));
                }
                else
                {
                    bool exotic = UnityEngine.Random.value < 0.28f;
                    float bonus = exotic ? 0.22f : 0.14f;
                    string pct = exotic ? "+22%" : "+14%";
                    drops.Add(new InventoryItem(
                        exotic ? "Overclocked Pulse Coil" : "Tuned Pulse Coil",
                        exotic ? LootRarity.Exotic : LootRarity.Rare,
                        ItemCategory.WeaponMod,
                        $"{pct} Pulse Crit • Weapon Mod",
                        "Superheated induction coil that amplifies precision weakpoint and critical burst output.",
                        1,
                        bonus,
                        true
                    ));
                }
            }

            return drops;
        }

        public static List<InventoryItem> RollBossDrops()
        {
            List<InventoryItem> drops = new List<InventoryItem>();

            // Guaranteed signature boss trophy
            bool astralHeart = UnityEngine.Random.value < 0.35f;
            drops.Add(new InventoryItem(
                "Astral Titan Heart",
                astralHeart ? LootRarity.Astral : LootRarity.Exotic,
                ItemCategory.MonsterPart,
                "Apex Trophy • Titan Boss",
                "Pulsing crystalline core torn from the Astral Crystal Beast. Radiates immense frontier value.",
                1,
                0f
            ));

            // High-tier weapon mod
            bool astralMod = UnityEngine.Random.value < 0.38f;
            if (astralMod)
            {
                drops.Add(new InventoryItem(
                    "Astral Singularity Barrel",
                    LootRarity.Astral,
                    ItemCategory.WeaponMod,
                    "+30% Pulse Damage • Weapon Mod",
                    "Mythic gravity-rifled barrel that supercharges every pulse burst with void-lattice energy.",
                    1,
                    0.30f,
                    false
                ));
            }
            else
            {
                drops.Add(new InventoryItem(
                    "Solaris Overdrive Core",
                    LootRarity.Exotic,
                    ItemCategory.WeaponMod,
                    "+24% Pulse Crit • Weapon Mod",
                    "Exotic solar-tuned accelerator that magnifies weakpoint and critical pulse rifle hits.",
                    1,
                    0.24f,
                    true
                ));
            }

            // Guaranteed high-tier material or trophy
            drops.Add(new InventoryItem(
                UnityEngine.Random.value < 0.5f ? "Sovereign Crown Fragment" : "Prism Core",
                LootRarity.Exotic,
                UnityEngine.Random.value < 0.5f ? ItemCategory.MonsterPart : ItemCategory.CoreMaterial,
                "Exotic Material • Titan",
                "Dense prismatic lattice fractured from the Crystal Beast's outer carapace.",
                1,
                0f
            ));

            // Bonus 4th drop (65% chance)
            if (UnityEngine.Random.value < 0.65f)
            {
                drops.Add(new InventoryItem(
                    "Quantum Med-Injector",
                    LootRarity.Rare,
                    ItemCategory.Consumable,
                    "+80 HP • Consumable",
                    "Military-grade nanite canister restoring 80 Health in the heat of extraction.",
                    1,
                    80f
                ));
            }

            return drops;
        }

        public static InventoryItem FromHarvestedPart(HarvestedPart part)
        {
            LootRarity r = LootRarity.Rare;
            if (part.rarity == PartRarity.Ascended) r = LootRarity.Exotic;
            else if (part.rarity == PartRarity.CorruptedMythic) r = LootRarity.Astral;

            return new InventoryItem(
                part.displayName,
                r,
                ItemCategory.MonsterPart,
                $"Boss Part • {part.perkName}",
                $"Harvested directly from the Astral Crystal Beast ({part.partType}). Extract at the Golden Beacon to slot into your Skill Tree.",
                1,
                part.nodeBonusMultiplier
            );
        }
    }

    [Serializable]
    public class HarvestedPart
    {
        public string id;
        public string displayName;
        public BossPartType partType;
        public PartRarity rarity;
        public string perkName;
        public float nodeBonusMultiplier;
        public bool isSlotted;
        public string slottedNodeId;

        public HarvestedPart(BossPartType type, string name)
        {
            id = Guid.NewGuid().ToString("N").Substring(0, 8);
            partType = type;
            displayName = name;
            rarity = PartRarity.Standard;
            perkName = "Standard Crystal Matrix";
            nodeBonusMultiplier = 1.0f;
            isSlotted = false;
            slottedNodeId = string.Empty;
        }

        public string GetRarityTag()
        {
            switch (rarity)
            {
                case PartRarity.Ascended: return "ASCENDED";
                case PartRarity.CorruptedMythic: return "CORRUPTED MYTHIC";
                default: return "STANDARD";
            }
        }

        public Color GetRarityColor()
        {
            switch (rarity)
            {
                case PartRarity.Ascended: return new Color(0.25f, 0.95f, 1.0f);
                case PartRarity.CorruptedMythic: return new Color(0.92f, 0.28f, 1.0f);
                default: return new Color(0.95f, 0.85f, 0.55f);
            }
        }

        public string GetShortLabel()
        {
            string slotTag = isSlotted ? " [SLOTTED]" : "";
            return $"[{GetRarityTag()}] {displayName} ({perkName}){slotTag}";
        }
    }
}
