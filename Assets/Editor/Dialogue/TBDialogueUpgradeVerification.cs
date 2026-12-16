using System;
using System.Collections.Generic;
using System.Reflection;
using TBGame;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Persistent menu, transient fixtures only. No SO assets, gameplay services or scene edits.
public static class TBDialogueUpgradeVerification
{
    private const string Prefix = "[DialogueUpgradeVerification] ";
    private const float Epsilon = 0.001f;
    private static int assertions;
    private static string section;

    [MenuItem("TB/剧本测试/检查核心功能")]
    public static void Verify()
    {
        assertions = 0;
        section = "环境";
        Require(!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling &&
            !EditorApplication.isUpdating, "请在非 Play 模式且编辑器空闲时运行");
        string scenes = SceneFingerprint();
        try
        {
            section = "时长";
            VerifyDuration();
            section = "分层属性";
            VerifyLayeredEffects();
            section = "逐字求值";
            VerifyGlyphs();
            section = "双时钟";
            VerifyClock();
            section = "稳定分支";
            VerifyFlow();
            section = "节点编辑与撤销";
            VerifyNodeEditing();
            section = "富文本渲染";
            VerifyTextRenderer();
            section = "多材质渲染";
            VerifyMultipleMaterials();
            section = "舞台继承";
            VerifyStageInheritance();
        }
        finally
        {
            // Read-only inspection: do not restore/dirty/open/close any user scene.
            Require(SceneFingerprint() == scenes, "用户场景、根对象或 dirty 状态发生变化");
        }
        // Deliberately outside finally: any assertion, rendering or disposal exception prevents PASS.
        Debug.Log(Prefix + "PASS：" + assertions + " 项断言；时长、叠加、显字、双时钟、稳定分支、节点编辑/撤销、" +
            "富文本/空白/多材质、持久舞台全部通过（仅内存配置与隐藏预览）。");
    }

    private static void VerifyNodeEditing()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(DialogueEditorView);
        for (int initialCount = 0; initialCount <= 2; initialCount += 2)
        {
            var asset = ScriptableObject.CreateInstance<DialogueScriptConfigSO>();
            asset.hideFlags = HideFlags.HideAndDontSave;
            var view = new DialogueEditorView(() => { });
            try
            {
                for (int i = 0; i < initialCount; ++i)
                    asset.config.nodes.Add(new DialogueNodeConfig { text = "节点" + i });
                if (initialCount > 0)
                    asset.config.nodes[0].choices.Add(new DialogueChoiceConfig { text = "分支", jumpToNode = 1 });
                string before = JsonUtility.ToJson(asset.config);
                view.SetAsset(asset);
                Require(JsonUtility.ToJson(asset.config) == before, "仅打开编辑器改写了资产");
                type.GetMethod("AddNode", flags).Invoke(view, null);
                Require(asset.config.schemaVersion == DialogueFlow.CurrentVersion, "新增节点未采用稳定引用");
                Require(asset.config.nodes.Count == initialCount + 1, "无升级按钮时无法新增节点");
                Require(asset.config.legacyNodeIds.Count == initialCount, "新增节点污染原始节点映射");
                Require(DialogueFlow.Validate(asset.config).Count == 0, "新增后节点引用无效");
                if (initialCount > 0)
                    Require(DialogueFlow.ResolveChoice(asset.config, asset.config.nodes[0].choices[0]) == 1,
                        "新增节点改变已有分支目标");
                Undo.FlushUndoRecordObjects();
                type.GetMethod("EndEdit", flags).Invoke(view, null);
                Undo.PerformUndo();
                Require(JsonUtility.ToJson(asset.config) == before, "一次撤销未同时还原节点编辑与引用整理");
                if (initialCount > 0)
                {
                    type.GetMethod("SelectNode", flags).Invoke(view, new object[] { 0 });
                    type.GetMethod("MoveNode", flags).Invoke(view, new object[] { 1 });
                    Require(asset.config.nodes[1].text == "节点0", "无升级按钮时无法重排节点");
                    Require(DialogueFlow.ResolveChoice(asset.config, asset.config.nodes[1].choices[0]) == 0,
                        "重排改变固定分支目标");
                    Require(DialogueFlow.LegacyNodeId(asset.config, 1) == asset.config.nodes[0].nodeId,
                        "重排改变事件原始节点映射");
                }
            }
            finally
            {
                type.GetField("savePending", flags).SetValue(view, false);
                view.Dispose();
                Undo.ClearUndo(asset);
                Object.DestroyImmediate(asset);
            }
        }
    }

    private static void VerifyDuration()
    {
        var track = new DialogueTrackConfig();
        var clip = Clip(DialogueClipEffect.Transform, 3, 9);
        var property = Property(DialogueProperty.PositionX, 0, 20, 20);
        track.clips.Add(clip);
        track.properties.Add(property);
        var timeline = Timeline(2, track);
        timeline.waits.Add(new DialogueWaitMarker { time = 22 });
        Near(DialogueTimelineEvaluator.GetDuration(timeline), 2, "显式边界忽略长片段/属性/等待点");
        track.muted = true;
        Near(DialogueTimelineEvaluator.GetDuration(timeline), 2, "显式边界不随静音改变");
        track.muted = false;
        clip.duration = 100;
        Near(DialogueTimelineEvaluator.GetDuration(timeline), 2, "延长片段不能延长显式边界");
        clip.duration = 9;
        timeline.explicitDuration = false;
        Near(DialogueTimelineEvaluator.GetDuration(timeline), 22, "旧自动时长包含等待点");
        timeline.waits.Clear();
        Near(DialogueTimelineEvaluator.GetDuration(timeline), 20, "旧自动时长包含属性末帧");
        property.enabled = false;
        Near(DialogueTimelineEvaluator.GetDuration(timeline), 12, "旧自动时长包含片段末端");
        track.muted = true;
        Near(DialogueTimelineEvaluator.GetDuration(timeline), 2, "旧自动时长排除静音轨");
        track.muted = false;
        clip.enabled = false;
        Near(DialogueTimelineEvaluator.GetDuration(timeline), 2, "旧自动时长排除禁用片段");
    }

    private static void VerifyLayeredEffects()
    {
        var track = new DialogueTrackConfig
        {
            layeredEffects = true, position = new Vector2(-100, -200),
            color = new Color(0.8f, 0.6f, 0.4f, 0.7f)
        };
        var transform = Clip(DialogueClipEffect.Transform, 0, 1);
        transform.fromPosition = new Vector2(10, 20);
        transform.toPosition = new Vector2(50, 100);
        transform.fromRotation = 10;
        transform.toRotation = 50;
        transform.fromScale = new Vector2(1, 2);
        transform.toScale = new Vector2(3, 4);
        var first = Motion(DialogueClipEffect.Shake, new Vector2(8, 4), 1);
        var second = Motion(DialogueClipEffect.Shake, new Vector2(3, 7), 3);
        var fade = Clip(DialogueClipEffect.Fade, 0, 1);
        var clips = new[] { transform, first, second };
        int[][] orders = { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 },
            new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } };
        // At t=.25: transform=(20,40), shake1=(8,4), shake2=(-3,-7).
        var expected = new DialogueTrackPose
        {
            position = new Vector2(25, 37), scale = new Vector2(1.5f, 2.5f), rotation = 20,
            opacity = 0.175f, color = track.color
        };
        foreach (int[] order in orders)
        {
            track.clips = new List<DialogueClipConfig> { clips[order[0]], clips[order[1]], clips[order[2]], fade };
            Pose(DialogueTimelineEvaluator.Evaluate(track, 0.25f), expected, "两震动与变换排列 " + string.Join(",", order));
        }
        track.properties.Add(Property(DialogueProperty.PositionX, 80, 120));
        track.properties.Add(Property(DialogueProperty.Rotation, -20, 20));
        track.properties.Add(Property(DialogueProperty.ScaleX, 0.5f, 2.5f));
        track.properties.Add(Property(DialogueProperty.ScaleY, 1, 2));
        track.properties.Add(Property(DialogueProperty.Opacity, 0.2f, 0.6f));
        track.properties.Add(Property(DialogueProperty.ColorR, 0.1f, 0.5f));
        track.properties.Add(Property(DialogueProperty.ColorG, 0.2f, 0.6f));
        track.properties.Add(Property(DialogueProperty.ColorB, 0.3f, 0.7f));
        expected.position.x = 95; // Property=90 overrides transform X, then +5 shake.
        expected.rotation = -10;
        expected.scale = new Vector2(1, 1.25f);
        expected.opacity = 0.3f;
        expected.color = new Color(0.2f, 0.3f, 0.4f, 0.7f);
        foreach (int[] order in orders)
        {
            track.clips = new List<DialogueClipConfig> { clips[order[0]], clips[order[1]], clips[order[2]], fade };
            string before = JsonUtility.ToJson(track);
            Pose(DialogueTimelineEvaluator.Evaluate(track, 0.25f), expected, "属性覆盖后震动仍加和");
            Require(JsonUtility.ToJson(track) == before, "求值改写了原配置");
        }
        var opacity = track.properties.Find(p => p.property == DialogueProperty.Opacity);
        opacity.keys = AnimationCurve.Linear(0, -1, 1, 2);
        Near(DialogueTimelineEvaluator.Evaluate(track, 0).opacity, 0, "透明度曲线下限");
        Near(DialogueTimelineEvaluator.Evaluate(track, 1).opacity, 1, "透明度曲线上限");
    }

    private static void VerifyGlyphs()
    {
        var track = TextTrack("ABC");
        var writer = Writer(0, 1, false);
        writer.charactersPerSecond = 2;
        var wave = Motion(DialogueClipEffect.TextWave, new Vector2(3, 6), 1);
        wave.characterPhase = 0;
        track.clips.Add(writer);
        track.clips.Add(wave);
        Glyph(DialogueTimelineEvaluator.EvaluateGlyph(track, 0.25f, 0, 3, 0.25f),
            new Vector2(5, 1), 0.75f, 0.5f, "打字机 offset/scale/opacity 与 wave 加和");
        track.clips.Reverse();
        Glyph(DialogueTimelineEvaluator.EvaluateGlyph(track, 0.25f, 0, 3, 0.25f),
            new Vector2(5, 1), 0.75f, 0.5f, "wave 与打字机反序仍相同");
        track.clips.Remove(wave);
        writer.fitTextDuration = true;
        for (int i = 0; i < 5; ++i)
            Glyph(DialogueTimelineEvaluator.EvaluateGlyph(track, 1, i, 5, 1), Vector2.zero, 1, 1, "fit 末端字符 " + i);
        Require(!DialogueTimelineEvaluator.IsTextRevealing(track, 1, 5), "fit 末端仍在显字");
        writer.fitTextDuration = false;
        Glyph(DialogueTimelineEvaluator.EvaluateGlyph(track, 1, 4, 5, 1), writer.characterOffset, 0.5f, 0,
            "自然字速不能在 clip 末端强制完成");
        Require(DialogueTimelineEvaluator.IsTextRevealing(track, 1, 5), "自然字速末端错误报告完成");
        Glyph(DialogueTimelineEvaluator.EvaluateGlyph(track, 2.25f, 4, 5, 2.25f), new Vector2(2, -5), 0.75f, 0.5f,
            "holdEnd 后继续按自然字速显字");
        Glyph(DialogueTimelineEvaluator.EvaluateGlyph(track, 2.5f, 4, 5, 2.5f), Vector2.zero, 1, 1, "自然字速真正完成");
        Require(!DialogueTimelineEvaluator.IsTextRevealing(track, 2.5f, 5), "自然完成仍在显字");
        writer.start = 2;
        writer.holdStart = false;
        Glyph(DialogueTimelineEvaluator.EvaluateGlyph(track, 1, 0, 3, 1), Vector2.zero, 1, 1, "未 holdStart 不提前隐藏");
        writer.holdStart = true;
        Glyph(DialogueTimelineEvaluator.EvaluateGlyph(track, 1, 0, 3, 1), writer.characterOffset, 0.5f, 0, "holdStart 延迟显字");

        var delayed = new DialogueTrackConfig { layeredEffects = true, position = new Vector2(30, 40) };
        var move = Clip(DialogueClipEffect.Transform, 2, 1);
        move.fromPosition = new Vector2(-20, -10);
        var fade = Clip(DialogueClipEffect.Fade, 2, 1);
        delayed.clips.Add(move);
        delayed.clips.Add(fade);
        Near(DialogueTimelineEvaluator.Evaluate(delayed, 1).position, delayed.position, "未 holdStart 保留基础位置");
        Near(DialogueTimelineEvaluator.Evaluate(delayed, 1).opacity, 1, "未 holdStart 保留基础透明度");
        move.holdStart = fade.holdStart = true;
        Near(DialogueTimelineEvaluator.Evaluate(delayed, 1).position, move.fromPosition, "holdStart 保持起始位置");
        Near(DialogueTimelineEvaluator.Evaluate(delayed, 1).opacity, 0, "holdStart 保持起始透明度");
    }

    private static void VerifyClock()
    {
        var zero = new DialogueWaitMarker { id = "zero", time = 0 };
        var first = new DialogueWaitMarker { id = "same", time = 1 };
        var second = new DialogueWaitMarker { id = "same", time = 1 };
        var end = new DialogueWaitMarker { time = 5 };
        var timeline = Timeline(5);
        timeline.waits.AddRange(new[] { first, zero, second, end, new DialogueWaitMarker { time = 6 } });
        string before = JsonUtility.ToJson(timeline);
        var clock = new DialoguePlaybackClock();
        clock.Reset(timeline);
        Clock(clock, 0, 0, false, false, "Reset 不触发零时刻等待");
        clock.Continue();
        clock.Tick(0);
        Require(ReferenceEquals(clock.CurrentWait, zero), "零 Tick 必须触发零时刻等待");
        clock.Tick(0.5f);
        Clock(clock, 0, 0.5f, true, false, "等待时仅氛围时钟前进");
        clock.Paused = true;
        clock.Tick(100, true, false);
        clock.Continue();
        Clock(clock, 0, 0.5f, true, false, "Paused 冻结双时钟且 Continue 无效");
        clock.Paused = false;
        clock.Continue();
        clock.Tick(1);
        Clock(clock, 1, 1.5f, true, false, "抵达第一个同刻等待");
        Require(ReferenceEquals(clock.CurrentWait, first), "同刻等待保持配置顺序");
        clock.Continue();
        clock.Continue();
        clock.Tick(0);
        Require(ReferenceEquals(clock.CurrentWait, second), "同 ID/同时间的第二个等待不能被跳过");
        clock.Seek(1);
        Clock(clock, 1, 1, false, false, "Seek 落点不立即触发等待");
        Require(clock.CurrentWait == null, "Seek 清除当前等待");
        clock.Tick(0);
        Require(ReferenceEquals(clock.CurrentWait, first), "Seek 等时落点的下一 Tick 才等待");
        clock.Seek(1.5f);
        clock.Tick(0.25f);
        Clock(clock, 1.75f, 1.75f, false, false, "Seek 不补触发之前的等待");
        clock.Paused = true;
        clock.Tick(1);
        Clock(clock, 1.75f, 1.75f, false, false, "非等待状态 Paused 也冻结双时钟");
        clock.Paused = false;
        clock.Seek(5);
        Clock(clock, 5, 5, false, false, "末端等待仍未被消费");
        clock.Tick(0);
        Require(ReferenceEquals(clock.CurrentWait, end), "末端零 Tick 触发等待");
        clock.Continue();
        Clock(clock, 5, 5, false, true, "消费末端等待即完成且忽略越界等待");
        Require(JsonUtility.ToJson(timeline) == before, "时钟改写等待配置");

        var automatic = new DialogueWaitMarker { time = 0, autoDelay = 0.5f, waitForVoice = true };
        timeline = Timeline(3);
        timeline.waits.Add(automatic);
        clock.Reset(timeline);
        clock.Tick(0);
        clock.Tick(0.25f, true, false);
        Require(clock.Waiting, "autoDelay 未满不能自动继续");
        clock.Paused = true;
        clock.Tick(10, true, false);
        clock.Paused = false;
        clock.Tick(0, true, false);
        Require(clock.Waiting, "暂停不能累计 autoDelay");
        clock.Tick(0.25f, true, true);
        Require(clock.Waiting, "autoDelay 满但配音未结束仍等待");
        clock.Tick(0, true, false);
        Clock(clock, 0, 0.5f, false, false, "配音结束释放等待但不补跑编排时间");
        clock.Tick(0.25f);
        Clock(clock, 0.25f, 0.75f, false, false, "释放后下一 Tick 恢复编排");
        automatic.waitForVoice = false;
        clock.Reset(timeline);
        clock.Tick(0);
        clock.Tick(1, false, true);
        Require(clock.Waiting, "非自动模式不能因延时已满继续");
        clock.Tick(0, true, true);
        Require(!clock.Waiting, "waitForVoice=false 不应被配音阻塞");
    }

    private static void VerifyFlow()
    {
        var fixedChoice = new DialogueChoiceConfig { text = "fixed", jumpToNode = 1, branchId = 7, reportCustomId = 9 };
        var dynamicChoice = new DialogueChoiceConfig { text = "dynamic", jumpToNode = 2, branchId = 11, reportCustomId = 13 };
        var finish = new DialogueChoiceConfig { jumpToNode = -1 };
        var a = new DialogueNodeConfig();
        var b = new DialogueNodeConfig();
        var c = new DialogueNodeConfig();
        a.choices.AddRange(new[] { fixedChoice, finish });
        var script = new DialogueScriptConfig { nodes = new List<DialogueNodeConfig> { a, b, c } };
        string old = JsonUtility.ToJson(script);
        Require(DialogueFlow.Validate(script).Count == 0, "合法旧剧本校验失败");
        Require(DialogueFlow.ResolveChoice(script, fixedChoice) == 1 && DialogueFlow.ResolveChoice(script, dynamicChoice) == 2,
            "旧固定/动态下标解析失败");
        Require(JsonUtility.ToJson(script) == old, "只读解析隐式升级了旧剧本");
        DialogueFlow.Upgrade(script);
        Require(script.schemaVersion == DialogueFlow.CurrentVersion, "升级版本未更新");
        Require(a.nodeId == "legacy-0" && b.nodeId == "legacy-1" && c.nodeId == "legacy-2", "稳定 ID 错误");
        Require(script.legacyNodeIds.Count == 3 && script.legacyNodeIds[0] == a.nodeId &&
            script.legacyNodeIds[1] == b.nodeId && script.legacyNodeIds[2] == c.nodeId, "首次映射未冻结");
        Require(fixedChoice.targetNodeId == b.nodeId && fixedChoice.jumpToNode == -1, "固定选项未升级为稳定引用");
        Require(fixedChoice.branchId == 7 && fixedChoice.reportCustomId == 9, "升级丢失选项元数据");
        string dynamicBefore = JsonUtility.ToJson(dynamicChoice);
        var stableDynamic = DialogueFlow.StableChoice(script, dynamicChoice);
        Require(!ReferenceEquals(stableDynamic, dynamicChoice) && stableDynamic.targetNodeId == c.nodeId &&
            stableDynamic.jumpToNode == -1 && stableDynamic.branchId == 11 && stableDynamic.reportCustomId == 13 &&
            stableDynamic.text == dynamicChoice.text, "动态选项稳定副本错误");
        Require(JsonUtility.ToJson(dynamicChoice) == dynamicBefore, "稳定化改写了旧动态选项");
        var frozen = script.legacyNodeIds;
        script.nodes = new List<DialogueNodeConfig> { c, a, b };
        DialogueFlow.Upgrade(script);
        Require(ReferenceEquals(frozen, script.legacyNodeIds) && DialogueFlow.LegacyNodeId(script, 0) == a.nodeId &&
            DialogueFlow.LegacyNodeId(script, 1) == b.nodeId && DialogueFlow.LegacyNodeId(script, 2) == c.nodeId,
            "重排后再次升级重建了永久映射");
        Require(DialogueFlow.ResolveChoice(script, fixedChoice) == 2, "重排后固定选项漂移");
        Require(DialogueFlow.ResolveChoice(script, dynamicChoice) == 0 && DialogueFlow.ResolveChoice(script, stableDynamic) == 0,
            "重排后旧动态/稳定动态选项漂移");
        Require(DialogueFlow.ResolveChoice(script, finish) == -1, "结束选项未返回 -1");
        var priority = new DialogueChoiceConfig { targetNodeId = b.nodeId, jumpToNode = 999 };
        Require(DialogueFlow.ResolveChoice(script, priority) == 2, "稳定 ID 未优先于旧下标");
        script.nodes.Remove(c);
        Require(DialogueFlow.ResolveChoice(script, dynamicChoice) == -2 && DialogueFlow.ResolveChoice(script, stableDynamic) == -2,
            "已删除动态目标必须返回 -2 而不是结束或其他节点");
        DialogueFlow.Upgrade(script);
        Require(ReferenceEquals(frozen, script.legacyNodeIds) && DialogueFlow.LegacyNodeId(script, 2) == c.nodeId,
            "删除后再次升级丢失墓碑映射");
        Require(DialogueFlow.ResolveChoice(script, fixedChoice) == 1, "删除无关目标影响固定选项");
        script.nodes.Remove(b);
        Require(DialogueFlow.ResolveChoice(script, fixedChoice) == -2, "已删除固定目标必须返回 -2");
        Require(DialogueFlow.Validate(script).Count > 0, "校验漏报悬空固定选项");
        string invalid = JsonUtility.ToJson(script);
        Throws<InvalidOperationException>(() => DialogueFlow.Upgrade(script), "悬空引用升级必须拒绝");
        Require(JsonUtility.ToJson(script) == invalid, "失败升级部分改写配置");
        foreach (int version in new[] { -1, DialogueFlow.CurrentVersion + 1 })
        {
            var unknown = new DialogueScriptConfig { schemaVersion = version };
            string snapshot = JsonUtility.ToJson(unknown);
            Require(DialogueFlow.Validate(unknown).Count > 0, "未知版本未报告错误 " + version);
            Throws<InvalidOperationException>(() => DialogueFlow.Upgrade(unknown), "拒绝升级未知版本 " + version);
            Throws<InvalidOperationException>(() => DialogueFlow.LegacyNodeId(unknown, 0), "拒绝解析未知版本 " + version);
            Require(JsonUtility.ToJson(unknown) == snapshot, "未知版本校验/升级改写配置");
        }
    }

    private static void VerifyTextRenderer()
    {
        const string rich = "<color=#FF0000>A</color> \n<color=#00FF00>B</color>\tC";
        var animated = TextTrack(rich);
        animated.ambientMotion = true;
        var writer = Writer(1, 2, true);
        writer.holdStart = true;
        var future = Writer(5, 1, false);
        future.charactersPerSecond = 1;
        var wave = Motion(DialogueClipEffect.TextWave, new Vector2(3, 7), 1);
        wave.duration = 12;
        wave.characterPhase = 0.4f;
        animated.clips.AddRange(new[] { writer, wave, future });
        var control = TextTrack(rich);
        var node = new DialogueNodeConfig { timeline = Timeline(12, animated, control) };
        string before = JsonUtility.ToJson(node);
        using (var stage = new DialoguePreviewStage(node))
        {
            var renderer = Renderer(stage);
            var label = Label(renderer, 0);
            var baseline = Label(renderer, 1);
            Require(label.font != null && label.font == baseline.font, "文本必须使用同一 fallbackFont");
            Require(!EditorUtility.IsPersistent(label.font) && !EditorUtility.IsPersistent(label.font.material) &&
                (label.font.hideFlags & HideFlags.DontSave) == HideFlags.DontSave, "预览字体/材质没有隔离");
            if (label.font.atlasPopulationMode != AtlasPopulationMode.Static)
                foreach (var atlas in label.font.atlasTextures)
                    Require(atlas == null || !EditorUtility.IsPersistent(atlas), "动态字体仍引用正式图集");
            Require(animated.font == null && control.font == null, "测试不应注入自制字体资源");
            Require(label.textInfo.characterCount == 6 && VisibleCount(label) == 3, "RichText tag/空白被计入可见字形");
            Require(Visible(label, 0).character == 'A' && Visible(label, 1).character == 'B' && Visible(label, 2).character == 'C',
                "fallbackFont 未正确解析测试字符");
            stage.Sample(0.5f, 0.25f);
            Require(Alpha(label, 0) == 0 && Alpha(label, 1) == 0 && Alpha(label, 2) == 0, "holdStart 未在 renderer 隐藏延迟文字");
            stage.Sample(1.25f, 0.25f);
            Require(renderer.IsTextRevealing(1.25f), "renderer 未报告正在显字");
            MeshGlyph(label, baseline, 0, new Vector2(5, 2), 0.75f, 0.5f, "首字打字机与氛围 wave 叠加");
            var sample = new MeshSnapshot(label);
            stage.Sample(2.75f, 0.25f);
            MeshGlyph(label, baseline, 2, new Vector2(2, -5) + WaveOffset(wave, 0.25f, 2), 0.75f, 0.5f,
                "空白/tag 不占 fit 字形进度");
            stage.Sample(3, 0.25f);
            Require(!renderer.IsTextRevealing(3), "renderer fit 末端未完成");
            for (int i = 0; i < 3; ++i)
                MeshGlyph(label, baseline, i, WaveOffset(wave, 0.25f, i), 1, 1, "fit 末端完整且保留 wave");
            stage.Sample(1.25f, 0.25f);
            sample.RequireEqual(label, "倒序采样不累计顶点变形");
            label.ForceMeshUpdate(true);
            sample.RequireEqual(label, "TMP 重建仍保持当前采样");
            renderer.CompleteText(1.25f);
            renderer.Sample(1.25f, 0.25f);
            Require(!renderer.IsTextRevealing(1.25f), "CompleteText 没有补完当前文字");
            for (int i = 0; i < 3; ++i)
                MeshGlyph(label, baseline, i, WaveOffset(wave, 0.25f, i), 1, 1, "CompleteText 保留波浪和富文本颜色");
            renderer.Sample(5.1f, 0.25f);
            Require(renderer.IsTextRevealing(5.1f) && Alpha(label, 2) == 0, "CompleteText 错误补完未来片段");
            renderer.Sample(6, 0.25f);
            Require(renderer.IsTextRevealing(6) && Alpha(label, 2) == 0, "renderer 自然字速在 clip 末端强制完成");
            renderer.CompleteText(6);
            renderer.Sample(6, 0.25f);
            Require(!renderer.IsTextRevealing(6) && Alpha(label, 2) == 255, "第二次 CompleteText 未补完当前片段");
            renderer.Sample(1.25f, 0.25f);
            Require(renderer.IsTextRevealing(1.25f), "倒退采样未重置补全文字状态");
            sample.RequireEqual(label, "补全文字后倒退恢复原始动画");
        }
        Require(JsonUtility.ToJson(node) == before, "预览/补全文字改写了原节点或曲线");
    }

    private static void VerifyMultipleMaterials()
    {
        // TMP 3.x splits at 16,383 visible quads. This forces real material/submesh routing
        // using only fallbackFont and ASCII, without creating/registering font/material assets.
        const int glyphs = 16384;
        var track = TextTrack("<color=#FF0000>" + new string('A', glyphs - 1) + "</color> \n<color=#00FF00>A</color>");
        track.size = new Vector2(1000000, 400);
        track.fontSize = 8;
        track.clips.Add(Writer(0, 2, true));
        var wave = Motion(DialogueClipEffect.TextWave, new Vector2(0, 5), 1);
        wave.characterPhase = 0.01f;
        track.clips.Add(wave);
        var node = new DialogueNodeConfig { timeline = Timeline(4, track) };
        string before = JsonUtility.ToJson(node);
        var materials = new HashSet<Material>();
        DialoguePreviewStage stage = null;
        TextMeshProUGUI label = null;
        try
        {
            stage = new DialoguePreviewStage(node);
            var renderer = Renderer(stage);
            label = Label(renderer, 0);
            RememberMaterials(label, materials);
            Require(label.font != null && !EditorUtility.IsPersistent(label.font), "多材质测试未隔离 fallbackFont");
            Require(label.textInfo.characterCount == glyphs + 2 && VisibleCount(label) == glyphs, "多材质解析误计 tag/空白");
            Require(label.textInfo.materialCount >= 2, "未真正生成多个 TMP 材质，不能视为多材质测试通过");
            var first = Visible(label, 0);
            var last = Visible(label, glyphs - 1);
            Require(first.materialReferenceIndex != last.materialReferenceIndex, "首尾字形未跨材质");
            Require(first.fontAsset == label.font && last.fontAsset == label.font, "多材质测试不应依赖另造字体");
            stage.Sample(1.75f, 1.75f);
            RememberMaterials(label, materials);
            Require(Alpha(label, 0) == 255 && Mathf.Abs(Alpha(label, glyphs - 1) - 128) <= 1,
                "跨材质末字没有按 fit 进度显字");
            Color32 lastColor = label.textInfo.meshInfo[last.materialReferenceIndex].colors32[last.vertexIndex];
            Require(lastColor.r == 0 && lastColor.g == 255 && lastColor.b == 0, "第二材质富文本颜色丢失");
            var sample = new MeshSnapshot(label);
            stage.Sample(1.8f, 1.8f);
            stage.Sample(1.75f, 1.75f);
            sample.RequireEqual(label, "多材质重复采样不得累计变形");
            label.ForceMeshUpdate(true);
            RememberMaterials(label, materials);
            sample.RequireEqual(label, "多材质 TMP 重建必须重放当前采样");
            stage.Sample(2, 2);
            Require(!renderer.IsTextRevealing(2) && Alpha(label, glyphs - 1) == 255, "多材质 fit 末端未完整");
            Require(JsonUtility.ToJson(node) == before, "多材质预览改写原配置");
        }
        finally
        {
            // TMP creates overflow material instances internally; clean those too, never assets.
            try { RememberMaterials(label, materials); }
            finally
            {
                try { stage?.Dispose(); }
                finally
                {
                    foreach (var material in materials)
                        if (material != null && !EditorUtility.IsPersistent(material)) Object.DestroyImmediate(material);
                }
            }
        }
    }

    private static void VerifyStageInheritance()
    {
        var actor = new DialogueTrackConfig
        {
            name = "Persistent", objectId = "actor", layeredEffects = true, ambientMotion = true,
            persistAcrossNodes = true, sprite = null, position = new Vector2(-999, -999),
            color = new Color(0.2f, 0.4f, 0.6f, 0.8f)
        };
        var move = Clip(DialogueClipEffect.Transform, 0, 2);
        move.fromPosition = new Vector2(10, 20);
        move.toPosition = new Vector2(90, 60);
        move.fromRotation = 10;
        move.toRotation = 50;
        move.toScale = new Vector2(2, 3);
        var fade = Clip(DialogueClipEffect.Fade, 0, 2);
        fade.fromOpacity = 0.2f;
        actor.clips.AddRange(new[] { move, fade, Motion(DialogueClipEffect.Shake, new Vector2(8, 4), 1) });
        actor.properties.Add(Property(DialogueProperty.PositionX, 30, 70, 2));
        var transient = new DialogueTrackConfig { name = "Transient", objectId = "temporary" };
        var original = new DialogueNodeConfig { timeline = Timeline(4, actor, transient) };
        var inherited = new DialogueNodeConfig { timeline = Timeline(4) };
        inherited.timeline.inheritStage = true;
        var replacement = new DialogueTrackConfig
        {
            name = "Replacement", objectId = "actor", layeredEffects = true, persistAcrossNodes = true,
            inheritPose = true, position = new Vector2(900, 800), rotation = 150,
            scale = new Vector2(9, 8), color = new Color(1, 0, 1, 0.1f)
        };
        var replaced = new DialogueNodeConfig { timeline = Timeline(4, replacement) };
        replaced.timeline.inheritStage = true;
        var cleared = new DialogueNodeConfig { timeline = Timeline(4) };
        string originalJson = JsonUtility.ToJson(original);
        string inheritedJson = JsonUtility.ToJson(inherited);
        string replacedJson = JsonUtility.ToJson(replaced);
        using (var stage = new DialoguePreviewStage(original))
        {
            var renderer = Renderer(stage);
            stage.Sample(0.5f, 0.25f);
            var oldRect = renderer.GetTrackRect(0);
            Require(oldRect != null && oldRect.gameObject.activeInHierarchy, "Sprite=null 仍应有可采样 RectTransform");
            RectPose(oldRect, new Vector2(48, 34), new Vector2(1.25f, 1.5f), 20, 0.32f, "当前姿态包含非零氛围震动");
            stage.Sample(0.5f, 0.75f);
            Near(oldRect.anchoredPosition, new Vector2(32, 26), "编排固定时氛围震动继续");
            stage.Sample(0.5f, 0.25f);
            stage.SetNode(inherited);
            Require(oldRect == null, "切节点未释放旧预览对象");
            var content = Content(renderer);
            Require(content.childCount == 1 && renderer.GetTrackRect(0) == null, "只继承持久对象且不冒充本节点 authored track");
            var carried = (RectTransform)content.GetChild(0);
            RectPose(carried, new Vector2(40, 30), new Vector2(1.25f, 1.5f), 20, 0.32f, "继承基础姿态而非烘焙 shake");
            stage.Sample(1, 0.25f);
            RectPose(carried, new Vector2(40, 30), new Vector2(1.25f, 1.5f), 20, 0.32f, "继承快照不继续旧动画");
            stage.SetNode(replaced);
            Require(Content(renderer).childCount == 1, "同 objectId 替换不应重复创建对象");
            RectPose(renderer.GetTrackRect(0), new Vector2(40, 30), new Vector2(1.25f, 1.5f), 20, 0.32f,
                "同 objectId 替换仍继承 pose 而不是自身初值");
            stage.SetNode(cleared);
            Require(Content(renderer).childCount == 0 && renderer.GetTrackRect(0) == null, "不继承节点必须清空舞台");
            stage.SetNode(inherited);
            Require(Content(renderer).childCount == 0, "清空后的持久对象不应复活");
        }
        Require(JsonUtility.ToJson(original) == originalJson && JsonUtility.ToJson(inherited) == inheritedJson &&
            JsonUtility.ToJson(replaced) == replacedJson, "跨节点继承/替换改写了源配置");
    }

    private static DialogueTimelineConfig Timeline(float duration, params DialogueTrackConfig[] tracks) =>
        new DialogueTimelineConfig { explicitDuration = true, duration = duration, tracks = new List<DialogueTrackConfig>(tracks) };

    private static DialogueClipConfig Clip(DialogueClipEffect effect, float start, float duration) =>
        new DialogueClipConfig { effect = effect, start = start, duration = duration, curve = AnimationCurve.Linear(0, 0, 1, 1) };

    private static DialogueClipConfig Motion(DialogueClipEffect effect, Vector2 amplitude, float frequency) =>
        new DialogueClipConfig { effect = effect, duration = 4, amplitude = amplitude, frequency = frequency,
            curve = AnimationCurve.Linear(0, 1, 1, 1) };

    private static DialoguePropertyTrack Property(DialogueProperty property, float from, float to, float end = 1) =>
        new DialoguePropertyTrack { property = property, keys = AnimationCurve.Linear(0, from, end, to) };

    private static DialogueTrackConfig TextTrack(string text) => new DialogueTrackConfig
    {
        type = DialogueTrackType.Text, layeredEffects = true, useNodeText = false, text = text,
        font = null, size = new Vector2(1600, 500), fontSize = 40
    };

    private static DialogueClipConfig Writer(float start, float duration, bool fit) => new DialogueClipConfig
    {
        effect = DialogueClipEffect.Typewriter, start = start, duration = duration, fitTextDuration = fit,
        charactersPerSecond = 2, characterDuration = 0.5f, characterOffset = new Vector2(4, -10),
        characterScale = AnimationCurve.Linear(0, 0.5f, 1, 1), characterOpacity = AnimationCurve.Linear(0, 0, 1, 1)
    };

    private static DialogueTimelineRenderer Renderer(DialoguePreviewStage stage)
    {
        var field = typeof(DialoguePreviewStage).GetField("renderer", BindingFlags.Instance | BindingFlags.NonPublic);
        Require(field != null, "找不到 PreviewStage.renderer，测试不能退化为模拟 renderer");
        var renderer = field.GetValue(stage) as DialogueTimelineRenderer;
        Require(renderer != null && renderer.Root != null, "隐藏预览没有真实 renderer");
        Require(EditorSceneManager.IsPreviewScene(renderer.Root.gameObject.scene), "renderer 不在隔离预览场景");
        return renderer;
    }

    private static TextMeshProUGUI Label(DialogueTimelineRenderer renderer, int index)
    {
        var rect = renderer.GetTrackRect(index);
        Require(rect != null, "缺少文本 RectTransform " + index);
        var label = rect.GetComponent<TextMeshProUGUI>();
        Require(label != null && label.textInfo != null, "没有真实 TMP 文本网格 " + index);
        return label;
    }

    private static RectTransform Content(DialogueTimelineRenderer renderer)
    {
        Require(renderer.Root.childCount == 1, "renderer 应仅包含一个 Content");
        var content = renderer.Root.GetChild(0) as RectTransform;
        Require(content != null, "Content 不是 RectTransform");
        return content;
    }

    private static int VisibleCount(TMP_Text label)
    {
        int count = 0;
        for (int i = 0; i < label.textInfo.characterCount; ++i)
            if (label.textInfo.characterInfo[i].isVisible) ++count;
        return count;
    }

    private static TMP_CharacterInfo Visible(TMP_Text label, int ordinal)
    {
        for (int i = 0; i < label.textInfo.characterCount; ++i)
        {
            var character = label.textInfo.characterInfo[i];
            if (character.isVisible && ordinal-- == 0) return character;
        }
        throw new InvalidOperationException(Prefix + section + "：缺少指定的可见字形");
    }

    private static byte Alpha(TMP_Text label, int ordinal)
    {
        var glyph = Visible(label, ordinal);
        return label.textInfo.meshInfo[glyph.materialReferenceIndex].colors32[glyph.vertexIndex].a;
    }

    private static Vector2 WaveOffset(DialogueClipConfig wave, float ambient, int index) =>
        wave.amplitude * Mathf.Sin(ambient * 2 * Mathf.PI * wave.frequency - index * wave.characterPhase);

    private static void MeshGlyph(TMP_Text label, TMP_Text baseline, int ordinal, Vector2 offset, float scale, float opacity, string message)
    {
        var glyph = Visible(label, ordinal);
        var original = Visible(baseline, ordinal);
        var actual = label.textInfo.meshInfo[glyph.materialReferenceIndex];
        var source = baseline.textInfo.meshInfo[original.materialReferenceIndex];
        Vector3 center = (source.vertices[original.vertexIndex] + source.vertices[original.vertexIndex + 2]) * 0.5f;
        bool positions = true, colors = true;
        for (int i = 0; i < 4; ++i)
        {
            Vector3 expected = center + (source.vertices[original.vertexIndex + i] - center) * scale + (Vector3)offset;
            positions &= Vector3.Distance(actual.vertices[glyph.vertexIndex + i], expected) < Epsilon;
            Color32 a = actual.colors32[glyph.vertexIndex + i], b = source.colors32[original.vertexIndex + i];
            colors &= a.r == b.r && a.g == b.g && a.b == b.b && Mathf.Abs(a.a - Mathf.RoundToInt(b.a * opacity)) <= 1;
        }
        Require(positions, message + "：四顶点位置/缩放");
        Require(colors, message + "：四顶点颜色/透明度");
    }

    private static void RememberMaterials(TMP_Text label, HashSet<Material> materials)
    {
        if (label == null) return;
        foreach (var material in label.fontSharedMaterials)
            if (material != null && !EditorUtility.IsPersistent(material)) materials.Add(material);
    }

    private sealed class MeshSnapshot
    {
        private readonly Vector3[][] vertices;
        private readonly Color32[][] colors;
        private readonly int[] counts;

        public MeshSnapshot(TMP_Text label)
        {
            int count = label.textInfo.materialCount;
            vertices = new Vector3[count][];
            colors = new Color32[count][];
            counts = new int[count];
            for (int i = 0; i < count; ++i)
            {
                var mesh = label.textInfo.meshInfo[i];
                vertices[i] = (Vector3[])mesh.vertices.Clone();
                colors[i] = (Color32[])mesh.colors32.Clone();
                counts[i] = mesh.vertexCount;
            }
        }

        public void RequireEqual(TMP_Text label, string message)
        {
            Require(label.textInfo.materialCount == counts.Length, message + "：材质数");
            for (int m = 0; m < counts.Length; ++m)
            {
                var mesh = label.textInfo.meshInfo[m];
                Require(mesh.vertexCount == counts[m], message + "：顶点数 " + m);
                bool sameVertices = true, sameColors = true;
                for (int i = 0; i < counts[m]; ++i)
                {
                    sameVertices &= Vector3.Distance(vertices[m][i], mesh.vertices[i]) < Epsilon;
                    sameColors &= colors[m][i].Equals(mesh.colors32[i]);
                }
                Require(sameVertices, message + "：顶点 " + m);
                Require(sameColors, message + "：颜色 " + m);
            }
        }
    }

    private static string SceneFingerprint()
    {
        var values = new List<string> { SceneManager.GetActiveScene().handle.ToString() };
        for (int i = 0; i < SceneManager.sceneCount; ++i)
        {
            var scene = SceneManager.GetSceneAt(i);
            var roots = new List<int>();
            if (scene.isLoaded)
                foreach (var root in scene.GetRootGameObjects()) roots.Add(root.GetInstanceID());
            roots.Sort();
            values.Add(scene.handle + ":" + scene.path + ":" + scene.isLoaded + ":" + scene.isDirty + ":" + string.Join(",", roots));
        }
        return string.Join("|", values);
    }

    private static void RectPose(RectTransform rect, Vector2 position, Vector2 scale, float rotation, float opacity, string message)
    {
        Require(rect != null, message + "：对象不存在");
        Near(rect.anchoredPosition, position, message + "：位置");
        Near((Vector2)rect.localScale, scale, message + "：缩放");
        Near(Mathf.DeltaAngle(rect.localEulerAngles.z, rotation), 0, message + "：旋转");
        var group = rect.GetComponent<CanvasGroup>();
        Require(group != null, message + "：缺少 CanvasGroup");
        Near(group.alpha, opacity, message + "：透明度");
    }

    private static void Pose(DialogueTrackPose actual, DialogueTrackPose expected, string message)
    {
        Near(actual.position, expected.position, message + "：位置");
        Near(actual.scale, expected.scale, message + "：缩放");
        Near(actual.rotation, expected.rotation, message + "：旋转");
        Near(actual.opacity, expected.opacity, message + "：透明度");
        Require(Mathf.Abs(actual.color.r - expected.color.r) < Epsilon && Mathf.Abs(actual.color.g - expected.color.g) < Epsilon &&
            Mathf.Abs(actual.color.b - expected.color.b) < Epsilon && Mathf.Abs(actual.color.a - expected.color.a) < Epsilon,
            message + "：颜色曲线");
    }

    private static void Glyph(DialogueGlyphPose actual, Vector2 offset, float scale, float opacity, string message)
    {
        Near(actual.offset, offset, message + "：offset");
        Near(actual.scale, scale, message + "：scale");
        Near(actual.opacity, opacity, message + "：opacity");
    }

    private static void Clock(DialoguePlaybackClock clock, float time, float ambient, bool waiting, bool complete, string message)
    {
        Near(clock.Time, time, message + "：Time");
        Near(clock.AmbientTime, ambient, message + "：AmbientTime");
        Require(clock.Waiting == waiting && clock.Complete == complete, message + "：等待/完成状态");
    }

    private static void Near(float actual, float expected, string message) =>
        Require(Mathf.Abs(actual - expected) < Epsilon, message + "；实际=" + actual + "，预期=" + expected);

    private static void Near(Vector2 actual, Vector2 expected, string message) =>
        Require(Vector2.Distance(actual, expected) < Epsilon, message + "；实际=" + actual + "，预期=" + expected);

    private static void Throws<T>(Action action, string message) where T : Exception
    {
        bool thrown = false;
        try { action(); }
        catch (T) { thrown = true; }
        Require(thrown, message);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(Prefix + "FAIL [" + section + "] 第 " + (assertions + 1) +
                " 项断言：" + message + "（此前通过 " + assertions + " 项）");
        ++assertions;
    }
}
