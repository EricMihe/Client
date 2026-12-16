using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TB.Effects2D
{
    [DisallowMultipleRendererFeature("TB 2D 后处理")]
    public sealed class TBPostProcessFeature : ScriptableRendererFeature
    {
        [SerializeField, InspectorName("后处理着色器"), Tooltip("使用 Hidden/TB/2D/Post Process；必须保存此引用以防构建时剔除着色器。")]
        private Shader shader;
        [SerializeField, InspectorName("在场景视图预览"), Tooltip("是否在场景视图显示后处理；仅影响编辑器预览。")]
        private bool showInSceneView;

        private Material material;
        private EffectPass pass;

        public override void Create()
        {
            DisposeResources();
#if UNITY_EDITOR
            if (shader == null)
                shader = Shader.Find("Hidden/TB/2D/Post Process");
#endif
            if (shader == null || !shader.isSupported)
                return;

            material = CoreUtils.CreateEngineMaterial(shader);
            pass = new EffectPass(material);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var camera = renderingData.cameraData;
            if (pass == null || !camera.postProcessEnabled || camera.renderType != CameraRenderType.Base)
                return;
            if (camera.cameraType != CameraType.Game && !(showInSceneView && camera.isSceneViewCamera))
                return;

            var settings = VolumeManager.instance.stack.GetComponent<TBPostProcessVolume>();
            if (settings == null || !settings.IsActive())
                return;

            pass.Setup(settings);
            renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing) => DisposeResources();

        private void DisposeResources()
        {
            pass?.Dispose();
            pass = null;
            CoreUtils.Destroy(material);
            material = null;
        }

        public static void ConfigureMaterial(Material target, TBPostProcessVolume settings, int width, int height, float time)
        {
            target.SetVector(Params0, new Vector4(settings.pixelSize.value, settings.radialBlur.value,
                settings.chromaticAberration.value, settings.grayscale.value));
            target.SetVector(Params1, new Vector4(settings.vignette.value, settings.vignetteSoftness.value,
                settings.scanlines.value, settings.grain.value));
            target.SetVector(Params2, new Vector4(settings.flashAmount.value, settings.scanlineSpacing.value, time, 0f));
            target.SetVector(Center, settings.blurCenter.value);
            target.SetColor(Tint, settings.tint.value);
            target.SetColor(FlashColor, settings.flashColor.value);
            target.SetColor(VignetteColor, settings.vignetteColor.value);

            // 各向量分量顺序与着色器属性默认值、材质常量缓冲保持一致。
            target.SetVector(DistortionParams, new Vector4(settings.heatHaze.value, settings.heatFrequency.value,
                settings.heatSpeed.value, settings.lensDistortion.value));
            target.SetVector(ShockwaveParams, new Vector4(settings.shockwave.value, settings.shockwaveRadius.value,
                settings.shockwaveWidth.value, 0f));
            target.SetVector(GlitchParams, new Vector4(settings.glitch.value, settings.glitchSpeed.value, 0f, 0f));
            target.SetVector(ColorParams, new Vector4(settings.duotone.value, settings.posterize.value,
                settings.posterizeLevels.value, 0f));
            target.SetVector(EdgeParams, new Vector4(settings.edgeStrength.value, settings.edgeWidth.value, 0f, 0f));
            target.SetVector(TransitionParams, new Vector4(settings.letterbox.value, settings.iris.value,
                settings.irisSoftness.value, 0f));
            target.SetVector(EffectCenters, new Vector4(settings.shockwaveCenter.value.x, settings.shockwaveCenter.value.y,
                settings.irisCenter.value.x, settings.irisCenter.value.y));
            target.SetColor(ShadowColor, settings.shadowColor.value);
            target.SetColor(HighlightColor, settings.highlightColor.value);
            target.SetColor(EdgeColor, settings.edgeColor.value);
            target.SetColor(TransitionColor, settings.transitionColor.value);
            target.SetVector(SourceSize, new Vector4(width, height, 1f / width, 1f / height));
        }

        private static readonly int Params0 = Shader.PropertyToID("_TBParams0");
        private static readonly int Params1 = Shader.PropertyToID("_TBParams1");
        private static readonly int Params2 = Shader.PropertyToID("_TBParams2");
        private static readonly int Center = Shader.PropertyToID("_TBCenter");
        private static readonly int Tint = Shader.PropertyToID("_TBTint");
        private static readonly int FlashColor = Shader.PropertyToID("_TBFlashColor");
        private static readonly int VignetteColor = Shader.PropertyToID("_TBVignetteColor");
        private static readonly int SourceSize = Shader.PropertyToID("_TBSourceSize");
        private static readonly int DistortionParams = Shader.PropertyToID("_TBDistortionParams");
        private static readonly int ShockwaveParams = Shader.PropertyToID("_TBShockwaveParams");
        private static readonly int GlitchParams = Shader.PropertyToID("_TBGlitchParams");
        private static readonly int ColorParams = Shader.PropertyToID("_TBColorParams");
        private static readonly int EdgeParams = Shader.PropertyToID("_TBEdgeParams");
        private static readonly int TransitionParams = Shader.PropertyToID("_TBTransitionParams");
        private static readonly int EffectCenters = Shader.PropertyToID("_TBEffectCenters");
        private static readonly int ShadowColor = Shader.PropertyToID("_TBShadowColor");
        private static readonly int HighlightColor = Shader.PropertyToID("_TBHighlightColor");
        private static readonly int EdgeColor = Shader.PropertyToID("_TBEdgeColor");
        private static readonly int TransitionColor = Shader.PropertyToID("_TBTransitionColor");

        private sealed class EffectPass : ScriptableRenderPass
        {
            private readonly Material material;
            private readonly ProfilingSampler sampler = new ProfilingSampler("TB 2D Post Process");
            private TBPostProcessVolume settings;
            private RTHandle temporary;

            public EffectPass(Material material)
            {
                this.material = material;
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                // URP 2D 需要显式请求颜色缓冲，不能直接采样后备缓冲区。
                ConfigureInput(ScriptableRenderPassInput.Color);
            }

            public void Setup(TBPostProcessVolume settings) => this.settings = settings;

            public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
            {
                var descriptor = renderingData.cameraData.cameraTargetDescriptor;
                descriptor.depthBufferBits = 0;
                descriptor.msaaSamples = 1;
                descriptor.bindMS = false;
                descriptor.useMipMap = false;
                descriptor.autoGenerateMips = false;
                RenderingUtils.ReAllocateIfNeeded(ref temporary, descriptor, FilterMode.Bilinear,
                    TextureWrapMode.Clamp, name: "_TBPostProcessColor");
            }

            public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
            {
                var descriptor = renderingData.cameraData.cameraTargetDescriptor;
                ConfigureMaterial(material, settings, descriptor.width, descriptor.height, Time.unscaledTime);
                var source = renderingData.cameraData.renderer.cameraColorTargetHandle;
                var cmd = CommandBufferPool.Get();
                try
                {
                    using (new ProfilingScope(cmd, sampler))
                    {
                        Blitter.BlitCameraTexture(cmd, source, temporary, material, 0);
                        Blitter.BlitCameraTexture(cmd, temporary, source);
                    }
                    context.ExecuteCommandBuffer(cmd);
                }
                finally
                {
                    CommandBufferPool.Release(cmd);
                }
            }

            public void Dispose()
            {
                temporary?.Release();
                temporary = null;
            }
        }
    }
}
