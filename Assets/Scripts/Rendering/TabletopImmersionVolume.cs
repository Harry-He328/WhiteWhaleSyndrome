using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 沉浸层后处理：玩家越是低头看着桌上的海，这个 Volume 的权重越高（0 = 站在房间里，1 = 俯身看海）。
/// 没有开关，只有连续渐变；Cinemachine 切到桌面视角时的镜头过渡会自然变成权重的过渡。
/// 同时把景深焦点放在视线落到桌面的位置，让桌面呈现微缩模型的移轴感。
/// </summary>
[ExecuteAlways, RequireComponent(typeof(Volume)), DefaultExecutionOrder(1000)]
public sealed class TabletopImmersionVolume : MonoBehaviour
{
    [Tooltip("桌面海域。用它的位置确定桌面高度，用它的窗口范围判断视线是否落在海上。")]
    [SerializeField] private OceanTableDisplay table;
    [Tooltip("留空时使用 Camera.main。")]
    [SerializeField] private Camera viewCamera;

    [Header("权重")]
    [Tooltip("镜头向下俯视到这个角度（度）时开始进入沉浸层。")]
    [SerializeField] private float pitchStart = 12f;
    [Tooltip("俯视到这个角度（度）时沉浸层完全生效。")]
    [SerializeField] private float pitchFull = 30f;
    [Tooltip("视线落点超出海域窗口多远（米）时完全淡出。")]
    [SerializeField, Min(0.01f)] private float edgeFade = 0.6f;
    [Tooltip("视线落点离镜头超过这个距离（米）时完全淡出。")]
    [SerializeField, Min(0.1f)] private float maxDistance = 7f;
    [Tooltip("权重跟随目标值的速度，越大越快。")]
    [SerializeField, Min(0.1f)] private float response = 4f;

    [Header("景深")]
    [Tooltip("景深焦点距离的取值范围（米）。")]
    [SerializeField] private Vector2 focusRange = new Vector2(0.5f, 8f);
    [Tooltip("高斯景深：视线落点往后多远（米）开始变糊。")]
    [SerializeField, Min(0f)] private float gaussianStartOffset = 0.8f;
    [Tooltip("高斯景深：从开始变糊到糊到最大的距离（米）。")]
    [SerializeField, Min(0.1f)] private float gaussianFalloff = 4f;

    [Header("编辑器预览")]
    [Tooltip("不在播放时用这个权重预览沉浸层效果。保存场景前建议调回 0。")]
    [SerializeField, Range(0f, 1f)] private float editorPreviewWeight;

    private Volume volume;
    private DepthOfField depthOfField;
    private float weight;

    /// <summary>当前沉浸权重，0–1。其他系统（音频、材质）也可以读它。</summary>
    public float Weight => weight;

    private void OnEnable()
    {
        volume = GetComponent<Volume>();
        weight = 0f;
        depthOfField = null;
        // 播放时访问 profile 会复制一份运行时实例，改焦点不会写回资产。
        if (Application.isPlaying && volume.sharedProfile != null)
            volume.profile.TryGet(out depthOfField);
        volume.weight = Application.isPlaying ? 0f : editorPreviewWeight;
    }

    private void LateUpdate()
    {
        if (volume == null) return;
        if (!Application.isPlaying)
        {
            volume.weight = editorPreviewWeight;
            return;
        }

        Camera cam = viewCamera != null ? viewCamera : Camera.main;
        float target = 0f;
        if (cam != null && table != null)
        {
            Vector3 origin = cam.transform.position;
            Vector3 forward = cam.transform.forward;
            float pitch = Mathf.Asin(Mathf.Clamp(-forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            float pitchFactor = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(pitchStart, pitchFull, pitch));

            float tableHeight = table.transform.position.y;
            if (forward.y < -0.01f && origin.y > tableHeight)
            {
                float distance = (origin.y - tableHeight) / -forward.y;
                Vector3 hit = origin + forward * distance;
                float outside = Vector3.Distance(hit, table.ClampToWindow(hit));
                float insideFactor = 1f - Mathf.Clamp01(outside / edgeFade);
                float distanceFactor = 1f - Mathf.InverseLerp(maxDistance * 0.7f, maxDistance, distance);
                target = pitchFactor * insideFactor * distanceFactor;

                if (depthOfField != null)
                {
                    float focus = Mathf.Clamp(distance, focusRange.x, focusRange.y);
                    // 散景模式对焦到落点；高斯模式只能糊远处，就从落点后方开始糊。
                    // 程序化水面在散景景深下会整片发亮，配置里用的是高斯。
                    if (depthOfField.mode.value == DepthOfFieldMode.Bokeh)
                        depthOfField.focusDistance.value = focus;
                    else
                    {
                        depthOfField.gaussianStart.value = focus + gaussianStartOffset;
                        depthOfField.gaussianEnd.value = focus + gaussianStartOffset + gaussianFalloff;
                    }
                }
            }
        }

        weight = Mathf.Lerp(weight, target, 1f - Mathf.Exp(-response * Time.unscaledDeltaTime));
        volume.weight = weight;
    }

    private void OnDisable()
    {
        if (volume != null) volume.weight = 0f;
    }
}
