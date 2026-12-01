using UnityEngine;

namespace WhiteWhale.Rendering
{
    /// <summary>
    /// 让烛光、灯笼光的亮度轻微闪动，光源位置也有一点晃动，影子会跟着动。
    /// </summary>
    [RequireComponent(typeof(Light))]
    public sealed class CandleFlicker : MonoBehaviour
    {
        [Tooltip("亮度闪动幅度，占基础亮度的比例。")]
        [SerializeField, Range(0f, 1f)] private float intensityAmount = 0.18f;
        [Tooltip("闪动速度。")]
        [SerializeField, Min(0f)] private float speed = 6f;
        [Tooltip("光源位置的晃动距离（米）。")]
        [SerializeField, Min(0f)] private float positionJitter = 0.008f;

        private Light targetLight;
        private float baseIntensity;
        private Vector3 basePosition;
        private float seed;

        private void Awake()
        {
            targetLight = GetComponent<Light>();
            baseIntensity = targetLight.intensity;
            basePosition = transform.localPosition;
            seed = Random.value * 100f;
        }

        private void OnDisable()
        {
            if (targetLight == null) return;
            targetLight.intensity = baseIntensity;
            transform.localPosition = basePosition;
        }

        private void Update()
        {
            float t = Time.time * speed + seed;
            float slow = Mathf.PerlinNoise(t * 0.35f, seed) - 0.5f;
            float fast = Mathf.PerlinNoise(t, seed + 17f) - 0.5f;
            targetLight.intensity = baseIntensity * (1f + (slow * 1.2f + fast * 0.8f) * intensityAmount);

            Vector3 offset = new Vector3(
                Mathf.PerlinNoise(t * 0.6f, seed + 3f) - 0.5f,
                Mathf.PerlinNoise(t * 0.6f, seed + 7f) - 0.5f,
                Mathf.PerlinNoise(t * 0.6f, seed + 11f) - 0.5f) * (positionJitter * 2f);
            transform.localPosition = basePosition + offset;
        }
    }
}
