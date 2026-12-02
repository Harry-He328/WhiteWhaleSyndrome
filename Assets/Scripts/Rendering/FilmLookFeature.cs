using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace WhiteWhale.Rendering
{
    /// <summary>
    /// 把 FilmLook 的参数应用到画面上。挂在 URP Renderer 上，放在其他后处理特性之后，作为画面的最后一道处理。
    /// 先在四分之一分辨率上取亮部并模糊（光晕），再回到全分辨率叠染色、颗粒、划痕和画框。
    /// </summary>
    public sealed class FilmLookFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader shader;
        [SerializeField] private RenderPassEvent passEvent = RenderPassEvent.AfterRenderingPostProcessing;
        [Tooltip("是否在 Scene 视图里也显示效果。")]
        [SerializeField] private bool applyInSceneView = false;
        [Tooltip("跳过渲染到贴图的摄像机（例如墙面投影），避免同一画面被处理两次。主摄像机不受影响。")]
        [SerializeField] private bool skipOffscreenCameras = true;

        private Material material;
        private FilmLookPass pass;
        private bool warnedMissingShader;

        public override void Create()
        {
            pass = new FilmLookPass { renderPassEvent = passEvent };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            CameraType cameraType = renderingData.cameraData.cameraType;
            Camera camera = renderingData.cameraData.camera;
            if (cameraType == CameraType.Preview || cameraType == CameraType.Reflection)
                return;
            if (cameraType == CameraType.SceneView && !applyInSceneView)
                return;
            if (skipOffscreenCameras && cameraType == CameraType.Game && camera.targetTexture != null &&
                !camera.CompareTag("MainCamera"))
                return;

            FilmLook settings = VolumeManager.instance.stack.GetComponent<FilmLook>();
            if (settings == null || !settings.IsActive())
                return;
            if (!EnsureMaterial())
            {
                if (!warnedMissingShader)
                {
                    warnedMissingShader = true;
                    Debug.LogWarning("[FilmLook] 着色器不可用，胶片后处理未生效。请检查 Renderer 上 FilmLook 的 Shader 引用。");
                }
                return;
            }

            pass.Setup(material, settings);
            renderer.EnqueuePass(pass);
        }

        private bool EnsureMaterial()
        {
            if (material != null)
                return true;
            if (shader == null)
                shader = Shader.Find("Hidden/WhiteWhale/FilmLook");
            if (shader == null || !shader.isSupported)
                return false;
            material = CoreUtils.CreateEngineMaterial(shader);
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(material);
            material = null;
        }

        private sealed class FilmLookPass : ScriptableRenderPass
        {
            private const int PrefilterPass = 0;
            private const int BlurHorizontalPass = 1;
            private const int BlurVerticalPass = 2;
            private const int DownsamplePass = 3;
            private const int CompositePass = 4;
            private const int HalationDownsample = 4;

            private static readonly int IntensityId = Shader.PropertyToID("_FilmIntensity");
            private static readonly int SourceTexelId = Shader.PropertyToID("_FilmSourceTexel");
            private static readonly int LowTexelId = Shader.PropertyToID("_FilmLowTexel");
            private static readonly int FrameId = Shader.PropertyToID("_FilmFrame");
            private static readonly int GrainFrameId = Shader.PropertyToID("_FilmGrainFrame");
            private static readonly int TintColorId = Shader.PropertyToID("_FilmTintColor");
            private static readonly int TintParamsId = Shader.PropertyToID("_FilmTintParams");
            private static readonly int HalationColorId = Shader.PropertyToID("_FilmHalationColor");
            private static readonly int HalationParamsId = Shader.PropertyToID("_FilmHalationParams");
            private static readonly int GrainParamsId = Shader.PropertyToID("_FilmGrainParams");
            private static readonly int DamageParamsId = Shader.PropertyToID("_FilmDamageParams");
            private static readonly int FrameParamsId = Shader.PropertyToID("_FilmFrameParams");
            private static readonly int OriginalTexId = Shader.PropertyToID("_FilmOriginalTex");

            private Material material;
            private FilmLook settings;

            private sealed class PassData
            {
                public TextureHandle source;
                public TextureHandle original;
                public Material material;
                public int passIndex;
                public bool bindOriginal;
            }

            public FilmLookPass()
            {
                profilingSampler = new ProfilingSampler("Film Look");
                requiresIntermediateTexture = true;
            }

            public void Setup(Material material, FilmLook settings)
            {
                this.material = material;
                this.settings = settings;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
                UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
                if (resourceData.isActiveTargetBackBuffer || material == null || settings == null)
                    return;

                TextureHandle source = resourceData.activeColorTexture;
                RenderTextureDescriptor fullDesc = cameraData.cameraTargetDescriptor;
                fullDesc.depthStencilFormat = GraphicsFormat.None;
                fullDesc.msaaSamples = 1;

                RenderTextureDescriptor lowDesc = fullDesc;
                lowDesc.width = Mathf.Max(1, fullDesc.width / HalationDownsample);
                lowDesc.height = Mathf.Max(1, fullDesc.height / HalationDownsample);

                PushParameters(fullDesc.width, fullDesc.height, lowDesc.width, lowDesc.height);

                TextureHandle bright = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, lowDesc, "_FilmHalationBright", false, FilmMode());
                TextureHandle blurH = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, lowDesc, "_FilmHalationBlurH", false, FilmMode());
                TextureHandle blurV = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, lowDesc, "_FilmHalationBlurV", false, FilmMode());
                TextureHandle result = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, fullDesc, "_FilmResult", false, FilmMode());

                AddBlit(renderGraph, "Film Halation Prefilter", source, bright, PrefilterPass);
                AddBlit(renderGraph, "Film Halation Blur H", bright, blurH, BlurHorizontalPass);
                AddBlit(renderGraph, "Film Halation Blur V", blurH, blurV, BlurVerticalPass);

                // 降分辨率：先缩小，合成时用双线性采样放大回全屏，画面变软。比例为 1 时直接用原图。
                TextureHandle image = source;
                float scale = settings.resolution.value;
                if (scale < 0.999f)
                {
                    RenderTextureDescriptor smallDesc = fullDesc;
                    smallDesc.width = Mathf.Max(1, Mathf.RoundToInt(fullDesc.width * scale));
                    smallDesc.height = Mathf.Max(1, Mathf.RoundToInt(fullDesc.height * scale));
                    image = UniversalRenderer.CreateRenderGraphTexture(
                        renderGraph, smallDesc, "_FilmLowResolution", false, FilterMode.Bilinear);
                    AddBlit(renderGraph, "Film Downsample", source, image, DownsamplePass);
                }

                using (var builder = renderGraph.AddRasterRenderPass<PassData>("Film Composite", out PassData data, profilingSampler))
                {
                    data.source = blurV;
                    data.original = image;
                    data.material = material;
                    data.passIndex = CompositePass;
                    data.bindOriginal = true;
                    builder.UseTexture(blurV);
                    builder.UseTexture(image);
                    builder.SetRenderAttachment(result, 0);
                    builder.SetRenderFunc(static (PassData d, RasterGraphContext context) => Execute(d, context));
                }

                resourceData.cameraColor = result;
            }

            private static FilterMode FilmMode() => FilterMode.Bilinear;

            private void AddBlit(RenderGraph renderGraph, string name, TextureHandle from, TextureHandle to, int passIndex)
            {
                using (var builder = renderGraph.AddRasterRenderPass<PassData>(name, out PassData data, profilingSampler))
                {
                    data.source = from;
                    data.material = material;
                    data.passIndex = passIndex;
                    data.bindOriginal = false;
                    builder.UseTexture(from);
                    builder.SetRenderAttachment(to, 0);
                    builder.SetRenderFunc(static (PassData d, RasterGraphContext context) => Execute(d, context));
                }
            }

            private static void Execute(PassData data, RasterGraphContext context)
            {
                if (data.bindOriginal)
                    data.material.SetTexture(OriginalTexId, data.original);
                Blitter.BlitTexture(context.cmd, data.source, new Vector4(1f, 1f, 0f, 0f), data.material, data.passIndex);
            }

            private void PushParameters(int width, int height, int lowWidth, int lowHeight)
            {
                FilmLook s = settings;
                // 颗粒、闪烁、划痕按胶片帧率跳动，不跟游戏帧率走。暂停时也保持跳动，像放映机还在转。
                float frame = Mathf.Floor(Time.realtimeSinceStartup * s.frameRate.value) % 10000f;

                material.SetFloat(IntensityId, s.intensity.value);
                material.SetVector(SourceTexelId, new Vector4(1f / width, 1f / height, width, height));
                material.SetVector(LowTexelId, new Vector4(1f / lowWidth, 1f / lowHeight, 0f, 0f));
                material.SetFloat(FrameId, frame);
                material.SetFloat(GrainFrameId, s.grainAnimated.value ? frame : 0f);
                material.SetColor(TintColorId, s.tintColor.value);
                material.SetVector(TintParamsId, new Vector4(s.tintStrength.value, s.highlightProtect.value, 0f, 0f));
                material.SetColor(HalationColorId, s.halationColor.value);
                material.SetVector(HalationParamsId, new Vector4(
                    s.halation.value, s.halationThreshold.value, s.halationRadius.value, 0f));
                material.SetVector(GrainParamsId, new Vector4(
                    s.grain.value, s.grainSize.value, s.flicker.value, s.gateWeave.value));
                material.SetVector(DamageParamsId, new Vector4(s.scratches.value, s.dust.value, 0f, 0f));
                material.SetVector(FrameParamsId, new Vector4(
                    s.frameVignette.value, s.frameRoundness.value, s.frameSoftness.value, 0f));
            }
        }
    }
}
