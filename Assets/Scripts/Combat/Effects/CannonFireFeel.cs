using UnityEngine;

/// <summary>开炮与命中的常规表现总控。只订阅 CannonFireEvents，武器逻辑不认识它。</summary>
[DisallowMultipleComponent]
public sealed class CannonFireFeel : MonoBehaviour
{
    [Header("资源")]
    [Tooltip("火光、烟、命中、拖尾材质都在这里配置。")]
    [SerializeField] private EffectLibrary effects;

    [Header("镜头冲击")]
    [SerializeField, Min(0f)] private float fireShake = 0.05f;
    [SerializeField, Min(0.01f)] private float fireShakeDuration = 0.32f;
    [SerializeField, Min(0f)] private float impactShake = 0.02f;
    [SerializeField, Min(0.01f)] private float impactShakeDuration = 0.2f;
    [Tooltip("命中点离镜头越远，冲击越弱；这个距离时衰减到一半。")]
    [SerializeField, Min(0.01f)] private float shakeFalloffDistance = 12f;

    [Header("尺寸")]
    [Tooltip("火光和烟在桌面上的实际尺寸倍率，1 表示默认大小。")]
    [SerializeField, Min(0.01f)] private float sizeScale = 1f;

    [Header("炮弹外观")]
    [Tooltip("炮弹在桌面上的放大倍率，只影响看起来的大小。")]
    [SerializeField, Min(1f)] private float projectileSizeBoost = 2.5f;
    // 拖尾、点光、拖尾材质都在 EffectLibrary 的 ProjectileView prefab 上配置。

    [Header("桌面映射")]
    [Tooltip("留空时自动查找场景里的 OceanTableDisplay。")]
    [SerializeField] private OceanTableDisplay display;

    private CameraShake shake;

    // 场景里没有手动摆放时，进游戏自动补一个，保证任何场景都能看到效果。
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureInstance()
    {
        if (FindAnyObjectByType<CannonFireFeel>() != null) return;
        new GameObject("Cannon Fire Feel").AddComponent<CannonFireFeel>();
    }

    private void Awake()
    {
        shake = gameObject.AddComponent<CameraShake>();
        if (display == null) display = FindAnyObjectByType<OceanTableDisplay>();
    }

    private void OnEnable()
    {
        CannonFireEvents.Fired += OnFired;
        CannonFireEvents.Impacted += OnImpacted;
    }

    private void OnDisable()
    {
        CannonFireEvents.Fired -= OnFired;
        CannonFireEvents.Impacted -= OnImpacted;
    }

    private void OnFired(Cannon cannon, CannonProjectile projectile)
    {
        if (cannon == null || effects == null) return;

        Vector3 muzzle = cannon.transform.position;
        Vector3 point = ToTable(muzzle) + Vector3.up * (0.04f * sizeScale);
        Vector3 direction = ToTableDirection(muzzle, cannon.transform.forward);

        MuzzleFlash.Play(effects.muzzleFlash, point, direction, sizeScale);
        MuzzleSmoke.Play(effects.muzzleSmoke, point, direction, sizeScale);
        shake.Play(fireShake, fireShakeDuration);
        ShowProjectile(projectile);
    }

    // 炮弹的外观单独复制一份跟随显示，避免受真实炮弹每秒一次的重绘延迟影响。
    private void ShowProjectile(CannonProjectile projectile)
    {
        if (projectile == null || effects.projectileView == null) return;;

        var view = Object.Instantiate(effects.projectileView).GetComponent<ProjectileTableView>();
        if (view != null) view.Initialize(projectile, display, projectileSizeBoost);
        // 拖尾与点光在 ProjectileView prefab 上配置。
        // 尺寸倍率仍由本组件控制。 null);
    }

    private void OnImpacted(ProjectileImpact impact)
    {
        if (effects == null) return;

        Vector3 point = ToTable(impact.Point);
        ImpactBurst.Play(impact.IsTabletop ? effects.impactWater : effects.impactWood,
            point, impact.Normal, sizeScale);

        Camera view = Camera.main;
        if (view == null) return;

        float distance = Vector3.Distance(view.transform.position, point);
        float attenuation = 1f / (1f + distance / Mathf.Max(0.01f, shakeFalloffDistance));
        shake.Play(impactShake * attenuation, impactShakeDuration);
    }

    // 海面在场景里位于很远的位置，桌上的画面由 OceanTableDisplay 用矩阵重绘。
    // 特效必须换算到桌子空间，否则会生成在玩家看不见的地方。
    private Vector3 ToTable(Vector3 worldPosition)
    {
        if (display == null || display.SourceRoot == null) return worldPosition;
        return display.DisplayMatrix.MultiplyPoint3x4(worldPosition);
    }

    private Vector3 ToTableDirection(Vector3 worldPosition, Vector3 worldDirection)
    {
        if (display == null || display.SourceRoot == null) return worldDirection;
        Vector3 from = display.DisplayMatrix.MultiplyPoint3x4(worldPosition);
        Vector3 to = display.DisplayMatrix.MultiplyPoint3x4(worldPosition + worldDirection);
        Vector3 mapped = to - from;
        return mapped.sqrMagnitude > 0.000001f ? mapped.normalized : worldDirection;
    }
}




