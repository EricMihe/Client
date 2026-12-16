using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TB.Effects2D.Editor
{
    public sealed class TBEffects2DWindow : EditorWindow
    {
        [SerializeField] private int tab;
        [SerializeField] private int spritePreset;
        [SerializeField] private int postPreset;
        [SerializeField] private bool animate = true;
        [SerializeField] private bool showInstructions = true;
        [SerializeField] private Vector2 scroll;

        private Texture2D spriteTexture, screenTexture;
        private Sprite sprite;
        private Material spriteMaterial, originalMaterial, postMaterial;
        private TBPostProcessVolume postSettings;
        private PreviewRenderUtility preview;
        private GameObject previewObject;
        private SpriteRenderer spriteRenderer;
        private RenderTexture spriteOriginal, spriteResult, postSource, postResult;
        private RTHandle postSourceHandle, postResultHandle;
        private bool spriteDirty = true, postDirty = true, originalRendered;
        private double lastUpdate;
        private float previewTime;
        private string previewError;

        [MenuItem("Tools/2D效果/效果预览与使用说明")]
        public static void Open()
        {
            var window = GetWindow<TBEffects2DWindow>("2D 效果预览");
            window.minSize = new Vector2(360f, 400f);
            window.Show();
        }

        private void OnEnable()
        {
            minSize = new Vector2(360f, 400f);
            spritePreset = Mathf.Clamp(spritePreset, 0, TBEffects2DAssets.SpritePresetNames.Length - 1);
            postPreset = Mathf.Clamp(postPreset, 0, TBEffects2DAssets.PostPresetNames.Length - 1);
            SetAnimation(animate);
        }

        private void OnDisable()
        {
            EditorApplication.update -= UpdateAnimation;
            ReleaseResources();
        }

        private void SetAnimation(bool enabled)
        {
            animate = enabled;
            EditorApplication.update -= UpdateAnimation;
            lastUpdate = EditorApplication.timeSinceStartup;
            if (animate) EditorApplication.update += UpdateAnimation;
        }

        private void UpdateAnimation()
        {
            double now = EditorApplication.timeSinceStartup;
            double elapsed = now - lastUpdate;
            if (elapsed < 1.0 / 30.0 || EditorApplication.isCompiling) return;
            previewTime += Mathf.Min((float)elapsed, 0.1f);
            lastUpdate = now;
            if (tab == 0) spriteDirty = true;
            else postDirty = true;
            Repaint();
        }

        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            float oldLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = Mathf.Min(165f, position.width * 0.43f);
            try
            {
                EditorGUILayout.LabelField("2D 效果预览与使用说明", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox("全部使用程序图与临时对象，不依赖现有美术，不创建示例 Scene，不修改场景、管线或 Renderer。参数修改仅作用于本窗口。", MessageType.Info);
                tab = GUILayout.Toolbar(tab, new[] { "精灵效果", "屏幕后处理" });
                bool nextAnimate = EditorGUILayout.ToggleLeft("自动动画（30 FPS；关闭后保留最后画面）", animate);
                if (nextAnimate != animate) SetAnimation(nextAnimate);
                if (GUILayout.Button("生成缺失的示例资源（保留已有文件）")) TBEffects2DAssets.GenerateSamples();

                bool ready = EnsureResources();
                if (ready)
                {
                    DrawPresetSelection();
                    if (Event.current.type == EventType.Repaint && string.IsNullOrEmpty(previewError)) RenderCurrentTab();
                    if (!string.IsNullOrEmpty(previewError))
                    {
                        EditorGUILayout.HelpBox(previewError, MessageType.Error);
                        if (GUILayout.Button("重建临时预览"))
                        {
                            ReleaseResources();
                            previewError = null;
                            Repaint();
                            return;
                        }
                    }
                    DrawComparison();
                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("参数（可组合；切换预设会全部复位）", EditorStyles.boldLabel);
                    EditorGUI.BeginChangeCheck();
                    if (tab == 0) DrawSpriteControls();
                    else DrawPostControls();
                    if (EditorGUI.EndChangeCheck())
                    {
                        if (tab == 0) spriteDirty = true;
                        else postDirty = true;
                        Repaint();
                    }
                    if (GUILayout.Button(tab == 0 ? "另存当前精灵材质…" : "另存当前后处理 Profile…")) SaveCurrent();
                    EditorGUILayout.LabelField("关闭窗口会释放临时对象；需保留调参结果请另存。", EditorStyles.wordWrappedMiniLabel);
                }
                else
                {
                    EditorGUILayout.HelpBox(previewError ?? "正在准备预览。", MessageType.Warning);
                }
                DrawInstructions();
            }
            finally
            {
                EditorGUIUtility.labelWidth = oldLabelWidth;
                EditorGUILayout.EndScrollView();
            }
        }

        private void DrawPresetSelection()
        {
            EditorGUILayout.BeginHorizontal();
            int current = tab == 0 ? spritePreset : postPreset;
            int next = EditorGUILayout.Popup("效果预设", current,
                tab == 0 ? TBEffects2DAssets.SpritePresetNames : TBEffects2DAssets.PostPresetNames);
            bool reset = GUILayout.Button("复位", GUILayout.Width(48));
            EditorGUILayout.EndHorizontal();
            if (next == current && !reset) return;
            if (tab == 0)
            {
                spritePreset = next;
                TBEffects2DAssets.ApplySpritePreset(spriteMaterial, next);
                spriteDirty = true;
            }
            else
            {
                postPreset = next;
                TBEffects2DAssets.ApplyPostPreset(postSettings, next);
                postDirty = true;
            }
            Repaint();
        }

        private void DrawSpriteControls()
        {
            ColorControl(spriteMaterial, "_Color", "整体颜色");
            FloatControl(spriteMaterial, "_FlashAmount", "受击闪色", 0f, 1f);
            ColorControl(spriteMaterial, "_FlashColor", "闪色颜色", true);
            FloatControl(spriteMaterial, "_Grayscale", "灰度", 0f, 1f);
            FloatControl(spriteMaterial, "_OutlineWidth", "内描边宽度（像素）", 0f, 8f);
            ColorControl(spriteMaterial, "_OutlineColor", "内描边颜色", true);
            FloatControl(spriteMaterial, "_DissolveAmount", "溶解进度", 0f, 1f);
            FloatControl(spriteMaterial, "_DissolveScale", "溶解噪声尺寸", 1f, 50f);
            FloatControl(spriteMaterial, "_DissolveEdgeWidth", "溶解边缘宽度", 0f, 0.3f);
            ColorControl(spriteMaterial, "_DissolveEdgeColor", "溶解边缘颜色", true);
            FloatControl(spriteMaterial, "_ShineStrength", "扫光强度", 0f, 4f);
            ColorControl(spriteMaterial, "_ShineColor", "扫光颜色", true);
            FloatControl(spriteMaterial, "_ShineWidth", "扫光宽度", 0.01f, 0.5f);
            FloatControl(spriteMaterial, "_ShineSpeed", "扫光速度", -2f, 2f);
            FloatControl(spriteMaterial, "_ShineAngle", "扫光角度", -180f, 180f);
            FloatControl(spriteMaterial, "_WaveStrength", "波动幅度（UV）", 0f, 0.05f);
            FloatControl(spriteMaterial, "_WaveFrequency", "波动频率", 0f, 40f);
            FloatControl(spriteMaterial, "_WaveSpeed", "波动速度", -8f, 8f);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("色相、渐变与像素风", EditorStyles.boldLabel);
            FloatControl(spriteMaterial, "_HueShift", "色相偏移（圈）", -1f, 1f);
            FloatControl(spriteMaterial, "_HueSpeed", "色相速度（圈/秒）", -1f, 1f);
            FloatControl(spriteMaterial, "_GradientStrength", "渐变染色强度", 0f, 1f);
            ColorControl(spriteMaterial, "_GradientBottom", "渐变起点颜色", true);
            ColorControl(spriteMaterial, "_GradientTop", "渐变终点颜色", true);
            FloatControl(spriteMaterial, "_GradientAngle", "渐变方向（度）", -180f, 180f);
            FloatControl(spriteMaterial, "_PixelSize", "像素块（纹理像素）", 1f, 32f);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("全息投影与方向擦除", EditorStyles.boldLabel);
            FloatControl(spriteMaterial, "_HologramAmount", "全息强度", 0f, 1f);
            ColorControl(spriteMaterial, "_HologramColor", "全息发光颜色", true);
            FloatControl(spriteMaterial, "_HologramLines", "全息扫描线数量", 1f, 128f);
            FloatControl(spriteMaterial, "_HologramSpeed", "全息扫描速度", -5f, 5f);
            FloatControl(spriteMaterial, "_WipeAmount", "擦除进度（1消失）", 0f, 1f);
            FloatControl(spriteMaterial, "_WipeAngle", "擦除方向（度）", -180f, 180f);
            FloatControl(spriteMaterial, "_WipeSoftness", "擦除边缘柔和度", 0.001f, 0.3f);
            EditorGUILayout.LabelField("预览使用 FullRect 精灵、白色顶点色、完整 _UVRect；透明区域以棋盘格显示。像素化以源纹理像素计，不是屏幕像素。", EditorStyles.wordWrappedMiniLabel);
        }

        private static void FloatControl(Material material, string property, string label, float min, float max) =>
            material.SetFloat(property, EditorGUILayout.Slider(label, material.GetFloat(property), min, max));

        private static void ColorControl(Material material, string property, string label, bool hdr = false) =>
            material.SetColor(property, EditorGUILayout.ColorField(new GUIContent(label), material.GetColor(property), true, true, hdr));

        private static Vector2 CenterControl(string label, Vector2 center)
        {
            center.x = EditorGUILayout.Slider(label + " X", center.x, 0f, 1f);
            center.y = EditorGUILayout.Slider(label + " Y（下→上）", center.y, 0f, 1f);
            return center;
        }

        private void DrawPostControls()
        {
            postSettings.pixelSize.value = EditorGUILayout.IntSlider("像素块大小", postSettings.pixelSize.value, 1, 64);
            postSettings.radialBlur.value = EditorGUILayout.Slider("径向模糊", postSettings.radialBlur.value, 0f, 1f);
            Vector2 center = postSettings.blurCenter.value;
            center.x = EditorGUILayout.Slider("模糊中心 X", center.x, 0f, 1f);
            center.y = EditorGUILayout.Slider("模糊中心 Y（下→上）", center.y, 0f, 1f);
            postSettings.blurCenter.value = center;
            postSettings.chromaticAberration.value = EditorGUILayout.Slider("色差（像素）", postSettings.chromaticAberration.value, 0f, 30f);
            postSettings.grayscale.value = EditorGUILayout.Slider("灰度", postSettings.grayscale.value, 0f, 1f);
            postSettings.tint.value = EditorGUILayout.ColorField("乘法染色", postSettings.tint.value);
            postSettings.flashAmount.value = EditorGUILayout.Slider("闪屏强度", postSettings.flashAmount.value, 0f, 1f);
            postSettings.flashColor.value = EditorGUILayout.ColorField(new GUIContent("闪屏颜色"), postSettings.flashColor.value, true, false, true);
            postSettings.vignette.value = EditorGUILayout.Slider("暗角强度", postSettings.vignette.value, 0f, 1f);
            postSettings.vignetteColor.value = EditorGUILayout.ColorField("暗角颜色", postSettings.vignetteColor.value);
            postSettings.vignetteSoftness.value = EditorGUILayout.Slider("暗角柔和度", postSettings.vignetteSoftness.value, 0.05f, 1f);
            postSettings.scanlines.value = EditorGUILayout.Slider("扫描线强度", postSettings.scanlines.value, 0f, 1f);
            postSettings.scanlineSpacing.value = EditorGUILayout.IntSlider("扫描线间距（像素）", postSettings.scanlineSpacing.value, 2, 12);
            postSettings.grain.value = EditorGUILayout.Slider("颗粒强度", postSettings.grain.value, 0f, 0.5f);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("热浪、冲击波与镜头扭曲", EditorStyles.boldLabel);
            postSettings.heatHaze.value = EditorGUILayout.Slider("热浪强度", postSettings.heatHaze.value, 0f, 1f);
            postSettings.heatFrequency.value = EditorGUILayout.Slider("热浪频率", postSettings.heatFrequency.value, 1f, 80f);
            postSettings.heatSpeed.value = EditorGUILayout.Slider("热浪速度", postSettings.heatSpeed.value, 0f, 10f);
            postSettings.shockwave.value = EditorGUILayout.Slider("冲击波强度", postSettings.shockwave.value, 0f, 1f);
            postSettings.shockwaveCenter.value = CenterControl("冲击波中心", postSettings.shockwaveCenter.value);
            postSettings.shockwaveRadius.value = EditorGUILayout.Slider("冲击波半径", postSettings.shockwaveRadius.value, 0f, 2f);
            postSettings.shockwaveWidth.value = EditorGUILayout.Slider("冲击波环宽", postSettings.shockwaveWidth.value, 0.01f, 0.5f);
            postSettings.glitch.value = EditorGUILayout.Slider("故障抖动强度", postSettings.glitch.value, 0f, 1f);
            postSettings.glitchSpeed.value = EditorGUILayout.Slider("故障刷新速度", postSettings.glitchSpeed.value, 0f, 30f);
            postSettings.lensDistortion.value = EditorGUILayout.Slider("镜头弯曲（正负）", postSettings.lensDistortion.value, -1f, 1f);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("风格化颜色与画面描边", EditorStyles.boldLabel);
            postSettings.duotone.value = EditorGUILayout.Slider("双色调强度", postSettings.duotone.value, 0f, 1f);
            postSettings.shadowColor.value = EditorGUILayout.ColorField("暗部颜色", postSettings.shadowColor.value);
            postSettings.highlightColor.value = EditorGUILayout.ColorField("亮部颜色", postSettings.highlightColor.value);
            postSettings.posterize.value = EditorGUILayout.Slider("色阶海报强度", postSettings.posterize.value, 0f, 1f);
            postSettings.posterizeLevels.value = EditorGUILayout.IntSlider("每通道色阶数", postSettings.posterizeLevels.value, 2, 32);
            postSettings.edgeStrength.value = EditorGUILayout.Slider("画面描边强度", postSettings.edgeStrength.value, 0f, 1f);
            postSettings.edgeColor.value = EditorGUILayout.ColorField("画面描边颜色", postSettings.edgeColor.value);
            postSettings.edgeWidth.value = EditorGUILayout.Slider("描边距离（像素）", postSettings.edgeWidth.value, 1f, 4f);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("电影遮幅与圆形收幕", EditorStyles.boldLabel);
            postSettings.letterbox.value = EditorGUILayout.Slider("上下单边遮幅比例", postSettings.letterbox.value, 0f, 0.45f);
            postSettings.iris.value = EditorGUILayout.Slider("圆形收幕（1全遮）", postSettings.iris.value, 0f, 1f);
            postSettings.irisCenter.value = CenterControl("收幕中心", postSettings.irisCenter.value);
            postSettings.irisSoftness.value = EditorGUILayout.Slider("收幕边缘柔和度", postSettings.irisSoftness.value, 0.001f, 0.3f);
            postSettings.transitionColor.value = EditorGUILayout.ColorField("遮幅与收幕颜色", postSettings.transitionColor.value);
            EditorGUILayout.LabelField("冲击波半径、擦除与收幕进度需由滑条或运行时代码驱动，不会自动循环。固定 512×288 输入；TOP / BOTTOM 可检查方向。所有参数已勾选 override。", EditorStyles.wordWrappedMiniLabel);
        }

        private void DrawComparison()
        {
            bool sideBySide = position.width >= 680f;
            if (sideBySide) EditorGUILayout.BeginHorizontal();
            DrawImage("原图", tab == 0 ? spriteOriginal : postSource, tab == 0, sideBySide);
            DrawImage("效果图", tab == 0 ? spriteResult : postResult, tab == 0, sideBySide);
            if (sideBySide) EditorGUILayout.EndHorizontal();
        }

        private void DrawImage(string label, Texture texture, bool transparent, bool sideBySide)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
            float width = sideBySide ? (position.width - 60f) * 0.5f : position.width - 45f;
            float height = Mathf.Min(300f, width / (transparent ? 1f : 16f / 9f));
            Rect rect = GUILayoutUtility.GetRect(64f, height, GUILayout.ExpandWidth(true));
            if (texture != null && Event.current.type == EventType.Repaint)
            {
                if (transparent) EditorGUI.DrawTextureTransparent(rect, texture, ScaleMode.ScaleToFit);
                else GUI.DrawTexture(rect, texture, ScaleMode.ScaleToFit, false);
            }
            EditorGUILayout.EndVertical();
        }

        private void DrawInstructions()
        {
            EditorGUILayout.Space();
            showInstructions = EditorGUILayout.Foldout(showInstructions, "接入项目与使用限制", true);
            if (!showInstructions) return;
            EditorGUILayout.HelpBox(
                "精灵：把 Samples/Materials/Sprite_*.mat 拖给任意 SpriteRenderer；材质不绑定主贴图。Shader 为 Unlit，不接收 2D 灯光。内描边不扩展网格，只在精灵内部显示。\n\n" +
                "图集：SpriteRenderer 配合 TBSpriteEffect 自动设置 _UVRect；该组件只支持 SpriteRenderer。UI 图集需自行设置材质 _UVRect，不建议 packed/rotated UI；不同图集区域应使用独立材质。\n\n" +
                "新增精灵效果：色相流转可用于品质与属性变化；渐变染色保留原图明暗；全息投影带扫描线与透明度变化；方向擦除可用于出现/退场，进度 0 完整、1 消失。TBSpriteEffect 支持逐对象覆盖全息和擦除，无需复制材质。\n\n" +
                "能量流光：ScrollingGlow.mat 绑定程序网格，可替换为自己的非图集纹理；流光只支持非图集纹理。HDR 颜色本身不等于 Bloom。", MessageType.Info);
            EditorGUILayout.HelpBox(
                "后处理接入（手动操作）：\n" +
                "1. 在相机实际使用的 Renderer2D.asset 中添加 TBPostProcessFeature，确认 Shader 引用为 Hidden/TB/2D/Post Process，避免构建剔除。\n" +
                "2. 开启基础 Camera 的 Post Processing 开关。\n" +
                "3. 新建或使用 Global Volume，指定 Samples/Profiles 中的 Profile；确认 Volume 启用、Weight 大于 0、相机 Volume Layer Mask 包含该层，并勾选所需参数的 override。\n" +
                "4. Screen Space - Overlay UI 默认不受后处理影响；基础相机内渲染的 UI 会受影响。\n\n" +
                "BuiltinBloom.asset 使用 URP 内置 Bloom，同样需要相机 Post Processing 开关、有效 Volume 和 override；建议 HDR 相机及超过阈值的亮色。窗口只预览 TB 后处理，不叠加场景 Volume，也不预览内置 Bloom。\n\n" +
                "新增屏幕效果：热浪适合炎热/水下氛围，冲击波适合技能冲击；故障抖动、镜头弯曲可组合复古屏幕；双色调、色阶海报与描边用于风格化；电影遮幅与圆形收幕用于演出转场。屏幕描边基于画面颜色而非物体轮廓；热浪是全屏效果，不区分场景深度。\n\n" +
                "运行时从 Volume.profile.TryGet<TBPostProcessVolume>(out var effects) 获取实例，再调整 effects.shockwaveRadius.value 或 effects.iris.value；同时启用对应强度及 override。圆形效果半径以屏幕高度为单位。建议避免同时拉满多个扭曲效果；径向模糊/画面描边会增加采样成本。\n\n" +
                "资源生成只补缺失文件，不覆写已有资源，不创建 Scene，不自动安装 RendererFeature。暂停动画会冻结预览时间；另存材质后自动恢复游戏时间驱动。", MessageType.Info);
        }

        private bool EnsureResources()
        {
            if (spriteMaterial != null && postMaterial != null && preview != null) return true;
            if (EditorApplication.isCompiling)
            {
                previewError = "等待脚本编译完成后再预览。";
                return false;
            }
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset))
            {
                previewError = "预览需要启用 URP；本窗口不会修改当前渲染管线配置。";
                return false;
            }
            Shader spriteShader = Shader.Find(TBEffects2DAssets.SpriteShaderName);
            Shader postShader = Shader.Find(TBEffects2DAssets.PostShaderName);
            if (spriteShader == null || postShader == null || !spriteShader.isSupported || !postShader.isSupported)
            {
                previewError = "找不到或不支持 TB Shader。请检查 Shader 导入及 Console 编译信息。";
                return false;
            }
            try
            {
                spriteTexture = TBEffects2DAssets.CreateSpriteTexture();
                screenTexture = TBEffects2DAssets.CreateScreenTexture();
                spriteMaterial = NewMaterial(spriteShader);
                originalMaterial = NewMaterial(spriteShader);
                postMaterial = NewMaterial(postShader);
                TBEffects2DAssets.ApplySpritePreset(spriteMaterial, spritePreset);
                TBEffects2DAssets.ApplySpritePreset(originalMaterial, 0);
                postSettings = CreateInstance<TBPostProcessVolume>();
                postSettings.hideFlags = HideFlags.HideAndDontSave;
                TBEffects2DAssets.ApplyPostPreset(postSettings, postPreset);
                sprite = Sprite.Create(spriteTexture, new Rect(0, 0, 128, 128), new Vector2(0.5f, 0.5f), 128f, 0, SpriteMeshType.FullRect);
                sprite.hideFlags = HideFlags.HideAndDontSave;
                preview = new PreviewRenderUtility();
                previewObject = EditorUtility.CreateGameObjectWithHideFlags("TB 临时精灵预览", HideFlags.HideAndDontSave, typeof(SpriteRenderer));
                preview.AddSingleGO(previewObject);
                spriteRenderer = previewObject.GetComponent<SpriteRenderer>();
                spriteRenderer.sprite = sprite;
                spriteRenderer.color = Color.white;
                Camera camera = preview.camera;
                camera.orthographic = true;
                camera.orthographicSize = 0.56f;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 20f;
                camera.transform.SetPositionAndRotation(new Vector3(0f, 0f, -10f), Quaternion.identity);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.allowHDR = true;
                camera.allowMSAA = false;
                var cameraData = camera.GetUniversalAdditionalCameraData();
                cameraData.renderPostProcessing = false;
                cameraData.renderShadows = false;
                cameraData.volumeLayerMask = 0;
                cameraData.antialiasing = AntialiasingMode.None;
                spriteOriginal = NewTarget(256, 256, "TB 精灵原图");
                spriteResult = NewTarget(256, 256, "TB 精灵效果");
                postSource = NewTarget(512, 288, "TB 后处理输入");
                postResult = NewTarget(512, 288, "TB 后处理输出");
                postSourceHandle = RTHandles.Alloc(postSource);
                postResultHandle = RTHandles.Alloc(postResult);
                spriteDirty = postDirty = true;
                originalRendered = false;
                previewError = null;
                return true;
            }
            catch (Exception exception)
            {
                ReleaseResources();
                previewError = "预览初始化失败：" + exception.Message;
                SetAnimation(false);
                return false;
            }
        }

        private static Material NewMaterial(Shader shader) => new Material(shader) { hideFlags = HideFlags.HideAndDontSave };

        private static RenderTexture NewTarget(int width, int height, string name)
        {
            var target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default)
            {
                name = name, hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
                useMipMap = false, autoGenerateMips = false, antiAliasing = 1
            };
            if (target.Create()) return target;
            DestroyImmediate(target);
            throw new InvalidOperationException("无法创建预览 RenderTexture。");
        }

        private void RenderCurrentTab()
        {
            RenderTexture previous = RenderTexture.active;
            bool previousSRGB = GL.sRGBWrite;
            try
            {
                if (tab == 0 && spriteDirty)
                {
                    if (!originalRendered)
                    {
                        RenderSprite(originalMaterial, spriteOriginal);
                        originalRendered = true;
                    }
                    RenderSprite(spriteMaterial, spriteResult);
                    spriteDirty = false;
                }
                else if (tab == 1 && postDirty)
                {
                    GL.sRGBWrite = postSource.sRGB;
                    Graphics.Blit(screenTexture, postSource);
                    TBPostProcessFeature.ConfigureMaterial(postMaterial, postSettings, postSource.width, postSource.height, previewTime);
                    var command = CommandBufferPool.Get("TB 后处理窗口预览");
                    try
                    {
                        GL.sRGBWrite = postResult.sRGB;
                        Blitter.BlitCameraTexture(command, postSourceHandle, postResultHandle, postMaterial, 0);
                        Graphics.ExecuteCommandBuffer(command);
                    }
                    finally { CommandBufferPool.Release(command); }
                    postDirty = false;
                }
            }
            catch (Exception exception)
            {
                previewError = "预览渲染失败：" + exception.Message;
                SetAnimation(false);
            }
            finally
            {
                RenderTexture.active = previous;
                GL.sRGBWrite = previousSRGB;
            }
        }

        private void RenderSprite(Material material, RenderTexture destination)
        {
            material.SetFloat("_PreviewTime", previewTime);
            spriteRenderer.sharedMaterial = material;
            preview.BeginPreview(new Rect(0, 0, 256, 256), GUIStyle.none);
            Texture result;
            try { preview.Render(true); }
            finally { result = preview.EndPreview(); }
            GL.sRGBWrite = destination.sRGB;
            Graphics.Blit(result, destination);
        }

        private void SaveCurrent()
        {
            string path = EditorUtility.SaveFilePanelInProject(tab == 0 ? "另存精灵材质" : "另存后处理 Profile",
                tab == 0 ? "Sprite_Custom" : "Post_Custom", tab == 0 ? "mat" : "asset",
                "只创建新资源，不覆写已有文件。", "Assets/Effects2D");
            if (string.IsNullOrEmpty(path)) return;
            if (TBEffects2DAssets.AssetExists(path))
            {
                EditorUtility.DisplayDialog("已保留现有资源", "该路径已存在，请换一个文件名。", "确定");
                return;
            }
            try
            {
                bool saved = tab == 0 ? TBEffects2DAssets.SaveSpriteMaterial(path, spriteMaterial) : TBEffects2DAssets.SavePostProfile(path, postSettings);
                if (saved) EditorGUIUtility.PingObject(AssetDatabase.LoadMainAssetAtPath(path));
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("保存失败", exception.Message, "确定");
            }
        }

        private void ReleaseResources()
        {
            preview?.Cleanup();
            preview = null;
            if (previewObject != null) DestroyImmediate(previewObject);
            previewObject = null;
            spriteRenderer = null;
            ReleaseTarget(ref spriteOriginal);
            ReleaseTarget(ref spriteResult);
            ReleaseHandle(ref postSourceHandle, ref postSource);
            ReleaseHandle(ref postResultHandle, ref postResult);
            if (sprite != null) DestroyImmediate(sprite);
            if (spriteTexture != null) DestroyImmediate(spriteTexture);
            if (screenTexture != null) DestroyImmediate(screenTexture);
            if (spriteMaterial != null) DestroyImmediate(spriteMaterial);
            if (originalMaterial != null) DestroyImmediate(originalMaterial);
            if (postMaterial != null) DestroyImmediate(postMaterial);
            if (postSettings != null) DestroyImmediate(postSettings);
            sprite = null;
            spriteTexture = screenTexture = null;
            spriteMaterial = originalMaterial = postMaterial = null;
            postSettings = null;
            spriteDirty = postDirty = true;
            originalRendered = false;
        }

        private static void ReleaseHandle(ref RTHandle handle, ref RenderTexture target)
        {
            // URP 14 的 RTHandle.Release 同时销毁其包装的 RenderTexture。
            if (handle != null)
            {
                handle.Release();
                handle = null;
                target = null;
            }
            else ReleaseTarget(ref target);
        }

        private static void ReleaseTarget(ref RenderTexture target)
        {
            if (target == null) return;
            target.Release();
            DestroyImmediate(target);
            target = null;
        }
    }
}
