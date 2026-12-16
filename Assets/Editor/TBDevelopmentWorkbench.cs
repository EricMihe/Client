using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public class TBDevelopmentWorkbench : EditorWindow
{
    private const int PageSize = 12;
    private readonly List<string> scenePaths = new List<string>();
    private readonly HashSet<string> favorites = new HashSet<string>();
    private readonly Dictionary<string, int> buildIndices = new Dictionary<string, int>();
    private List<string> visiblePaths = new List<string>();
    private Vector2 scroll;
    private string search = "";
    private bool favoritesOnly;
    private bool buildOnly = true;
    private int page;

    private static string FavoritesKey => TBDevelopmentPlay.PreferencePrefix + "Favorites";

    [MenuItem("TB/开发工具/开发工作台", priority = 100)]
    public static void Open()
    {
        GetWindow<TBDevelopmentWorkbench>("开发工作台").minSize = new Vector2(580, 520);
    }

    private void OnEnable()
    {
        favorites.Clear();
        foreach (string guid in EditorPrefs.GetString(FavoritesKey, "").Split(';'))
            if (!string.IsNullOrEmpty(guid)) favorites.Add(guid);
        RefreshScenes();
        EditorApplication.projectChanged += RefreshScenes;
        EditorBuildSettings.sceneListChanged += RefreshScenes;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    private void OnDisable()
    {
        EditorApplication.projectChanged -= RefreshScenes;
        EditorBuildSettings.sceneListChanged -= RefreshScenes;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
    }

    private void OnPlayModeChanged(PlayModeStateChange state) => Repaint();

    private void RefreshScenes()
    {
        scenePaths.Clear();
        scenePaths.AddRange(AssetDatabase.FindAssets("t:Scene", new[] { "Assets" })
            .Select(AssetDatabase.GUIDToAssetPath).OrderBy(path => path, StringComparer.Ordinal));
        buildIndices.Clear();
        int index = 0;
        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
        {
            buildIndices[scene.path] = scene.enabled ? index++ : -1;
        }
        FilterScenes();
        Repaint();
    }

    private void FilterScenes()
    {
        visiblePaths = scenePaths.Where(path =>
            (!buildOnly || buildIndices.ContainsKey(path)) &&
            (!favoritesOnly || favorites.Contains(AssetDatabase.AssetPathToGUID(path))) &&
            path.IndexOf(search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        page = 0;
    }

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("开发工作台", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("先从入口验证完整流程，再回到业务场景迭代。收藏与入口选择仅保存在本机；不修改构建设置。", MessageType.Info);
        DrawPlayControls();
        EditorGUILayout.Space(8);
        DrawShortcuts();
        EditorGUILayout.Space(8);
        DrawSceneList();
        EditorGUILayout.EndScrollView();
    }

    private void DrawPlayControls()
    {
        EditorGUILayout.LabelField("运行入口", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling))
        {
            EditorGUI.BeginChangeCheck();
            SceneAsset entry = (SceneAsset)EditorGUILayout.ObjectField("入口场景", TBDevelopmentPlay.EntryScene, typeof(SceneAsset), false);
            if (EditorGUI.EndChangeCheck()) TBDevelopmentPlay.EntryScene = entry;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(entry == null || PrefabStageUtility.GetCurrentPrefabStage() != null))
                {
                    if (GUILayout.Button("从入口运行  Ctrl+Alt+P", GUILayout.Height(28)))
                        TBDevelopmentPlay.Run();
                }
                if (GUILayout.Button("定位入口", GUILayout.Width(90))) EditorGUIUtility.PingObject(entry);
                if (GUILayout.Button("重置为 Init", GUILayout.Width(100))) TBDevelopmentPlay.ResetEntry();
            }
        }
        EditorGUILayout.LabelField("退出运行后由 Unity 恢复原编辑场景；临时运行入口也会还原。", EditorStyles.wordWrappedMiniLabel);
        if (PrefabStageUtility.GetCurrentPrefabStage() != null)
            EditorGUILayout.HelpBox("请先保存并退出预制体编辑模式，再切换场景或从入口运行。", MessageType.Info);
    }

    private static void DrawShortcuts()
    {
        EditorGUILayout.LabelField("常用入口", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("配置管理")) EditorApplication.ExecuteMenuItem("TB/配置管理");
            if (GUILayout.Button("资源健康检查")) EditorApplication.ExecuteMenuItem("TB/开发工具/资源健康检查");
            if (GUILayout.Button("资源引用查询")) EditorApplication.ExecuteMenuItem("TB/开发工具/资源引用查询");
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("定位场景目录")) EditorGUIUtility.PingObject(AssetDatabase.LoadMainAssetAtPath("Assets/Scenes"));
            if (GUILayout.Button("打开存档目录")) RevealExistingFolder(Application.persistentDataPath);
            if (GUILayout.Button("打开项目目录")) EditorUtility.RevealInFinder(Application.dataPath);
        }
    }

    private static void RevealExistingFolder(string path)
    {
        if (Directory.Exists(path)) EditorUtility.RevealInFinder(path);
        else EditorUtility.DisplayDialog("目录尚未创建", "游戏尚未生成该目录：\n" + path, "确定");
    }

    private void DrawSceneList()
    {
        EditorGUILayout.LabelField("场景导航", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        search = EditorGUILayout.TextField("搜索名称或路径", search);
        using (new EditorGUILayout.HorizontalScope())
        {
            buildOnly = GUILayout.Toggle(buildOnly, "仅构建设置中的场景");
            favoritesOnly = GUILayout.Toggle(favoritesOnly, "仅收藏");
            if (GUILayout.Button("刷新", GUILayout.Width(60))) RefreshScenes();
        }
        if (EditorGUI.EndChangeCheck()) FilterScenes();
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField($"共 {visiblePaths.Count} 个场景 · 第 {page + 1}/{Math.Max(1, (visiblePaths.Count + PageSize - 1) / PageSize)} 页");
            using (new EditorGUI.DisabledScope(page == 0))
                if (GUILayout.Button("上一页", GUILayout.Width(65))) page--;
            using (new EditorGUI.DisabledScope((page + 1) * PageSize >= visiblePaths.Count))
                if (GUILayout.Button("下一页", GUILayout.Width(65))) page++;
        }
        if (visiblePaths.Count == 0)
            EditorGUILayout.HelpBox("没有匹配场景。可清空搜索或关闭上方筛选。", MessageType.Info);
        int end = Math.Min(visiblePaths.Count, (page + 1) * PageSize);
        for (int i = page * PageSize; i < end; i++) DrawScene(visiblePaths[i]);
    }

    private void DrawScene(string path)
    {
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                string guid = AssetDatabase.AssetPathToGUID(path);
                bool favorite = favorites.Contains(guid);
                if (GUILayout.Button(favorite ? "已收藏" : "收藏", GUILayout.Width(58)))
                {
                    if (favorite) favorites.Remove(guid); else favorites.Add(guid);
                    EditorPrefs.SetString(FavoritesKey, string.Join(";", favorites.OrderBy(value => value)));
                    FilterScenes();
                    GUIUtility.ExitGUI();
                }
                Scene loaded = SceneManager.GetSceneByPath(path);
                string badge = loaded.IsValid() && loaded.isLoaded ? "已加载" :
                    buildIndices.TryGetValue(path, out int index) ? (index < 0 ? "构建已禁用" : "构建 " + index) : "未加入构建";
                EditorGUILayout.LabelField(new GUIContent(Path.GetFileNameWithoutExtension(path), path), EditorStyles.boldLabel);
                GUILayout.Label(badge, EditorStyles.miniLabel, GUILayout.Width(80));
                if (GUILayout.Button("定位", GUILayout.Width(46))) EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<SceneAsset>(path));
            }
            EditorGUILayout.LabelField(path, EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUI.DisabledScope(!TBDevelopmentPlay.CanChangeScenes))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("打开场景"))
                {
                    OpenScene(path, OpenSceneMode.Single);
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button("叠加打开 / 激活"))
                {
                    OpenScene(path, OpenSceneMode.Additive);
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button("设为运行入口")) TBDevelopmentPlay.EntryScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            }
        }
    }

    internal static bool OpenScene(string path, OpenSceneMode mode)
    {
        if (!TBDevelopmentPlay.CanChangeScenes || AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null) return false;
        if (mode == OpenSceneMode.Single && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
        Scene loaded = SceneManager.GetSceneByPath(path);
        if (mode == OpenSceneMode.Additive && loaded.IsValid() && loaded.isLoaded)
            return SceneManager.SetActiveScene(loaded);
        Scene opened = EditorSceneManager.OpenScene(path, mode);
        if (mode == OpenSceneMode.Additive) SceneManager.SetActiveScene(opened);
        return true;
    }
}

[InitializeOnLoad]
internal static class TBDevelopmentPlay
{
    internal static string PreferencePrefix => "TB.Development." + Hash128.Compute(Application.dataPath) + ".";
    private static string EntryKey => PreferencePrefix + "Entry";
    private static string PendingKey => PreferencePrefix + "PendingPlay";
    private static string PreviousKey => PreferencePrefix + "PreviousPlayScene";
    private static string TargetKey => PreferencePrefix + "TargetPlayScene";

    internal static bool CanChangeScenes => !EditorApplication.isPlayingOrWillChangePlaymode &&
        !EditorApplication.isCompiling && !EditorApplication.isUpdating && PrefabStageUtility.GetCurrentPrefabStage() == null;

    internal static SceneAsset EntryScene
    {
        get
        {
            string guid = EditorPrefs.GetString(EntryKey, AssetDatabase.AssetPathToGUID("Assets/Scenes/Init.unity"));
            return AssetDatabase.LoadAssetAtPath<SceneAsset>(AssetDatabase.GUIDToAssetPath(guid));
        }
        set => EditorPrefs.SetString(EntryKey, value == null ? "" : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(value)));
    }

    static TBDevelopmentPlay()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        EditorApplication.delayCall += RestoreIfIdle;
        EditorApplication.quitting += RestoreOverride;
    }

    internal static void ResetEntry() => EditorPrefs.DeleteKey(EntryKey);

    [MenuItem("TB/开发工具/从入口运行 %&p", priority = 101)]
    internal static void Run()
    {
        if (!CanChangeScenes) return;
        SceneAsset entry = EntryScene;
        if (entry == null)
        {
            EditorUtility.DisplayDialog("入口场景无效", "请在开发工作台指定入口场景。", "确定");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        PrepareOverride(entry);
        try { EditorApplication.EnterPlaymode(); }
        catch { RestoreOverride(); throw; }
        EditorApplication.delayCall += RestoreIfIdle;
    }

    [MenuItem("TB/开发工具/从入口运行 %&p", true)]
    private static bool ValidateRun() => CanChangeScenes;

    internal static void PrepareOverride(SceneAsset scene)
    {
        RestoreOverride();
        SessionState.SetString(PreviousKey, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene)));
        SessionState.SetString(TargetKey, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(scene)));
        SessionState.SetBool(PendingKey, true);
        EditorSceneManager.playModeStartScene = scene;
    }

    internal static void RestoreOverride()
    {
        if (!SessionState.GetBool(PendingKey, false)) return;
        string current = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
        // 不覆盖运行期间由其它工具主动设置的新入口。
        if (current == SessionState.GetString(TargetKey, ""))
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(AssetDatabase.GUIDToAssetPath(SessionState.GetString(PreviousKey, "")));
        SessionState.EraseBool(PendingKey);
        SessionState.EraseString(PreviousKey);
        SessionState.EraseString(TargetKey);
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode) RestoreOverride();
    }

    private static void RestoreIfIdle()
    {
        if (!EditorApplication.isPlayingOrWillChangePlaymode) RestoreOverride();
    }
}
