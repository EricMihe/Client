using System;
using System.Collections.Generic;
using TBGame;
using TMPro;
using UnityEditor;
using UnityEngine;

internal sealed partial class DialogueEditorView
{
    private void DrawProperties(Rect rect)
    {
        GUILayout.BeginArea(rect, EditorStyles.helpBox);
        propertyTab = GUILayout.Toolbar(propertyTab, new[] { "轨道", "片段", "节点", "属性" });
        propertiesScroll = EditorGUILayout.BeginScrollView(propertiesScroll);
        EditorGUIUtility.labelWidth = Mathf.Min(110, rect.width * 0.41f);
        serialized.Update();
        if (propertyTab == 2) DrawNodeProperties();
        else if (Node == null) EditorGUILayout.HelpBox("请先新增节点。", MessageType.Info);
        else if (!HasTracks)
        {
            EditorGUILayout.HelpBox("创建轨道后即可编排图片、对白和屏幕效果。", MessageType.Info);
            DrawNodeProperties();
        }
        else if (propertyTab == 0) DrawTrackProperties();
        else if (propertyTab == 3) DrawPropertyTracks();
        else using (new EditorGUI.DisabledScope(Track != null && Track.locked)) DrawClipProperties();
        DrawSandbox();
        ApplyProperties();
        EditorGUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    private void ApplyProperties()
    {
        if (serialized == null || !serialized.hasModifiedProperties) return;
        BeginEdit("编辑剧本属性与曲线");
        if (serialized.ApplyModifiedProperties()) MarkChanged();
    }

    private SerializedProperty NodeProperty => serialized.FindProperty("config.nodes").GetArrayElementAtIndex(nodeIndex);
    private SerializedProperty TrackProperty => NodeProperty.FindPropertyRelative("timeline.tracks").GetArrayElementAtIndex(trackIndex);
    private SerializedProperty ClipProperty => TrackProperty.FindPropertyRelative("clips").GetArrayElementAtIndex(clipIndex);

    private static void Field(SerializedProperty parent, string name, string label)
    {
        EditorGUILayout.PropertyField(parent.FindPropertyRelative(name), new GUIContent(label), true);
    }

    private static void EnumField(SerializedProperty parent, string name, string label, string[] names)
    {
        var property = parent.FindPropertyRelative(name);
        EditorGUI.BeginChangeCheck();
        int value = EditorGUILayout.Popup(label, property.enumValueIndex, names);
        if (EditorGUI.EndChangeCheck()) property.enumValueIndex = value;
    }

    private static void MinFloat(SerializedProperty parent, string name, string label, float min)
    {
        var property = parent.FindPropertyRelative(name);
        EditorGUI.BeginChangeCheck();
        float next = EditorGUILayout.FloatField(label, property.floatValue);
        if (EditorGUI.EndChangeCheck() && !float.IsNaN(next) && !float.IsInfinity(next)) property.floatValue = Mathf.Max(min, next);
    }

    private static void VectorField(SerializedProperty parent, string name, string label, bool positive = false)
    {
        var property = parent.FindPropertyRelative(name);
        EditorGUI.BeginChangeCheck();
        Vector2 next = EditorGUILayout.Vector2Field(label, property.vector2Value);
        if (EditorGUI.EndChangeCheck())
        {
            if (positive) next = new Vector2(Mathf.Max(1, next.x), Mathf.Max(1, next.y));
            property.vector2Value = next;
        }
    }

    private static void AssetField(SerializedProperty parent, string name, string label, Type type)
    {
        var property = parent.FindPropertyRelative(name);
        EditorGUI.BeginChangeCheck();
        var next = EditorGUILayout.ObjectField(label, property.objectReferenceValue, type, false);
        if (EditorGUI.EndChangeCheck()) property.objectReferenceValue = next;
    }

    private void DrawNodeProperties()
    {
        var config = serialized.FindProperty("config");
        if (asset.config == null)
        {
            EditorGUILayout.HelpBox("配置为空，请先新增节点。", MessageType.Info);
            return;
        }
        GUILayout.Label("剧本", EditorStyles.boldLabel);
        Field(config, "id", "剧本 ID");
        Field(config, "name", "剧本名称");
        EnumField(config, "timing", "演出时机", new[] { "大厅演出", "即时演出" });
        EditorGUILayout.HelpBox("分支按节点标识关联，重排不会改变目标；复制节点保留原分支目标。", MessageType.Info);
        DrawDiagnostics();
        if (Node == null) return;
        var node = NodeProperty;
        GUILayout.Label($"节点 [{nodeIndex}]", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("稳定 ID", DialogueFlow.NodeId(asset.config, nodeIndex) ?? "缺失");
        Field(node, "speakerName", "说话者姓名");
        GUILayout.Label("正文（对白轨道可直接引用）");
        var text = node.FindPropertyRelative("text");
        EditorGUI.BeginChangeCheck();
        string value = EditorGUILayout.TextArea(text.stringValue, GUILayout.MinHeight(80));
        if (EditorGUI.EndChangeCheck()) text.stringValue = value;
        Field(node, "bgm", "背景音乐名");
        Field(node, "sfx", "音效名");
        EditorGUILayout.HelpBox("音频与分支保留配置；编辑器不会播放音频或执行剧情。", MessageType.None);
        if (Timeline != null)
        {
            var timeline = node.FindPropertyRelative("timeline");
            GUILayout.Label("节点时间轴", EditorStyles.boldLabel);
            VectorField(timeline, "canvasSize", "参考画布", true);
            Field(timeline, "explicitDuration", "固定时长边界");
            MinFloat(timeline, "duration", timeline.FindPropertyRelative("explicitDuration").boolValue ? "总时长（秒）" : "最低时长（秒）", 0.1f);
            Field(timeline, "waitForInput", "结束等待点击");
            Field(timeline, "inheritStage", "继承前节点舞台");
            EditorGUILayout.LabelField("有效时长", Duration.ToString("0.00") + " 秒");
            if (Timeline.inheritStage && !sandboxHasStageHistory) EditorGUILayout.HelpBox("当前是单节点入口快照；从前一节点运行流程预演可验证继承。", MessageType.Warning);
            DrawWaitsAndAudio(timeline);
        }
        DrawChoices(node.FindPropertyRelative("choices"));
        if (!HasTracks)
        {
            if (GUILayout.Button("创建图片轨道")) ScheduleGUI(() => AddTrack(DialogueTrackType.Image));
            if (GUILayout.Button("创建对白轨道")) ScheduleGUI(() => AddTrack(DialogueTrackType.Text));
            if (GUILayout.Button("创建屏幕轨道")) ScheduleGUI(() => AddTrack(DialogueTrackType.Screen));
        }
    }

    private void DrawChoices(SerializedProperty choices)
    {
        GUILayout.Space(6);
        GUILayout.Label("选项分支", EditorStyles.boldLabel);
        for (int i = 0; i < choices.arraySize; i++)
        {
            var choice = choices.GetArrayElementAtIndex(i);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label($"选项 {i + 1}", EditorStyles.miniBoldLabel);
                Field(choice, "text", "选项文案");
                var jump = choice.FindPropertyRelative("jumpToNode");
                var target = choice.FindPropertyRelative("targetNodeId");
                var labels = new List<string> { "结束（-1 / 空 ID）" };
                for (int n = 0; n < asset.config.nodes.Count; ++n) labels.Add(NodeLabel(n));
                int resolved = DialogueFlow.ResolveChoice(asset.config, new DialogueChoiceConfig
                    { targetNodeId = target.stringValue, jumpToNode = jump.intValue });
                int selected = resolved + 1;
                if (resolved == -2) { selected = labels.Count; labels.Add("目标失效（保留，需修正）"); }
                EditorGUI.BeginChangeCheck();
                int next = EditorGUILayout.Popup("目标节点", selected, labels.ToArray());
                if (EditorGUI.EndChangeCheck() && next <= asset.config.nodes.Count)
                {
                    target.stringValue = StableReferences && next > 0 ? DialogueFlow.NodeId(asset.config, next - 1) : "";
                    jump.intValue = StableReferences ? -1 : next - 1;
                }
                if (resolved == -2) EditorGUILayout.HelpBox("目标失效，不能静默当作结束。", MessageType.Error);
                Field(choice, "reportCustomId", "业务上报 ID");
                Field(choice, "branchId", "分支标识 ID");
                int index = i;
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(i == 0))
                        if (GUILayout.Button("上移")) QueueArrayEdit(choices, array => array.MoveArrayElement(index, index - 1));
                    using (new EditorGUI.DisabledScope(i == choices.arraySize - 1))
                        if (GUILayout.Button("下移")) QueueArrayEdit(choices, array => array.MoveArrayElement(index, index + 1));
                    if (GUILayout.Button("删除")) QueueArrayEdit(choices, array => array.DeleteArrayElementAtIndex(index));
                }
            }
        }
        if (GUILayout.Button("+ 选项分支")) QueueArrayEdit(choices, array =>
        {
            int index = array.arraySize;
            array.InsertArrayElementAtIndex(index);
            var choice = array.GetArrayElementAtIndex(index);
            choice.FindPropertyRelative("text").stringValue = "新选项";
            choice.FindPropertyRelative("targetNodeId").stringValue = "";
            choice.FindPropertyRelative("jumpToNode").intValue = -1;
            choice.FindPropertyRelative("reportCustomId").intValue = 0;
            choice.FindPropertyRelative("branchId").intValue = 0;
        });
    }

    private void DrawTrackProperties()
    {
        if (Track == null) { EditorGUILayout.HelpBox("选择轨道，或用“+ 轨道”创建新轨道。", MessageType.Info); return; }
        var track = TrackProperty;
        Field(track, "locked", "锁定对象（仍播放）");
        using (new EditorGUI.DisabledScope(track.FindPropertyRelative("locked").boolValue))
        {
        Field(track, "name", "轨道名称");
        Field(track, "objectId", "舞台对象 ID");
        Field(track, "layeredEffects", "属性后叠加效果");
        Field(track, "ambientMotion", "氛围时钟动画");
        Field(track, "persistAcrossNodes", "跨节点保留对象");
        Field(track, "inheritPose", "继承同 ID 姿态");
        EditorGUILayout.HelpBox("跨节点继承使用相同对象 ID；修改 ID 会改变继承关联。同一节点不可重复。", MessageType.None);
        var type = track.FindPropertyRelative("type");
        EditorGUI.BeginChangeCheck();
        int nextType = EditorGUILayout.Popup("轨道类型", type.enumValueIndex, TrackNames);
        if (EditorGUI.EndChangeCheck())
        {
            bool compatible = true;
            if (Track.clips != null)
                foreach (var clip in Track.clips)
                    if (clip != null && !Allows((DialogueTrackType)nextType, clip.effect)) compatible = false;
            if (compatible) type.enumValueIndex = nextType;
            else EditorUtility.DisplayDialog("类型不兼容", "现有片段含该类型不支持的效果。请先删除 / 调整对应片段；不会自动丢弃原数据。", "确定");
        }
        Field(track, "muted", "配置禁用（正式生效）");
        var selectedType = (DialogueTrackType)type.enumValueIndex;
        if (selectedType == DialogueTrackType.Image)
        {
            AssetField(track, "sprite", "图片 Sprite", typeof(Sprite));
            EditorGUILayout.HelpBox("可从 Project 拖入任意 Sprite 资产，不限 Resources 路径。", MessageType.None);
        }
        else if (selectedType == DialogueTrackType.Text)
        {
            Field(track, "useNodeText", "使用节点姓名与正文");
            if (!track.FindPropertyRelative("useNodeText").boolValue)
            {
                GUILayout.Label("轨道文字");
                var text = track.FindPropertyRelative("text");
                EditorGUI.BeginChangeCheck();
                string value = EditorGUILayout.TextArea(text.stringValue, GUILayout.MinHeight(70));
                if (EditorGUI.EndChangeCheck()) text.stringValue = value;
            }
            AssetField(track, "font", "TMP 字体资产", typeof(TMP_FontAsset));
            MinFloat(track, "fontSize", "字号", 1);
            DrawAlignment(track.FindPropertyRelative("alignment"));
            EditorGUILayout.HelpBox("未指定字体时，优先使用 DialoguePanel 对白 / 全景文字字体，再使用 TMP 默认字体。", MessageType.None);
        }
        if (selectedType != DialogueTrackType.Screen)
        {
            GUILayout.Label("基础变换（画布中心为原点）", EditorStyles.boldLabel);
            VectorField(track, "position", "中心位置 X / Y");
            Field(track, "rotation", "Z 旋转（度）");
            VectorField(track, "scale", "缩放 X / Y");
            VectorField(track, "size", "尺寸 X / Y", true);
        }
        else EditorGUILayout.HelpBox("屏幕震动作用于整个舞台；同轨后片段优先，不同屏幕轨道的震动叠加。屏幕闪光覆盖画布，颜色用于闪光。", MessageType.Info);
        Field(track, "color", "颜色 / 基础透明度");
        EditorGUILayout.HelpBox("基础模式拖动只改基础位置；录制只插入当前帧 X/Y。变换片段可覆盖基础值；独立属性在属性页编辑。后方轨道显示在前。", MessageType.None);
        DrawRecordFields();
        if (GUILayout.Button("添加兼容预设")) { ApplyProperties(); ShowPresetMenu(); }
        if (GUILayout.Button("添加空白片段"))
        {
            ApplyProperties();
            ScheduleGUI(() => Mutate("添加动画片段", () =>
            {
                if (Track.locked) return;
                if (Track.clips == null) Track.clips = new List<DialogueClipConfig>();
                Track.clips.Add(new DialogueClipConfig
                {
                    id = NewId(),
                    name = Track.type == DialogueTrackType.Screen ? "屏幕震动" : "变换",
                    effect = Track.type == DialogueTrackType.Screen ? DialogueClipEffect.Shake : DialogueClipEffect.Transform,
                    start = SnapTime(time),
                    fromPosition = Track.position,
                    toPosition = Track.position,
                    fromRotation = Track.rotation,
                    toRotation = Track.rotation,
                    fromScale = Track.scale,
                    toScale = Track.scale
                });
                clipIndex = Track.clips.Count - 1;
                propertyTab = 1;
            }));
        }
        }
    }

    private static void DrawAlignment(SerializedProperty property)
    {
        var values = new[] { TextAlignmentOptions.TopLeft, TextAlignmentOptions.Top, TextAlignmentOptions.TopRight,
            TextAlignmentOptions.Left, TextAlignmentOptions.Center, TextAlignmentOptions.Right,
            TextAlignmentOptions.BottomLeft, TextAlignmentOptions.Bottom, TextAlignmentOptions.BottomRight };
        var labels = new List<string> { "左上", "中上", "右上", "左中", "居中", "右中", "左下", "中下", "右下" };
        int selected = Array.IndexOf(values, (TextAlignmentOptions)property.intValue);
        if (selected < 0) { selected = labels.Count; labels.Add("保留其他对齐（" + (TextAlignmentOptions)property.intValue + "）"); }
        EditorGUI.BeginChangeCheck();
        int next = EditorGUILayout.Popup("文字对齐", selected, labels.ToArray());
        if (EditorGUI.EndChangeCheck() && next < values.Length) property.intValue = (int)values[next];
    }

    private void DrawClipProperties()
    {
        if (Track?.clips != null && Track.clips.Count > 0)
        {
            var labels = new string[Track.clips.Count + 1];
            labels[0] = "请选择片段";
            for (int i = 0; i < Track.clips.Count; ++i)
                labels[i + 1] = $"{i + 1}. {Track.clips[i]?.name}";
            clipIndex = EditorGUILayout.Popup("选择片段（含重叠）", clipIndex + 1, labels) - 1;
        }
        if (Clip == null) { EditorGUILayout.HelpBox("在时间轴上选择片段。精确时间与曲线都可在这里调整。", MessageType.Info); return; }
        var clip = ClipProperty;
        Field(clip, "name", "片段名称");
        Field(clip, "enabled", "启用片段");
        var effect = clip.FindPropertyRelative("effect");
        var effects = new List<DialogueClipEffect>();
        var names = new List<string>();
        foreach (DialogueClipEffect candidate in Enum.GetValues(typeof(DialogueClipEffect)))
            if (Allows(Track.type, candidate)) { effects.Add(candidate); names.Add(EffectNames[(int)candidate]); }
        int current = effects.IndexOf((DialogueClipEffect)effect.enumValueIndex);
        if (current < 0)
        {
            EditorGUILayout.HelpBox("当前效果与轨道类型不匹配，请选择一个兼容效果。原参数保持不变。", MessageType.Warning);
            effects.Insert(0, (DialogueClipEffect)effect.enumValueIndex);
            names.Insert(0, "不兼容（保留）");
            current = 0;
        }
        EditorGUI.BeginChangeCheck();
        int next = EditorGUILayout.Popup("效果类型", current, names.ToArray());
        if (EditorGUI.EndChangeCheck()) effect.enumValueIndex = (int)effects[next];
        MinFloat(clip, "start", "开始时间（秒）", 0);
        MinFloat(clip, "duration", "时长（秒）", 0.01f);
        var selectedEffect = (DialogueClipEffect)effect.enumValueIndex;
        bool hold = selectedEffect == DialogueClipEffect.Transform || selectedEffect == DialogueClipEffect.Fade || selectedEffect == DialogueClipEffect.Typewriter;
        if (hold)
        {
            Field(clip, "holdStart", "开始前保持首值");
            Field(clip, "holdEnd", "结束后保持终值");
        }
        else EditorGUILayout.HelpBox("此效果只在片段时间范围内生效。", MessageType.None);
        if (Timeline.explicitDuration && Clip.start + Clip.duration > Duration)
            EditorGUILayout.HelpBox("片段越过固定结束边界；请手动调整片段或节点时长。", MessageType.Warning);
        CurveField(clip, "curve", selectedEffect == DialogueClipEffect.Typewriter ? "逐字时间进度曲线" : "进度 / 强度曲线");
        switch (selectedEffect)
        {
            case DialogueClipEffect.Transform:
                GUILayout.Label("绝对变换（覆盖轨道基础变换）", EditorStyles.boldLabel);
                VectorField(clip, "fromPosition", "起点中心位置");
                VectorField(clip, "toPosition", "终点中心位置");
                Field(clip, "fromRotation", "起点 Z 旋转");
                Field(clip, "toRotation", "终点 Z 旋转");
                VectorField(clip, "fromScale", "起点缩放");
                VectorField(clip, "toScale", "终点缩放");
                break;
            case DialogueClipEffect.Fade:
            case DialogueClipEffect.Flash:
                Field(clip, "fromOpacity", "起点透明度");
                Field(clip, "toOpacity", "终点透明度");
                break;
            case DialogueClipEffect.Shake:
            case DialogueClipEffect.TextWave:
                VectorField(clip, "amplitude", "振幅 X / Y");
                MinFloat(clip, "frequency", "频率（Hz）", 0);
                if (selectedEffect == DialogueClipEffect.TextWave) Field(clip, "characterPhase", "逐字相位差（弧度）");
                break;
            case DialogueClipEffect.Typewriter:
                Field(clip, "fitTextDuration", "全文适配片段时长");
                MinFloat(clip, "charactersPerSecond", "逐字速度（字/秒）", 0.1f);
                MinFloat(clip, "characterDuration", "单字浮出时长", 0.01f);
                VectorField(clip, "characterOffset", "单字初始偏移");
                CurveField(clip, "characterScale", "单字缩放曲线");
                CurveField(clip, "characterOpacity", "单字透明度曲线");
                if (GUILayout.Button("按当前文字长度适配片段时长"))
                {
                    string text = Track.useNodeText ? (Node.speakerName ?? "") + (Node.text ?? "") : Track.text;
                    clip.FindPropertyRelative("duration").floatValue = Mathf.Max(0.01f,
                        ((text?.Length ?? 0) + 2) / Mathf.Max(0.1f, clip.FindPropertyRelative("charactersPerSecond").floatValue) +
                        clip.FindPropertyRelative("characterDuration").floatValue);
                }
                break;
        }
        EditorGUILayout.HelpBox("曲线横轴为归一化时间。点击曲线打开 Unity 原生曲线编辑器，可增删关键点、调整切线。相同属性重叠时，列表靠后的片段优先。", MessageType.None);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("复制")) ScheduleGUI(DuplicateClip);
            if (GUILayout.Button("删除")) ScheduleGUI(DeleteClip);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(clipIndex == 0))
                if (GUILayout.Button("优先级前移")) ScheduleGUI(() => ReorderClip(-1));
            using (new EditorGUI.DisabledScope(clipIndex == Track.clips.Count - 1))
                if (GUILayout.Button("优先级后移")) ScheduleGUI(() => ReorderClip(1));
        }
    }

    private void ReorderClip(int delta)
    {
        if (Clip == null || Track.locked || clipIndex + delta < 0 || clipIndex + delta >= Track.clips.Count) return;
        ApplyProperties();
        Mutate("调整片段覆盖顺序", () =>
        {
            var clip = Clip;
            Track.clips.RemoveAt(clipIndex);
            clipIndex += delta;
            Track.clips.Insert(clipIndex, clip);
        });
    }

    private static void CurveField(SerializedProperty parent, string name, string label)
    {
        var property = parent.FindPropertyRelative(name);
        EditorGUILayout.PropertyField(property, new GUIContent(label), GUILayout.Height(36));
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("线性", EditorStyles.miniButton)) property.animationCurveValue = AnimationCurve.Linear(0, 0, 1, 1);
            if (GUILayout.Button("缓入", EditorStyles.miniButton)) property.animationCurveValue = new AnimationCurve(new Keyframe(0, 0, 0, 0), new Keyframe(1, 1, 2, 2));
            if (GUILayout.Button("缓出", EditorStyles.miniButton)) property.animationCurveValue = new AnimationCurve(new Keyframe(0, 0, 2, 2), new Keyframe(1, 1, 0, 0));
            if (GUILayout.Button("缓入缓出", EditorStyles.miniButton)) property.animationCurveValue = AnimationCurve.EaseInOut(0, 0, 1, 1);
        }
    }
}
