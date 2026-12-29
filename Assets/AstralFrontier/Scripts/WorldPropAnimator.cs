using UnityEngine;

namespace AstralFrontier
{
    /// <summary>
    /// Lightweight procedural animator for world props: RingedPlanet, FateTerminal,
    /// AncientArchway, JumpPad, ExtractionBeacon, and distant floating vista islands.
    /// </summary>
    public class WorldPropAnimator : MonoBehaviour
    {
        public Vector3 rotateSpeed = Vector3.zero;
        public float bobAmplitude = 0f;
        public float bobFrequency = 1.0f;
        public float pulseScaleAmplitude = 0f;
        public float pulseFrequency = 2.0f;
        public float phaseOffset = 0f;

        private Vector3 _basePos;
        private Vector3 _baseScale;
        private float _speedMultiplier = 1f;
        private float _elapsed;

        private void Start()
        {
            _basePos = transform.localPosition;
            _baseScale = transform.localScale;
        }

        public void SetSpeedMultiplier(float mult)
        {
            _speedMultiplier = Mathf.Max(0.1f, mult);
        }

        private void Update()
        {
            float dt = Time.deltaTime * _speedMultiplier;
            _elapsed += dt;

            if (rotateSpeed.sqrMagnitude > 0.0001f)
            {
                transform.Rotate(rotateSpeed * dt, Space.Self);
            }

            if (bobAmplitude > 0.0001f)
            {
                float y = Mathf.Sin((_elapsed * bobFrequency) + phaseOffset) * bobAmplitude;
                transform.localPosition = _basePos + new Vector3(0f, y, 0f);
            }

            if (pulseScaleAmplitude > 0.0001f)
            {
                float s = 1f + Mathf.Sin((_elapsed * pulseFrequency) + phaseOffset) * pulseScaleAmplitude;
                transform.localScale = _baseScale * s;
            }
        }
    }
}
