using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    public class FateWheelGambling : MonoBehaviour
    {
        public bool isOpen;
        public string selectedPartId = string.Empty;
        public string lastResultMessage = "Select any harvested part and spin the Fate Wheel.";
        public Color lastResultColor = Color.white;

        private PlayerController _player;

        private static readonly string[] AscendedPerks =
        {
            "Astral Overclock",
            "Solar Edge",
            "Void Siphon",
            "Precision Resonance",
            "Glaive Mastery"
        };

        private static readonly string[] MythicPerks =
        {
            "Corrupted Singularity (+120% Node Power / +15% Dmg Taken)",
            "Abyssal Ruin (+120% Node Power / +15% Dmg Taken)",
            "Starfall Cataclysm (+120% Node Power / +15% Dmg Taken)"
        };

        private void Awake()
        {
            _player = GetComponent<PlayerController>();
        }

        public List<HarvestedPart> GetWagerableParts()
        {
            List<HarvestedPart> list = new List<HarvestedPart>();
            if (_player == null) return list;

            for (int i = 0; i < _player.carriedParts.Count; i++)
            {
                if (!_player.carriedParts[i].isSlotted) list.Add(_player.carriedParts[i]);
            }
            for (int i = 0; i < _player.stashedParts.Count; i++)
            {
                if (!_player.stashedParts[i].isSlotted) list.Add(_player.stashedParts[i]);
            }
            return list;
        }

        public void SpinSelectedPart()
        {
            if (_player == null || string.IsNullOrEmpty(selectedPartId))
            {
                lastResultMessage = "Select a part first before spinning!";
                lastResultColor = Color.yellow;
                return;
            }

            HarvestedPart target = FindPartById(selectedPartId);
            if (target == null)
            {
                lastResultMessage = "Selected part is no longer available.";
                lastResultColor = Color.yellow;
                selectedPartId = string.Empty;
                return;
            }

            if (target.isSlotted)
            {
                lastResultMessage = "Unslot this part from the Skill Tree before wagering it.";
                lastResultColor = Color.yellow;
                return;
            }

            float roll = Random.value; // 0.0 to 1.0
            if (roll < 0.50f)
            {
                // 50% Ascended Upgrade
                target.rarity = PartRarity.Ascended;
                target.perkName = AscendedPerks[Random.Range(0, AscendedPerks.Length)];
                target.nodeBonusMultiplier = 1.55f;
                lastResultMessage = $"ASCENDED! {target.displayName} gained [{target.perkName}] (1.55x Skill Tree Power)!";
                lastResultColor = new Color(0.25f, 0.95f, 1.0f);
                _player.ShowNotification($"Fate Wheel: ASCENDED {target.displayName}!");
            }
            else if (roll < 0.65f)
            {
                // 15% Corrupted Mythic Upgrade
                target.rarity = PartRarity.CorruptedMythic;
                target.perkName = MythicPerks[Random.Range(0, MythicPerks.Length)];
                target.nodeBonusMultiplier = 2.20f;
                lastResultMessage = $"CORRUPTED MYTHIC! {target.displayName} mutated into a 2.2x Mythic Relic!";
                lastResultColor = new Color(0.92f, 0.30f, 1.0f);
                _player.ShowNotification($"Fate Wheel: CORRUPTED MYTHIC {target.displayName}!");
            }
            else
            {
                // 35% Bust - part destroyed!
                string lostName = target.displayName;
                _player.RemovePart(target);
                selectedPartId = string.Empty;
                lastResultMessage = $"BUST! The Fate Wheel shattered {lostName} into cosmic dust.";
                lastResultColor = new Color(1.0f, 0.32f, 0.32f);
                _player.ShowNotification($"Fate Wheel BUST: Lost {lostName}!");
            }
        }

        private HarvestedPart FindPartById(string partId)
        {
            for (int i = 0; i < _player.carriedParts.Count; i++)
            {
                if (_player.carriedParts[i].id == partId) return _player.carriedParts[i];
            }
            for (int i = 0; i < _player.stashedParts.Count; i++)
            {
                if (_player.stashedParts[i].id == partId) return _player.stashedParts[i];
            }
            return null;
        }
    }
}
