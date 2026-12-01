using UnityEngine;

/// <summary>命中迸溅：水面扬起白花，船体溅起木屑，一秒左右消失。</summary>
public static class ImpactBurst
{
    public static void Play(GameObject prefab, Vector3 point, Vector3 normal, float scale)
    {
        if (prefab == null) return;

        Vector3 up = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
        var instance = Object.Instantiate(prefab, point, Quaternion.LookRotation(up));
        instance.transform.localScale = Vector3.one * scale;
    }

    private static Gradient FadeOut()
    {
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
        return gradient;
    }
}
