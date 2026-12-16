using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class TBAssetReferenceVerification
{
    [MenuItem("TB/开发工具/验证/资源引用查询")]
    public static void Verify()
    {
        if (!CanVerify()) throw new InvalidOperationException("请在非运行、非编译状态下验证。");
        Check("Assets/Resources/UI/button.dark.v2.prefab", false, "UI/button.dark.v2");
        Check("Assets/Resources/Outer/Resources/UI/icon.png", false, "UI/icon");
        Check("Assets/Art/Resources/Data.v2/item.bytes", false, "Data.v2/item");
        Check("Assets/Resources/Data.v2/extensionless", false, "Data.v2/extensionless");
        Check("Assets/Resources/plain", false, "plain");
        Check("Assets/UI/icon.png", false, null);
        Check("Packages/demo/Resources/icon.png", false, null);
        Check("Assets/resources/icon.png", false, null);
        Check("assets/Resources/icon.png", false, null);
        Check("Assets/MyResources/icon.png", false, null);
        Check("Assets/Resources/UI.folder", true, null);
        Check("Assets/Resources", true, null);
        Check("Assets/Resources/", false, null);
        Check("", false, null);
        Check(null, false, null);
        VerifyQueries();
        Debug.Log("[资源引用查询验证] PASS：路径转换、空选择、直接依赖、分帧反查、取消、过期标记、目标切换和复制菜单；未修改资产。");
    }

    private static void VerifyQueries()
    {
        const string scenePath = "Assets/Scenes/Init.unity";
        const string scriptPath = "Assets/Scripts/Game/GameEntry.cs";
        var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath);
        var script = AssetDatabase.LoadAssetAtPath<MonoScript>(scriptPath);
        Require(scene != null && script != null, "验证所需入口场景或脚本不存在");
        var window = ScriptableObject.CreateInstance<TBAssetReferenceWindow>();
        var selection = Selection.objects;
        string clipboard = GUIUtility.systemCopyBuffer;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(TBAssetReferenceWindow);
        Action<string, object[]> invoke = (name, args) => type.GetMethod(name, flags).Invoke(window, args);
        Func<string, object> field = name => type.GetField(name, flags).GetValue(window);
        try
        {
            invoke("SetTarget", new object[] { null });
            invoke("StartQuery", new object[] { true });
            Require(!(bool)field("_running"), "空选择启动了反查");
            invoke("SetTarget", new object[] { scene });
            invoke("StartQuery", new object[] { false });
            var results = (List<string>)field("_results");
            Require(results.Contains(scriptPath) && !results.Contains(scenePath), "直接依赖结果不正确");

            invoke("SetTarget", new object[] { script });
            invoke("StartQuery", new object[] { true });
            type.GetField("_candidates", flags).SetValue(window, new[] { AssetDatabase.AssetPathToGUID(scenePath), AssetDatabase.AssetPathToGUID(scriptPath) });
            for (int i = 0; i < 10 && (bool)field("_running"); i++) invoke("ScanUpdate", null);
            Require((bool)field("_complete") && results.Contains(scenePath) && !results.Contains(scriptPath), "分帧反查未完成或包含自身");
            invoke("ResourcesChanged", null);
            Require(!(bool)field("_complete") && ((string)field("_status")).Contains("过期"), "资源更改未标记过期");
            invoke("StartQuery", new object[] { true });
            invoke("StopScan", new object[] { "已取消：仅部分结果。" });
            Require(!(bool)field("_running") && !(bool)field("_complete"), "取消后仍在扫描或误报完成");
            invoke("SetTarget", new object[] { scene });
            Require(results.Count == 0 && !(bool)field("_queried"), "切换目标保留旧结果");

            Selection.objects = new UnityEngine.Object[] { scene };
            Require(EditorApplication.ExecuteMenuItem("Assets/TB开发工具/复制资产路径"), "复制路径菜单不可执行");
            Require(GUIUtility.systemCopyBuffer == scenePath, "复制的路径不正确");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(window);
            Selection.objects = selection;
            GUIUtility.systemCopyBuffer = clipboard;
        }
    }

    [MenuItem("TB/开发工具/验证/资源引用查询", true)]
    private static bool CanVerify() => !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling;

    private static void Check(string path, bool folder, string expected)
    {
        bool valid = TBAssetReferenceWindow.TryGetResourcesPath(path, folder, out string actual);
        Require(valid == (expected != null) && string.Equals(actual, expected ?? "", StringComparison.Ordinal),
            "路径转换不符合预期：" + (path ?? "空输入"));
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("[资源引用查询验证] " + message);
    }
}
