using System;
using TBGame;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

public sealed class DialogueEditorWindow : EditorWindow
{
    [SerializeField] private DialogueScriptConfigSO asset;
    private DialogueEditorView view;

    [MenuItem("TB/剧本编辑器")]
    private static void OpenMenu() => Open(Selection.activeObject as DialogueScriptConfigSO);

    public static void Open(DialogueScriptConfigSO asset)
    {
        var window = GetWindow<DialogueEditorWindow>("剧本编辑器");
        window.minSize = new Vector2(880, 620);
        if (asset != null) window.asset = asset;
        window.Show();
        window.Focus();
    }

    [OnOpenAsset]
    private static bool OnOpenAsset(int instanceID, int line)
    {
        var script = EditorUtility.InstanceIDToObject(instanceID) as DialogueScriptConfigSO;
        if (script == null) return false;
        Open(script);
        return true;
    }

    private void OnGUI()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            asset = (DialogueScriptConfigSO)EditorGUILayout.ObjectField("剧本资产", asset,
                typeof(DialogueScriptConfigSO), false);
            if (GUILayout.Button("定位资产", EditorStyles.toolbarButton, GUILayout.Width(70)) && asset != null)
                EditorGUIUtility.PingObject(asset);
        }
        if (view == null) view = new DialogueEditorView(Repaint);
        view.SetAsset(asset);
        // A failed save keeps the old asset active; never label its editable view as another asset.
        asset = view.CurrentAsset;
        view.Draw(new Rect(0, 24, position.width, Mathf.Max(1, position.height - 24)));
    }

    private void OnDisable()
    {
        view?.Dispose();
        view = null;
    }
}

[CustomEditor(typeof(DialogueScriptConfigSO))]
public sealed class DialogueScriptConfigSOEditor : Editor
{
    private DialogueEditorView view;
    private Action hostRepaint;
    private bool expanded;

    public override void OnInspectorGUI()
    {
        if (GUILayout.Button("打开独立剧本编辑器")) DialogueEditorWindow.Open((DialogueScriptConfigSO)target);
        EditorGUILayout.HelpBox("直接编辑当前资产。TB 配置管理提供全宽工作区；窄 Inspector 请使用独立窗口。", MessageType.Info);
        expanded = EditorGUILayout.Foldout(expanded, "内嵌同一编辑视图", true);
        if (expanded && EditorGUIUtility.currentViewWidth >= 760)
            DrawEmbedded(Repaint, EditorGUIUtility.currentViewWidth - 24, 690);
        else if (view != null)
        {
            view.Dispose();
            view = null;
        }
    }

    public void DrawEmbedded(Action repaint, float width, float height)
    {
        hostRepaint = repaint;
        if (view == null) view = new DialogueEditorView(() => { Repaint(); hostRepaint?.Invoke(); });
        view.SetAsset((DialogueScriptConfigSO)target);
        width = Mathf.Max(1, width);
        height = Mathf.Max(360, height);
        Rect rect = GUILayoutUtility.GetRect(width, height, GUILayout.ExpandWidth(false), GUILayout.ExpandHeight(false));
        // Layout 阶段尚无最终占位坐标，子区域必须使用独立的局部原点。
        GUI.BeginGroup(rect);
        try { view.Draw(new Rect(0, 0, width, height)); }
        finally { GUI.EndGroup(); }
    }

    private void OnDisable()
    {
        view?.Dispose();
        view = null;
        hostRepaint = null;
    }
}
