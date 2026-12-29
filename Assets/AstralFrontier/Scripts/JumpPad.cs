using System.Collections;
using UnityEngine;

namespace AstralFrontier
{
    public class JumpPad : MonoBehaviour
    {
        [Header("Launch Settings")]
        public Vector3 launchVelocity = new Vector3(0f, 16.5f, 0f);
        public bool useLocalDirection = false;
        public float cooldown = 0.65f;
        public string launchMessage = "Anti-Gravity Launch!";

        [Header("Visual Feedback")]
        public Light padLight;
        public float idleIntensity = 2.0f;
        public float pulseIntensity = 6.5f;

        private float _nextLaunchTime;

        private void Awake()
        {
            if (padLight == null)
            {
                padLight = GetComponentInChildren<Light>();
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (Time.time < _nextLaunchTime) return;

            PlayerController player = other.GetComponentInParent<PlayerController>();
            if (player == null) return;

            _nextLaunchTime = Time.time + cooldown;
            Vector3 finalVelocity = useLocalDirection
                ? transform.TransformDirection(launchVelocity)
                : launchVelocity;

            player.ApplyExternalImpulse(finalVelocity);
            AudioManager.PlayJumpJet();
            if (!string.IsNullOrEmpty(launchMessage))
            {
                player.ShowNotification(launchMessage);
            }

            if (padLight != null)
            {
                StopAllCoroutines();
                StartCoroutine(PulseLightRoutine());
            }
        }

        private IEnumerator PulseLightRoutine()
        {
            padLight.intensity = pulseIntensity;
            float t = 0f;
            while (t < 0.45f)
            {
                t += Time.deltaTime;
                padLight.intensity = Mathf.Lerp(pulseIntensity, idleIntensity, t / 0.45f);
                yield return null;
            }
            padLight.intensity = idleIntensity;
        }
    }
}
