using UnityEngine;

namespace AstralFrontier
{
    public class ExtractionBeacon : MonoBehaviour
    {
        public float interactRadius = 5.5f;
        public float extractionZoneRadius = 8.5f;
        public float extractionDuration = 10.0f;
        public GameObject skyBeamObject;
        public Light beaconLight;

        [Header("Extraction Wave Spawning")]
        public GameObject stalkerTemplate;
        public Transform[] waveSpawnPoints;
        public int extractionWaveCount = 0; // GD-31: no ambush wave when extraction starts (enemies trickle back after extraction)

        public bool IsExtracting { get; private set; }
        public float ExtractionProgress { get; private set; }
        public bool PlayerInRange { get; private set; }

        private PlayerController _player;
        private float _extractionElapsed;
        private WorldPropAnimator _propAnim;
        private AstralAmbientVFX _emberVfx;

        private void Start()
        {
            CollisionUtility.EnsureSolidMeshColliders(gameObject);
            _player = FindPlayer();
            _propAnim = GetComponent<WorldPropAnimator>();
            _emberVfx = GetComponentInChildren<AstralAmbientVFX>();
            if (skyBeamObject != null) skyBeamObject.SetActive(false);
        }

        private PlayerController FindPlayer()
        {
#if UNITY_2023_1_OR_NEWER
            return FindFirstObjectByType<PlayerController>();
#else
            return FindObjectOfType<PlayerController>();
#endif
        }

        private void Update()
        {
            if (!GameMenuManager.IsGameplayActive) return;
            if (_player == null)
            {
                _player = FindPlayer();
                return;
            }

            float dist = Vector3.Distance(transform.position, _player.transform.position);
            PlayerInRange = dist <= interactRadius;

            if (!IsExtracting)
            {
                if (PlayerInRange && Input.GetKey(KeyCode.X))
                {
                    bool hasInvLoot = InventoryManager.Instance != null && InventoryManager.Instance.carriedItems.Count > 0;
                    if (_player.carriedParts.Count == 0 && !hasInvLoot)
                    {
                        _player.ShowNotification("No carried loot to extract! Defeat monsters or break Crystal Beast parts first.");
                    }
                    else
                    {
                        StartExtraction();
                    }
                }
            }
            else
            {
                // Stay inside the golden extraction zone until countdown finishes
                if (dist > extractionZoneRadius)
                {
                    CancelExtraction("Left extraction zone! Extraction canceled.");
                    return;
                }

                _extractionElapsed += Time.deltaTime;
                ExtractionProgress = Mathf.Clamp01(_extractionElapsed / extractionDuration);

                // Pulse golden sky beam
                if (skyBeamObject != null)
                {
                    float pulse = 1.0f + Mathf.Sin(Time.time * 8f) * 0.22f;
                    skyBeamObject.transform.localScale = new Vector3(0.45f * pulse, 25f, 0.45f * pulse);
                }
                if (beaconLight != null)
                {
                    beaconLight.intensity = 3.5f + Mathf.Sin(Time.time * 10f) * 1.5f;
                }

                if (_extractionElapsed >= extractionDuration)
                {
                    CompleteExtraction();
                }
            }
        }

        private void StartExtraction()
        {
            IsExtracting = true;
            _extractionElapsed = 0f;
            ExtractionProgress = 0f;
            if (skyBeamObject != null) skyBeamObject.SetActive(true);
            if (_propAnim != null) _propAnim.SetSpeedMultiplier(3.2f);
            if (_emberVfx != null) _emberVfx.SetIntensified(true);
            int spawned = SpawnExtractionWave();
            string waveMsg = spawned > 0
                ? $"EXTRACTION STARTED! Defend for 10s — {spawned} Crystal Stalkers incoming!"
                : "EXTRACTION STARTED! Hold inside the Golden Zone for 10 seconds!";
            _player.ShowNotification(waveMsg);
        }

        private int SpawnExtractionWave()
        {
            if (stalkerTemplate == null || extractionWaveCount <= 0) return 0;
            int spawned = 0;
            for (int i = 0; i < extractionWaveCount; i++)
            {
                Vector3 spawnPos;
                if (waveSpawnPoints != null && waveSpawnPoints.Length > 0)
                {
                    Transform pt = waveSpawnPoints[i % waveSpawnPoints.Length];
                    spawnPos = pt != null ? pt.position : transform.position + transform.forward * 9f;
                }
                else
                {
                    float ang = (360f / extractionWaveCount) * i * Mathf.Deg2Rad;
                    spawnPos = transform.position + new Vector3(Mathf.Cos(ang) * 9.5f, 0.05f, Mathf.Sin(ang) * 9.5f);
                }

                Vector3 safePos = CollisionUtility.FindSafeGroundPosition(spawnPos, 0.55f, 1.15f, transform, 5.0f);
                GameObject go = Instantiate(stalkerTemplate, safePos, Quaternion.identity);
                go.name = "ExtractionStalker_" + (i + 1);
                go.SetActive(true);
                CrystalStalkerEnemy stalker = go.GetComponent<CrystalStalkerEnemy>();
                if (stalker != null && _player != null)
                {
                    stalker.ForceAggro(_player.transform);
                }
                spawned++;
            }
            return spawned;
        }

        private void CancelExtraction(string reason)
        {
            IsExtracting = false;
            _extractionElapsed = 0f;
            ExtractionProgress = 0f;
            if (skyBeamObject != null) skyBeamObject.SetActive(false);
            if (beaconLight != null) beaconLight.intensity = 2.0f;
            if (_propAnim != null) _propAnim.SetSpeedMultiplier(1.0f);
            if (_emberVfx != null) _emberVfx.SetIntensified(false);
            _player.ShowNotification(reason);
        }

        private void CompleteExtraction()
        {
            IsExtracting = false;
            _extractionElapsed = 0f;
            ExtractionProgress = 0f;
            if (skyBeamObject != null) skyBeamObject.SetActive(false);
            if (beaconLight != null) beaconLight.intensity = 2.0f;
            if (_propAnim != null) _propAnim.SetSpeedMultiplier(1.0f);
            if (_emberVfx != null) _emberVfx.SetIntensified(false);
            int bankedParts = _player.BankCarriedParts();
            int bankedItems = InventoryManager.Instance != null ? InventoryManager.Instance.ExtractAllCarriedLoot() : 0;
            if (bankedParts == 0 && bankedItems > 0)
            {
                _player.ShowNotification($"EXTRACTION COMPLETE! Secured {bankedItems} item(s) in your Safe Stash!");
            }
            else if (bankedParts > 0 && bankedItems > 0)
            {
                _player.ShowNotification($"EXTRACTION COMPLETE! Secured {bankedParts} boss part(s) & {bankedItems} loot item(s) in Safe Stash!");
            }
        }
    }
}
