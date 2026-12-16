using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TB.Effects2D.Editor
{
    public static class TBEffects2DVerification
    {
        [MenuItem("Tools/2D效果/运行渲染自检")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("请退出运行模式后执行效果自检。");

            VerifyShader("TB/2D/Sprite Effects");
            VerifyShader("TB/2D/Scrolling Glow");
            VerifyShader("Hidden/TB/2D/Post Process");
            VerifyVolume();
            VerifySprites();
            VerifySpriteAtlas();
            VerifyUI();
            VerifyPostProcess();
            VerifyRendererIntegration();
            Debug.Log("[TB Effects2D] PASS：全部精灵/后处理预设、转场端点、动画时间、属性块恢复、UGUI 遮罩、分辨率与 URP 2D 相机集成全部通过。");
        }

        private static void VerifyShader(string name)
        {
            var shader = Shader.Find(name);
            Require(shader != null && shader.isSupported, "Shader 不可用：" + name);
            var material = new Material(shader);
            try
            {
                Require(material.SetPass(0), "Shader Pass 不可用：" + name);
                foreach (var message in ShaderUtil.GetShaderMessages(shader))
                    Require(message.severity != UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error,
                        name + ": " + message.message);
            }
            finally { Object.DestroyImmediate(material); }
        }

        private static void VerifyVolume()
        {
            var volume = ScriptableObject.CreateInstance<TBPostProcessVolume>();
            try
            {
                Require(!volume.IsActive(), "默认 Volume 应无额外绘制。");
                for (int i = 1; i < TBEffects2DAssets.PostPresetNames.Length; i++)
                {
                    TBEffects2DAssets.ApplyPostPreset(volume, i);
                    Require(volume.IsActive(), "预设应激活后处理：" + TBEffects2DAssets.PostPresetNames[i]);
                    volume.active = false;
                    Require(!volume.IsActive(), "禁用 Volume 应停止后处理。");
                }
                TBEffects2DAssets.ApplyPostPreset(volume, 0);
                volume.heatFrequency.value = 80f;
                volume.shockwaveRadius.value = 2f;
                volume.glitchSpeed.value = 30f;
                volume.posterizeLevels.value = 2;
                volume.irisCenter.value = Vector2.zero;
                Require(!volume.IsActive(), "辅助参数不应激活额外绘制。");
                volume.lensDistortion.value = -0.5f;
                Require(volume.IsActive(), "负值镜头弯曲也应激活后处理。");
            }
            finally { Object.DestroyImmediate(volume); }
        }

        private static void VerifySprites()
        {
            var texture = TBEffects2DAssets.CreateSpriteTexture();
            var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * 0.5f,
                texture.width, 0, SpriteMeshType.FullRect);
            var material = new Material(Shader.Find("TB/2D/Sprite Effects"));
            var reference = new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default"));
            var preview = new PreviewRenderUtility();
            Texture2D baseline = null;
            Texture2D original = null;
            Texture2D dissolved = null;
            GameObject go = null;
            try
            {
                go = new GameObject("TB Sprite Verification", typeof(SpriteRenderer));
                preview.AddSingleGO(go);
                var renderer = go.GetComponent<SpriteRenderer>();
                renderer.sprite = sprite;
                renderer.color = new Color(0.65f, 0.85f, 1f, 1f);
                preview.camera.orthographic = true;
                preview.camera.orthographicSize = 0.65f;
                preview.camera.transform.position = new Vector3(0f, 0f, -5f);
                preview.camera.clearFlags = CameraClearFlags.SolidColor;
                preview.camera.backgroundColor = Color.black;
                renderer.sharedMaterial = reference;
                original = RenderSprite(preview);
                renderer.sharedMaterial = material;
                baseline = RenderSprite(preview);
                Require(MeanBrightness(original) > 0.01f, "精灵基准图必须可见。");
                Require(Difference(original, baseline) < 0.015f, "精灵关闭效果后应保留原图和顶点色。");
                material.SetFloat("_DissolveAmount", 1f);
                dissolved = RenderSprite(preview);
                Require(MeanBrightness(dissolved) < 0.005f, "溶解为 1 时应完全不可见。");
                material.SetFloat("_DissolveAmount", 0f);
                Object.DestroyImmediate(dissolved);
                material.SetVector("_ClipRect", Vector4.zero);
                material.EnableKeyword("UNITY_UI_CLIP_RECT");
                dissolved = RenderSprite(preview);
                Require(MeanBrightness(dissolved) < 0.005f, "空裁剪区域应隐藏全部像素。");
                Object.DestroyImmediate(dissolved);
                material.DisableKeyword("UNITY_UI_CLIP_RECT");
                dissolved = RenderSprite(preview);
                Require(Difference(baseline, dissolved) < 0.005f, "退出裁剪后不能残留旧裁剪区域。");
                int rows = Mathf.CeilToInt(TBEffects2DAssets.SpritePresetNames.Length / 4f);
                var sheet = new Texture2D(128 * 4, 128 * rows, TextureFormat.RGBA32, false);
                try
                {
                    for (int i = 0; i < TBEffects2DAssets.SpritePresetNames.Length; i++)
                    {
                        TBEffects2DAssets.ApplySpritePreset(material, i);
                        material.SetFloat("_PreviewTime", 1f);
                        var image = RenderSprite(preview);
                        try
                        {
                            if (i > 0) Require(Difference(baseline, image) > 0.001f,
                                "精灵预设应改变原图：" + TBEffects2DAssets.SpritePresetNames[i]);
                            sheet.SetPixels(i % 4 * 128, (rows - 1 - i / 4) * 128, 128, 128, image.GetPixels());
                        }
                        finally { Object.DestroyImmediate(image); }
                    }
                    sheet.Apply();
                    Directory.CreateDirectory(Path.GetFullPath(".unity/capture"));
                    File.WriteAllBytes(Path.GetFullPath(".unity/capture/tb-sprite-presets.png"), sheet.EncodeToPNG());
                }
                finally { Object.DestroyImmediate(sheet); }
                TBEffects2DAssets.ApplySpritePreset(material, 10);
                material.SetFloat("_WipeAmount", 1f);
                material.SetFloat("_FlashAmount", 1f);
                Object.DestroyImmediate(dissolved);
                dissolved = RenderSprite(preview);
                Require(MeanBrightness(dissolved) < 0.005f, "全息和闪白叠加不能使已擦除精灵重新出现。");
                TBEffects2DAssets.ApplySpritePreset(material, 0);
                Object.DestroyImmediate(dissolved);
                dissolved = RenderSprite(preview);
                Require(Difference(baseline, dissolved) < 0.005f, "精灵切回原图必须清除全部新增参数。");
                TBEffects2DAssets.ApplySpritePreset(material, 7);
                material.SetFloat("_PreviewTime", 0f);
                Object.DestroyImmediate(dissolved);
                dissolved = RenderSprite(preview);
                material.SetFloat("_PreviewTime", 2f);
                var animated = RenderSprite(preview);
                try { Require(Difference(dissolved, animated) > 0.005f, "色相应随预览时间流转。"); }
                finally { Object.DestroyImmediate(animated); }
                TBEffects2DAssets.ApplySpritePreset(material, 0);
                var block = new MaterialPropertyBlock();
                block.SetFloat("_FlashAmount", 0.25f);
                renderer.SetPropertyBlock(block);
                var effect = go.AddComponent<TBSpriteEffect>();
                effect.enabled = false;
                renderer.GetPropertyBlock(block);
                Require(Mathf.Approximately(block.GetFloat("_FlashAmount"), 0.25f), "关闭组件应恢复原属性块。");
                Require(Mathf.Approximately(material.GetFloat("_FlashAmount"), 0f), "组件不能修改共享材质。");
                material.SetFloat("_HologramAmount", 0.3f);
                material.SetFloat("_WipeAmount", 0.2f);
                effect.enabled = true;
                renderer.GetPropertyBlock(block);
                Require(Mathf.Approximately(block.GetFloat("_HologramAmount"), 0.3f) &&
                    Mathf.Approximately(block.GetFloat("_WipeAmount"), 0.2f), "未覆盖时应读取材质的新增参数。");
                effect.overrideHologram = effect.overrideWipe = true;
                effect.hologramAmount = 0.8f;
                effect.wipeAmount = 0.7f;
                go.SendMessage("LateUpdate");
                renderer.GetPropertyBlock(block);
                Require(Mathf.Approximately(block.GetFloat("_HologramAmount"), 0.8f) &&
                    Mathf.Approximately(block.GetFloat("_WipeAmount"), 0.7f), "逐对象全息与擦除覆盖应生效。");
                Require(Mathf.Approximately(material.GetFloat("_WipeAmount"), 0.2f), "新增覆盖不能修改共享材质。");
                effect.enabled = false;
                renderer.GetPropertyBlock(block);
                Require(Mathf.Approximately(block.GetFloat("_WipeAmount"), 0f), "禁用后应清除新增覆盖。");
                var packed = Sprite.Create(texture, new Rect(16, 16, texture.width - 32, texture.height - 32),
                    Vector2.one * 0.5f, texture.width, 0, SpriteMeshType.FullRect);
                try
                {
                    renderer.sprite = packed;
                    effect.enabled = true;
                    renderer.GetPropertyBlock(block);
                    var actual = block.GetVector("_UVRect");
                    var expected = UnityEngine.Sprites.DataUtility.GetOuterUV(packed);
                    Require((actual - expected).sqrMagnitude < 0.00001f, "组件应使用当前 Sprite 的 UV 范围。");
                }
                finally { Object.DestroyImmediate(packed); }
            }
            finally
            {
                preview.Cleanup();
                Object.DestroyImmediate(original);
                Object.DestroyImmediate(baseline);
                Object.DestroyImmediate(dissolved);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(reference);
                Object.DestroyImmediate(sprite);
                Object.DestroyImmediate(texture);
            }
        }

        private static Texture2D RenderSprite(PreviewRenderUtility preview)
        {
            preview.BeginStaticPreview(new Rect(0, 0, 128, 128));
            preview.Render(true);
            return preview.EndStaticPreview();
        }

        private static void VerifySpriteAtlas()
        {
            var texture = new Texture2D(64, 32, TextureFormat.RGBA32, false);
            var pixels = new Color[64 * 32];
            for (int y = 0; y < 32; y++)
            for (int x = 0; x < 64; x++)
                pixels[y * 64 + x] = x < 32 ? Color.red : Color.green;
            texture.SetPixels(pixels);
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, 32, 32), Vector2.one * 0.5f, 32, 0, SpriteMeshType.FullRect);
            var material = new Material(Shader.Find(TBEffects2DAssets.SpriteShaderName));
            var preview = new PreviewRenderUtility();
            try
            {
                var go = new GameObject("TB Atlas Verification", typeof(SpriteRenderer));
                preview.AddSingleGO(go);
                var renderer = go.GetComponent<SpriteRenderer>();
                renderer.sprite = sprite;
                renderer.sharedMaterial = material;
                TBEffects2DAssets.ApplySpritePreset(material, 9);
                material.SetFloat("_PixelSize", 7f);
                material.SetFloat("_WaveStrength", 0.05f);
                material.SetFloat("_PreviewTime", 1f);
                go.AddComponent<TBSpriteEffect>();
                preview.camera.orthographic = true;
                preview.camera.orthographicSize = 0.65f;
                preview.camera.transform.position = new Vector3(0, 0, -5);
                preview.camera.clearFlags = CameraClearFlags.SolidColor;
                preview.camera.backgroundColor = Color.black;
                foreach (bool flip in new[] { false, true })
                {
                    renderer.flipX = flip;
                    var image = RenderSprite(preview);
                    try
                    {
                        Require(MeanBrightness(image) > 0.01f, "图集中的精灵应可见。");
                        foreach (var color in image.GetPixels())
                            Require(color.g < 0.01f, "像素化与波动不能采样相邻图集区域。");
                    }
                    finally { Object.DestroyImmediate(image); }
                }
            }
            finally
            {
                preview.Cleanup();
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(sprite);
                Object.DestroyImmediate(texture);
            }
        }

        private static void VerifyUI()
        {
            var preview = new PreviewRenderUtility();
            var texture = TBEffects2DAssets.CreateSpriteTexture();
            var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * 0.5f);
            var material = new Material(Shader.Find("TB/2D/Sprite Effects"));
            Texture2D baseline = null;
            Texture2D result = null;
            try
            {
                var root = new GameObject("TB UI Verification", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
                preview.AddSingleGO(root);
                root.transform.localScale = Vector3.one * 0.01f;
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = preview.camera;
                root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                ((RectTransform)root.transform).sizeDelta = new Vector2(100, 100);
                var container = new GameObject("Mask", typeof(RectTransform), typeof(UnityEngine.UI.RectMask2D));
                container.transform.SetParent(root.transform, false);
                ((RectTransform)container.transform).sizeDelta = new Vector2(40, 100);
                var rectMask = container.GetComponent<UnityEngine.UI.RectMask2D>();
                rectMask.enabled = false;
                var child = new GameObject("Image", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                child.transform.SetParent(container.transform, false);
                ((RectTransform)child.transform).sizeDelta = new Vector2(100, 100);
                var image = child.GetComponent<UnityEngine.UI.Image>();
                image.sprite = sprite;
                image.material = material;
                preview.camera.cameraType = CameraType.Game;
                preview.camera.orthographic = true;
                preview.camera.orthographicSize = 0.65f;
                preview.camera.transform.position = new Vector3(0, 0, -5);
                preview.camera.clearFlags = CameraClearFlags.SolidColor;
                preview.camera.backgroundColor = Color.black;
                Canvas.ForceUpdateCanvases();
                baseline = RenderSprite(preview);
                Require(MeanBrightness(baseline) > 0.01f, "UGUI Image 应可见。");
                rectMask.enabled = true;
                Canvas.ForceUpdateCanvases();
                result = RenderSprite(preview);
                Require(Difference(baseline, result) > 0.005f, "RectMask2D 应裁剪 Image。");
                Require(MeanBrightness(result) > 0.005f, "RectMask2D 不能隐藏全部 Image。");
                Object.DestroyImmediate(result);
                rectMask.enabled = false;
                Canvas.ForceUpdateCanvases();
                result = RenderSprite(preview);
                Require(Difference(baseline, result) < 0.005f, "禁用 RectMask2D 后应还原 Image。");
                Object.DestroyImmediate(result);
                root.GetComponent<CanvasGroup>().alpha = 0;
                Canvas.ForceUpdateCanvases();
                result = RenderSprite(preview);
                Require(MeanBrightness(result) < 0.005f, "CanvasGroup 透明度应生效。");
                Object.DestroyImmediate(result);
                root.GetComponent<CanvasGroup>().alpha = 1;
                container.AddComponent<UnityEngine.UI.Image>();
                var stencilMask = container.AddComponent<UnityEngine.UI.Mask>();
                stencilMask.showMaskGraphic = false;
                Canvas.ForceUpdateCanvases();
                result = RenderSprite(preview);
                Require(Difference(baseline, result) > 0.005f && MeanBrightness(result) > 0.005f,
                    "UGUI 模板 Mask 应仅裁剪区域外像素。");
                var maskedMaterial = image.materialForRendering;
                maskedMaterial.SetFloat("_HologramAmount", 1f);
                maskedMaterial.SetFloat("_GradientStrength", 0.5f);
                maskedMaterial.SetFloat("_PixelSize", 8f);
                Object.DestroyImmediate(result);
                result = RenderSprite(preview);
                Require(MeanBrightness(result) > 0.005f && result.GetPixel(28, 64).maxColorComponent < 0.02f,
                    "新增精灵效果叠加后必须保留 UGUI 模板裁剪。");
                maskedMaterial.SetFloat("_WipeAmount", 1f);
                Canvas.ForceUpdateCanvases();
                Object.DestroyImmediate(result);
                result = RenderSprite(preview);
                Require(MeanBrightness(result) < 0.005f, "UGUI 全息叠加完全擦除后应不可见。");
            }
            finally
            {
                preview.Cleanup();
                Object.DestroyImmediate(result);
                Object.DestroyImmediate(baseline);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(sprite);
                Object.DestroyImmediate(texture);
            }
        }

        private static void VerifyPostProcess()
        {
            var texture = TBEffects2DAssets.CreateScreenTexture();
            var volume = ScriptableObject.CreateInstance<TBPostProcessVolume>();
            var material = new Material(Shader.Find("Hidden/TB/2D/Post Process"));
            Texture2D baseline = null;
            Texture2D result = null;
            try
            {
                baseline = RenderPost(texture, material, volume, 256, 144, false);
                result = RenderPost(texture, material, volume, 256, 144, true);
                File.WriteAllBytes(Path.GetFullPath(".unity/capture/tb-post-baseline.png"), baseline.EncodeToPNG());
                File.WriteAllBytes(Path.GetFullPath(".unity/capture/tb-post-identity.png"), result.EncodeToPNG());
                Require(MeanBrightness(baseline) > 0.01f, "内置 Blitter 的基准图应可见。");
                Require(Difference(baseline, result) < 0.005f, "后处理关闭时必须保持原图和方向。");
                Object.DestroyImmediate(result);
                volume.grayscale.value = 1f;
                result = RenderPost(texture, material, volume, 256, 144, true);
                Require(IsGrayscale(result), "灰度输出三通道应相等。");
                Require(Difference(baseline, result) > 0.01f, "灰度必须改变彩色输入。");
                Object.DestroyImmediate(result);
                volume.flashColor.value = Color.red;
                volume.flashAmount.value = 1f;
                result = RenderPost(texture, material, volume, 256, 144, true);
                foreach (var color in result.GetPixels())
                    Require(color.r > 0.99f && color.g < 0.01f && color.b < 0.01f, "全强度闪屏应覆盖全部像素。");
                Object.DestroyImmediate(result);
                volume.flashAmount.value = 0f;
                volume.grayscale.value = 0f;
                volume.pixelSize.value = 8;
                volume.radialBlur.value = 0.6f;
                volume.chromaticAberration.value = 12f;
                volume.vignette.value = 0.5f;
                volume.scanlines.value = 0.25f;
                volume.grain.value = 0.1f;
                result = RenderPost(texture, material, volume, 256, 144, true);
                Require(Difference(baseline, result) > 0.01f, "组合效果应改变原图。");
                var directory = Path.GetFullPath(".unity/capture");
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(Path.Combine(directory, "tb-effects-original.png"), baseline.EncodeToPNG());
                File.WriteAllBytes(Path.Combine(directory, "tb-effects-combined.png"), result.EncodeToPNG());
                Object.DestroyImmediate(result);
                result = RenderPost(texture, material, volume, 96, 128, true);
                Require(MeanBrightness(result) > 0.01f, "切换到竖屏尺寸后不能黑屏。");
                Object.DestroyImmediate(result);
                result = RenderPost(texture, material, volume, 1, 1, true);
                Require(result.width == 1, "最小渲染尺寸应有效。");
                Object.DestroyImmediate(result);
                int rows = Mathf.CeilToInt(TBEffects2DAssets.PostPresetNames.Length / 4f);
                var sheet = new Texture2D(256 * 4, 144 * rows, TextureFormat.RGBA32, false, true);
                try
                {
                    for (int i = 0; i < TBEffects2DAssets.PostPresetNames.Length; i++)
                    {
                        TBEffects2DAssets.ApplyPostPreset(volume, i);
                        result = RenderPost(texture, material, volume, 256, 144, true);
                        if (i > 0) Require(Difference(baseline, result) > 0.001f,
                            "后处理预设应改变原图：" + TBEffects2DAssets.PostPresetNames[i]);
                        sheet.SetPixels(i % 4 * 256, (rows - 1 - i / 4) * 144, 256, 144, result.GetPixels());
                        Object.DestroyImmediate(result);
                    }
                    sheet.Apply();
                    File.WriteAllBytes(Path.Combine(directory, "tb-post-presets.png"), sheet.EncodeToPNG());
                }
                finally { Object.DestroyImmediate(sheet); }
                TBEffects2DAssets.ApplyPostPreset(volume, 0);
                result = RenderPost(texture, material, volume, 256, 144, true);
                Require(Difference(baseline, result) < 0.005f, "切回原图应清除全部新增后处理参数。");
                Object.DestroyImmediate(result);
                VerifyPostTransitions(texture, material, volume);
                foreach (int preset in new[] { 8, 10 })
                {
                    TBEffects2DAssets.ApplyPostPreset(volume, preset);
                    result = RenderPost(texture, material, volume, 256, 144, true, 0f);
                    var animated = RenderPost(texture, material, volume, 256, 144, true, 2f);
                    try { Require(Difference(result, animated) > 0.001f, "热浪/故障效果应随时间变化。"); }
                    finally { Object.DestroyImmediate(animated); }
                    Object.DestroyImmediate(result);
                }
                volume.glitchSpeed.value = 0f;
                result = RenderPost(texture, material, volume, 256, 144, true, 0f);
                var frozen = RenderPost(texture, material, volume, 256, 144, true, 2f);
                try { Require(Difference(result, frozen) < 0.005f, "故障速度为零应冻结图案。"); }
                finally { Object.DestroyImmediate(frozen); }
            }
            finally
            {
                Object.DestroyImmediate(result);
                Object.DestroyImmediate(baseline);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(volume);
                Object.DestroyImmediate(texture);
            }
        }

        private static void VerifyPostTransitions(Texture texture, Material material, TBPostProcessVolume volume)
        {
            TBEffects2DAssets.ApplyPostPreset(volume, 0);
            volume.heatHaze.value = volume.shockwave.value = volume.glitch.value = 1f;
            volume.lensDistortion.value = 1f;
            volume.duotone.value = volume.posterize.value = volume.edgeStrength.value = 1f;
            volume.flashAmount.value = 1f;
            volume.letterbox.value = 0.2f;
            volume.transitionColor.value = Color.green;
            volume.irisSoftness.value = 0.3f;
            foreach (var size in new[] { new Vector2Int(256, 144), new Vector2Int(96, 128), Vector2Int.one })
            foreach (var center in new[] { Vector2.zero, Vector2.one, Vector2.one * 0.5f })
            {
                volume.iris.value = 1f;
                volume.irisCenter.value = center;
                var closed = RenderPost(texture, material, volume, size.x, size.y, true);
                try
                {
                    foreach (var color in closed.GetPixels())
                        Require(color.g > 0.99f && color.r < 0.01f && color.b < 0.01f && color.a > 0.99f,
                            "全收幕应覆盖全部像素并保留源透明度，不受其他效果/尺寸/中心影响。");
                }
                finally { Object.DestroyImmediate(closed); }
            }
            TBEffects2DAssets.ApplyPostPreset(volume, 15);
            var letterbox = RenderPost(texture, material, volume, 256, 144, true);
            try
            {
                Require(letterbox.GetPixel(128, 0).maxColorComponent < 0.01f &&
                    letterbox.GetPixel(128, 143).maxColorComponent < 0.01f &&
                    letterbox.GetPixel(128, 72).maxColorComponent > 0.1f, "电影遮幅应遮住上下边缘并保留中心画面。");
            }
            finally { Object.DestroyImmediate(letterbox); }
            TBEffects2DAssets.ApplyPostPreset(volume, 0);
            volume.lensDistortion.value = -1f;
            volume.shockwave.value = 1f;
            volume.shockwaveRadius.value = 0f;
            var extreme = RenderPost(texture, material, volume, 1, 1, true);
            try { Require(extreme.GetPixel(0, 0).a > 0.99f, "中心冲击波与负弯曲在最小尺寸应保持不透明。"); }
            finally { Object.DestroyImmediate(extreme); }
        }

        private static Texture2D RenderPost(Texture texture, Material material, TBPostProcessVolume settings,
            int width, int height, bool apply, float time = 1f)
        {
            var sourceHandle = RTHandles.Alloc(width, height, colorFormat: UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm);
            var destinationHandle = RTHandles.Alloc(width, height, colorFormat: UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm);
            var cmd = new CommandBuffer();
            var previous = RenderTexture.active;
            try
            {
                Graphics.Blit(texture, sourceHandle.rt);
                cmd.DisableScissorRect();
                if (apply)
                {
                    TBPostProcessFeature.ConfigureMaterial(material, settings, width, height, time);
                    Blitter.BlitCameraTexture(cmd, sourceHandle, destinationHandle, material, 0);
                }
                else
                {
                    Blitter.BlitCameraTexture(cmd, sourceHandle, destinationHandle);
                }
                Graphics.ExecuteCommandBuffer(cmd);
                return ReadTexture(destinationHandle.rt);
            }
            finally
            {
                RenderTexture.active = previous;
                cmd.Release();
                sourceHandle.Release();
                destinationHandle.Release();
            }
        }

        private static void VerifyRendererIntegration()
        {
            var originalQualityPipeline = QualitySettings.renderPipeline;
            var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Require(pipeline != null, "自检需要当前项目使用 URP。");
            var pipelineCopy = Object.Instantiate(pipeline);
            pipelineCopy.hideFlags = HideFlags.HideAndDontSave;
            var pipelineObject = new SerializedObject(pipelineCopy);
            var list = pipelineObject.FindProperty("m_RendererDataList");
            int rendererIndex = pipelineObject.FindProperty("m_DefaultRendererIndex").intValue;
            var rendererCopy = Object.Instantiate((ScriptableRendererData)list.GetArrayElementAtIndex(rendererIndex).objectReferenceValue);
            rendererCopy.hideFlags = HideFlags.HideAndDontSave;
            rendererCopy.rendererFeatures.Clear();
            var feature = ScriptableObject.CreateInstance<TBPostProcessFeature>();
            feature.hideFlags = HideFlags.HideAndDontSave;
            feature.Create();
            rendererCopy.rendererFeatures.Add(feature);
            list.GetArrayElementAtIndex(rendererIndex).objectReferenceValue = rendererCopy;
            pipelineObject.ApplyModifiedPropertiesWithoutUndo();
            var scene = EditorSceneManager.NewPreviewScene();
            var texture = TBEffects2DAssets.CreateSpriteTexture();
            var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * 0.5f,
                texture.width, 0, SpriteMeshType.FullRect);
            var material = new Material(Shader.Find("TB/2D/Sprite Effects"));
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var settings = profile.Add<TBPostProcessVolume>(true);
            var target = new RenderTexture(160, 120, 24, RenderTextureFormat.ARGB32);
            Texture2D original = null;
            Texture2D grayscale = null;
            Texture2D disabled = null;
            Texture2D inactive = null;
            try
            {
                var cameraObject = new GameObject("TB Verification Camera", typeof(Camera));
                SceneManager.MoveGameObjectToScene(cameraObject, scene);
                var camera = cameraObject.GetComponent<Camera>();
                camera.scene = scene;
                camera.enabled = false;
                camera.orthographic = true;
                camera.orthographicSize = 0.65f;
                camera.transform.position = new Vector3(0f, 0f, -5f);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.targetTexture = target;
                var data = camera.GetUniversalAdditionalCameraData();
                data.volumeLayerMask = 1 << 31;
                data.renderPostProcessing = true;
                var spriteObject = new GameObject("TB Verification Sprite", typeof(SpriteRenderer));
                SceneManager.MoveGameObjectToScene(spriteObject, scene);
                var spriteRenderer = spriteObject.GetComponent<SpriteRenderer>();
                spriteRenderer.sprite = sprite;
                spriteRenderer.sharedMaterial = material;
                var volumeObject = new GameObject("TB Verification Volume", typeof(Volume));
                SceneManager.MoveGameObjectToScene(volumeObject, scene);
                volumeObject.layer = 31;
                var volume = volumeObject.GetComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 10000;
                volume.sharedProfile = profile;
                // 只替换内存中的质量管线，finally 恢复，不保存或修改项目管线资产。
                QualitySettings.renderPipeline = pipelineCopy;
                camera.Render();
                original = ReadTexture(target);
                Require(MeanBrightness(original) > 0.01f && !IsGrayscale(original), "URP 基准画面应为彩色精灵。");
                settings.grayscale.value = 1f;
                camera.Render();
                grayscale = ReadTexture(target);
                Require(IsGrayscale(grayscale), "Renderer Feature 应读取 Volume 并渲染灰度。");
                Require(Difference(original, grayscale) > 0.005f, "Renderer Feature 不应被静默跳过。");
                for (int i = 8; i < TBEffects2DAssets.PostPresetNames.Length; i++)
                {
                    TBEffects2DAssets.ApplyPostPreset(settings, i);
                    if (i == 15) settings.transitionColor.value = Color.red;
                    if (i == 16) settings.iris.value = 0.85f;
                    camera.Render();
                    var rendered = ReadTexture(target);
                    try
                    {
                        Require(Difference(original, rendered) > 0.0005f,
                            "URP 相机应实际渲染新增预设：" + TBEffects2DAssets.PostPresetNames[i]);
                    }
                    finally { Object.DestroyImmediate(rendered); }
                }
                data.renderPostProcessing = false;
                camera.Render();
                disabled = ReadTexture(target);
                Require(Difference(original, disabled) < 0.015f, "关闭相机后处理应恢复原图。");
                data.renderPostProcessing = true;
                settings.active = false;
                camera.Render();
                inactive = ReadTexture(target);
                Require(Difference(original, inactive) < 0.015f, "关闭 Volume 应恢复原图。");
            }
            finally
            {
                QualitySettings.renderPipeline = originalQualityPipeline;
                EditorSceneManager.ClosePreviewScene(scene);
                Object.DestroyImmediate(original);
                Object.DestroyImmediate(grayscale);
                Object.DestroyImmediate(disabled);
                Object.DestroyImmediate(inactive);
                target.Release();
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(sprite);
                Object.DestroyImmediate(texture);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(settings);
                Object.DestroyImmediate(profile);
                Object.DestroyImmediate(pipelineCopy);
                Object.DestroyImmediate(rendererCopy);
                Object.DestroyImmediate(feature);
            }
        }

        private static Texture2D ReadTexture(RenderTexture texture)
        {
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = texture;
                var result = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false, true);
                result.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
                result.Apply();
                return result;
            }
            finally { RenderTexture.active = previous; }
        }

        private static bool IsGrayscale(Texture2D texture)
        {
            foreach (var color in texture.GetPixels())
                if (Mathf.Abs(color.r - color.g) > 0.015f || Mathf.Abs(color.g - color.b) > 0.015f)
                    return false;
            return true;
        }

        private static float MeanBrightness(Texture2D texture)
        {
            float sum = 0f;
            foreach (var color in texture.GetPixels()) sum += color.r + color.g + color.b;
            return sum / (texture.width * texture.height * 3);
        }

        private static float Difference(Texture2D a, Texture2D b)
        {
            var first = a.GetPixels();
            var second = b.GetPixels();
            float total = 0f;
            for (int i = 0; i < first.Length; i++)
                total += Mathf.Abs(first[i].r - second[i].r) + Mathf.Abs(first[i].g - second[i].g) + Mathf.Abs(first[i].b - second[i].b);
            return total / (first.Length * 3);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("[TB Effects2D] " + message);
        }
    }
}
