using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace TB.Effects2D.Editor
{
    public static class TBEffects2DAssets
    {
        public static readonly string[] SpritePresetNames =
        {
            "原图", "受击闪白", "灰度", "描边", "溶解", "扫光", "波动",
            "色相流转", "渐变染色", "精灵像素化", "全息投影", "方向擦除"
        };
        public static readonly string[] PostPresetNames =
        {
            "原图", "像素化", "径向模糊", "色差", "灰度", "暗角", "复古屏幕", "受击闪屏",
            "热浪扭曲", "冲击波", "故障抖动", "镜头弯曲", "双色调", "色阶海报", "画面描边", "电影遮幅", "圆形收幕"
        };
        internal const string SamplesPath = "Assets/Effects2D/Samples";
        internal const string SpriteShaderName = "TB/2D/Sprite Effects";
        internal const string PostShaderName = "Hidden/TB/2D/Post Process";

        public static Texture2D CreateSpriteTexture()
        {
            const int size = 128;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                float halfWidth = v > 0.25f ? Mathf.Lerp(0.72f, 0.39f, (v - 0.25f) / 0.59f) : 0.72f * (v + 0.82f) / 1.07f;
                float edge = Mathf.Min(halfWidth - Mathf.Abs(u), Mathf.Min(v + 0.82f, 0.84f - v));
                Color color = Color.clear;
                if (edge > 0f)
                {
                    float hue = u < -0.12f ? 0.5f : u > 0.24f ? 0.78f : 0.61f;
                    float value = v > 0.25f ? 1f : u + v * 0.55f > 0.12f ? 0.7f : 0.95f;
                    color = Color.HSVToRGB(hue, v > 0.25f ? 0.43f : 0.72f, value);
                    if (edge < 0.035f || Mathf.Abs(v - 0.25f) < 0.014f)
                        color = Color.Lerp(color, Color.white, 0.65f);
                    if (Mathf.Abs(u + 0.25f + v * 0.22f) < 0.035f && v > 0.35f && v < 0.69f)
                        color = Color.white;
                    float eye = Mathf.Min(new Vector2(u - 0.19f, v - 0.03f).sqrMagnitude,
                        new Vector2(u + 0.19f, v - 0.03f).sqrMagnitude);
                    if (eye < 0.004f) color = new Color(0.04f, 0.07f, 0.18f);
                    if (Mathf.Abs(u) < 0.08f && Mathf.Abs(v + 0.14f) < 0.015f) color = Color.white;
                    color.a = Mathf.Clamp01(edge * size * 0.5f);
                }
                if (Mathf.Abs(u - 0.69f) + Mathf.Abs(v - 0.67f) < 0.09f)
                    color = new Color(1f, 0.91f, 0.5f);
                pixels[y * size + x] = color;
            }
            return MakeTexture(size, size, pixels, "TB 程序宝石");
        }

        public static Texture2D CreateScreenTexture()
        {
            const int width = 512, height = 288;
            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                Color color = Color.HSVToRGB((x / 64 * 0.105f + y / 48 * 0.035f) % 1f, 0.6f,
                    Mathf.Lerp(0.32f, 0.74f, y / (float)height));
                if (x % 32 < 2 || y % 32 < 2) color = Color.Lerp(color, Color.white, 0.35f);
                if ((x - 98) * (x - 98) + (y - 202) * (y - 202) < 35 * 35)
                    color = new Color(1f, 0.75f, 0.13f);
                if (x > 65 && x < 130 && y > 54 && y < 111) color = new Color(0.92f, 0.18f, 0.65f);
                if (x > 341 && x < 423 && Mathf.Abs(y - 198) < (423 - x) * 0.6f)
                    color = new Color(0.2f, 1f, 0.65f);
                bool arrow = (x > 196 && x < 285 && Mathf.Abs(y - 137) < 9) ||
                             (x >= 285 && x < 319 && Mathf.Abs(y - 137) < 319 - x);
                if (arrow) color = Color.white;
                if (y >= height - 7) color = Color.cyan;
                if (y < 7) color = new Color(1f, 0.2f, 0.12f);
                pixels[y * width + x] = color;
            }
            DrawLetters(pixels, width, "TOP", 232, 265, 4);
            DrawLetters(pixels, width, "BOTTOM", 208, 39, 4);
            DrawLetters(pixels, width, "L", 17, 153, 4);
            DrawLetters(pixels, width, "R", 482, 153, 4);
            return MakeTexture(width, height, pixels, "TB 程序方向网格");
        }

        private static Texture2D MakeTexture(int width, int height, Color[] pixels, string name)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = name, hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            texture.SetPixels(pixels);
            texture.Apply(false, false);
            return texture;
        }

        private static void DrawLetters(Color[] pixels, int width, string text, int left, int top, int scale)
        {
            foreach (char letter in text)
            {
                string bits;
                switch (letter)
                {
                    case 'T': bits = "111010010010010"; break;
                    case 'O': bits = "111101101101111"; break;
                    case 'P': bits = "110101110100100"; break;
                    case 'B': bits = "110101110101110"; break;
                    case 'M': bits = "101111111101101"; break;
                    case 'L': bits = "100100100100111"; break;
                    default: bits = "110101110101101"; break;
                }
                for (int row = 0; row < 5; row++)
                for (int col = 0; col < 3; col++)
                {
                    if (bits[row * 3 + col] != '1') continue;
                    for (int yy = 0; yy < scale; yy++)
                    for (int xx = 0; xx < scale; xx++)
                        pixels[(top - row * scale - yy) * width + left + col * scale + xx] = Color.white;
                }
                left += 4 * scale;
            }
        }

        public static void ApplySpritePreset(Material material, int index)
        {
            if (material == null) throw new ArgumentNullException(nameof(material));
            material.SetColor("_Color", Color.white);
            material.SetColor("_FlashColor", Color.white);
            material.SetFloat("_FlashAmount", 0f);
            material.SetFloat("_Grayscale", 0f);
            material.SetColor("_OutlineColor", new Color(0.2f, 1f, 0.8f));
            material.SetFloat("_OutlineWidth", 0f);
            material.SetFloat("_DissolveAmount", 0f);
            material.SetFloat("_DissolveScale", 10f);
            material.SetFloat("_DissolveEdgeWidth", 0.06f);
            material.SetColor("_DissolveEdgeColor", new Color(1f, 0.45f, 0.05f, 1f));
            material.SetColor("_ShineColor", Color.white);
            material.SetFloat("_ShineStrength", 0f);
            material.SetFloat("_ShineWidth", 0.12f);
            material.SetFloat("_ShineSpeed", 0.4f);
            material.SetFloat("_ShineAngle", 30f);
            material.SetFloat("_WaveStrength", 0f);
            material.SetFloat("_WaveFrequency", 12f);
            material.SetFloat("_WaveSpeed", 2f);
            material.SetFloat("_HueShift", 0f);
            material.SetFloat("_HueSpeed", 0f);
            material.SetFloat("_GradientStrength", 0f);
            material.SetColor("_GradientBottom", new Color(0.15f, 0.1f, 0.6f));
            material.SetColor("_GradientTop", new Color(1f, 0.65f, 0.2f));
            material.SetFloat("_GradientAngle", 90f);
            material.SetFloat("_PixelSize", 1f);
            material.SetFloat("_HologramAmount", 0f);
            material.SetColor("_HologramColor", new Color(0.1f, 2f, 2.5f));
            material.SetFloat("_HologramLines", 32f);
            material.SetFloat("_HologramSpeed", 1f);
            material.SetFloat("_WipeAmount", 0f);
            material.SetFloat("_WipeAngle", 90f);
            material.SetFloat("_WipeSoftness", 0.03f);
            material.SetFloat("_PreviewTime", -1f);
            material.SetVector("_UVRect", new Vector4(0f, 0f, 1f, 1f));
            switch (index)
            {
                case 1: material.SetFloat("_FlashAmount", 0.85f); break;
                case 2: material.SetFloat("_Grayscale", 1f); break;
                case 3: material.SetFloat("_OutlineWidth", 3f); break;
                case 4: material.SetFloat("_DissolveAmount", 0.48f); break;
                case 5: material.SetFloat("_ShineStrength", 1.4f); break;
                case 6: material.SetFloat("_WaveStrength", 0.025f); break;
                case 7:
                    material.SetFloat("_HueShift", 0.25f);
                    material.SetFloat("_HueSpeed", 0.12f);
                    break;
                case 8: material.SetFloat("_GradientStrength", 1f); break;
                case 9: material.SetFloat("_PixelSize", 8f); break;
                case 10: material.SetFloat("_HologramAmount", 1f); break;
                case 11: material.SetFloat("_WipeAmount", 0.45f); break;
            }
        }

        public static void ApplyPostPreset(TBPostProcessVolume volume, int index)
        {
            if (volume == null) throw new ArgumentNullException(nameof(volume));
            volume.active = true;
            volume.pixelSize.value = 1;
            volume.radialBlur.value = 0f;
            volume.blurCenter.value = new Vector2(0.5f, 0.5f);
            volume.chromaticAberration.value = 0f;
            volume.grayscale.value = 0f;
            volume.tint.value = Color.white;
            volume.flashColor.value = Color.white;
            volume.flashAmount.value = 0f;
            volume.vignette.value = 0f;
            volume.vignetteColor.value = Color.black;
            volume.vignetteSoftness.value = 0.5f;
            volume.scanlines.value = 0f;
            volume.scanlineSpacing.value = 3;
            volume.grain.value = 0f;
            volume.heatHaze.value = 0f;
            volume.heatFrequency.value = 24f;
            volume.heatSpeed.value = 1f;
            volume.shockwave.value = 0f;
            volume.shockwaveCenter.value = new Vector2(0.5f, 0.5f);
            volume.shockwaveRadius.value = 0.35f;
            volume.shockwaveWidth.value = 0.08f;
            volume.glitch.value = 0f;
            volume.glitchSpeed.value = 12f;
            volume.lensDistortion.value = 0f;
            volume.duotone.value = 0f;
            volume.shadowColor.value = new Color(0.06f, 0.02f, 0.18f);
            volume.highlightColor.value = new Color(1f, 0.75f, 0.3f);
            volume.posterize.value = 0f;
            volume.posterizeLevels.value = 6;
            volume.edgeStrength.value = 0f;
            volume.edgeColor.value = Color.black;
            volume.edgeWidth.value = 1f;
            volume.letterbox.value = 0f;
            volume.iris.value = 0f;
            volume.irisCenter.value = new Vector2(0.5f, 0.5f);
            volume.irisSoftness.value = 0.03f;
            volume.transitionColor.value = Color.black;
            volume.SetAllOverridesTo(true);
            switch (index)
            {
                case 1: volume.pixelSize.value = 8; break;
                case 2: volume.radialBlur.value = 0.65f; break;
                case 3: volume.chromaticAberration.value = 7f; break;
                case 4: volume.grayscale.value = 1f; break;
                case 5: volume.vignette.value = 0.9f; break;
                case 6:
                    volume.pixelSize.value = 2;
                    volume.scanlines.value = 0.35f;
                    volume.grain.value = 0.12f;
                    volume.vignette.value = 0.45f;
                    volume.tint.value = new Color(0.8f, 1f, 0.85f);
                    break;
                case 7:
                    volume.flashColor.value = new Color(1f, 0.25f, 0.15f);
                    volume.flashAmount.value = 0.55f;
                    break;
                case 8: volume.heatHaze.value = 0.65f; break;
                case 9: volume.shockwave.value = 0.8f; break;
                case 10: volume.glitch.value = 0.65f; break;
                case 11: volume.lensDistortion.value = 0.65f; break;
                case 12: volume.duotone.value = 1f; break;
                case 13: volume.posterize.value = 1f; break;
                case 14:
                    volume.edgeStrength.value = 1f;
                    volume.edgeWidth.value = 1.5f;
                    break;
                case 15: volume.letterbox.value = 0.12f; break;
                case 16: volume.iris.value = 0.55f; break;
            }
        }

        [MenuItem("Tools/2D效果/生成示例资源")]
        public static void GenerateSamples()
        {
            Shader spriteShader = Shader.Find(SpriteShaderName);
            Shader glowShader = Shader.Find("TB/2D/Scrolling Glow");
            if (spriteShader == null || glowShader == null)
            {
                EditorUtility.DisplayDialog("无法生成", "请先等待 Sprite Effects 和 Scrolling Glow Shader 导入完成。", "确定");
                return;
            }
            try
            {
                EnsureFolder(SamplesPath + "/Textures");
                EnsureFolder(SamplesPath + "/Materials");
                EnsureFolder(SamplesPath + "/Profiles");
                int created = 0;
                if (CreateTextureAsset(SamplesPath + "/Textures/ProceduralGem.png", CreateSpriteTexture)) created++;
                string screenPath = SamplesPath + "/Textures/ProceduralScreen.png";
                if (CreateTextureAsset(screenPath, CreateScreenTexture)) created++;
                for (int i = 0; i < SpritePresetNames.Length; i++)
                {
                    int preset = i;
                    if (CreateMaterialAsset($"{SamplesPath}/Materials/Sprite_{i:00}_{SpritePresetNames[i]}.mat", spriteShader,
                        m => { ApplySpritePreset(m, preset); m.SetTexture("_MainTex", null); })) created++;
                }
                if (CreateMaterialAsset(SamplesPath + "/Materials/ScrollingGlow.mat", glowShader, m =>
                {
                    m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(screenPath));
                    m.SetColor("_Color", new Color(1.5f, 2.5f, 3f, 1f));
                    m.SetVector("_ScrollSpeed", new Vector4(0.2f, 0.08f, 0f, 0f));
                    m.SetFloat("_PulseSpeed", 2f);
                    m.SetFloat("_PulseStrength", 0.25f);
                })) created++;
                for (int i = 0; i < PostPresetNames.Length; i++)
                {
                    int preset = i;
                    if (CreateProfileAsset<TBPostProcessVolume>($"{SamplesPath}/Profiles/Post_{i:00}_{PostPresetNames[i]}.asset",
                        v => ApplyPostPreset(v, preset))) created++;
                }
                if (CreateProfileAsset<Bloom>(SamplesPath + "/Profiles/BuiltinBloom.asset", bloom =>
                {
                    bloom.threshold.value = 1f;
                    bloom.intensity.value = 0.8f;
                    bloom.scatter.value = 0.65f;
                    bloom.SetAllOverridesTo(true);
                })) created++;
                Debug.Log($"[TB Effects2D] 新增 {created} 个示例资源，已有文件均保留。位置：{SamplesPath}。后处理接入方式见效果预览窗口。");
                EditorGUIUtility.PingObject(AssetDatabase.LoadMainAssetAtPath(SamplesPath));
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("生成未完成", "已创建的资源保留；请查看 Console，修复后可再次生成缺失资源。", "确定");
            }
        }

        internal static bool AssetExists(string path) => File.Exists(AbsolutePath(path)) ||
            Directory.Exists(AbsolutePath(path)) || !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path));

        private static string AbsolutePath(string path) => Path.Combine(Application.dataPath, path.Substring("Assets/".Length));

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = path.Substring(0, path.LastIndexOf('/'));
            EnsureFolder(parent);
            if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, Path.GetFileName(path))))
                throw new IOException("无法创建目录：" + path);
        }

        private static bool CreateTextureAsset(string path, Func<Texture2D> factory)
        {
            if (AssetExists(path)) return false;
            Texture2D texture = factory();
            try
            {
                byte[] png = texture.EncodeToPNG();
                using (var stream = new FileStream(AbsolutePath(path), FileMode.CreateNew, FileAccess.Write))
                    stream.Write(png, 0, png.Length);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 128f;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.npotScale = TextureImporterNPOTScale.None;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
                return true;
            }
            finally { Object.DestroyImmediate(texture); }
        }

        private static bool CreateMaterialAsset(string path, Shader shader, Action<Material> configure)
        {
            if (AssetExists(path)) return false;
            var material = new Material(shader);
            try
            {
                configure(material);
                AssetDatabase.CreateAsset(material, path);
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
                return true;
            }
            finally { if (!EditorUtility.IsPersistent(material)) Object.DestroyImmediate(material); }
        }

        private static bool CreateProfileAsset<T>(string path, Action<T> configure) where T : VolumeComponent
        {
            if (AssetExists(path)) return false;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            T component = null;
            try
            {
                component = profile.Add<T>(true);
                configure(component);
                AssetDatabase.CreateAsset(profile, path);
                AssetDatabase.AddObjectToAsset(component, profile);
                EditorUtility.SetDirty(component);
                EditorUtility.SetDirty(profile);
                AssetDatabase.SaveAssetIfDirty(profile);
                return true;
            }
            finally
            {
                if (component != null && !EditorUtility.IsPersistent(component)) Object.DestroyImmediate(component);
                if (!EditorUtility.IsPersistent(profile)) Object.DestroyImmediate(profile);
            }
        }

        internal static bool SaveSpriteMaterial(string path, Material source) => CreateMaterialAsset(path, source.shader, m =>
        {
            m.CopyPropertiesFromMaterial(source);
            m.SetTexture("_MainTex", null);
            m.SetVector("_UVRect", new Vector4(0f, 0f, 1f, 1f));
            m.SetFloat("_PreviewTime", -1f);
        });

        internal static bool SavePostProfile(string path, TBPostProcessVolume source) => CreateProfileAsset<TBPostProcessVolume>(path, v =>
        {
            EditorUtility.CopySerialized(source, v);
            v.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            v.SetAllOverridesTo(true);
        });
    }
}
