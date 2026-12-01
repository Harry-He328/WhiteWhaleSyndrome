using UnityEngine;

/// <summary>炮口白烟：一小团向前上方喷出的粒子，两秒内自然淡出。</summary>
public static class MuzzleSmoke
{
    public static void Play(GameObject prefab, Vector3 position, Vector3 direction, float scale)
    {
        if (prefab == null) return;

        Vector3 forward = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
        var instance = Object.Instantiate(prefab, position + forward * (0.2f * scale),
            Quaternion.LookRotation(forward));
        instance.transform.localScale = Vector3.one * scale;
    }

    private static Gradient FadeOut(float alpha)
    {
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(alpha, 0f), new GradientAlphaKey(0f, 1f) });
        return gradient;
    }
}
