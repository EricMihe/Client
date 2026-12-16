using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 思源宋体SDF就地扩容工具：在现有字体资产上直接增补字符集字形，资产GUID与全部既有引用（预制体/TMP Settings/配置）保持不变。
/// 与 TMPFontBaker 的区别：Baker 重建新资产（新GUID，需配合替换工具）；本工具原地扩充，适合项目主字体逐步补字。
/// 流程：开启动态多页图集 → 临时切Dynamic → TryAddCharacters烤字 → 冻结回Static → 新图集页挂为子资源 → 全量校验。
/// </summary>
public static class TMPFontExpander
{
    private const string FontPath = "Assets/Fonts/思源宋体 SDF.asset";
    private const string CharsetPath = "Assets/Editor/Font/汉字字符集.txt";
    private const string Script40001 = "Assets/Resources/Configs/剧本/剧本_40001.asset";
    private const string Script40002 = "Assets/Resources/Configs/剧本/剧本_40002.asset";

    [MenuItem("Tools/字体工具/思源宋体就地扩容并统一切换")]
    public static void ExpandAndUnify()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling &&
            !EditorApplication.isUpdating, "请在编辑器空闲且退出 Play 模式后执行。");

        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        var charset = AssetDatabase.LoadAssetAtPath<TextAsset>(CharsetPath);
        Require(font != null, $"找不到字体资产：{FontPath}");
        Require(charset != null && !string.IsNullOrEmpty(charset.text), $"找不到字符集：{CharsetPath}");

        try
        {
            bool needBake = false;
            foreach (var c in charset.text)
                if (!font.HasCharacter(c, false)) { needBake = true; break; }

            if (needBake)
            {
                EditorUtility.DisplayProgressBar("思源宋体扩容", "开启多页图集并切换动态模式…", 0.15f);

                // 静态字体的 m_SourceFontFile 常被置空，需经 EditorRef/GUID 兜底解析后手动写回，
                // 再切Dynamic（其setter仅在有EditorRef时自动回填）
                var source = ResolveSourceFont(font);
                Require(source != null, "字体资产缺少源字体引用（m_SourceFontFile/EditorRef/GUID 均解析失败），无法增补字形。");
                var restore = new SerializedObject(font);
                restore.FindProperty("m_SourceFontFile").objectReferenceValue = source;
                restore.FindProperty("m_SourceFontFile_EditorRef").objectReferenceValue = source;
                restore.ApplyModifiedPropertiesWithoutUndo();

                var so = new SerializedObject(font);
                so.FindProperty("m_IsMultiAtlasTexturesEnabled").boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();

                font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                Require(font.sourceFontFile != null, "切换Dynamic后源字体引用仍为空，无法烤字。");
                try
                {
                    EditorUtility.DisplayProgressBar("思源宋体扩容", $"烤入 {charset.text.Length} 个字符…", 0.45f);
                    font.TryAddCharacters(charset.text, out string missing);
                    if (!string.IsNullOrEmpty(missing))
                        Debug.LogWarning("[TMPFontExpander] 源字体缺字（将显示为方块）：" + Truncate(missing, 300));
                }
                finally
                {
                    font.atlasPopulationMode = AtlasPopulationMode.Static;
                }

                EditorUtility.DisplayProgressBar("思源宋体扩容", "保存图集与资产…", 0.75f);
                int newPage = 0;
                foreach (var tex in font.atlasTextures)
                {
                    if (tex == null || EditorUtility.IsPersistent(tex)) continue;
                    // TMP在编辑器下会自动把新增图集页AddObjectToAsset，仅手动挂载仍在内存中的新页。
                    tex.name = $"{font.name} Atlas {font.atlasTextures.Length - 1 + newPage++}";
                    AssetDatabase.AddObjectToAsset(tex, font);
                }
                EditorUtility.SetDirty(font);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(FontPath, ImportAssetOptions.ForceSynchronousImport);
            }
            else
            {
                Debug.Log("[TMPFontExpander] 字符集已全覆盖，跳过烤字，仅执行冻结与校验。");
            }

            // 无论本轮是否烤字，都在重载后的资产上显式冻结回Static并保存；
            // 上一轮曾出现内存已冻结但落盘仍是Dynamic的假成功，故随后直接读磁盘原文校验。
            FreezeToStaticOnDisk();

            EditorUtility.DisplayProgressBar("思源宋体扩容", "校验剧本字体覆盖…", 0.9f);
            var reloaded = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            VerifyCoverage(reloaded, Script40001);
            VerifyCoverage(reloaded, Script40002);
            SwitchScriptFont(Script40001, reloaded);
            SwitchScriptFont(Script40002, reloaded);

            int pageCount = 0;
            foreach (var tex in reloaded.atlasTextures) if (tex != null) pageCount++;
            Debug.Log($"[TMPFontExpander] 思源宋体就地扩容完成：字符 {reloaded.characterTable.Count}，图集 {pageCount} 页，" +
                      "剧本40001/40002文字轨道已全部切回思源宋体，资产GUID未变。");
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    // 在重载后的字体资产上显式写回Static（含清空动态源字体引用），保存后读磁盘原文确认模式，
    // 杜绝"内存冻结成功、落盘仍为动态"导致的打包后缺字形问题。
    private static void FreezeToStaticOnDisk()
    {
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        Require(font != null, "冻结前重载字体资产失败。");
        var so = new SerializedObject(font);
        so.FindProperty("m_AtlasPopulationMode").intValue = (int)AtlasPopulationMode.Static;
        so.FindProperty("m_SourceFontFile").objectReferenceValue = null;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(font);
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(FontPath, ImportAssetOptions.ForceSynchronousImport);

        var m = System.Text.RegularExpressions.Regex.Match(
            File.ReadAllText(FontPath, Encoding.UTF8), @"m_AtlasPopulationMode:\s*(\d+)");
        Require(m.Success && m.Groups[1].Value == ((int)AtlasPopulationMode.Static).ToString(),
            "冻结未生效：磁盘上 m_AtlasPopulationMode 仍非 Static，请排查是否有编辑器扩展在改写字体资产。");
        Debug.Log("[TMPFontExpander] 字体已冻结为 Static 并确认落盘。");
    }

    // 静态字体资产上源字体引用三级兜底解析：m_SourceFontFile → m_SourceFontFile_EditorRef → m_SourceFontFileGUID。
    private static Font ResolveSourceFont(TMP_FontAsset font)
    {
        var so = new SerializedObject(font);
        var src = so.FindProperty("m_SourceFontFile")?.objectReferenceValue as Font;
        if (src != null) return src;
        var ed = so.FindProperty("m_SourceFontFile_EditorRef")?.objectReferenceValue as Font;
        if (ed != null) return ed;
        var guid = so.FindProperty("m_SourceFontFileGUID")?.stringValue;
        if (!string.IsNullOrEmpty(guid))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (!string.IsNullOrEmpty(path)) return AssetDatabase.LoadAssetAtPath<Font>(path);
        }
        return null;
    }

    // 校验剧本全部可见字符都能被字体渲染，再统一切换轨道字体。
    private static void VerifyCoverage(TMP_FontAsset font, string scriptPath)
    {
        var so = AssetDatabase.LoadAllAssetsAtPath(scriptPath);
        Require(so != null && so.Length > 0, $"找不到剧本资产：{scriptPath}");
        var missing = new System.Collections.Generic.SortedSet<char>();
        foreach (var obj in so)
        {
            var text = ExtractVisibleText(File.ReadAllText(scriptPath, Encoding.UTF8));
            foreach (var c in text)
                if (!font.HasCharacter(c, false)) missing.Add(c);
            break;
        }
        Require(missing.Count == 0, $"扩容后仍缺字：{string.Join(" ", missing)}");
    }

    private static void SwitchScriptFont(string scriptPath, TMP_FontAsset font)
    {
        var config = AssetDatabase.LoadAssetAtPath<ScriptableObject>(scriptPath);
        Require(config != null, $"找不到剧本资产：{scriptPath}");
        var so = new SerializedObject(config);
        var nodes = so.FindProperty("config.nodes");
        Require(nodes != null, $"{scriptPath} 缺少 config.nodes 结构。");
        int switched = 0;
        for (int i = 0; i < nodes.arraySize; ++i)
        {
            var tracks = nodes.GetArrayElementAtIndex(i).FindPropertyRelative("timeline.tracks");
            if (tracks == null) continue;
            for (int j = 0; j < tracks.arraySize; ++j)
            {
                var fontProp = tracks.GetArrayElementAtIndex(j).FindPropertyRelative("font");
                if (fontProp != null && fontProp.objectReferenceValue != null)
                {
                    fontProp.objectReferenceValue = font;
                    switched++;
                }
            }
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(config);
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(scriptPath, ImportAssetOptions.ForceSynchronousImport);
        Debug.Log($"[TMPFontExpander] {Path.GetFileName(scriptPath)} 已切换 {switched} 条文字轨道到思源宋体。");
    }

    // 从剧本YAML中提取全部 \uXXXX 转义文本，去掉标签与空白后作为覆盖校验的字符来源。
    private static string ExtractVisibleText(string yaml)
    {
        var decoded = System.Text.RegularExpressions.Regex.Unescape(yaml);
        var sb = new StringBuilder(decoded.Length);
        bool inTag = false;
        foreach (var c in decoded)
        {
            if (c == '<') inTag = true;
            else if (c == '>') inTag = false;
            else if (!inTag && !char.IsWhiteSpace(c)) sb.Append(c);
        }
        return sb.ToString();
    }

    private static string Truncate(string s, int max)
        => string.IsNullOrEmpty(s) || s.Length <= max ? s : s.Substring(0, max) + "…";

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new System.InvalidOperationException("[TMPFontExpander] " + message);
    }
}
