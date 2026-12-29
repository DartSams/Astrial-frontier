using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    public class HarvestedPartPickup : MonoBehaviour
    {
        public BossPartType partType;
        public string partDisplayName = "Boss Crystal Part";
        public float pickupRadius = 4.5f;

        public static HarvestedPartPickup CurrentHighlighted { get; private set; }

        private static readonly List<HarvestedPartPickup> ActiveParts = new List<HarvestedPartPickup>();
        private static int _lastSelectionFrame = -1;

        private float _baseY;
        private float _spawnTime;
        private PlayerController _player;

        private void OnEnable()
        {
            if (!ActiveParts.Contains(this)) ActiveParts.Add(this);
        }

        private void OnDisable()
        {
            ActiveParts.Remove(this);
            if (CurrentHighlighted == this) CurrentHighlighted = null;
        }

        private void OnDestroy()
        {
            ActiveParts.Remove(this);
            if (CurrentHighlighted == this) CurrentHighlighted = null;
        }

        private PlayerController FindPlayer()
        {
#if UNITY_2023_1_OR_NEWER
            return FindFirstObjectByType<PlayerController>();
#else
            return FindObjectOfType<PlayerController>();
#endif
        }

        private void Start()
        {
            _baseY = Mathf.Max(0.75f, transform.position.y);
            if (Physics.Raycast(transform.position + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 12f))
            {
                _baseY = hit.point.y + 0.75f;
            }
            _spawnTime = Time.time;
            _player = FindPlayer();
        }

        private void Update()
        {
            float bob = Mathf.Sin((Time.time - _spawnTime) * 3.2f) * 0.22f;
            transform.position = new Vector3(transform.position.x, _baseY + bob, transform.position.z);
            transform.Rotate(Vector3.up, 95f * Time.deltaTime, Space.World);

            if (_player == null)
            {
                _player = FindPlayer();
                return;
            }

            UpdateNearestHighlight(_player);

            if (CurrentHighlighted == this
                && !_player.isDead
                && GameMenuManager.IsGameplayActive
                && !_player.IsAnyOverlayOpen()
                && LootDropPickup.CurrentHighlighted == null
                && Input.GetKeyDown(KeyCode.E))
            {
                Collect();
            }
        }

        private static void UpdateNearestHighlight(PlayerController player)
        {
            if (_lastSelectionFrame == Time.frameCount) return;
            _lastSelectionFrame = Time.frameCount;

            if (player == null || player.isDead)
            {
                CurrentHighlighted = null;
                return;
            }

            Vector3 pPos = player.transform.position;
            HarvestedPartPickup best = null;
            float bestDist = float.MaxValue;

            for (int i = ActiveParts.Count - 1; i >= 0; i--)
            {
                HarvestedPartPickup p = ActiveParts[i];
                if (p == null)
                {
                    ActiveParts.RemoveAt(i);
                    continue;
                }
                float dist = Vector3.Distance(p.transform.position, pPos);
                if (dist <= p.pickupRadius && dist < bestDist)
                {
                    bestDist = dist;
                    best = p;
                }
            }

            CurrentHighlighted = best;
        }

        private void Collect()
        {
            HarvestedPart newPart = new HarvestedPart(partType, partDisplayName);
            _player.AddCarriedPart(newPart);
            InventoryManager.EnsureInstance().AddCarriedItem(LootTables.FromHarvestedPart(newPart));
            AudioManager.PlayLootPickup();
            AstralVFX.SpawnImpactSparks(transform.position, Vector3.up, true, true);
            if (CurrentHighlighted == this) CurrentHighlighted = null;
            Destroy(gameObject);
        }

        private void OnGUI()
        {
            if (CurrentHighlighted != this) return;
            if (LootDropPickup.CurrentHighlighted != null) return;
            if (_player == null || _player.isDead) return;
            if (!GameMenuManager.IsGameplayActive || _player.IsAnyOverlayOpen()) return;

            Camera cam = _player.playerCamera != null ? _player.playerCamera : Camera.main;
            LootDropPickup.DrawMinimalLootCard(
                cam,
                transform.position + Vector3.up * 1.15f,
                "BOSS PART",
                partDisplayName,
                "Boss Trophy • Skill Tree Part",
                InventoryItem.GetRarityColor(LootRarity.Exotic),
                "[E] Pick Up"
            );
        }
    }
}
