using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace WhiteWhale.Rendering
{
    /// <summary>
    /// 把 StorybookLook 的参数应用到画面上。挂在 URP Renderer 上。
    /// 第一步在低分辨率上做油画式抹平，第二步回到全分辨率叠墨线、暗部色阶和纸面调色。
    /// </summary>
    public sealed class StorybookLookFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader shader;
        [SerializeField] private RenderPassEvent passEvent = RenderPassEvent.AfterRenderingPostProcessing;
        [Tooltip("是否在 Scene 视图里也显示效果。")]
        [SerializeField] private bool applyInSceneView = true;
        [Tooltip("跳过渲染到贴图的摄像机（例如墙面投影），避免同一画面被处理两次。主摄像机不受影响。")]
        [SerializeField] private bool skipOffscreenCameras = true;

        private Material material;
        private StorybookLookPass pass;

        private bool warnedMissingShader;

        public override void Create()
        {
            pass = new StorybookLookPass { renderPassEvent = passEvent };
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

            StorybookLook settings = VolumeManager.instance.stack.GetComponent<StorybookLook>();
            if (settings == null || !settings.IsActive())
                return;
            if (!EnsureMaterial())
            {
                if (!warnedMissingShader)
                {
                    warnedMissingShader = true;
                    Debug.LogWarning("[StorybookLook] 着色器不可用，统一画风后处理未生效。请检查 Renderer 上 StorybookLook 的 Shader 引用。");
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
                shader = Shader.Find("Hidden/WhiteWhale/StorybookLook");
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

        private sealed class StorybookLookPass : ScriptableRenderPass
        {
            private const int SmoothPass = 0;
            private const int CompositePass = 1;

            private static readonly int IntensityId = Shader.PropertyToID("_StoryIntensity");
            private static readonly int SourceTexelId = Shader.PropertyToID("_StorySourceTexel");
            private static readonly int SmoothRadiusId = Shader.PropertyToID("_StorySmoothRadius");
            private static readonly int DownsampleId = Shader.PropertyToID("_StoryDownsample");
            private static readonly int PixelSnapId = Shader.PropertyToID("_StoryPixelSnap");
            private static readonly int InkParamsId = Shader.PropertyToID("_StoryInkParams");
            private static readonly int InkColorId = Shader.PropertyToID("_StoryInkColor");
            private static readonly int ShadowParamsId = Shader.PropertyToID("_StoryShadowParams");
            private static readonly int ShadowTintId = Shader.PropertyToID("_StoryShadowTint");
            private static readonly int ShadowMixId = Shader.PropertyToID("_StoryShadowMix");
            private static readonly int BandSoftnessId = Shader.PropertyToID("_StoryBandSoftness");
            private static readonly int PaperColorId = Shader.PropertyToID("_StoryPaperColor");
            private static readonly int GradeParamsId = Shader.PropertyToID("_StoryGradeParams");
            private static readonly int OriginalTexId = Shader.PropertyToID("_StoryOriginalTex");

            private Material material;
            private StorybookLook settings;

            private sealed class PassData
            {
                public TextureHandle source;
                public TextureHandle original;
                public Material material;
                public int passIndex;
                public bool bindOriginal;
            }

            public StorybookLookPass()
            {
                profilingSampler = new ProfilingSampler("Storybook Look");
                requiresIntermediateTexture = true;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public void Setup(Material material, StorybookLook settings)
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

                int downsample = Mathf.Max(1, settings.downsample.value);
                RenderTextureDescriptor lowDesc = fullDesc;
                lowDesc.width = Mathf.Max(1, fullDesc.width / downsample);
                lowDesc.height = Mathf.Max(1, fullDesc.height / downsample);

                PushParameters(fullDesc.width, fullDesc.height);

                TextureHandle low = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, lowDesc, "_StorybookSmoothed", false, FilterMode.Bilinear);
                TextureHandle result = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, fullDesc, "_StorybookResult", false, FilterMode.Bilinear);

                using (var builder = renderGraph.AddRasterRenderPass<PassData>("Storybook Smooth", out PassData data, profilingSampler))
                {
                    data.source = source;
                    data.material = material;
                    data.passIndex = SmoothPass;
                    data.bindOriginal = false;
                    builder.UseTexture(source);
                    builder.SetRenderAttachment(low, 0);
                    builder.SetRenderFunc(static (PassData d, RasterGraphContext context) => Execute(d, context));
                }

                using (var builder = renderGraph.AddRasterRenderPass<PassData>("Storybook Composite", out PassData data, profilingSampler))
                {
                    data.source = low;
                    data.original = source;
                    data.material = material;
                    data.passIndex = CompositePass;
                    data.bindOriginal = true;
                    builder.UseTexture(low);
                    builder.UseTexture(source);
                    if (resourceData.cameraDepthTexture.IsValid())
                        builder.UseTexture(resourceData.cameraDepthTexture);
                    builder.UseAllGlobalTextures(true);
                    builder.SetRenderAttachment(result, 0);
                    builder.SetRenderFunc(static (PassData d, RasterGraphContext context) => Execute(d, context));
                }

                resourceData.cameraColor = result;
            }

            private static void Execute(PassData data, RasterGraphContext context)
            {
                if (data.bindOriginal)
                    data.material.SetTexture(OriginalTexId, data.original);
                Blitter.BlitTexture(context.cmd, data.source, new Vector4(1f, 1f, 0f, 0f), data.material, data.passIndex);
            }

            private void PushParameters(int width, int height)
            {
                StorybookLook s = settings;
                material.SetFloat(IntensityId, s.intensity.value);
                material.SetVector(SourceTexelId, new Vector4(1f / width, 1f / height, width, height));
                material.SetFloat(SmoothRadiusId, s.smoothRadius.value);
                material.SetFloat(DownsampleId, s.downsample.value);
                material.SetFloat(PixelSnapId, s.pixelSnap.value);
                material.SetVector(InkParamsId, new Vector4(
                    s.inkStrength.value, s.inkWidth.value, s.inkDepthThreshold.value, s.inkColorThreshold.value));
                material.SetColor(InkColorId, s.inkColor.value);
                material.SetVector(ShadowParamsId, new Vector4(
                    s.shadowThreshold.value, s.shadowSteps.value, s.thresholdSoftness.value, s.shadowTintStrength.value));
                material.SetColor(ShadowTintId, s.shadowTint.value);
                material.SetFloat(ShadowMixId, s.shadowMix.value);
                material.SetFloat(BandSoftnessId, s.bandSoftness.value);
                material.SetColor(PaperColorId, s.paperColor.value);
                material.SetVector(GradeParamsId, new Vector4(
                    s.saturation.value, s.paperTint.value, s.grain.value, s.grainScale.value));
            }
        }
    }
}
