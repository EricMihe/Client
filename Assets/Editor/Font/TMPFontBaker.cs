using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

/// <summary>
/// TMP字体一键烘焙工具（等价于Font Asset Creator的Characters from File模式 但全自动）
///
/// 作用:
///   用「静态字重TTF + 汉字字符集.txt」烘焙出一个Static字体SDF资源，
///   把字符集里全部字形一次性烤进图集（Multi Atlas自动分页），运行时零动态生成、永不缺字。
///   解决 Dynamic 字体因图集满/VF可变字体导致的 "character was not found" 警告。
///
/// 为什么用静态字重TTF而不是VF:
///   WenYuanSerifSCVF.ttf 是可变字体（含fvar表），Unity FontEngine对可变字体支持差、打包后易异常；
///   应改用同目录 WenYuanSerifSC-TTF/WenYuanSerifSC-Regular.ttf 这类静态字重。
///
/// 菜单项:
///   Tools/字体工具/一键烘焙字体SDF — 打开烘焙窗口
///
/// 典型流程:
///   1) Tools/字体工具/收集汉字字符集  → 生成 汉字字符集.txt
///   2) Tools/字体工具/一键烘焙字体SDF  → 生成 WenYuanSerifSC SDF.asset（本工具）
///   3) 烘焙完成弹窗选“是” → 自动打开TMP字体替换窗口 → 点“开始替换”把全项目引用切到新字体
/// </summary>
public class TMPFontBaker : EditorWindow
{
    // ==================== 窗口状态（带默认值 打开时自动探测） ====================

    /// <summary>烘焙源字体（务必是静态字重TTF 不要用VF可变字体）</summary>
    private Font sourceFont;

    /// <summary>字符集txt（收集汉字字符集工具的输出）</summary>
    private TextAsset charsetFile;

    /// <summary>输出字体SDF资源路径（默认从源字体目录推导 可编辑）</summary>
    private string outputPath = string.Empty;

    // 记录上次源字体 变更时联动重算输出路径
    private Font lastSourceFont;

    private int samplingPointSize = 64;   // 采样字号：越大越清晰但图集页数越多
    private int atlasPadding = 5;          // SDF边缘留白
    private int atlasResolution = 4096;    // 单页图集边长（正方形）

    private Vector2 scroll;

    // ==================== 菜单入口 ====================

    [MenuItem("Tools/字体工具/一键烘焙字体SDF")]
    public static void Open()
    {
        var win = GetWindow<TMPFontBaker>("烘焙字体SDF");
        win.minSize = new Vector2(460, 340);
        win.AutoDetect();
    }

    /// <summary>自动探测源字体与字符集文件 省去手动拖拽</summary>
    private void AutoDetect()
    {
        if (sourceFont == null)
        {
            // 优先静态字重Regular 找不到就退回任意同名TTF
            sourceFont = FindFont("WenYuanSerifSC-Regular") ?? FindFont("WenYuanSerifSC");
        }
        if (charsetFile == null)
        {
            string p = "Assets/Editor/Font/汉字字符集.txt";
            charsetFile = AssetDatabase.LoadAssetAtPath<TextAsset>(p);
        }
        lastSourceFont = sourceFont;
        DeriveOutputPath();
    }

    /// <summary>根据源字体所在目录推导输出路径（与源字体同目录 名为 xxx SDF.asset）</summary>
    private void DeriveOutputPath()
    {
        if (sourceFont == null) return;
        string srcPath = AssetDatabase.GetAssetPath(sourceFont);
        if (string.IsNullOrEmpty(srcPath)) return;
        string dir = Path.GetDirectoryName(srcPath).Replace('\\', '/');
        outputPath = dir + "/" + Path.GetFileNameWithoutExtension(srcPath) + " SDF.asset";
    }

    private static Font FindFont(string nameWithoutExt)
    {
        string[] guids = AssetDatabase.FindAssets(nameWithoutExt + " t:Font");
        foreach (var g in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(g);
            if (Path.GetFileNameWithoutExtension(path) == nameWithoutExt)
                return AssetDatabase.LoadAssetAtPath<Font>(path);
        }
        return guids.Length > 0 ? AssetDatabase.LoadAssetAtPath<Font>(AssetDatabase.GUIDToAssetPath(guids[0])) : null;
    }

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);

        EditorGUILayout.Space(6);
        EditorGUILayout.HelpBox("用「静态字重TTF + 字符集txt」一键烘焙Static字体SDF，全部字形烤进图集，运行时不缺字。\n" +
                                "⚠️ 源字体请选静态字重（如 WenYuanSerifSC-Regular.ttf），不要选 VF 可变字体。", MessageType.Info);
        EditorGUILayout.Space(4);

        sourceFont = (Font)EditorGUILayout.ObjectField("源字体（静态TTF）", sourceFont, typeof(Font), false);
        if (sourceFont != lastSourceFont)   // 源字体变了就重算输出路径
        {
            lastSourceFont = sourceFont;
            DeriveOutputPath();
        }
        WarnIfVariableFont();

        charsetFile = (TextAsset)EditorGUILayout.ObjectField("字符集 txt", charsetFile, typeof(TextAsset), false);
        outputPath = EditorGUILayout.TextField("输出路径", outputPath);

        EditorGUILayout.Space(4);
        samplingPointSize = EditorGUILayout.IntSlider("采样字号", samplingPointSize, 16, 128);
        atlasPadding = EditorGUILayout.IntSlider("边缘留白 Padding", atlasPadding, 0, 20);
        atlasResolution = EditorGUILayout.IntField("图集分辨率(正方)", atlasResolution);
        EditorGUILayout.HelpBox($"采样{samplingPointSize}/留白{atlasPadding}/图集{atlasResolution}：字号越大越清晰但图集页数与内存越多。UI常用字建议采样64、留白5。", MessageType.None);

        EditorGUILayout.Space(8);
        GUI.enabled = sourceFont != null && charsetFile != null && !Application.isPlaying;
        if (GUILayout.Button("开始烘焙", GUILayout.Height(34)))
            Bake();
        GUI.enabled = true;

        if (Application.isPlaying)
            EditorGUILayout.HelpBox("运行中禁止烘焙，请先停止播放。", MessageType.Warning);

        EditorGUILayout.EndScrollView();
    }

    /// <summary>源字体疑似可变字体时给出醒目提醒</summary>
    private void WarnIfVariableFont()
    {
        if (sourceFont == null) return;
        string path = AssetDatabase.GetAssetPath(sourceFont);
        if (!string.IsNullOrEmpty(path) && (path.Contains("VF") || Path.GetFileNameWithoutExtension(path).EndsWith("VF")))
            EditorGUILayout.HelpBox("⚠️ 当前源字体名含 VF，疑似可变字体，Unity 支持差、易缺字。建议改选静态字重 Regular/Bold 等。", MessageType.Warning);
    }

    // ==================== 烘焙主流程 ====================

    private void Bake()
    {
        if (sourceFont == null || charsetFile == null)
        {
            EditorUtility.DisplayDialog("烘焙字体", "请先指定源字体和字符集txt。", "确定");
            return;
        }

        string chars = charsetFile.text;
        if (string.IsNullOrEmpty(chars))
        {
            EditorUtility.DisplayDialog("烘焙字体", "字符集为空。", "确定");
            return;
        }

        // 输出目录存在性
        string outDir = Path.GetDirectoryName(outputPath).Replace('\\', '/');
        if (!AssetDatabase.IsValidFolder(outDir))
        {
            EditorUtility.DisplayDialog("烘焙字体", $"输出目录不存在：{outDir}", "确定");
            return;
        }

        try
        {
            EditorUtility.DisplayProgressBar("烘焙字体SDF", "正在生成字形图集…", 0.3f);

            // 1. 先按Dynamic创建（TryAddCharacters仅对Dynamic生效 且需sourceFontFile已设置）
            TMP_FontAsset fontAsset = TMP_FontAsset.CreateFontAsset(
                sourceFont, samplingPointSize, atlasPadding,
                GlyphRenderMode.SDFAA, atlasResolution, atlasResolution,
                AtlasPopulationMode.Dynamic, true);

            if (fontAsset == null)
            {
                EditorUtility.DisplayDialog("烘焙字体", $"无法从 [{sourceFont.name}] 加载字面，请确认字体导入设置勾选了 Include Font Data。", "确定");
                return;
            }

            fontAsset.name = Path.GetFileNameWithoutExtension(outputPath);

            // 2. 烘焙字符集全部字形（多页图集自动分页）
            EditorUtility.DisplayProgressBar("烘焙字体SDF", $"正在烤入 {chars.Length} 个字符…", 0.6f);
            fontAsset.TryAddCharacters(chars, out string missing);

            // 3. 字形烤入后冻结为Static（setter会自动置空sourceFontFile 不嵌入源字体进包 运行时零动态生成）
            fontAsset.atlasPopulationMode = AtlasPopulationMode.Static;

            // 4. 落盘：先建主资源 再把图集纹理与材质作为子资源挂进去
            if (File.Exists(outputPath)) AssetDatabase.DeleteAsset(outputPath);
            AssetDatabase.CreateAsset(fontAsset, outputPath);

            Texture2D[] atlasTextures = fontAsset.atlasTextures;
            for (int i = 0; i < atlasTextures.Length; ++i)
            {
                atlasTextures[i].name = fontAsset.name + " Atlas" + (i > 0 ? " " + i : string.Empty);
                AssetDatabase.AddObjectToAsset(atlasTextures[i], fontAsset);
            }

            fontAsset.material.name = fontAsset.name + " Material";
            AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);

            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(outputPath);

            EditorUtility.DisplayProgressBar("烘焙字体SDF", "完成", 1f);

            int baked = chars.Length - (string.IsNullOrEmpty(missing) ? 0 : missing.Length);
            string msg = $"烘焙完成：{outputPath}\n" +
                         $"图集页数：{atlasTextures.Length}（{atlasResolution}×{atlasResolution}）\n" +
                         $"成功烤入：约 {baked} 字，源字体缺失：{(string.IsNullOrEmpty(missing) ? 0 : missing.Length)} 字\n" +
                         "模式：Static（运行时不再动态生成，永不缺字）";
            if (!string.IsNullOrEmpty(missing))
            {
                msg += "\n\n缺失字符（源字体不含 会显示为方块）：\n" + Truncate(missing, 400);
                Debug.LogWarning("[TMPFontBaker] 源字体缺失字符：" + missing);
            }
            Debug.Log("[TMPFontBaker] " + msg);

            // 5. 无缝衔接替换工具
            bool go = EditorUtility.DisplayDialog("烘焙字体", msg + "\n\n是否立即打开【TMP字体替换】把全项目引用切到新字体？", "立即替换", "稍后手动");
            if (go) TMPFontReplacer.OpenWith(fontAsset);
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    private static string Truncate(string s, int max)
    {
        if (string.IsNullOrEmpty(s) || s.Length <= max) return s;
        return s.Substring(0, max) + "…";
    }
}
