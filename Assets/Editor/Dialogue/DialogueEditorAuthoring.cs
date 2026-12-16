using System;
using System.Collections.Generic;
using TBGame;
using UnityEditor;
using UnityEngine;

internal sealed partial class DialogueEditorView
{
    private static readonly string[] PropertyNames = { "位置 X", "位置 Y", "旋转", "缩放 X", "缩放 Y", "透明度", "红色", "绿色", "蓝色" };
    private int selectedProperty = -1, selectedKey = -1, newProperty;
    private bool snap = true, sandbox, sandboxNavigating, sandboxEnded, sandboxHasStageHistory;
    private float snapStep = 0.1f;
    private readonly List<string> sandboxPath = new List<string>();
    private readonly Dictionary<DialogueProperty, float> recordValues = new Dictionary<DialogueProperty, float>();
    private DialogueTrackConfig recordTrack;
    private float recordTime = -1;
    private string sandboxError;
    private DialoguePropertyTrack SelectedProperty => Track?.properties != null && selectedProperty >= 0 &&
        selectedProperty < Track.properties.Count ? Track.properties[selectedProperty] : null;

    private static string NewId() => Guid.NewGuid().ToString("N");
    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private float SnapTime(float value) => Mathf.Max(0, snap ? Mathf.Round(value / Mathf.Max(0.001f, snapStep)) * snapStep : value);

    private static bool PropertyInUse(DialogueTrackConfig track, DialogueProperty property, int except = -1)
    {
        if (track.properties == null) return false;
        for (int i = 0; i < track.properties.Count; ++i)
            if (i != except && track.properties[i] != null && track.properties[i].enabled && track.properties[i].property == property) return true;
        return false;
    }

    private float CurrentPropertyValue(DialogueTrackConfig track, DialogueProperty property)
    {
        // Sample the authored pose without procedural shake: recording must not bake ambient offsets.
        var sample = new DialogueTrackConfig
        {
            position = track.position, rotation = track.rotation, scale = track.scale, color = track.color,
            type = track.type, layeredEffects = track.layeredEffects, properties = track.properties,
            clips = new List<DialogueClipConfig>()
        };
        if (track.clips != null)
            foreach (var clip in track.clips)
                if (clip != null && clip.effect != DialogueClipEffect.Shake) sample.clips.Add(clip);
        return DialogueTimelineEvaluator.PropertyValue(DialogueTimelineEvaluator.Evaluate(sample, time), property);
    }

    private static int KeyAtTime(AnimationCurve curve, float at, int except = -1)
    {
        for (int i = 0; i < curve.length; ++i)
            if (i != except && Mathf.Abs(curve[i].time - at) < 0.0001f) return i;
        return -1;
    }

    private static void SetPropertyKey(DialogueTrackConfig track, DialogueProperty property, float at, float value)
    {
        if (track.locked || !IsFinite(at) || !IsFinite(value)) return;
        if (track.properties == null) track.properties = new List<DialoguePropertyTrack>();
        DialoguePropertyTrack channel = null;
        foreach (var existing in track.properties)
            if (existing != null && existing.property == property && (channel == null || existing.enabled))
            { channel = existing; if (existing.enabled) break; }
        if (channel == null)
        {
            channel = new DialoguePropertyTrack { id = NewId(), property = property };
            track.properties.Add(channel);
        }
        channel.enabled = true;
        if (channel.keys == null) channel.keys = new AnimationCurve();
        at = Mathf.Max(0, at);
        int index = KeyAtTime(channel.keys, at);
        if (index >= 0)
        {
            var key = channel.keys[index];
            key.value = value;
            channel.keys.MoveKey(index, key);
        }
        else channel.keys.AddKey(new Keyframe(at, value));
    }

    private void DrawRecordFields()
    {
        if (Track == null || Track.type == DialogueTrackType.Screen) return;
        if (recordTrack != Track || !Mathf.Approximately(recordTime, time))
        {
            recordTrack = Track;
            recordTime = time;
            recordValues.Clear();
        }
        GUILayout.Label($"当前帧记录 · {time:0.000} 秒", EditorStyles.boldLabel);
        foreach (var property in new[] { DialogueProperty.Rotation, DialogueProperty.ScaleX, DialogueProperty.ScaleY })
        {
            if (!recordValues.ContainsKey(property)) recordValues[property] = CurrentPropertyValue(Track, property);
            using (new EditorGUILayout.HorizontalScope())
            {
                float value = EditorGUILayout.FloatField(PropertyNames[(int)property], recordValues[property]);
                if (IsFinite(value)) recordValues[property] = value;
                if (GUILayout.Button("记录", GUILayout.Width(42)))
                {
                    var channel = property;
                    float recorded = recordValues[property];
                    ApplyProperties();
                    ScheduleGUI(() => Mutate("在当前帧记录属性", () => SetPropertyKey(Track, channel, time, recorded)));
                }
            }
        }
        EditorGUILayout.HelpBox("“记录”仅写独立属性关键帧，不改基础值或变换片段。", MessageType.None);
    }

    private void DrawPropertyTracks()
    {
        if (Track == null) { EditorGUILayout.HelpBox("请选择一个对象轨道。", MessageType.Info); return; }
        EditorGUILayout.HelpBox("横轴：秒；纵轴：实际属性值。曲线可直接增删多关键帧、调整切线。同属性只能启用一条。", MessageType.Info);
        using (new EditorGUI.DisabledScope(Track.locked))
        {
            var list = TrackProperty.FindPropertyRelative("properties");
            for (int p = 0; p < list.arraySize; ++p)
            {
                var channel = list.GetArrayElementAtIndex(p);
                var kind = channel.FindPropertyRelative("property");
                var enabled = channel.FindPropertyRelative("enabled");
                if (kind == null || enabled == null) continue;
                int index = p;
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        bool nextEnabled = EditorGUILayout.Toggle(enabled.boolValue, GUILayout.Width(18));
                        int nextKind = EditorGUILayout.Popup(kind.enumValueIndex, PropertyNames);
                        if (nextEnabled != enabled.boolValue || nextKind != kind.enumValueIndex)
                        {
                            if (nextEnabled && PropertyInUse(Track, (DialogueProperty)nextKind, p))
                                EditorUtility.DisplayDialog("属性已启用", "请先禁用同名属性轨道，不能同时启用重复属性。", "确定");
                            else { enabled.boolValue = nextEnabled; kind.enumValueIndex = nextKind; }
                        }
                        if (GUILayout.Button(selectedProperty == p ? "已选" : "选择", GUILayout.Width(40)))
                        { selectedProperty = p; selectedKey = -1; }
                        if (GUILayout.Button("删", GUILayout.Width(25))) QueueArrayEdit(list, array => array.DeleteArrayElementAtIndex(index));
                    }
                    EnumField(channel, "before", "首帧之前", new[] { "基础值", "保持首值" });
                    EnumField(channel, "after", "末帧之后", new[] { "基础值", "保持末值" });
                    var curveProperty = channel.FindPropertyRelative("keys");
                    EditorGUI.BeginChangeCheck();
                    var curve = EditorGUILayout.CurveField("属性曲线（秒）", curveProperty.animationCurveValue,
                        GUILayout.Height(48));
                    if (EditorGUI.EndChangeCheck() && ValidCurve(curve)) curveProperty.animationCurveValue = curve;
                    if (selectedProperty == p) DrawKeyList(curveProperty);
                    if (GUILayout.Button($"在当前帧记录 {PropertyNames[kind.enumValueIndex]}"))
                    {
                        var property = (DialogueProperty)kind.enumValueIndex;
                        ApplyProperties();
                        float value = CurrentPropertyValue(Track, property);
                        ScheduleGUI(() => Mutate("记录属性关键帧", () => SetPropertyKey(Track, property, time, value)));
                    }
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                newProperty = EditorGUILayout.Popup(newProperty, PropertyNames);
                if (GUILayout.Button("+ 属性", GUILayout.Width(65)))
                {
                    ApplyProperties();
                    if (PropertyInUse(Track, (DialogueProperty)newProperty))
                        EditorUtility.DisplayDialog("属性已启用", "该属性已有启用轨道。请选择现有曲线编辑。", "确定");
                    else ScheduleGUI(() => Mutate("添加独立属性轨道", () =>
                    {
                        if (Track.properties == null) Track.properties = new List<DialoguePropertyTrack>();
                        Track.properties.Add(new DialoguePropertyTrack { id = NewId(), property = (DialogueProperty)newProperty });
                        selectedProperty = Track.properties.Count - 1;
                        selectedKey = -1;
                    }));
                }
            }
            DrawRecordFields();
        }
        if (Track.locked) EditorGUILayout.HelpBox("对象已锁定，请在轨道页解锁。锁定不影响播放。", MessageType.Warning);
    }

    private static bool ValidCurve(AnimationCurve curve)
    {
        if (curve == null) return true;
        foreach (var key in curve.keys) if (!IsFinite(key.time) || key.time < 0 || !IsFinite(key.value)) return false;
        return true;
    }

    private void DrawKeyList(SerializedProperty property)
    {
        var curve = property.animationCurveValue ?? new AnimationCurve();
        for (int k = 0; k < curve.length; ++k)
        {
            var key = curve[k];
            int index = k;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(selectedKey == k ? "◆" : "◇", GUILayout.Width(22))) { selectedKey = k; Seek(key.time); }
                EditorGUI.BeginChangeCheck();
                float at = EditorGUILayout.DelayedFloatField(key.time, GUILayout.MinWidth(45));
                float value = EditorGUILayout.DelayedFloatField(key.value, GUILayout.MinWidth(45));
                if (EditorGUI.EndChangeCheck() && IsFinite(at) && IsFinite(value))
                {
                    if (!Mathf.Approximately(at, key.time)) at = SnapTime(at);
                    if (KeyAtTime(curve, at, k) < 0)
                    {
                        string path = property.propertyPath;
                        ScheduleGUI(() => EditCurveKey(path, index, at, value, false));
                    }
                }
                if (GUILayout.Button("删", GUILayout.Width(25)))
                {
                    string path = property.propertyPath;
                    ScheduleGUI(() => EditCurveKey(path, index, 0, 0, true));
                }
            }
        }
        EditorGUILayout.LabelField("时间（秒） / 实际值；移动吸附，不合并重合帧", EditorStyles.miniLabel);
    }

    private void EditCurveKey(string path, int index, float at, float value, bool remove)
    {
        serialized.Update();
        var property = serialized.FindProperty(path);
        var curve = property?.animationCurveValue;
        if (Track == null || Track.locked || curve == null || index < 0 || index >= curve.length) return;
        if (remove) { curve.RemoveKey(index); selectedKey = -1; }
        else
        {
            if (KeyAtTime(curve, at, index) >= 0) return;
            var key = curve[index];
            key.time = at;
            key.value = value;
            selectedKey = curve.MoveKey(index, key);
        }
        property.animationCurveValue = curve;
        ApplyProperties();
    }

    private void QueueArrayEdit(SerializedProperty property, Action<SerializedProperty> action)
    {
        // propertyPath is stable through display-name renames and avoids stale array element handles.
        string path = property.propertyPath;
        ScheduleGUI(() =>
        {
            serialized.Update();
            var array = serialized.FindProperty(path);
            if (array == null) return;
            action(array);
            ApplyProperties();
            ValidateSelection();
        });
    }

    private void DrawWaitsAndAudio(SerializedProperty timeline)
    {
        GUILayout.Space(6);
        GUILayout.Label("等待标记", EditorStyles.boldLabel);
        var waits = timeline.FindPropertyRelative("waits");
        for (int i = 0; i < waits.arraySize; ++i)
        {
            int index = i;
            var wait = waits.GetArrayElementAtIndex(i);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                Field(wait, "id", "标记 ID");
                Field(wait, "name", "标记名称");
                MinFloat(wait, "time", "时间（秒）", 0);
                MinFloat(wait, "autoDelay", "自动阅读停留", 0);
                Field(wait, "waitForVoice", "自动继续前等配音");
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("定位")) Seek(wait.FindPropertyRelative("time").floatValue);
                    if (GUILayout.Button("删除等待")) QueueArrayEdit(waits, array => array.DeleteArrayElementAtIndex(index));
                }
            }
        }
        if (GUILayout.Button("+ 当前时间等待标记"))
        {
            ApplyProperties();
            ScheduleGUI(() => Mutate("添加等待标记", () =>
            {
                if (Timeline.waits == null) Timeline.waits = new List<DialogueWaitMarker>();
                Timeline.waits.Add(new DialogueWaitMarker { id = NewId(), time = SnapTime(time) });
            }));
        }
        GUILayout.Label("音频条（编辑器始终静音）", EditorStyles.boldLabel);
        var audio = timeline.FindPropertyRelative("audio");
        for (int i = 0; i < audio.arraySize; ++i)
        {
            int index = i;
            var item = audio.GetArrayElementAtIndex(i);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                Field(item, "id", "音频 ID");
                Field(item, "name", "名称");
                AssetField(item, "clip", "音频资产", typeof(AudioClip));
                EnumField(item, "kind", "用途", new[] { "配音", "音效", "环境声" });
                MinFloat(item, "start", "开始（秒）", 0);
                MinFloat(item, "duration", "持续（秒）", 0.01f);
                MinFloat(item, "offset", "源音频偏移（秒）", 0);
                Field(item, "volume", "音量");
                Field(item, "loop", "循环");
                CurveField(item, "volumeCurve", "音量包络（归一化）");
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("定位")) Seek(item.FindPropertyRelative("start").floatValue);
                    if (GUILayout.Button("删除音频")) QueueArrayEdit(audio, array => array.DeleteArrayElementAtIndex(index));
                }
            }
        }
        if (GUILayout.Button("+ 音频条"))
        {
            ApplyProperties();
            ScheduleGUI(() => Mutate("添加音频条", () =>
            {
                if (Timeline.audio == null) Timeline.audio = new List<DialogueAudioClipConfig>();
                Timeline.audio.Add(new DialogueAudioClipConfig { id = NewId(), start = SnapTime(time) });
            }));
        }
        EditorGUILayout.HelpBox("时间线标记 / 音频条可点击定位。拖动游标只 Seek、不播声音；配音等待仅保留配置，不模拟实际音频时长。", MessageType.None);
    }

    private void DrawDiagnostics()
    {
        if (asset.config == null) return;
        foreach (string error in DialogueFlow.Validate(asset.config)) EditorGUILayout.HelpBox(error, MessageType.Error);
        if (Timeline == null) return;
        var ids = new HashSet<string>();
        if (Timeline.tracks != null)
            foreach (var track in Timeline.tracks)
            {
                if (track == null) continue;
                if (!string.IsNullOrEmpty(track.objectId) && !ids.Add(track.objectId))
                    EditorGUILayout.HelpBox("重复舞台对象 ID：" + track.objectId, MessageType.Warning);
                var properties = new HashSet<DialogueProperty>();
                if (track.properties != null)
                    foreach (var channel in track.properties)
                    {
                        if (channel == null) continue;
                        if (channel.enabled && !properties.Add(channel.property))
                            EditorGUILayout.HelpBox(track.name + " 重复启用属性：" + PropertyNames[(int)channel.property], MessageType.Error);
                        if (Timeline.explicitDuration && channel.keys != null && channel.keys.length > 0 && channel.keys[channel.keys.length - 1].time > Duration)
                            EditorGUILayout.HelpBox(track.name + " 属性关键帧超出固定时长。", MessageType.Warning);
                    }
                if (Timeline.explicitDuration && track.clips != null)
                    foreach (var clip in track.clips)
                        if (clip != null && clip.start + clip.duration > Duration + 0.0001f)
                            EditorGUILayout.HelpBox(track.name + " / " + clip.name + " 超出固定时长；不自动延长或禁用。", MessageType.Warning);
            }
        if (Timeline.waits != null)
            foreach (var wait in Timeline.waits)
                if (wait != null && wait.time > Duration) EditorGUILayout.HelpBox("等待标记超出节点边界：" + wait.name, MessageType.Warning);
        if (Timeline.audio != null)
            foreach (var item in Timeline.audio)
            {
                if (item == null) continue;
                if (item.start + item.duration > Duration) EditorGUILayout.HelpBox("音频超出节点边界：" + item.name, MessageType.Warning);
                if (item.clip != null && item.offset >= item.clip.length) EditorGUILayout.HelpBox("音频裁剪起点超出源长度：" + item.name, MessageType.Warning);
            }
    }

    private void CollectExternalIncoming(string nodeId, List<string> incoming)
    {
        // Read-only validation for an explicit delete command, never part of sandbox playback.
        try
        {
            foreach (string guid in AssetDatabase.FindAssets("t:GameEventConfigSO", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var eventAsset = AssetDatabase.LoadAssetAtPath<GameEventConfigSO>(path);
                if (eventAsset?.config?.changes == null) continue;
                foreach (var change in eventAsset.config.changes)
                {
                    if (change == null || change.type != E_EventChangeType.AddScriptBranch || change.targetId != asset.config.id) continue;
                    string attached = !string.IsNullOrEmpty(change.scriptNodeId) ? change.scriptNodeId :
                        DialogueFlow.LegacyNodeId(asset.config, change.subTargetId);
                    if (attached == nodeId || (change.branch != null &&
                        (change.branch.targetNodeId == nodeId || DialogueFlow.ResolveChoice(asset.config, change.branch) == nodeIndex)))
                        incoming.Add("事件：" + path);
                }
            }
        }
        catch (Exception ex)
        {
            incoming.Add("外部引用检查未完成，已阻止删除：" + ex.Message);
        }
    }

    private void AddSandboxPath()
    {
        if (Node == null) return;
        if (sandboxPath.Count >= 64) sandboxPath.RemoveAt(0);
        sandboxPath.Add($"[{nodeIndex}] {DialogueFlow.NodeId(asset.config, nodeIndex)}");
    }

    private void SandboxNext()
    {
        if (Node?.choices != null && Node.choices.Count > 0) return;
        SandboxGoto(nodeIndex + 1 < (asset.config?.nodes?.Count ?? 0) ? nodeIndex + 1 : -1);
    }

    private void SandboxGoto(int target)
    {
        if (!sandbox) return;
        if (target < 0)
        {
            playing = false;
            clock.Paused = true;
            sandboxEnded = target == -1;
            sandboxError = target == -2 ? "固定分支目标失效，预演已停止；不会当作结束。" : null;
            return;
        }
        var previousStage = stage;
        if (previewDirty) { previousStage?.Dispose(); previousStage = null; }
        previousStage?.Sample(time, clock.AmbientTime);
        stage = null;
        sandboxNavigating = true;
        try
        {
            StopPreview();
            SelectNode(target);
            if (previousStage != null && HasPreview)
            {
                previousStage.SetNode(Node);
                stage = previousStage;
                previousStage = null;
                previewDirty = false;
                sandboxHasStageHistory = Timeline.inheritStage;
            }
        }
        finally { sandboxNavigating = false; previousStage?.Dispose(); }
        sandboxEnded = false;
        sandboxError = null;
        AddSandboxPath();
        playing = true;
        clockDirty = true;
        EnsureClock();
    }

    private void DrawSandbox()
    {
        if (!sandbox) return;
        GUILayout.Label("隔离流程预演", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("只模拟固定分支与顺序节点；不调用事件、运行管理器或存档。自动转移每个编辑器 Tick 最多一次。", MessageType.None);
        EditorGUILayout.SelectableLabel("路径（最近 64 项）：\n" + string.Join(" → ", sandboxPath),
            EditorStyles.wordWrappedMiniLabel, GUILayout.MinHeight(45));
        if (sandboxError != null) EditorGUILayout.HelpBox(sandboxError, MessageType.Error);
        if (sandboxEnded) EditorGUILayout.LabelField("预演已结束");
        using (new EditorGUI.DisabledScope(Node == null || !clock.Complete || clock.Waiting || sandboxEnded))
        {
            if (Node?.choices != null && Node.choices.Count > 0)
            {
                foreach (var choice in Node.choices)
                {
                    if (choice == null) continue;
                    var selected = choice;
                    if (GUILayout.Button("选择：" + choice.text))
                        ScheduleGUI(() => SandboxGoto(DialogueFlow.ResolveChoice(asset.config, selected)));
                }
            }
            else if (GUILayout.Button("继续到下一节点")) ScheduleGUI(SandboxNext);
        }
    }
}
