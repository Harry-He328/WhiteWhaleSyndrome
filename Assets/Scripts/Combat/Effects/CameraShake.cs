using UnityEngine;

/// <summary>镜头冲击：在 Cinemachine 每帧摆好机位之后，再叠加一段衰减抖动。</summary>
[DefaultExecutionOrder(10000)]
public sealed class CameraShake : MonoBehaviour
{
    private Camera view;
    private float strength;
    private float duration = 0.1f;
    private float remaining;

    /// <summary>叠加一次冲击；同一帧多次调用取最强的那次。</summary>
    public void Play(float amount, float seconds)
    {
        float current = remaining > 0f ? strength * (remaining / duration) : 0f;
        strength = Mathf.Max(current, amount);
        duration = Mathf.Max(0.01f, seconds);
        remaining = duration;
    }

    private void LateUpdate()
    {
        if (remaining <= 0f) return;
        if (view == null) view = Camera.main;
        if (view == null) return;

        remaining -= Time.unscaledDeltaTime;
        float falloff = Mathf.Clamp01(remaining / duration);
        float amplitude = strength * falloff * falloff;
        float time = Time.unscaledTime * 30f;

        Vector3 offset = new Vector3(
            Mathf.PerlinNoise(time, 0.11f) - 0.5f,
            Mathf.PerlinNoise(0.43f, time) - 0.5f,
            0f) * (2f * amplitude);
        view.transform.position += offset;

        float roll = (Mathf.PerlinNoise(time * 0.7f, 0.71f) - 0.5f) * (amplitude * 60f);
        view.transform.rotation *= Quaternion.Euler(0f, 0f, roll);
    }
}
