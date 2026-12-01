using UnityEngine;

/// <summary>特效资源表：新增一种效果只要在这里补一项，触发方按需取用。</summary>
[CreateAssetMenu(menuName = "White Whale/Effect Library")]
public sealed class EffectLibrary : ScriptableObject
{
    [Header("火炮")]
    public GameObject muzzleFlash;
    public GameObject muzzleSmoke;
    public GameObject impactWater;
    public GameObject impactWood;

    [Header("炮弹")]
    public GameObject projectileView;
}

