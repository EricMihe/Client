using System;
using System.Linq;
using TBGame;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class TBDialogueTimelineVerification
{
    [MenuItem("TB/验证剧本时间轴")]
    public static void Verify()
    {
        var track = new DialogueTrackConfig { position = new Vector2(10, 20) };
        var fade = DialogueTimelinePresets.Create(DialogueEffectPreset.FadeIn, track, 1f);
        track.clips.Add(fade);
        Require(Mathf.Approximately(DialogueTimelineEvaluator.Evaluate(track, 0).opacity, 0), "延迟淡入提前显示");
        Require(Mathf.Approximately(DialogueTimelineEvaluator.Evaluate(track, 1 + fade.duration).opacity, 1), "淡入终点");
        var move = new DialogueClipConfig
        {
            effect = DialogueClipEffect.Transform, start = 0, duration = 2,
            fromPosition = Vector2.zero, toPosition = new Vector2(100, 200),
            curve = AnimationCurve.Linear(0, 0, 1, 1)
        };
        track.clips.Add(move);
        Require(Vector2.Distance(DialogueTimelineEvaluator.Evaluate(track, 1).position, new Vector2(50, 100)) < .01f, "中心坐标插值");
        Require(Vector2.Distance(DialogueTimelineEvaluator.Evaluate(track, 8).position, new Vector2(100, 200)) < .01f, "保持终值");
        move.holdEnd = false;
        Require(Vector2.Distance(DialogueTimelineEvaluator.Evaluate(track, 8).position, track.position) < .01f, "不保持终值");
        move.holdEnd = true;
        var text = new DialogueTrackConfig { type = DialogueTrackType.Text };
        var writer = DialogueTimelinePresets.Create(DialogueEffectPreset.TypewriterPop, text, 1);
        writer.duration = 2;
        text.clips.Add(writer);
        Require(DialogueTimelineEvaluator.EvaluateGlyph(text, .5f, 0).opacity == 0, "延迟打字提前显示");
        Require(Mathf.Approximately(DialogueTimelineEvaluator.EvaluateGlyph(text, 3, 200).opacity, 1), "跳过后文字未全显");
        var first = DialogueTimelineEvaluator.EvaluateGlyph(text, 1.1f, 0);
        DialogueTimelineEvaluator.EvaluateGlyph(text, 2, 0);
        var again = DialogueTimelineEvaluator.EvaluateGlyph(text, 1.1f, 0);
        Require(first.offset == again.offset && first.scale == again.scale && first.opacity == again.opacity, "倒序采样不确定");
        var timeline = new DialogueTimelineConfig { duration = 1 };
        timeline.tracks.Add(track);
        Require(DialogueTimelineEvaluator.GetDuration(timeline) >= 2, "片段超出时长");
        track.muted = true;
        Require(Mathf.Approximately(DialogueTimelineEvaluator.GetDuration(timeline), 1), "静音片段延长时长");
        var other = DialogueTimelinePresets.Create(DialogueEffectPreset.TypewriterPop, text);
        Require(!ReferenceEquals(writer.curve, other.curve) && !ReferenceEquals(writer.characterScale, other.characterScale), "预设共享可变曲线");
        VerifyRenderer();
        Debug.Log("[TimelineVerification] PASS: interpolation, hold, delayed fade/typewriter, skip, deterministic seek, duration, independent curves, renderer lifecycle/mesh");
    }

    private static void VerifyRenderer()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("请退出 Play 模式后运行自检。");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/UI/DialoguePanel.prefab");
        var panel = prefab.GetComponent<DialoguePanel>();
        var font = UnityEngine.Object.Instantiate(panel.dialogueText.font);
        font.hideFlags = HideFlags.HideAndDontSave;
        font.atlasPopulationMode = AtlasPopulationMode.Static;
        font.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset>();
        var scene = EditorSceneManager.NewPreviewScene();
        var canvasObject = new GameObject("TimelineVerification", typeof(RectTransform), typeof(Canvas));
        SceneManager.MoveGameObjectToScene(canvasObject, scene);
        canvasObject.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        ((RectTransform)canvasObject.transform).sizeDelta = new Vector2(1920, 1080);
        DialogueTimelineRenderer renderer = null;
        try
        {
            Require(font.HasCharacter('动') && font.HasCharacter('画'), "测试字体尚未包含测试字符");
            renderer = new DialogueTimelineRenderer((RectTransform)canvasObject.transform, font);
            var node = new DialogueNodeConfig { text = "动画 <color=red>动画</color>" };
            var track = new DialogueTrackConfig { type = DialogueTrackType.Text, size = new Vector2(1600, 400), fontSize = 80 };
            var wave = DialogueTimelinePresets.Create(DialogueEffectPreset.TextWave, track);
            wave.duration = 5;
            track.clips.Add(wave);
            node.timeline.tracks.Add(track);
            renderer.Build(node);
            renderer.Sample(1);
            var label = renderer.Root.GetComponentInChildren<TextMeshProUGUI>();
            Require(label != null && label.textInfo.characterCount > 0, "渲染器没有生成文字");
            var baseline = label.textInfo.meshInfo[0].vertices.ToArray();
            renderer.Sample(2);
            renderer.Sample(1);
            Require(baseline.SequenceEqual(label.textInfo.meshInfo[0].vertices), "反复采样累计顶点变形");
            Require(label.font == font, "未使用指定字体");
            renderer.Clear();
            Require(renderer.Root.GetComponentsInChildren<TextMeshProUGUI>().Length == 0, "清理后仍有文字");
            renderer.Build(node);
            renderer.Sample(0);
            Require(renderer.Root.GetComponentsInChildren<TextMeshProUGUI>().Length == 1, "重建后媒体数量错误");
        }
        finally
        {
            renderer?.Dispose();
            UnityEngine.Object.DestroyImmediate(canvasObject);
            EditorSceneManager.ClosePreviewScene(scene);
            UnityEngine.Object.DestroyImmediate(font);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("[TimelineVerification] " + message);
    }
}
