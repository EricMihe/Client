using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public sealed class TBDevelopmentAuditWindow : EditorWindow
{
    internal sealed class AuditIssue
    {
        internal string Kind, AssetPath, ObjectPath, ComponentType, PropertyPath;
        internal Object Target;
        internal string Report => $"{Kind}\n资产/场景：{AssetPath}\n对象：{ObjectPath}\n组件/类型：{ComponentType}\n属性：{PropertyPath}";
    }

    readonly List<AuditIssue> issues = new List<AuditIssue>();
    readonly HashSet<int> visited = new HashSet<int>();
    readonly HashSet<string> paths = new HashSet<string>(StringComparer.Ordinal);
    IEnumerator<AuditIssue> scan;
    Vector2 scroll;
    int page, completed, total, missing, skipped;
    bool hasRun, stale;
    string status = "尚未检查。", currentPath = "", scope = "";
    const int PageSize = 20;
    static bool Unavailable => EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode;

    [MenuItem("TB/开发工具/资源健康检查")]
    static void Open() => GetWindow<TBDevelopmentAuditWindow>("资源健康检查");

    void OnEnable()
    {
        minSize = new Vector2(540, 440);
        EditorApplication.projectChanged += Invalidate;
        EditorApplication.hierarchyChanged += Invalidate;
        ObjectChangeEvents.changesPublished += ObjectsChanged;
        EditorSceneManager.sceneOpened += SceneOpened;
        EditorSceneManager.sceneClosed += SceneChanged;
        EditorSceneManager.sceneSaved += SceneChanged;
        EditorSceneManager.sceneDirtied += SceneChanged;
        CompilationPipeline.compilationStarted += CompilationStarted;
        AssemblyReloadEvents.beforeAssemblyReload += Interrupt;
        EditorApplication.playModeStateChanged += PlayChanged;
    }

    void OnDisable()
    {
        Interrupt();
        EditorApplication.projectChanged -= Invalidate;
        EditorApplication.hierarchyChanged -= Invalidate;
        ObjectChangeEvents.changesPublished -= ObjectsChanged;
        EditorSceneManager.sceneOpened -= SceneOpened;
        EditorSceneManager.sceneClosed -= SceneChanged;
        EditorSceneManager.sceneSaved -= SceneChanged;
        EditorSceneManager.sceneDirtied -= SceneChanged;
        CompilationPipeline.compilationStarted -= CompilationStarted;
        AssemblyReloadEvents.beforeAssemblyReload -= Interrupt;
        EditorApplication.playModeStateChanged -= PlayChanged;
    }

    void SceneOpened(Scene scene, OpenSceneMode mode) => Invalidate();
    void SceneChanged(Scene scene) => Invalidate();
    void ObjectsChanged(ref ObjectChangeEventStream changes) => Invalidate();
    void CompilationStarted(object context) => Interrupt();
    void PlayChanged(PlayModeStateChange state) { Interrupt(); Invalidate(); }
    void Interrupt() { if (scan != null) Stop("已中断，结果不完整。请重新检查。"); }
    void Invalidate()
    {
        if (!hasRun) return;
        stale = true;
        if (scan != null) Stop("内容发生变化，检查已中断，结果不完整。");
        Repaint();
    }

    void OnGUI()
    {
        EditorGUILayout.HelpBox("只读检查丢失脚本及非空标识的丢失引用，不删除、不修复。现场对象包含未激活子级；资源按整个文件检查，文件夹递归。仅扫描 Assets 资源及已加载的非预览场景（含未保存场景）；不打开选中的场景资产，不检查 Library、Packages。", MessageType.Info);
        using (new EditorGUI.DisabledScope(Unavailable || scan != null))
        {
            if (GUILayout.Button("检查已加载场景")) Begin(0);
            if (GUILayout.Button("检查选中对象/资源（可含文件夹）")) Begin(1);
            if (GUILayout.Button("检查 Assets 下预制体")) Begin(2);
        }
        if (Unavailable) EditorGUILayout.HelpBox("编译或运行期间不能检查。", MessageType.Warning);
        EditorGUILayout.LabelField(status, EditorStyles.wordWrappedLabel);
        if (hasRun) EditorGUILayout.LabelField($"范围项：{completed}/{total}；已检查对象：{visited.Count}；发现：{missing}；跳过：{skipped}");
        if (scan != null) EditorGUILayout.LabelField("正在处理：" + currentPath, EditorStyles.wordWrappedLabel);
        if (stale) EditorGUILayout.HelpBox("结果已过期，请重新检查。", MessageType.Warning);
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(scan == null))
                if (GUILayout.Button("取消")) Stop("已取消，结果不完整。请勿据此判断资源健康。");
            if (GUILayout.Button("清空")) { issues.Clear(); page = 0; }
            if (GUILayout.Button("复制报告"))
            {
                var text = new StringBuilder($"资源健康检查：{scope}\n{status}\n结果过期：{(stale ? "是" : "否")}；范围项：{completed}/{total}；发现：{missing}；跳过：{skipped}\n当前列表 {issues.Count} 项（列表可被手动清空，不代表无问题）。\n");
                foreach (var issue in issues) text.AppendLine(issue.Report).AppendLine();
                EditorGUIUtility.systemCopyBuffer = text.ToString();
            }
        }
        int pages = Math.Max(1, (issues.Count + PageSize - 1) / PageSize);
        page = Mathf.Clamp(page, 0, pages - 1);
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(page == 0))
                if (GUILayout.Button("上一页")) { page--; scroll = Vector2.zero; }
            GUILayout.Label($"第 {page + 1}/{pages} 页，列表 {issues.Count} 项");
            using (new EditorGUI.DisabledScope(page + 1 == pages))
                if (GUILayout.Button("下一页")) { page++; scroll = Vector2.zero; }
        }
        scroll = EditorGUILayout.BeginScrollView(scroll);
        for (int i = page * PageSize; i < Math.Min(issues.Count, (page + 1) * PageSize); i++)
        {
            var issue = issues[i];
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(issue.Report, EditorStyles.wordWrappedLabel);
                using (new EditorGUI.DisabledScope(!issue.Target || stale || Unavailable || scan != null))
                    if (GUILayout.Button(new GUIContent("定位", "预制体节点将打开预制体编辑模式；现场对象将选中并聚焦。"))) Locate(issue);
            }
        }
        EditorGUILayout.EndScrollView();
    }

    void Begin(int mode)
    {
        if (Unavailable || scan != null) return;
        issues.Clear(); visited.Clear(); paths.Clear();
        page = completed = total = missing = skipped = 0;
        hasRun = true; stale = false; scroll = Vector2.zero;
        scope = mode == 0 ? "已加载场景" : mode == 1 ? "选中对象/资源" : "Assets 下预制体";
        status = "检查中，结果尚不完整。"; currentPath = "准备范围";
        scan = Scan(mode, Selection.objects).GetEnumerator();
        EditorApplication.update += Tick;
    }

    void Tick()
    {
        if (Unavailable) { Interrupt(); return; }
        // 每帧最多 256 个检查点或 4 毫秒；单次 Unity 原生查询无法抢占。
        double deadline = EditorApplication.timeSinceStartup + .004;
        try
        {
            for (int step = 0; scan != null && step < 256 && EditorApplication.timeSinceStartup < deadline; step++)
            {
                if (!scan.MoveNext()) { Stop("检查结束，仅覆盖本次范围及可读取内容；请留意跳过提醒。"); break; }
                if (scan.Current == null) continue;
                issues.Add(scan.Current);
                if (scan.Current.Kind == "跳过") skipped++; else missing++;
            }
        }
        catch (Exception ex)
        {
            issues.Add(Skip(currentPath, "读取异常，检查中断：" + ex.Message)); skipped++;
            Stop("读取异常，结果不完整。请重新检查。");
        }
        Repaint();
    }

    void Stop(string message)
    {
        EditorApplication.update -= Tick;
        var previous = scan; scan = null; status = message;
        try { previous?.Dispose(); }
        catch (Exception ex) { status += " 释放检查器时发生异常：" + ex.Message; }
        Repaint();
    }

    IEnumerable<AuditIssue> Scan(int mode, Object[] selection)
    {
        if (mode == 0)
        {
            total = SceneManager.sceneCount;
            for (int i = 0; i < total; i++, completed++)
            {
                var scene = SceneManager.GetSceneAt(i);
                currentPath = ScenePath(scene);
                yield return null;
                if (!scene.isLoaded || EditorSceneManager.IsPreviewScene(scene) || (!string.IsNullOrEmpty(scene.path) && !InAssets(scene.path)))
                { yield return Skip(currentPath, "未加载、预览场景或范围外场景"); continue; }
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var issue in InspectHierarchy(root, currentPath, visited)) yield return issue;
            }
        }
        else if (mode == 2)
        {
            currentPath = "正在查找 Assets 下预制体";
            yield return null;
            var guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" });
            total = guids.Length;
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                    foreach (var issue in InspectAsset(path)) yield return issue;
                else yield return Skip(path, "不是预制体文件");
                completed++; yield return null;
            }
        }
        else
        {
            total = selection.Length;
            foreach (var selected in selection)
            {
                yield return null;
                if (!selected) yield return Skip("选择范围", "对象已经失效");
                else if (EditorUtility.IsPersistent(selected))
                {
                    foreach (var issue in InspectAsset(AssetDatabase.GetAssetPath(selected))) yield return issue;
                }
                else
                {
                    var root = selected is Component component ? component.gameObject : selected as GameObject;
                    currentPath = root ? ScenePath(root.scene) : selected.name;
                    if (!root || !root.scene.IsValid() || !root.scene.isLoaded || EditorSceneManager.IsPreviewScene(root.scene)
                        || (!string.IsNullOrEmpty(root.scene.path) && !InAssets(root.scene.path)))
                        yield return Skip(currentPath, "不是已加载的非预览场景对象");
                    else foreach (var issue in InspectHierarchy(root, currentPath, visited)) yield return issue;
                }
                completed++;
            }
        }
        if (visited.Count == 0) yield return Skip(scope, "没有可检查对象，不能据此判断资源健康");
    }

    IEnumerable<AuditIssue> InspectAsset(string path)
    {
        currentPath = path;
        yield return null;
        if (!InAssets(path)) { yield return Skip(path, "仅允许 Assets 范围"); yield break; }
        if (!paths.Add(path)) yield break;
        if (AssetDatabase.IsValidFolder(path))
        {
            foreach (var guid in AssetDatabase.FindAssets("", new[] { path }))
            {
                var child = AssetDatabase.GUIDToAssetPath(guid);
                yield return null;
                if (!AssetDatabase.IsValidFolder(child))
                    foreach (var issue in InspectAsset(child)) yield return issue;
            }
            yield break;
        }
        if (path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
        { yield return Skip(path, "场景资产不会自动打开；请手动打开后使用“检查已加载场景”"); yield break; }
        // 直接读取预制体资产，绝不实例化或使用 LoadPrefabContents。
        var objects = path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)
            ? new Object[] { AssetDatabase.LoadAssetAtPath<GameObject>(path) } : AssetDatabase.LoadAllAssetsAtPath(path);
        if (objects.Length == 0) yield return Skip(path, "没有可读取的资源对象");
        foreach (var obj in objects)
        {
            yield return null;
            if (!obj) { yield return Skip(path, "资源对象无法读取"); continue; }
            var root = obj is Component component ? component.gameObject : obj as GameObject;
            if (root)
            { foreach (var issue in InspectHierarchy(root, path, visited)) yield return issue; }
            else if (visited.Add(obj.GetInstanceID()))
                foreach (var issue in InspectObject(obj, path, obj.name)) yield return issue;
        }
    }

    static bool InAssets(string path) => path == "Assets" || (path != null && path.StartsWith("Assets/", StringComparison.Ordinal));
    static string ScenePath(Scene scene) => string.IsNullOrEmpty(scene.path) ? $"未保存场景：{scene.name}（句柄 {scene.handle}）" : scene.path;
    static AuditIssue Skip(string path, string reason) => new AuditIssue
        { Kind = "跳过", AssetPath = path, ObjectPath = reason, ComponentType = "不适用", PropertyPath = "不适用" };

    // null 是分帧检查点，不是问题；调用方必须 Dispose 枚举器（foreach 会自动释放）。
    internal static IEnumerable<AuditIssue> InspectHierarchy(GameObject root, string assetPath)
        => InspectHierarchy(root, assetPath, new HashSet<int>());

    static IEnumerable<AuditIssue> InspectHierarchy(GameObject root, string assetPath, HashSet<int> seen)
    {
        var stack = new Stack<Transform>();
        if (root) stack.Push(root.transform);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            yield return null;
            if (!node || !seen.Add(node.gameObject.GetInstanceID())) continue;
            var names = new Stack<string>();
            for (var parent = node; parent; parent = parent.parent)
            { names.Push(parent.name.Replace("/", "\\/") + $"[{parent.GetSiblingIndex()}]"); yield return null; }
            string objectPath = string.Join("/", names);
            var components = node.GetComponents<Component>(); // 保留 null 槽位，包含未激活对象。
            for (int i = 0; i < components.Length; i++)
            {
                var component = components[i];
                yield return null;
                if (!component)
                    yield return new AuditIssue { Kind = "丢失脚本", AssetPath = assetPath, ObjectPath = objectPath,
                        ComponentType = $"丢失的 MonoBehaviour（槽位 {i}）", PropertyPath = $"m_Component.Array.data[{i}]", Target = node.gameObject };
                else if (seen.Add(component.GetInstanceID()))
                    foreach (var issue in InspectObject(component, assetPath, objectPath)) yield return issue;
            }
            for (int i = node.childCount - 1; i >= 0; i--)
            { stack.Push(node.GetChild(i)); yield return null; }
        }
    }

    static IEnumerable<AuditIssue> InspectObject(Object target, string assetPath, string objectPath)
    {
        var serialized = new SerializedObject(target);
        try
        {
            var property = serialized.GetIterator();
            try
            {
                var managedIds = new HashSet<long>();
                bool enterChildren = true;
                while (property.Next(enterChildren)) // 包含隐藏属性，不仅检查可见 Inspector 字段。
                {
                    enterChildren = property.propertyType != SerializedPropertyType.ManagedReference || managedIds.Add(property.managedReferenceId);
                    if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == null
                        && property.objectReferenceInstanceIDValue != 0)
                        yield return new AuditIssue { Kind = "丢失引用", AssetPath = assetPath, ObjectPath = objectPath,
                            ComponentType = target.GetType().FullName, PropertyPath = property.propertyPath, Target = target };
                    else yield return null;
                }
            }
            finally { property.Dispose(); }
        }
        finally { serialized.Dispose(); } // 取消、异常或窗口关闭时，嵌套 foreach 将释放到这里。
    }

    static void Locate(AuditIssue issue)
    {
        var target = issue.Target;
        var node = target is Component component ? component.gameObject : target as GameObject;
        if (node && EditorUtility.IsPersistent(node) && issue.AssetPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
        {
            var indices = new Stack<int>();
            for (var t = node.transform; t.parent; t = t.parent) indices.Push(t.GetSiblingIndex());
            var stage = PrefabStageUtility.OpenPrefab(issue.AssetPath); // 仅用户主动定位时打开。
            if (stage == null) return;
            var cursor = stage.prefabContentsRoot.transform;
            foreach (int index in indices)
            {
                if (index >= cursor.childCount) return;
                cursor = cursor.GetChild(index);
            }
            target = cursor.gameObject;
        }
        Selection.activeObject = target;
        EditorGUIUtility.PingObject(target);
        if (target && !EditorUtility.IsPersistent(target)) SceneView.lastActiveSceneView?.FrameSelected();
    }
}
