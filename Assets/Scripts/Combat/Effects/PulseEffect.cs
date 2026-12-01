using UnityEngine;

/// <summary>一次性闪光：灯光衰减、外观放大，结束后自己销毁。挂在 prefab 上即可生效。</summary>
public sealed class PulseEffect : MonoBehaviour
{
    [SerializeField, Min(0.01f)] private float duration = 0.1f;
    [SerializeField, Min(0f)] private float grow = 0.6f;

    private Light glow;
    private Transform visual;
    private float elapsed;
    private float startIntensity;
    private Vector3 startScale;

    private void Awake()
    {
        glow = GetComponent<Light>();
        visual = transform.childCount > 0 ? transform.GetChild(0) : null;
        startIntensity = glow != null ? glow.intensity : 0f;
        startScale = visual != null ? visual.localScale : Vector3.one;
    }

    private void Update()
    {
        elapsed += Time.deltaTime;
        float progress = Mathf.Clamp01(elapsed / duration);
        if (glow != null) glow.intensity = startIntensity * (1f - progress);
        if (visual != null) visual.localScale = startScale * (1f + progress * grow);
        if (progress >= 1f) Destroy(gameObject);
    }
}

