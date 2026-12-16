using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 批量资源命名工具：多选资源后以 name_1、name_2 … 的格式统一重命名
/// 入口：Project 窗口右键 → Batch Rename / 菜单栏 Tools → Batch Rename
/// </summary>
public class TBBatchRenameWindow : EditorWindow
{
    private string _baseName = "";
    private int _startIndex = 1;
    private string _separator = "_";
    private Object[] _targets;

    [MenuItem("Assets/Batch Rename", priority = 10000)]
    private static void OpenFromContext()
    {
        Open(Selection.objects);
    }

    [MenuItem("Tools/Batch Rename")]
    private static void OpenFromMenu()
    {
        Open(Selection.objects);
    }

    private static void Open(Object[] objs)
    {
        TBBatchRenameWindow win = GetWindow<TBBatchRenameWindow>(true, "批量命名", true);
        win._targets = objs;
        win._baseName = "";
        win._startIndex = 1;
        win._separator = "_";
        win.minSize = new Vector2(340f, 200f);
    }

    private void OnGUI()
    {
        if (_targets == null || _targets.Length == 0)
        {
            EditorGUILayout.HelpBox("请先在 Project 窗口中选择需要重命名的资源。", MessageType.Info);
            if (GUILayout.Button("关闭")) Close();
            return;
        }

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField($"已选中 {_targets.Length} 个资源", EditorStyles.boldLabel);
        EditorGUILayout.Space(2);

        // 预览前几个资源的当前名称
        int previewCount = Mathf.Min(_targets.Length, 5);
        using (new EditorGUI.DisabledScope(true))
        {
            for (int i = 0; i < previewCount; i++)
                EditorGUILayout.TextField(" ", _targets[i].name);
            if (_targets.Length > previewCount)
                EditorGUILayout.LabelField($"  … 还有 {_targets.Length - previewCount} 个");
        }

        EditorGUILayout.Space(6);
        EditorGUI.BeginChangeCheck();
        _baseName = EditorGUILayout.TextField("基础名称", _baseName);
        _separator = EditorGUILayout.TextField("分隔符", _separator);
        _startIndex = EditorGUILayout.IntField("起始编号", _startIndex);
        EditorGUI.EndChangeCheck();

        // 实时预览
        if (!string.IsNullOrEmpty(_baseName))
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("命名预览", EditorStyles.boldLabel);
            int showCount = Mathf.Min(_targets.Length, 5);
            for (int i = 0; i < showCount; i++)
            {
                string ext = GetExtension(_targets[i]);
                EditorGUILayout.LabelField($"  →  {_baseName}{_separator}{_startIndex + i}{ext}");
            }
            if (_targets.Length > showCount)
                EditorGUILayout.LabelField($"  … 还有 {_targets.Length - showCount} 个");
        }

        EditorGUILayout.Space(8);

        using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(_baseName)))
        {
            if (GUILayout.Button("确认重命名", GUILayout.Height(30)))
                DoRename();
        }
    }

    private void DoRename()
    {
        int renamed = 0;
        for (int i = 0; i < _targets.Length; i++)
        {
            Object asset = _targets[i];
            string assetPath = AssetDatabase.GetAssetPath(asset);
            if (string.IsNullOrEmpty(assetPath))
                continue;

            string newName = $"{_baseName}{_separator}{_startIndex + i}";
            string result = AssetDatabase.RenameAsset(assetPath, newName);

            if (!string.IsNullOrEmpty(result))
                Debug.LogWarning($"[批量命名] 重命名失败: {assetPath} → {newName} ({result})");
            else
                renamed++;
        }

        AssetDatabase.Refresh();
        Debug.Log($"[批量命名] 完成，成功重命名 {renamed}/{_targets.Length} 个资源");
        Close();
    }

    // 获取资产扩展名用于预览显示
    private static string GetExtension(Object asset)
    {
        string path = AssetDatabase.GetAssetPath(asset);
        if (string.IsNullOrEmpty(path)) return "";
        string ext = Path.GetExtension(path);
        return string.IsNullOrEmpty(ext) ? "" : ext;
    }
}
