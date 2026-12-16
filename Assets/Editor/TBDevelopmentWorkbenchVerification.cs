using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class TBDevelopmentWorkbenchVerification
{
    [MenuItem("TB/开发工具/验证/开发工作台")]
    public static void Verify()
    {
        if (!TBDevelopmentPlay.CanChangeScenes)
            throw new InvalidOperationException("请在非运行、非预制体编辑模式下验证。");
        SceneAsset entry = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/Init.unity");
        SceneAsset other = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/Begin.unity");
        Require(entry != null && other != null, "项目入口或开始场景不存在");
        SceneSetup[] before = EditorSceneManager.GetSceneManagerSetup();
        SceneAsset previous = EditorSceneManager.playModeStartScene;
        try
        {
            EditorSceneManager.playModeStartScene = null;
            TBDevelopmentPlay.PrepareOverride(entry);
            Require(EditorSceneManager.playModeStartScene == entry, "临时入口未设置");
            TBDevelopmentPlay.RestoreOverride();
            Require(EditorSceneManager.playModeStartScene == null, "空入口未还原");

            EditorSceneManager.playModeStartScene = other;
            TBDevelopmentPlay.PrepareOverride(entry);
            TBDevelopmentPlay.RestoreOverride();
            Require(EditorSceneManager.playModeStartScene == other, "已有入口未还原");
            TBDevelopmentPlay.RestoreOverride();
            Require(EditorSceneManager.playModeStartScene == other, "重复恢复覆盖入口");

            TBDevelopmentPlay.PrepareOverride(entry);
            EditorSceneManager.playModeStartScene = null;
            TBDevelopmentPlay.RestoreOverride();
            Require(EditorSceneManager.playModeStartScene == null, "覆盖了其它工具设置的新入口");

            Require(!TBDevelopmentWorkbench.OpenScene("Assets/__nonexistent_scene__.unity", OpenSceneMode.Single), "无效场景未拒绝");
            RequireSameScenes(before, EditorSceneManager.GetSceneManagerSetup());
        }
        finally
        {
            TBDevelopmentPlay.RestoreOverride();
            EditorSceneManager.playModeStartScene = previous;
        }
        Debug.Log("[开发工作台验证] PASS：临时入口、恢复原入口、重复恢复、外部改动保护、无效场景拒绝、原场景布局保持；未进入运行或写入场景。");
    }

    private static void RequireSameScenes(SceneSetup[] before, SceneSetup[] after)
    {
        Require(before.Length == after.Length, "已加载场景数量发生变化");
        for (int i = 0; i < before.Length; i++)
            Require(before[i].path == after[i].path && before[i].isLoaded == after[i].isLoaded && before[i].isActive == after[i].isActive,
                "已加载场景布局发生变化");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("[开发工作台验证] " + message);
    }
}
