using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WhiteWhale.Rendering
{
    /// <summary>
    /// 统一画风后处理的参数。放进 Volume Profile 后由 StorybookLookFeature 读取。
    /// 处理顺序：细节抹平（Kuwahara）→ 墨线 → 暗部色阶 → 纸面调色与颗粒。
    /// </summary>
    [Serializable]
    [VolumeComponentMenu("White Whale/Storybook Look")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class StorybookLook : VolumeComponent
    {
        [Tooltip("整体强度。0 为关闭，1 为完整效果。")]
        public ClampedFloatParameter intensity = new ClampedFloatParameter(0f, 0f, 1f);

        [Header("细节抹平")]
        [Tooltip("在几分之一的分辨率上做抹平。1 为全分辨率，2 为半分辨率。")]
        public ClampedIntParameter downsample = new ClampedIntParameter(1, 1, 4);

        [Tooltip("油画式抹平的半径，0 为不抹平。越大越像颜料色块，细节越少。")]
        public ClampedIntParameter smoothRadius = new ClampedIntParameter(2, 0, 5);

        [Tooltip("0 为平滑放大，1 为像素块放大（接近 Inscryption 的像素感）。")]
        public ClampedFloatParameter pixelSnap = new ClampedFloatParameter(0f, 0f, 1f);

        [Header("墨线")]
        [Tooltip("物体轮廓墨线的浓度。")]
        public ClampedFloatParameter inkStrength = new ClampedFloatParameter(0.35f, 0f, 1f);

        [Tooltip("墨线宽度，单位为屏幕像素。")]
        public ClampedFloatParameter inkWidth = new ClampedFloatParameter(1f, 0.5f, 3f);

        [Tooltip("深度相差多少（相对比例）才画墨线。越小线越多。")]
        public ClampedFloatParameter inkDepthThreshold = new ClampedFloatParameter(0.06f, 0.005f, 1f);

        [Tooltip("颜色明暗相差多少才画墨线。越小线越多，1 为只用深度。")]
        public ClampedFloatParameter inkColorThreshold = new ClampedFloatParameter(0.6f, 0.02f, 1f);

        public ColorParameter inkColor = new ColorParameter(new Color(0.09f, 0.075f, 0.1f), false, false, true);

        [Header("暗部色阶")]
        [Tooltip("人眼感受的亮度（0 黑 1 白）低于这个值的部分会被压成色块，高于它的保持原样。")]
        public ClampedFloatParameter shadowThreshold = new ClampedFloatParameter(0.26f, 0f, 1f);

        [Tooltip("暗部被压成几档。")]
        public ClampedIntParameter shadowSteps = new ClampedIntParameter(3, 1, 8);

        [Tooltip("暗部色块混入的比例。1 为完全替换成色块，越小保留的原细节越多。")]
        public ClampedFloatParameter shadowMix = new ClampedFloatParameter(0.75f, 0f, 1f);

        [Tooltip("档位分界处的渐变宽度（占一档的比例）。0 为硬切，调大可减少纹理碎斑。")]
        public ClampedFloatParameter bandSoftness = new ClampedFloatParameter(0.35f, 0f, 1f);

        [Tooltip("阈值处的过渡宽度。0 为硬切。")]
        public ClampedFloatParameter thresholdSoftness = new ClampedFloatParameter(0.03f, 0f, 0.3f);

        [Tooltip("暗部偏向的墨色。")]
        public ColorParameter shadowTint = new ColorParameter(new Color(0.2f, 0.26f, 0.4f), false, false, true);

        [Tooltip("暗部向墨色靠拢的程度。")]
        public ClampedFloatParameter shadowTintStrength = new ClampedFloatParameter(0.3f, 0f, 1f);

        [Header("纸面调色")]
        [Tooltip("饱和度。1 为原样。")]
        public ClampedFloatParameter saturation = new ClampedFloatParameter(1f, 0f, 2f);

        [Tooltip("亮部偏向的纸色。")]
        public ColorParameter paperColor = new ColorParameter(new Color(1f, 0.95f, 0.85f), false, false, true);

        [Tooltip("亮部向纸色靠拢的程度。")]
        public ClampedFloatParameter paperTint = new ClampedFloatParameter(0.15f, 0f, 1f);

        [Tooltip("纸面与颜料颗粒的强度。")]
        public ClampedFloatParameter grain = new ClampedFloatParameter(0.1f, 0f, 1f);

        [Tooltip("颗粒大小，单位为屏幕像素。")]
        public ClampedFloatParameter grainScale = new ClampedFloatParameter(1.5f, 0.5f, 8f);

        public bool IsActive() => active && intensity.value > 0f;
    }
}
