using UnityEngine;

/// <summary>集中配置各操作装置的灵敏度和阻尼；与普通视角灵敏度独立。</summary>
[CreateAssetMenu(menuName = "White Whale/Drag Input Settings")]
public class DragInputSettings : ScriptableObject
{
    [Tooltip("船舵：模型半径不可用时的兜底角度，正常情况下按轮缘的屏幕半径换算。")]
    [Min(0f)] public float helmDegreesPerPixel = 0.4f;
    [Tooltip("舵轮轮缘跟随准星的倍率。1 表示轮缘与准星同速，数值越大舵轮转得越快。")]
    [Min(0.01f)] public float helmRimFollowGain = 1f;

    [Tooltip("帆绳：绳把手跟随准星的倍率。1 表示把手与准星同速，数值越大收放越猛。")]
    [Min(0.01f)] public float sailFollowGain = 1f;
    [Tooltip("帆绳：相机不可用时的兜底比例。")]
    [Min(0f)] public float sailAmountPerPixel = 0.00175f;
    [Tooltip("击发绳：向后拖动多少像素尝试击发一次。")]
    [Min(1f)] public float cannonPullDistancePixels = 60f;

    [Header("拖拽鼠标速度倍率")]
    [Tooltip("拖舵时的准星速度倍率。沿轮缘推拉会带动舵轮，视角保持固定。1 为普通速度。")]
    [Range(0.01f, 1f)] public float helmDragMultiplier = 0.5f;
    [Tooltip("拖帆绳时，光标、视角和装置共用此位移倍率。1 为普通速度。")]
    [Range(0.01f, 1f)] public float sailDragMultiplier = 0.5f;
    [Tooltip("拖火炮拉环时，光标、视角和装置共用此位移倍率。1 为普通速度。")]
    [Range(0.01f, 1f)] public float cannonDragMultiplier = 0.5f;
    [Tooltip("横轴是累计拉动距离与基础击发距离的比值，纵轴是拉环行程。保持曲线递增，末端斜率越小越难拉。")]
    public AnimationCurve cannonPullResponse = new AnimationCurve(
        new Keyframe(0f, 0f, 1f, 1f),
        new Keyframe(0.6f, 0.6f, 1f, 1f),
        new Keyframe(1.45f, 1f, 0.3f, 0.3f));
}
