using System;
using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    [Serializable]
    public class SkillNode
    {
        public string nodeId;
        public string title;
        public string description;
        public SkillBranch branch;
        public float baseBonus;
        public HarvestedPart slottedPart;

        public bool IsUnlocked => slottedPart != null;

        public float GetEffectiveBonus()
        {
            if (slottedPart == null) return 0f;
            return baseBonus * slottedPart.nodeBonusMultiplier;
        }
    }

    public class SkillTreeManager : MonoBehaviour
    {
        public bool isOpen;
        public List<SkillNode> nodes = new List<SkillNode>();
        public string selectedNodeId = string.Empty;

        private PlayerController _player;

        private void Awake()
        {
            _player = GetComponent<PlayerController>();
            InitializeNodes();
        }

        private void InitializeNodes()
        {
            if (nodes.Count > 0) return;

            nodes.Add(new SkillNode
            {
                nodeId = "Hunter_ExoticFrame",
                title = "Exotic Frame Tuning",
                description = "+20% Pulse Rifle Damage (scales with part rarity)",
                branch = SkillBranch.Hunter,
                baseBonus = 0.20f
            });
            nodes.Add(new SkillNode
            {
                nodeId = "Hunter_PartShredder",
                title = "Part Shredder",
                description = "+30% Damage to Breakable Boss Parts",
                branch = SkillBranch.Hunter,
                baseBonus = 0.30f
            });
            nodes.Add(new SkillNode
            {
                nodeId = "Assassin_SkyReaper",
                title = "Sky Reaper",
                description = "+35% Aerial Energy Glaive Damage",
                branch = SkillBranch.Assassin,
                baseBonus = 0.35f
            });
            nodes.Add(new SkillNode
            {
                nodeId = "Assassin_PhantomStep",
                title = "Phantom Step",
                description = "-25% Stealth Cooldown & +0.5x Stealth Crit",
                branch = SkillBranch.Assassin,
                baseBonus = 0.25f
            });
            nodes.Add(new SkillNode
            {
                nodeId = "Mage_CosmicSurge",
                title = "Cosmic Surge",
                description = "+40% Space-Magic Nova Damage",
                branch = SkillBranch.Mage,
                baseBonus = 0.40f
            });
            nodes.Add(new SkillNode
            {
                nodeId = "Mage_GravityWell",
                title = "Gravity Well",
                description = "+30% Nova Radius & -20% Cooldown",
                branch = SkillBranch.Mage,
                baseBonus = 0.30f
            });
        }

        public SkillNode GetNode(string nodeId)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].nodeId == nodeId) return nodes[i];
            }
            return null;
        }

        public bool SlotPartIntoNode(string nodeId, HarvestedPart part)
        {
            if (part == null || part.isSlotted) return false;
            SkillNode node = GetNode(nodeId);
            if (node == null) return false;

            if (node.slottedPart != null)
            {
                UnslotNode(nodeId);
            }

            node.slottedPart = part;
            part.isSlotted = true;
            part.slottedNodeId = nodeId;
            if (_player != null)
            {
                _player.ShowNotification($"Slotted {part.displayName} into {node.title}!");
            }
            return true;
        }

        public void UnslotNode(string nodeId)
        {
            SkillNode node = GetNode(nodeId);
            if (node == null || node.slottedPart == null) return;

            node.slottedPart.isSlotted = false;
            node.slottedPart.slottedNodeId = string.Empty;
            node.slottedPart = null;
        }

        public float GetWeaponDamageMultiplier()
        {
            SkillNode n = GetNode("Hunter_ExoticFrame");
            return 1.0f + (n != null ? n.GetEffectiveBonus() : 0f);
        }

        public float GetPartBreakMultiplier()
        {
            SkillNode n = GetNode("Hunter_PartShredder");
            return 1.0f + (n != null ? n.GetEffectiveBonus() : 0f);
        }

        public float GetGlaiveAerialMultiplier()
        {
            SkillNode n = GetNode("Assassin_SkyReaper");
            return 1.0f + (n != null ? n.GetEffectiveBonus() : 0f);
        }

        public float GetStealthCooldownMultiplier()
        {
            SkillNode n = GetNode("Assassin_PhantomStep");
            float reduction = n != null ? Mathf.Clamp(n.GetEffectiveBonus(), 0f, 0.55f) : 0f;
            return 1.0f - reduction;
        }

        public float GetStealthCritBonus()
        {
            SkillNode n = GetNode("Assassin_PhantomStep");
            return (n != null && n.IsUnlocked) ? 0.5f * n.slottedPart.nodeBonusMultiplier : 0f;
        }

        public float GetNovaDamageMultiplier()
        {
            SkillNode n = GetNode("Mage_CosmicSurge");
            return 1.0f + (n != null ? n.GetEffectiveBonus() : 0f);
        }

        public float GetNovaRadiusMultiplier()
        {
            SkillNode n = GetNode("Mage_GravityWell");
            return 1.0f + (n != null ? n.GetEffectiveBonus() : 0f);
        }

        public float GetNovaCooldownMultiplier()
        {
            SkillNode n = GetNode("Mage_GravityWell");
            float reduction = n != null ? Mathf.Clamp(n.GetEffectiveBonus() * 0.65f, 0f, 0.50f) : 0f;
            return 1.0f - reduction;
        }

        public float GetIncomingDamageMultiplier()
        {
            float mult = 1.0f;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].slottedPart != null && nodes[i].slottedPart.rarity == PartRarity.CorruptedMythic)
                {
                    mult += 0.15f;
                }
            }
            return mult;
        }
    }
}
