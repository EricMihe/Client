using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class TBAssetReferenceWindow : EditorWindow
{
    private const int PageSize = 30;
    [SerializeField] private Object _target;
    private string _path = "", _status = "请选择资源，再点击查询按钮。";
    private readonly List<string> _results = new List<string>();
    private string[] _candidates;
    private int _index, _checked, _page;
    private bool _running, _queried, _complete;
    private Vector2 _scroll;
    private static bool Busy => EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode;

    [MenuItem("TB/开发工具/资源引用查询")]
    private static void OpenWindow() => GetWindow<TBAssetReferenceWindow>("资源引用查询");

    [MenuItem("Assets/TB开发工具/查找资源引用")]
    private static void OpenSelected()
    {
        var window = GetWindow<TBAssetReferenceWindow>("资源引用查询");
        var target = PersistentPath(Selection.activeObject) != "" ? Selection.activeObject :
            Selection.objects.FirstOrDefault(o => PersistentPath(o) != "");
        window.SetTarget(target);
        window.Show();
    }

    [MenuItem("Assets/TB开发工具/查找资源引用", true)]
    private static bool ValidateFind() => Selection.objects.Any(o => PersistentPath(o) != "");

    private void OnEnable()
    {
        minSize = new Vector2(640, 400);
        SetTarget(_target);
        EditorApplication.projectChanged += ResourcesChanged;
        TBAssetReferencePostprocessor.AssetsChanged += ResourcesChanged;
        EditorApplication.playModeStateChanged += PlayModeChanged;
        CompilationPipeline.compilationStarted += CompilationStarted;
        AssemblyReloadEvents.beforeAssemblyReload += OnDisable;
    }

    private void OnDisable()
    {
        if (_running) StopScan("窗口关闭或脚本重载：查询中断，仅有部分结果。");
        EditorApplication.update -= ScanUpdate;
        EditorApplication.projectChanged -= ResourcesChanged;
        TBAssetReferencePostprocessor.AssetsChanged -= ResourcesChanged;
        EditorApplication.playModeStateChanged -= PlayModeChanged;
        CompilationPipeline.compilationStarted -= CompilationStarted;
        AssemblyReloadEvents.beforeAssemblyReload -= OnDisable;
    }

    private void PlayModeChanged(PlayModeStateChange state) => CancelForEditorState();
    private void CompilationStarted(object context) => CancelForEditorState();
    private void CancelForEditorState()
    {
        if (_running) StopScan("运行或编译状态发生变化：已取消，仅有部分结果。");
        Repaint();
    }

    private void SetTarget(Object target)
    {
        StopScan("请选择查询方式。");
        _path = PersistentPath(target);
        _target = _path == "" ? null : target;
        _results.Clear();
        _queried = false;
        _index = _checked = _page = 0;
        _scroll = Vector2.zero;
        if (_path == "") _status = "请选择资源，再点击查询按钮。";
        if (target != null && _target == null) _status = "只能选择持久化资源文件，不能选择文件夹或场景对象。";
    }

    private void ResourcesChanged()
    {
        if (PersistentPath(_target) != _path)
        {
            SetTarget(_target);
            _status = "目标已移动或失效：旧结果已清除，请重新查询。";
        }
        else if (_queried)
            StopScan("资源已更改：结果已过期且可能不完整，请重新查询。");
        Repaint();
    }

    private void OnGUI()
    {
        EditorGUILayout.HelpBox("仅查询资产数据库记录的直接引用；反查范围为 Assets，依赖结果可以来自 Packages。\n这不是未使用资源判定，无法覆盖 Resources.Load 字符串、AB（资源包）或运行时代码动态引用。", MessageType.Info);
        EditorGUI.BeginChangeCheck();
        var next = EditorGUILayout.ObjectField("目标资源", _target, typeof(Object), false);
        if (EditorGUI.EndChangeCheck()) SetTarget(next);
        EditorGUILayout.SelectableLabel(_path, GUILayout.Height(EditorGUIUtility.singleLineHeight));
        if (_target != null && AssetDatabase.IsSubAsset(_target))
            EditorGUILayout.HelpBox("当前选择为子资源：查询按整个资产文件进行，不能区分文件内的子资源引用。", MessageType.Info);
        if (Busy) EditorGUILayout.HelpBox("运行、准备运行或编译期间不可查询。", MessageType.Warning);
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(Busy || _running || _path == ""))
            {
                if (GUILayout.Button("查看直接依赖")) StartQuery(false);
                if (GUILayout.Button("查找谁引用它")) StartQuery(true);
            }
            using (new EditorGUI.DisabledScope(!_running))
                if (GUILayout.Button("取消")) StopScan("已取消：仅保留部分结果，不能视为完整查询。");
        }
        EditorGUILayout.HelpBox(_status, _queried && !_complete ? MessageType.Warning : MessageType.Info);
        if (_running)
        {
            int total = _candidates == null ? 0 : _candidates.Length;
            var rect = GUILayoutUtility.GetRect(1, 20, GUILayout.ExpandWidth(true));
            EditorGUI.ProgressBar(rect, total == 0 ? 0 : (float)_index / total,
                total == 0 ? "准备 Assets 范围列表…" : $"范围条目 {_index}/{total}（含文件夹过滤），已检查 {_checked} 个文件");
            EditorGUILayout.LabelField("每帧约 8 毫秒；单次资产数据库调用无法中断。", EditorStyles.miniLabel);
        }
        DrawResults();
    }

    private void StartQuery(bool reverse)
    {
        if (Busy || _running) return;
        if (PersistentPath(_target) != _path) SetTarget(_target);
        if (_path == "") return;
        SetTarget(_target);
        _queried = true;
        if (reverse)
        {
            _running = true;
            _status = "反查进行中：当前仅为部分结果。";
            EditorApplication.update += ScanUpdate;
            return;
        }
        try
        {
            _results.AddRange(AssetDatabase.GetDependencies(_path, false)
                .Where(p => !string.Equals(p, _path, StringComparison.Ordinal)).Distinct(StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal));
            _complete = true;
            _status = "直接依赖查询完成（仅资产数据库记录的直接依赖）。";
        }
        catch (Exception ex) { StopScan("查询失败：结果不完整。" + ex.Message); }
    }

    private void ScanUpdate()
    {
        if (!_running) return;
        if (Busy) { CancelForEditorState(); return; }
        if (PersistentPath(_target) != _path) { ResourcesChanged(); return; }
        var budget = Stopwatch.StartNew();
        try
        {
            if (_candidates == null) _candidates = AssetDatabase.FindAssets("", new[] { "Assets" });
            while (_running && _index < _candidates.Length && budget.Elapsed.TotalMilliseconds < 8)
            {
                string candidate = AssetDatabase.GUIDToAssetPath(_candidates[_index++]);
                if (!candidate.StartsWith("Assets/", StringComparison.Ordinal) ||
                    AssetDatabase.IsValidFolder(candidate) || string.Equals(candidate, _path, StringComparison.Ordinal)) continue;
                var dependencies = AssetDatabase.GetDependencies(candidate, false);
                _checked++;
                if (Array.IndexOf(dependencies, _path) >= 0) _results.Add(candidate);
            }
            if (_running && _index >= _candidates.Length)
            {
                StopScan($"反查完成：已检查 Assets 下 {_checked} 个文件（排除目标自身），仅限静态直接引用。");
                _complete = true;
            }
        }
        catch (Exception ex) { StopScan("反查失败：仅有部分结果。" + ex.Message); }
        Repaint();
    }

    private void StopScan(string status)
    {
        EditorApplication.update -= ScanUpdate;
        _running = _complete = false;
        _candidates = null;
        _status = status;
        Repaint();
    }

    private void DrawResults()
    {
        int pages = Math.Max(1, (_results.Count + PageSize - 1) / PageSize);
        _page = Mathf.Clamp(_page, 0, pages - 1);
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField($"结果 {_results.Count} 条 · 第 {_page + 1}/{pages} 页");
            using (new EditorGUI.DisabledScope(_results.Count == 0))
                if (GUILayout.Button("复制结果", GUILayout.Width(80)))
                    GUIUtility.systemCopyBuffer = $"目标：{_path}\n状态：{_status}\n仅静态直接引用，不能作为未使用判定。\n" + string.Join("\n", _results);
            using (new EditorGUI.DisabledScope(_page == 0))
                if (GUILayout.Button("上一页", GUILayout.Width(60))) { _page--; _scroll = Vector2.zero; }
            using (new EditorGUI.DisabledScope(_page >= pages - 1))
                if (GUILayout.Button("下一页", GUILayout.Width(60))) { _page++; _scroll = Vector2.zero; }
        }
        using (var scroll = new EditorGUILayout.ScrollViewScope(_scroll))
        {
            _scroll = scroll.scrollPosition;
            int end = Math.Min(_results.Count, (_page + 1) * PageSize);
            for (int i = _page * PageSize; i < end; i++)
            {
                string path = _results[i];
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.SelectableLabel(path, GUILayout.Height(EditorGUIUtility.singleLineHeight));
                    if (GUILayout.Button("选择定位", GUILayout.Width(65))) AccessResult(path, false);
                    if (GUILayout.Button("打开资产", GUILayout.Width(65))) AccessResult(path, true);
                }
            }
        }
    }

    private void AccessResult(string path, bool open)
    {
        var asset = AssetDatabase.LoadMainAssetAtPath(path);
        if (asset == null) { StopScan("结果资源无法加载：列表可能已过期，请重新查询。"); return; }
        if (open) AssetDatabase.OpenAsset(asset);
        else { Selection.activeObject = asset; EditorGUIUtility.PingObject(asset); }
    }

    private static string PersistentPath(Object asset, bool allowFolder = false)
    {
        if (asset == null || !EditorUtility.IsPersistent(asset)) return "";
        string path = AssetDatabase.GetAssetPath(asset);
        return string.IsNullOrEmpty(path) || (!allowFolder && AssetDatabase.IsValidFolder(path)) ? "" : path;
    }

    private static IEnumerable<string> SelectedPaths() => Selection.objects
        .Select(o => PersistentPath(o, true)).Where(p => p != "").Distinct(StringComparer.Ordinal);

    [MenuItem("Assets/TB开发工具/复制资产路径")]
    private static void CopyPaths() => GUIUtility.systemCopyBuffer = string.Join("\n", SelectedPaths());
    [MenuItem("Assets/TB开发工具/复制资产路径", true)]
    private static bool ValidatePaths() => SelectedPaths().Any();

    [MenuItem("Assets/TB开发工具/复制GUID")]
    private static void CopyGuids() => GUIUtility.systemCopyBuffer = string.Join("\n", SelectedPaths().Select(AssetDatabase.AssetPathToGUID));
    [MenuItem("Assets/TB开发工具/复制GUID", true)]
    private static bool ValidateGuids() => ValidatePaths();

    [MenuItem("Assets/TB开发工具/复制Resources加载路径")]
    private static void CopyResources() => GUIUtility.systemCopyBuffer = string.Join("\n", SelectedResourcesPaths());
    [MenuItem("Assets/TB开发工具/复制Resources加载路径", true)]
    private static bool ValidateResources() => SelectedResourcesPaths().Any();

    private static IEnumerable<string> SelectedResourcesPaths()
    {
        foreach (string path in SelectedPaths())
            if (TryGetResourcesPath(path, AssetDatabase.IsValidFolder(path), out string resource)) yield return resource;
    }

    internal static bool TryGetResourcesPath(string path, bool isFolder, out string resource)
    {
        resource = "";
        if (isFolder || string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.Ordinal) ||
            path.EndsWith("/", StringComparison.Ordinal)) return false;
        const string marker = "/Resources/";
        int start = path.LastIndexOf(marker, StringComparison.Ordinal);
        if (start < 0) return false;
        string relative = path.Substring(start + marker.Length);
        int dot = relative.LastIndexOf('.');
        if (dot > relative.LastIndexOf('/')) relative = relative.Substring(0, dot);
        if (relative.Length == 0) return false;
        resource = relative;
        return true;
    }
}

internal sealed class TBAssetReferencePostprocessor : AssetPostprocessor
{
    internal static event Action AssetsChanged;
    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        => AssetsChanged?.Invoke();
}
