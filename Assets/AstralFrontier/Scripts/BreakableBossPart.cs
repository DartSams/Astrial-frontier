using System.Collections;
using UnityEngine;

namespace AstralFrontier
{
    public class BreakableBossPart : MonoBehaviour
    {
        public BossPartType partType = BossPartType.CrownHorns;
        public string partDisplayName = "Crown Horns";
        public float maxHealth = 180f;
        public float currentHealth;
        public bool isBroken;
        public CrystalBeastBoss ownerBoss;

        private Renderer _renderer;
        private Material[] _originalMaterials;
        private Coroutine _flashRoutine;

        private void Awake()
        {
            currentHealth = maxHealth;
            _renderer = GetComponentInChildren<Renderer>();
            if (_renderer != null)
            {
                _originalMaterials = _renderer.materials;
            }
            if (ownerBoss == null)
            {
                ownerBoss = GetComponentInParent<CrystalBeastBoss>();
            }
        }

        public void ResetPart()
        {
            currentHealth = maxHealth;
            isBroken = false;
            gameObject.SetActive(true);
        }

        public void TakePartDamage(float damage, bool isAerialGlaive = false)
        {
            if (isBroken) return;

            float finalDamage = isAerialGlaive ? damage * 1.6f : damage;
            currentHealth = Mathf.Max(0f, currentHealth - finalDamage);

            if (ownerBoss != null)
            {
                ownerBoss.TakeBodyDamage(finalDamage * 0.65f, true);
            }

            if (_flashRoutine != null) StopCoroutine(_flashRoutine);
            if (gameObject.activeInHierarchy)
            {
                _flashRoutine = StartCoroutine(HitFlashRoutine());
            }

            if (currentHealth <= 0f)
            {
                BreakOff();
            }
        }

        private IEnumerator HitFlashRoutine()
        {
            if (_renderer == null) yield break;

            Material[] mats = _renderer.materials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i].HasProperty("_EmissionColor"))
                {
                    mats[i].SetColor("_EmissionColor", Color.white * 2.5f);
                }
            }
            yield return new WaitForSeconds(0.08f);
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i].HasProperty("_EmissionColor"))
                {
                    Color baseGlow = (partType == BossPartType.TailCore)
                        ? new Color(0.1f, 0.92f, 1.0f)
                        : new Color(0.68f, 0.16f, 1.0f);
                    mats[i].SetColor("_EmissionColor", baseGlow);
                }
            }
        }

        private void BreakOff()
        {
            isBroken = true;
            Vector3 breakPos = transform.position;
            Quaternion breakRot = transform.rotation;

            Color partCol = (partType == BossPartType.TailCore) ? new Color(0.10f, 0.94f, 1.0f) : new Color(0.76f, 0.22f, 1.0f);
            AstralVFX.SpawnPartBreakExplosion(breakPos, partCol);
            SpawnBreakParticles(breakPos);
            SpawnDetachedDebris(breakPos, breakRot);
            SpawnLootPickup(breakPos);

            if (ownerBoss != null)
            {
                ownerBoss.OnPartBroken(this);
            }

            // Hide original child part on the boss (cleanly supports boss respawn)
            gameObject.SetActive(false);
        }

        private void SpawnDetachedDebris(Vector3 pos, Quaternion rot)
        {
            MeshFilter mf = GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;

            GameObject debris = new GameObject($"{gameObject.name}_BrokenDebris");
            debris.transform.position = pos;
            debris.transform.rotation = rot;
            debris.transform.localScale = transform.lossyScale;

            MeshFilter dmf = debris.AddComponent<MeshFilter>();
            dmf.sharedMesh = mf.sharedMesh;
            MeshRenderer dmr = debris.AddComponent<MeshRenderer>();
            if (_renderer != null) dmr.sharedMaterials = _renderer.sharedMaterials;

            BoxCollider col = debris.AddComponent<BoxCollider>();
            Rigidbody rb = debris.AddComponent<Rigidbody>();
            rb.mass = 3f;
            Vector3 away = (ownerBoss != null)
                ? (pos - ownerBoss.transform.position).normalized
                : Random.onUnitSphere;
            rb.AddForce((away + Vector3.up * 1.4f) * 6.5f, ForceMode.Impulse);
            rb.AddTorque(Random.insideUnitSphere * 8f, ForceMode.Impulse);

            Destroy(debris, 4.5f);
        }

        private void SpawnLootPickup(Vector3 breakPos)
        {
            Vector3 dropPos = new Vector3(breakPos.x, Mathf.Max(0.8f, breakPos.y - 0.5f), breakPos.z);
            GameObject pickupObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pickupObj.transform.rotation = Quaternion.Euler(45f, 45f, 0f);
            pickupObj.name = $"Pickup_{partDisplayName}";
            pickupObj.transform.position = dropPos;
            pickupObj.transform.localScale = Vector3.one * 0.65f;

            Collider c = pickupObj.GetComponent<Collider>();
            if (c != null) c.isTrigger = true;

            Renderer r = pickupObj.GetComponent<Renderer>();
            if (r != null)
            {
                Shader sh = Shader.Find("AstralFrontier/AstralCelShader") ?? Shader.Find("Standard");
                Material m = new Material(sh);
                Color glow = (partType == BossPartType.TailCore)
                    ? new Color(0.1f, 0.95f, 1.0f)
                    : new Color(0.75f, 0.22f, 1.0f);
                m.color = glow;
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", glow * 1.8f);
                if (m.HasProperty("_EmissionStrength")) m.SetFloat("_EmissionStrength", 2.2f);
                r.material = m;
            }

            Light pt = pickupObj.AddComponent<Light>();
            pt.type = LightType.Point;
            pt.color = new Color(0.3f, 0.9f, 1.0f);
            pt.range = 6f;
            pt.intensity = 2.4f;

            HarvestedPartPickup pickup = pickupObj.AddComponent<HarvestedPartPickup>();
            pickup.partType = partType;
            pickup.partDisplayName = partDisplayName;
        }

        private void SpawnBreakParticles(Vector3 pos)
        {
            GameObject fx = new GameObject("PartBreakBurstFX");
            fx.transform.position = pos;
            ParticleSystem ps = fx.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.6f;
            main.startLifetime = 0.65f;
            main.startSpeed = 7.5f;
            main.startSize = 0.28f;
            main.startColor = new Color(0.72f, 0.24f, 1.0f);
            main.loop = false;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 32) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.4f;

            ps.Play();
            Destroy(fx, 2.0f);
        }
    }
}
