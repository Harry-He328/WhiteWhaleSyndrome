using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WhiteWhale.Rendering
{
    /// <summary>
    /// 老胶片电影质感的参数。放进 Volume Profile 后由 FilmLookFeature 读取，叠在其他后处理之后。
    /// 处理顺序：画面晃动 → 光晕 → 染色 → 闪烁 → 颗粒 → 划痕与灰尘 → 放映画框。
    /// 颗粒、划痕在亮部会减弱，避免盖住海上的船这类需要看清的东西。
    /// </summary>
    [Serializable]
    [VolumeComponentMenu("White Whale/Film Look")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class FilmLook : VolumeComponent
    {
        [Tooltip("整体强度。0 为关闭，1 为完整效果。")]
        public ClampedFloatParameter intensity = new ClampedFloatParameter(0f, 0f, 1f);

        [Tooltip("颗粒、闪烁、划痕每秒变化几次。老胶片约 16–24。")]
        public ClampedFloatParameter frameRate = new ClampedFloatParameter(18f, 8f, 30f);

        [Header("分辨率")]
        [Tooltip("画面分辨率比例。小于 1 时先把画面缩小再平滑放大，细节变少、画面变软，像老胶片的成像。界面不受影响。")]
        public ClampedFloatParameter resolution = new ClampedFloatParameter(1f, 0.25f, 1f);

        [Header("染色")]
        [Tooltip("整卷胶片染上的颜色。早期电影的室内戏多染琥珀色。")]
        public ColorParameter tintColor = new ColorParameter(new Color(1f, 0.8f, 0.55f), false, false, true);

        [Tooltip("染色程度。1 为完全变成单色染色片，越小保留的原色越多。")]
        public ClampedFloatParameter tintStrength = new ClampedFloatParameter(0.3f, 0f, 1f);

        [Tooltip("亮部少染一些，让被照亮的海保留自己的颜色。")]
        public ClampedFloatParameter highlightProtect = new ClampedFloatParameter(0.6f, 0f, 1f);

        [Header("光晕")]
        [Tooltip("亮处（火焰、灯芯）周围一圈偏红的光晕，胶片特有的现象。")]
        public ClampedFloatParameter halation = new ClampedFloatParameter(0.35f, 0f, 2f);

        [Tooltip("多亮才产生光晕。")]
        public ClampedFloatParameter halationThreshold = new ClampedFloatParameter(0.7f, 0f, 1f);

        [Tooltip("光晕扩散范围。")]
        public ClampedFloatParameter halationRadius = new ClampedFloatParameter(1f, 0.25f, 3f);

        public ColorParameter halationColor = new ColorParameter(new Color(1f, 0.32f, 0.12f), false, false, true);

        [Header("颗粒与闪烁")]
        [Tooltip("胶片颗粒。")]
        public ClampedFloatParameter grain = new ClampedFloatParameter(0.08f, 0f, 0.5f);

        [Tooltip("颗粒大小，单位为屏幕像素。")]
        public ClampedFloatParameter grainSize = new ClampedFloatParameter(1.5f, 0.5f, 4f);

        [Tooltip("颗粒是否随胶片帧跳动。关闭后颗粒固定在屏幕上不动。")]
        public BoolParameter grainAnimated = new BoolParameter(true);

        [Tooltip("整幅画面亮度的轻微闪烁。")]
        public ClampedFloatParameter flicker = new ClampedFloatParameter(0.025f, 0f, 0.2f);

        [Tooltip("画面在片门里的轻微晃动，单位为屏幕像素。")]
        public ClampedFloatParameter gateWeave = new ClampedFloatParameter(0.6f, 0f, 4f);

        [Header("划痕与灰尘")]
        [Tooltip("偶尔出现的竖向划痕。")]
        public ClampedFloatParameter scratches = new ClampedFloatParameter(0.2f, 0f, 1f);

        [Tooltip("一闪而过的灰尘斑点。")]
        public ClampedFloatParameter dust = new ClampedFloatParameter(0.2f, 0f, 1f);

        [Header("放映画框")]
        [Tooltip("画面四周压暗，像老放映机投出的画框。")]
        public ClampedFloatParameter frameVignette = new ClampedFloatParameter(0.35f, 0f, 1f);

        [Tooltip("画框四角的圆角程度。")]
        public ClampedFloatParameter frameRoundness = new ClampedFloatParameter(0.08f, 0f, 0.3f);

        [Tooltip("画框边缘的过渡宽度。")]
        public ClampedFloatParameter frameSoftness = new ClampedFloatParameter(0.25f, 0.01f, 0.6f);

        public bool IsActive() => active && intensity.value > 0f;
    }
}
