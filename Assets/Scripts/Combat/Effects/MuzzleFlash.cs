using UnityEngine;

/// <summary>炮口火光：一团短命亮球加一盏点光源，约 0.1 秒后自行消失。</summary>
public static class MuzzleFlash
{
    public static void Play(GameObject prefab, Vector3 position, Vector3 direction, float scale)
    {
        if (prefab == null) return;

        var instance = Object.Instantiate(prefab, position + direction * (0.15f * scale),
            Quaternion.LookRotation(direction));
        instance.transform.localScale = Vector3.one * scale;
    }
}
