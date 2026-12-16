using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// TMP字体一键替换工具
///
/// 覆盖项目中TMP字体的三个来源：
///   1. 所有 .prefab 上的 TMP_Text 组件（含嵌套子物体 通过 LoadPrefabContents 直接改资源本体）
///   2. 所有 .unity 场景里的 TMP_Text 组件（含场景中的预制体实例 替换后成为实例覆盖）
///   3. TMP Settings 的默认字体（覆盖 DialoguePanel/CharacterPanel 等代码动态创建的UI）
///
/// 材质预设处理：
///   若组件原来用的不是旧字体默认材质而是某个材质预设（如 "xxx - Outline"），
///   会在新字体资源的子资产材质里按"-"后缀同名匹配；匹配不到则回退为新字体默认材质并告警。
///
/// 菜单项:
///   Tools/字体工具/一键替换TMP字体 — 打开替换窗口
/// </summary>
public class TMPFontReplacer : EditorWindow
{
    // ==================== 窗口状态 ====================

    /// <summary>替换目标：新字体资源</summary>
    private TMP_FontAsset newFont;

    /// <summary>只替换该旧字体（留空 = 替换所有非新字体的TMP组件）</summary>
    private TMP_FontAsset oldFontFilter;

    private bool includePrefabs = true;
    private bool includeScenes = true;
    private bool includeTMPSettings = true;

    // ==================== 菜单入口 ====================

    [MenuItem("Tools/字体工具/一键替换TMP字体")]
    public static void Open()
    {
        var win = GetWindow<TMPFontReplacer>("TMP字体替换");
        win.minSize = new Vector2(420, 260);
    }

    /// <summary>
    /// 带指定新字体打开窗口（供TMPFontBaker烘焙完成后无缝衔接）
    /// </summary>
    public static void OpenWith(TMP_FontAsset font)
    {
        var win = GetWindow<TMPFontReplacer>("TMP字体替换");
        win.minSize = new Vector2(420, 260);
        win.newFont = font;
        win.Repaint();
    }

    private void OnGUI()
    {
        EditorGUILayout.Space(6);
        EditorGUILayout.HelpBox("把项目中所有TMP文字组件的字体统一替换为新字体。\n" +
                                "覆盖范围：全部prefab资源本体 + 全部场景 + TMP默认字体设置。\n" +
                                "执行前请先保存当前场景。", MessageType.Info);
        EditorGUILayout.Space(4);

        newFont = (TMP_FontAsset)EditorGUILayout.ObjectField("新字体（替换为）", newFont, typeof(TMP_FontAsset), false);
        oldFontFilter = (TMP_FontAsset)EditorGUILayout.ObjectField("旧字体过滤（可选）", oldFontFilter, typeof(TMP_FontAsset), false);
        if (oldFontFilter != null)
            EditorGUILayout.HelpBox("只替换当前使用该旧字体的组件；留空则替换所有字体不一致的组件。", MessageType.None);

        EditorGUILayout.Space(4);
        includePrefabs = EditorGUILayout.Toggle("替换所有 Prefab", includePrefabs);
        includeScenes = EditorGUILayout.Toggle("替换所有场景", includeScenes);
        includeTMPSettings = EditorGUILayout.Toggle("替换 TMP 默认字体", includeTMPSettings);

        EditorGUILayout.Space(8);
        GUI.enabled = newFont != null && !Application.isPlaying;
        if (GUILayout.Button("开始替换", GUILayout.Height(32)))
            Execute();
        GUI.enabled = true;
        if (Application.isPlaying)
            EditorGUILayout.HelpBox("运行中禁止执行，请先停止播放。", MessageType.Warning);
    }

    // ==================== 替换主流程 ====================

    private void Execute()
    {
        if (newFont == null)
        {
            EditorUtility.DisplayDialog("TMP字体替换", "请先指定新字体资源。", "确定");
            return;
        }

        // 场景替换会逐个打开场景 当前未保存的修改会丢失 先提示保存
        if (includeScenes && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        int prefabCount = 0, sceneCount = 0;
        var warnings = new List<string>();

        try
        {
            AssetDatabase.StartAssetEditing();
            if (includePrefabs) prefabCount = ReplaceAllPrefabs(warnings);
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }

        if (includeScenes) sceneCount = ReplaceAllScenes(warnings);
        if (includeTMPSettings) ReplaceTMPDefaultFont();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        string summary = $"替换完成：Prefab中 {prefabCount} 个TMP组件，场景中 {sceneCount} 个TMP组件，" +
                         $"TMP默认字体 {(includeTMPSettings ? "已更新" : "未改动")}。";
        if (warnings.Count > 0)
            summary += $"\n\n材质预设匹配告警 {warnings.Count} 条：\n" + string.Join("\n", warnings.ToArray());

        Debug.Log("[TMPFontReplacer] " + summary);
        EditorUtility.DisplayDialog("TMP字体替换", summary, "确定");
    }

    /// <summary>
    /// 遍历Assets下所有prefab 逐个以资源本体方式替换并保存
    /// </summary>
    private int ReplaceAllPrefabs(List<string> warnings)
    {
        int total = 0;
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" });
        for (int i = 0; i < guids.Length; ++i)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            EditorUtility.DisplayProgressBar("替换Prefab字体", path, (float)i / guids.Length);

            // LoadPrefabContents 拿到独立副本 改完存回 不影响当前打开的场景
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                int count = ReplaceInHierarchy(root.GetComponentsInChildren<TMP_Text>(true), warnings, path);
                if (count > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    total += count;
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
        EditorUtility.ClearProgressBar();
        return total;
    }

    /// <summary>
    /// 遍历Assets下所有场景 逐个打开-替换-保存 结束后恢复原场景
    /// </summary>
    private int ReplaceAllScenes(List<string> warnings)
    {
        // 记录当前打开的场景 替换结束后恢复
        var originalScenes = new List<string>();
        for (int i = 0; i < SceneManager.sceneCount; ++i)
            originalScenes.Add(SceneManager.GetSceneAt(i).path);

        int total = 0;
        string[] guids = AssetDatabase.FindAssets("t:Scene", new[] { "Assets" });
        for (int i = 0; i < guids.Length; ++i)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            EditorUtility.DisplayProgressBar("替换场景字体", path, (float)i / guids.Length);

            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            int count = 0;
            foreach (GameObject root in scene.GetRootGameObjects())
                count += ReplaceInHierarchy(root.GetComponentsInChildren<TMP_Text>(true), warnings, path);

            if (count > 0)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                total += count;
            }
        }
        EditorUtility.ClearProgressBar();

        // 恢复用户原来打开的场景
        if (originalScenes.Count > 0 && File.Exists(originalScenes[0]))
            EditorSceneManager.OpenScene(originalScenes[0], OpenSceneMode.Single);

        return total;
    }

    /// <summary>
    /// 替换一组TMP组件的字体 返回实际替换数量
    /// </summary>
    private int ReplaceInHierarchy(TMP_Text[] texts, List<string> warnings, string assetPath)
    {
        int count = 0;
        foreach (var tmp in texts)
        {
            if (tmp == null) continue;

            TMP_FontAsset current = tmp.font;
            if (current == newFont) continue;                              // 已是新字体
            if (oldFontFilter != null && current != oldFontFilter) continue; // 不在过滤范围

            // 记录旧材质是否为预设（非旧字体默认材质 说明用了描边/阴影等预设）
            Material oldMat = tmp.fontSharedMaterial;
            string presetSuffix = GetPresetSuffix(oldMat, current);

            tmp.font = newFont; // 会同时把材质切回新字体默认材质

            // 旧材质是预设时 尝试在新字体里按同名后缀匹配对应预设
            if (presetSuffix != null)
            {
                Material matched = FindPresetBySuffix(newFont, presetSuffix);
                if (matched != null) tmp.fontSharedMaterial = matched;
                else warnings.Add($"{assetPath} → {GetPath(tmp.transform)}：旧材质预设 [{oldMat.name}] 在新字体中无同名预设，已回退默认材质");
            }

            EditorUtility.SetDirty(tmp);
            ++count;
        }
        return count;
    }

    /// <summary>
    /// 取材质相对字体默认材质的预设后缀（如 "思源宋体 SDF - Outline" → "Outline"）
    /// 不是预设返回null
    /// </summary>
    private static string GetPresetSuffix(Material mat, TMP_FontAsset font)
    {
        if (mat == null || font == null || mat == font.material) return null;
        int idx = mat.name.LastIndexOf(" - ");
        return idx >= 0 ? mat.name.Substring(idx + 3) : mat.name;
    }

    /// <summary>
    /// 在新字体的材质预设（字体资源的子资产）里按后缀名匹配
    /// </summary>
    private static Material FindPresetBySuffix(TMP_FontAsset font, string suffix)
    {
        string fontPath = AssetDatabase.GetAssetPath(font);
        if (string.IsNullOrEmpty(fontPath)) return null;

        foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(fontPath))
        {
            Material mat = sub as Material;
            if (mat == null) continue;
            if (mat.name.EndsWith(suffix) || mat.name.EndsWith(" - " + suffix))
                return mat;
        }
        return null;
    }

    /// <summary>
    /// 更新TMP Settings的默认字体（影响所有代码动态创建的TMP文本）
    /// </summary>
    private void ReplaceTMPDefaultFont()
    {
        string[] guids = AssetDatabase.FindAssets("t:TMP_Settings");
        if (guids.Length == 0)
        {
            Debug.LogWarning("[TMPFontReplacer] 未找到TMP Settings资源，默认字体未修改。");
            return;
        }

        string path = AssetDatabase.GUIDToAssetPath(guids[0]);
        var settings = AssetDatabase.LoadAssetAtPath<TMP_Settings>(path);
        var so = new SerializedObject(settings);
        SerializedProperty prop = so.FindProperty("m_defaultFontAsset");
        if (prop != null)
        {
            prop.objectReferenceValue = newFont;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
            Debug.Log($"[TMPFontReplacer] TMP默认字体已替换：{path} → {newFont.name}");
        }
    }

    /// <summary>
    /// 获取组件在层级里的路径（用于告警定位）
    /// </summary>
    private static string GetPath(Transform t)
    {
        string path = t.name;
        while (t.parent != null)
        {
            t = t.parent;
            path = t.name + "/" + path;
        }
        return path;
    }
}
