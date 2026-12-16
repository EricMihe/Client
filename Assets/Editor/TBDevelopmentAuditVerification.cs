using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

internal static class TBDevelopmentAuditVerification
{
    const string Menu = "TB/开发工具/验证/资源健康检查";
    [MenuItem(Menu, true)]
    static bool CanVerify() => !EditorApplication.isCompiling && !EditorApplication.isPlayingOrWillChangePlaymode;

    [MenuItem(Menu)]
    static void Verify()
    {
        Require(CanVerify(), "请停止运行并等待编译结束。");
        var active = SceneManager.GetActiveScene();
        var scenes = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).ToArray();
        var dirty = scenes.Select(s => s.isDirty).ToArray();
        var roots = scenes.Select(s => s.rootCount).ToArray();
        var preview = EditorSceneManager.NewPreviewScene();
        GameObject root = null, child = null;
        Mesh mesh = null;
        const string path = "未保存场景：资源健康检查自检";
        try
        {
            // 创建时即设为不保存，组件与引用的修改全部发生在预览场景内。
            root = EditorUtility.CreateGameObjectWithHideFlags("健康检查临时根", HideFlags.HideAndDontSave);
            SceneManager.MoveGameObjectToScene(root, preview);
            child = EditorUtility.CreateGameObjectWithHideFlags("同名节点", HideFlags.HideAndDontSave);
            SceneManager.MoveGameObjectToScene(child, preview);
            child.transform.SetParent(root.transform, false);
            var filter = child.AddComponent<MeshFilter>();
            root.SetActive(false);
            Require(!TBDevelopmentAuditWindow.InspectHierarchy(root, path).Any(i => i != null), "有意留空的引用被误报。");
            mesh = new Mesh { name = "临时引用", hideFlags = HideFlags.HideAndDontSave };
            filter.sharedMesh = mesh;
            Require(!TBDevelopmentAuditWindow.InspectHierarchy(root, path).Any(i => i != null), "有效引用被误报。");
            Object.DestroyImmediate(mesh);
            mesh = null;
            var issues = TBDevelopmentAuditWindow.InspectHierarchy(root, path).Where(i => i != null).ToArray();
            var broken = issues.FirstOrDefault(i => i.Kind == "丢失引用" && i.PropertyPath == "m_Mesh");
            Require(broken != null, "未能报告临时网格销毁后的断引用。");
            Require(broken.AssetPath == path && broken.ObjectPath.EndsWith("/同名节点[0]")
                && broken.ComponentType == typeof(MeshFilter).FullName && broken.Target == filter, "报告路径或定位目标不正确。");
            // 在 SerializedObject 的 yield 内提前停止，验证调用方可以安全释放枚举器。
            using (var iterator = TBDevelopmentAuditWindow.InspectHierarchy(root, path).GetEnumerator())
                while (iterator.MoveNext()) if (iterator.Current != null) break;
            Require(TBDevelopmentAuditWindow.InspectHierarchy(root, path).Count(i => i != null) == issues.Length, "提前释放影响后续检查。");
        }
        finally
        {
            try
            {
                if (mesh) Object.DestroyImmediate(mesh);
                if (child) Object.DestroyImmediate(child);
                if (root) Object.DestroyImmediate(root);
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
        }
        Require(SceneManager.GetActiveScene() == active && SceneManager.sceneCount == scenes.Length, "原有场景状态发生变化。");
        for (int i = 0; i < scenes.Length; i++)
            Require(scenes[i].isDirty == dirty[i] && scenes[i].rootCount == roots[i], "原有场景被修改。");
        Debug.Log("资源健康检查自检通过：正常空值、有效引用、断引用、未激活子级、报告定位及提前释放。缺失脚本未强行构造；未创建资产或进入运行模式。");
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("资源健康检查自检：" + message);
    }
}
