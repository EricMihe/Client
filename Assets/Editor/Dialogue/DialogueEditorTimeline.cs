using System;
using System.Collections.Generic;
using TBGame;
using UnityEditor;
using UnityEngine;

internal sealed partial class DialogueEditorView
{
    private float pixelsPerSecond = 90;
    private Vector2 timelineScroll;
    private int timelineDragControl, timelineUndoGroup = -1, dragMode;
    private float dragMouseX, dragStart, dragDuration;
    private DialogueClipConfig draggedClip;
    private DialogueTrackConfig draggedTrack;
    private DialoguePropertyTrack draggedProperty;
    private int draggedKey = -1;
    // View-session state only; the indices remain the sole property-editor selection.
    private readonly HashSet<DialogueClipConfig> timelineClipSelection = new HashSet<DialogueClipConfig>();
    private readonly HashSet<DialogueClipConfig> timelinePresentClips = new HashSet<DialogueClipConfig>();
    private readonly List<TimelineClipDragState> timelineClipDragStates = new List<TimelineClipDragState>();
    private DialogueNodeConfig timelineSelectionNode;
    private DialogueTimelineConfig timelineSelectionTimeline;
    private DialogueClipConfig timelineSelectionAnchor;
    private bool timelineDragChanged;

    private struct TimelineClipDragState
    {
        public DialogueClipConfig clip;
        public DialogueTrackConfig track;
        public float start;
    }

    private static readonly string[] TrackNames = { "图片", "文字", "屏幕" };
    private static readonly string[] EffectNames = { "变换", "透明度", "震动", "文字波浪", "逐字浮出", "闪光" };
    private static readonly string[] PresetNames = { "淡入", "淡出", "从左滑入", "从上滑入", "水平震动", "垂直震动", "文字波浪", "逐字显示", "逐字弹出", "全屏闪白", "全舞台震动" };

    private float ContentEnd()
    {
        float end = Duration;
        if (Timeline?.tracks != null)
            foreach (var track in Timeline.tracks)
            {
                if (track?.clips != null)
                    foreach (var clip in track.clips) if (clip != null) end = Mathf.Max(end, clip.start + clip.duration);
                if (track?.properties != null)
                    foreach (var channel in track.properties)
                        if (channel?.keys != null && channel.keys.length > 0) end = Mathf.Max(end, channel.keys[channel.keys.length - 1].time);
            }
        if (Timeline?.waits != null) foreach (var wait in Timeline.waits) if (wait != null) end = Mathf.Max(end, wait.time);
        if (Timeline?.audio != null) foreach (var audio in Timeline.audio) if (audio != null) end = Mathf.Max(end, audio.start + audio.duration);
        return IsFinite(end) ? end : Duration;
    }

    private void DrawTimeline(Rect rect)
    {
        PruneTimelineClipSelection();
        GUI.Box(rect, GUIContent.none);
        GUILayout.BeginArea(new Rect(rect.x + 3, rect.y + 3, rect.width - 6, 45));
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            GUILayout.Label("多轨时间轴", EditorStyles.boldLabel);
            if (GUILayout.Button("+ 轨道", EditorStyles.toolbarButton, GUILayout.Width(58))) ShowTrackMenu();
            using (new EditorGUI.DisabledScope(Track == null || Track.locked))
                if (GUILayout.Button("+ 预设", EditorStyles.toolbarButton, GUILayout.Width(58))) ShowPresetMenu();
            if (soloObjects.Count > 0 && GUILayout.Button("清独奏", EditorStyles.toolbarButton, GUILayout.Width(52)))
            { soloObjects.Clear(); stage?.SetSolo(soloObjects); repaint(); }
            GUILayout.FlexibleSpace();
            GUILayout.Label(new GUIContent($"已选 {timelineClipSelection.Count}",
                "亮色顶边为主选择，右侧只编辑该片段。Ctrl/Cmd 切换选择；Shift 按轨道顺序、轨内开始时间选范围；Ctrl/Cmd+Shift 追加范围。"), EditorStyles.miniLabel);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label("缩放", GUILayout.Width(28));
            pixelsPerSecond = GUILayout.HorizontalSlider(pixelsPerSecond, 10, 500, GUILayout.MinWidth(30));
            snap = GUILayout.Toggle(snap, "吸附", GUILayout.Width(46));
            float step = EditorGUILayout.FloatField(snapStep, GUILayout.Width(42));
            if (IsFinite(step)) snapStep = Mathf.Clamp(step, 0.001f, 60);
            GUILayout.Label("秒", GUILayout.Width(18));
        }
        GUILayout.EndArea();
        Rect viewport = new Rect(rect.x + 3, rect.y + 49, rect.width - 6, Mathf.Max(40, rect.height - 101));
        float gutter = Mathf.Min(170, viewport.width * 0.42f);
        float timeWidth = Mathf.Max(30, viewport.width - gutter - 18);
        float maxPixels = Mathf.Max(ContentEnd() + 2, (timelineScroll.x + timeWidth) / pixelsPerSecond) * pixelsPerSecond;
        int count = Timeline?.tracks?.Count ?? 0;
        float height = 51 + (Timeline?.audio?.Count ?? 0) * 26;
        for (int i = 0; i < count; ++i) height += 64 + (Timeline.tracks[i]?.properties?.Count ?? 0) * 24;
        Rect content = new Rect(0, 0, viewport.width - 18, Mathf.Max(viewport.height - 1, height));
        Vector2 scroll = GUI.BeginScrollView(viewport, new Vector2(0, timelineScroll.y), content);
        timelineScroll.y = scroll.y;
        GUI.Label(new Rect(3, 2, gutter - 6, 22), "独奏仅预览 / 禁用写配置", EditorStyles.miniLabel);
        GUI.BeginGroup(new Rect(gutter, 0, timeWidth, 25));
        DrawRuler(new Rect(0, 0, timeWidth, 25));
        GUI.EndGroup();
        float y = 25;
        GUI.Label(new Rect(3, y, gutter - 6, 24), "等待标记", EditorStyles.miniLabel);
        GUI.BeginGroup(new Rect(gutter, y, timeWidth, 25));
        DrawWaitRow(new Rect(0, 0, timeWidth, 25));
        GUI.EndGroup();
        y += 26;
        if (Timeline?.audio != null)
            for (int a = 0; a < Timeline.audio.Count; ++a)
            {
                var audio = Timeline.audio[a];
                GUI.Label(new Rect(3, y, gutter - 6, 24), "音频 · " + audio?.name, EditorStyles.miniLabel);
                GUI.BeginGroup(new Rect(gutter, y, timeWidth, 25));
                DrawAudioRow(new Rect(0, 0, timeWidth, 25), audio);
                GUI.EndGroup();
                y += 26;
            }
        for (int i = 0; i < count; ++i)
        {
            var track = Timeline.tracks[i];
            if (track == null) { y += 64; continue; }
            DrawTrackHeader(new Rect(0, y, gutter - 3, 63), track, i);
            GUI.BeginGroup(new Rect(gutter, y, timeWidth, 63));
            DrawClipRow(new Rect(0, 0, timeWidth, 63), track, i);
            GUI.EndGroup();
            y += 64;
            if (track.properties == null) continue;
            for (int p = 0; p < track.properties.Count; ++p)
            {
                var channel = track.properties[p];
                if (channel != null)
                {
                    if (GUI.Button(new Rect(10, y, gutter - 13, 23), PropertyNames[(int)channel.property] + (channel.enabled ? "" : "（禁用）"), EditorStyles.miniButton))
                    { trackIndex = i; selectedProperty = p; selectedKey = clipIndex = -1; propertyTab = 3; }
                    GUI.BeginGroup(new Rect(gutter, y, timeWidth, 23));
                    DrawKeyRow(new Rect(0, 0, timeWidth, 23), track, i, channel, p);
                    GUI.EndGroup();
                }
                y += 24;
            }
        }
        GUI.EndScrollView();
        timelineScroll.x = GUI.HorizontalScrollbar(new Rect(rect.x + gutter + 3, rect.yMax - 49, timeWidth, 15),
            timelineScroll.x, timeWidth, 0, Mathf.Max(timeWidth, maxPixels));
        GUI.Label(new Rect(rect.x + 5, rect.yMax - 33, rect.width - 10, 16),
            "Ctrl/Cmd 点选 · Shift 范围 · 多选仅水平平移", EditorStyles.miniLabel);
        GUI.Label(new Rect(rect.x + 5, rect.yMax - 17, rect.width - 10, 16),
            "单选两端调时长 · 含锁定轨禁止拖动 · Esc 取消", EditorStyles.miniLabel);
        HandleTimelineDrag();
    }

    private void PruneTimelineClipSelection()
    {
        if (timelineSelectionNode != Node || timelineSelectionTimeline != Timeline)
        {
            ReleaseTimelineDrag();
            timelineClipSelection.Clear();
            timelineSelectionAnchor = null;
            timelineSelectionNode = Node;
            timelineSelectionTimeline = Timeline;
        }
        timelinePresentClips.Clear();
        if (Timeline?.tracks != null)
            foreach (var track in Timeline.tracks)
                if (track?.clips != null)
                    foreach (var clip in track.clips)
                        if (clip != null) timelinePresentClips.Add(clip);
        timelineClipSelection.IntersectWith(timelinePresentClips);
        if (timelineSelectionAnchor != null && !timelinePresentClips.Contains(timelineSelectionAnchor))
            timelineSelectionAnchor = null;

        // Property popups, preview clicks and structural edits also change the primary indices.
        var primary = Clip;
        if (primary == null)
        {
            timelineClipSelection.Clear();
            timelineSelectionAnchor = null;
        }
        else if (!timelineClipSelection.Contains(primary))
        {
            timelineClipSelection.Clear();
            timelineClipSelection.Add(primary);
            timelineSelectionAnchor = primary;
        }
    }

    private void SetTimelinePrimaryClip(DialogueClipConfig primary)
    {
        clipIndex = selectedProperty = selectedKey = -1;
        propertyTab = 0;
        if (Timeline?.tracks == null) return;
        for (int t = 0; t < Timeline.tracks.Count; ++t)
        {
            var clips = Timeline.tracks[t]?.clips;
            if (clips == null) continue;
            for (int c = 0; c < clips.Count; ++c)
                if (clips[c] != null && (primary != null ? clips[c] == primary : timelineClipSelection.Contains(clips[c])))
                {
                    trackIndex = t;
                    clipIndex = c;
                    propertyTab = 1;
                    return;
                }
        }
    }

    private void SelectTimelineClip(DialogueClipConfig clip, bool toggle, bool range)
    {
        var primary = Clip;
        if (range)
        {
            // Deterministic visual order: track order, then start time, then overlap priority.
            var ordered = new List<DialogueClipConfig>();
            foreach (var track in Timeline.tracks)
            {
                if (track?.clips == null) continue;
                int first = ordered.Count;
                foreach (var candidate in track.clips) if (candidate != null) ordered.Add(candidate);
                ordered.Sort(first, ordered.Count - first, Comparer<DialogueClipConfig>.Create((a, b) =>
                {
                    int timeOrder = a.start.CompareTo(b.start);
                    return timeOrder != 0 ? timeOrder : track.clips.IndexOf(a).CompareTo(track.clips.IndexOf(b));
                }));
            }
            int anchor = timelineSelectionAnchor == null ? -1 : ordered.IndexOf(timelineSelectionAnchor);
            int end = ordered.IndexOf(clip);
            if (anchor < 0) { anchor = end; timelineSelectionAnchor = clip; }
            if (!toggle) timelineClipSelection.Clear();
            for (int i = Mathf.Min(anchor, end); i <= Mathf.Max(anchor, end); ++i)
                timelineClipSelection.Add(ordered[i]);
        }
        else
        {
            timelineSelectionAnchor = clip;
            if (toggle && timelineClipSelection.Remove(clip))
            {
                SetTimelinePrimaryClip(primary != clip && timelineClipSelection.Contains(primary) ? primary : null);
                return;
            }
            // Clicking an already selected member keeps the group available for dragging.
            if (!toggle && !timelineClipSelection.Contains(clip)) timelineClipSelection.Clear();
            timelineClipSelection.Add(clip);
        }
        SetTimelinePrimaryClip(clip);
    }

    private bool CanDragTimelineClipSelection()
    {
        if (timelineClipSelection.Count == 0 || Timeline?.tracks == null) return false;
        foreach (var track in Timeline.tracks)
            if (track?.clips != null && track.locked)
                foreach (var clip in track.clips)
                    if (clip != null && timelineClipSelection.Contains(clip)) return false;
        return true;
    }

    private void DrawRuler(Rect rect)
    {
        EditorGUI.DrawRect(rect, new Color(0.12f, 0.13f, 0.15f));
        float step = pixelsPerSecond >= 200 ? 0.25f : pixelsPerSecond >= 70 ? 1 : pixelsPerSecond >= 25 ? 2 : 5;
        float first = Mathf.Floor(timelineScroll.x / pixelsPerSecond / step) * step;
        int ticks = Mathf.Min(512, Mathf.CeilToInt(rect.width / pixelsPerSecond / step) + 2);
        for (int tick = 0; tick < ticks; ++tick)
        {
            float second = first + tick * step;
            float x = second * pixelsPerSecond - timelineScroll.x;
            EditorGUI.DrawRect(new Rect(x, 15, 1, 10), Color.gray);
            GUI.Label(new Rect(x + 2, 0, 60, 17), second.ToString("0.##") + " 秒", EditorStyles.miniLabel);
        }
        DrawPlayhead(rect.height);
        Event evt = Event.current;
        int id = GUIUtility.GetControlID("VNRuler".GetHashCode(), FocusType.Passive);
        if (evt.type == EventType.MouseDown && evt.button == 0 && rect.Contains(evt.mousePosition))
        {
            ReleaseDrag();
            Seek(SnapTime((evt.mousePosition.x + timelineScroll.x) / pixelsPerSecond));
            timelineDragControl = id;
            dragMode = 3;
            GUIUtility.hotControl = id;
            dragMouseX = GUIUtility.GUIToScreenPoint(evt.mousePosition).x;
            dragStart = time;
            evt.Use();
        }
    }

    private void DrawPlayhead(float height)
    {
        float boundary = Duration * pixelsPerSecond - timelineScroll.x;
        EditorGUI.DrawRect(new Rect(boundary, 0, 1, height), new Color(0.85f, 0.6f, 0.1f));
        float x = time * pixelsPerSecond - timelineScroll.x;
        EditorGUI.DrawRect(new Rect(x, 0, 2, height), new Color(1, 0.38f, 0.22f));
    }

    private void DrawTrackHeader(Rect rect, DialogueTrackConfig track, int index)
    {
        EditorGUI.DrawRect(rect, trackIndex == index ? new Color(0.20f, 0.31f, 0.42f) : new Color(0.18f, 0.19f, 0.21f));
        if (GUI.Button(new Rect(rect.x + 2, rect.y + 2, rect.width - 4, 20),
            $"{index + 1}. {track.name} [{TrackNames[(int)track.type]}]", EditorStyles.miniButton))
        { trackIndex = index; clipIndex = selectedProperty = selectedKey = -1; propertyTab = 0; repaint(); }
        using (new EditorGUI.DisabledScope(track.locked))
        {
            bool muted = GUI.Toggle(new Rect(rect.x + 3, rect.y + 24, 49, 18), track.muted, "禁用");
            if (muted != track.muted) ScheduleGUI(() => Mutate("切换配置禁用", () => track.muted = muted));
        }
        using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(track.objectId)))
        {
            bool solo = GUI.Toggle(new Rect(rect.x + 54, rect.y + 24, 55, 18), soloObjects.Contains(track.objectId ?? ""),
                new GUIContent("独奏", "仅此视图预览；需要有效的对象 ID"));
            if (solo != soloObjects.Contains(track.objectId ?? ""))
            {
                if (solo) soloObjects.Add(track.objectId); else soloObjects.Remove(track.objectId);
                stage?.SetSolo(soloObjects);
                repaint();
            }
        }
        bool locked = GUI.Toggle(new Rect(rect.x + 3, rect.y + 44, 49, 18), track.locked, "锁定");
        if (locked != track.locked) ScheduleGUI(() => Mutate("切换对象锁定", () => track.locked = locked));
        float x = rect.xMax - 80;
        using (new EditorGUI.DisabledScope(track.locked))
        {
            using (new EditorGUI.DisabledScope(index == 0 || Timeline.tracks[index - 1]?.locked == true))
                if (GUI.Button(new Rect(x, rect.y + 44, 24, 18), "↑")) ScheduleGUI(() => MoveTrack(index, -1));
            using (new EditorGUI.DisabledScope(index == Timeline.tracks.Count - 1 || Timeline.tracks[index + 1]?.locked == true))
                if (GUI.Button(new Rect(x + 26, rect.y + 44, 24, 18), "↓")) ScheduleGUI(() => MoveTrack(index, 1));
            if (GUI.Button(new Rect(x + 52, rect.y + 44, 26, 18), "删")) ScheduleGUI(() => RemoveTrack(index));
        }
    }

    private Rect ClipRect(DialogueClipConfig clip, float height) =>
        new Rect(clip.start * pixelsPerSecond - timelineScroll.x, 7, Mathf.Max(7, clip.duration * pixelsPerSecond), height - 14);

    private void DrawClipRow(Rect rect, DialogueTrackConfig track, int index)
    {
        EditorGUI.DrawRect(rect, index % 2 == 0 ? new Color(0.115f, 0.125f, 0.145f) : new Color(0.14f, 0.15f, 0.17f));
        if (track.clips != null)
            for (int c = 0; c < track.clips.Count; ++c)
            {
                var clip = track.clips[c];
                if (clip == null) continue;
                Rect clipRect = ClipRect(clip, rect.height);
                if (clipRect.xMax < 0 || clipRect.xMin > rect.width) continue;
                bool primary = trackIndex == index && clipIndex == c;
                bool selected = timelineClipSelection.Contains(clip);
                bool groupMove = selected && timelineClipSelection.Count > 1;
                Color color = track.type == DialogueTrackType.Text ? new Color(0.22f, 0.47f, 0.35f) :
                    track.type == DialogueTrackType.Screen ? new Color(0.50f, 0.29f, 0.44f) : new Color(0.22f, 0.39f, 0.58f);
                if (track.muted || !clip.enabled) color *= 0.5f;
                if (selected) color = Color.Lerp(color, Color.white, 0.3f);
                EditorGUI.DrawRect(clipRect, color);
                if (!groupMove)
                {
                    EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, 3, clipRect.height), Color.gray);
                    EditorGUI.DrawRect(new Rect(clipRect.xMax - 3, clipRect.y, 3, clipRect.height), Color.gray);
                }
                if (primary) EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, clipRect.width, 2), new Color(1, 0.75f, 0.3f));
                if (Timeline.explicitDuration && clip.start + clip.duration > Duration)
                    EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.yMax - 3, clipRect.width, 3), new Color(1, 0.35f, 0.2f));
                if (clipRect.width > 30) GUI.Label(clipRect, new GUIContent(" " + clip.name,
                    $"{EffectNames[(int)clip.effect]}  起始 {clip.start:0.00} 秒 / 时长 {clip.duration:0.00} 秒"), EditorStyles.whiteMiniLabel);
                if (!track.locked && (!groupMove || CanDragTimelineClipSelection()))
                {
                    if (groupMove) EditorGUIUtility.AddCursorRect(clipRect, MouseCursor.MoveArrow);
                    else
                    {
                        EditorGUIUtility.AddCursorRect(new Rect(clipRect.x, clipRect.y, 6, clipRect.height), MouseCursor.ResizeHorizontal);
                        EditorGUIUtility.AddCursorRect(new Rect(clipRect.xMax - 6, clipRect.y, 6, clipRect.height), MouseCursor.ResizeHorizontal);
                    }
                }
            }
        DrawPlayhead(rect.height);
        Event evt = Event.current;
        int id = GUIUtility.GetControlID("VNClipDrag".GetHashCode() + index, FocusType.Passive);
        if (((evt.type == EventType.MouseDown && evt.button == 0) || evt.type == EventType.ContextClick) &&
            GUIUtility.hotControl == 0 && rect.Contains(evt.mousePosition))
        {
            int hit = -1;
            if (track.clips != null)
                for (int c = track.clips.Count - 1; c >= 0; --c)
                    if (track.clips[c] != null && ClipRect(track.clips[c], rect.height).Contains(evt.mousePosition)) { hit = c; break; }
            bool context = evt.type == EventType.ContextClick;
            bool toggle = !context && (evt.control || evt.command);
            bool range = !context && evt.shift;
            GUIUtility.keyboardControl = 0;
            if (hit >= 0)
            {
                var clip = track.clips[hit];
                SelectTimelineClip(clip, toggle, range);
                if (!context && !toggle && !range && CanDragTimelineClipSelection())
                {
                    BeginTimelineDrag(id, "调整动画片段时间");
                    draggedTrack = track;
                    draggedClip = clip;
                    Rect clipRect = ClipRect(clip, rect.height);
                    dragMode = timelineClipSelection.Count > 1 ? 0 :
                        evt.mousePosition.x <= clipRect.x + 6 ? -1 : evt.mousePosition.x >= clipRect.xMax - 6 ? 1 : 0;
                    dragStart = clip.start;
                    dragDuration = clip.duration;
                    foreach (var owner in Timeline.tracks)
                        if (owner?.clips != null)
                            foreach (var member in owner.clips)
                                if (member != null && timelineClipSelection.Contains(member))
                                    timelineClipDragStates.Add(new TimelineClipDragState { clip = member, track = owner, start = member.start });
                }
            }
            else if (!toggle && !range)
            {
                timelineClipSelection.Clear();
                timelineSelectionAnchor = null;
                trackIndex = index;
                clipIndex = selectedProperty = selectedKey = -1;
                propertyTab = 0;
            }
            if (context && !track.locked) ShowClipMenu();
            evt.Use();
            repaint();
        }
    }

    private void DrawKeyRow(Rect rect, DialogueTrackConfig track, int trackAt, DialoguePropertyTrack channel, int propertyAt)
    {
        EditorGUI.DrawRect(rect, new Color(0.11f, 0.13f, 0.16f));
        Event evt = Event.current;
        int id = GUIUtility.GetControlID("VNKeyDrag".GetHashCode() + trackAt * 397 + propertyAt, FocusType.Passive);
        if (channel.keys != null)
            for (int k = channel.keys.length - 1; k >= 0; --k)
            {
                var key = channel.keys[k];
                float x = key.time * pixelsPerSecond - timelineScroll.x;
                var hit = new Rect(x - 7, 3, 14, 18);
                if (hit.xMax < 0 || hit.x > rect.width) continue;
                bool selected = trackIndex == trackAt && selectedProperty == propertyAt && selectedKey == k;
                Color old = GUI.color;
                GUI.color = selected ? new Color(1, 0.65f, 0.2f) : channel.enabled ? Color.white : Color.gray;
                GUI.Label(hit, new GUIContent("◆", $"{key.time:0.000} 秒 / {key.value:0.###}"));
                GUI.color = old;
                if (evt.type == EventType.MouseDown && evt.button == 0 && hit.Contains(evt.mousePosition))
                {
                    trackIndex = trackAt;
                    selectedProperty = propertyAt;
                    selectedKey = k;
                    clipIndex = -1;
                    propertyTab = 3;
                    Seek(key.time);
                    if (!track.locked)
                    {
                        BeginTimelineDrag(id, "移动属性关键帧");
                        dragMode = 4;
                        draggedTrack = track;
                        draggedProperty = channel;
                        draggedKey = k;
                        dragStart = key.time;
                    }
                    evt.Use();
                }
            }
        DrawPlayhead(rect.height);
    }

    private void DrawWaitRow(Rect rect)
    {
        EditorGUI.DrawRect(rect, new Color(0.16f, 0.14f, 0.09f));
        if (Timeline?.waits != null)
            foreach (var marker in Timeline.waits)
            {
                if (marker == null) continue;
                float x = marker.time * pixelsPerSecond - timelineScroll.x;
                if (GUI.Button(new Rect(x - 5, 2, 65, 21), new GUIContent("◆ " + marker.name, $"等待 {marker.time:0.000} 秒"), EditorStyles.miniButton))
                { propertyTab = 2; Seek(marker.time); }
            }
        DrawPlayhead(rect.height);
    }

    private void DrawAudioRow(Rect rect, DialogueAudioClipConfig audio)
    {
        EditorGUI.DrawRect(rect, new Color(0.12f, 0.16f, 0.15f));
        if (audio != null)
        {
            var bar = new Rect(audio.start * pixelsPerSecond - timelineScroll.x, 2, Mathf.Max(12, audio.duration * pixelsPerSecond), 21);
            if (GUI.Button(bar, new GUIContent(audio.name, "点击定位；编辑器静音"), EditorStyles.miniButton))
            { propertyTab = 2; Seek(audio.start); }
        }
        DrawPlayhead(rect.height);
    }

    private void BeginTimelineDrag(int id, string label)
    {
        ReleaseDrag();
        EndEdit();
        Seek(time);
        dragMouseX = GUIUtility.GUIToScreenPoint(Event.current.mousePosition).x;
        timelineDragControl = id;
        GUIUtility.keyboardControl = 0;
        GUIUtility.hotControl = id;
        Undo.IncrementCurrentGroup();
        timelineUndoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(label);
    }

    private bool CanApplyTimelineClipDrag()
    {
        if (Timeline?.tracks == null || timelineClipDragStates.Count == 0) return false;
        foreach (var state in timelineClipDragStates)
            if (state.track.locked || !Timeline.tracks.Contains(state.track) ||
                state.track.clips == null || !state.track.clips.Contains(state.clip)) return false;
        return true;
    }

    private void MoveTimelineClipSelection(float mouseDelta)
    {
        // Snap only the primary, then clamp the common delta, never individual members.
        float delta = SnapTime(dragStart + mouseDelta) - dragStart;
        foreach (var state in timelineClipDragStates) delta = Mathf.Max(delta, -state.start);
        if (!IsFinite(delta)) return;
        bool changed = false;
        foreach (var state in timelineClipDragStates)
            if (state.clip.start != state.start + delta) { changed = true; break; }
        if (!changed) return;
        Mutate("调整动画片段时间", () =>
        {
            timelineDragChanged = true;
            foreach (var state in timelineClipDragStates) state.clip.start = state.start + delta;
        });
    }

    private void HandleTimelineDrag()
    {
        Event evt = Event.current;
        if (timelineDragControl == 0) return;
        if (GUIUtility.hotControl != timelineDragControl)
        {
            ReleaseTimelineDrag();
            return;
        }
        if (evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Escape)
        {
            evt.Use();
            CancelTimelineDrag();
            return;
        }
        if (draggedClip != null && !CanApplyTimelineClipDrag())
        {
            ReleaseDrag();
            repaint();
            return;
        }
        if (evt.type == EventType.MouseDrag)
        {
            float delta = (GUIUtility.GUIToScreenPoint(evt.mousePosition).x - dragMouseX) / pixelsPerSecond;
            if (dragMode == 3) Seek(SnapTime(dragStart + delta));
            else if (draggedTrack != null && !draggedTrack.locked)
            {
                if (dragMode == 4 && draggedProperty?.keys != null && draggedKey >= 0 && draggedKey < draggedProperty.keys.length)
                {
                    float at = SnapTime(dragStart + delta);
                    if (KeyAtTime(draggedProperty.keys, at, draggedKey) < 0)
                    {
                        Mutate("移动属性关键帧", () =>
                        {
                            timelineDragChanged = true;
                            var key = draggedProperty.keys[draggedKey];
                            key.time = at;
                            draggedKey = draggedProperty.keys.MoveKey(draggedKey, key);
                            selectedKey = draggedKey;
                        });
                        Seek(at);
                    }
                }
                else if (draggedClip != null)
                {
                    if (dragMode == 0) MoveTimelineClipSelection(delta);
                    else Mutate("调整动画片段时间", () =>
                    {
                        timelineDragChanged = true;
                        if (dragMode == 1) draggedClip.duration = Mathf.Max(0.01f, SnapTime(dragStart + dragDuration + delta) - dragStart);
                        else
                        {
                            float end = dragStart + dragDuration;
                            draggedClip.start = Mathf.Clamp(SnapTime(dragStart + delta), 0, end - 0.01f);
                            draggedClip.duration = Mathf.Max(0.01f, end - draggedClip.start);
                        }
                    });
                }
            }
            evt.Use();
            repaint();
        }
        if (evt.rawType == EventType.MouseUp) { ReleaseTimelineDrag(); repaint(); }
    }

    private void CancelTimelineDrag()
    {
        int group = timelineUndoGroup;
        bool changed = timelineDragChanged;
        // Clear the group before ReleaseDrag / Undo callbacks to avoid collapsing a reverted group.
        timelineUndoGroup = -1;
        ReleaseDrag();
        if (group >= 0 && changed)
        {
            Undo.FlushUndoRecordObjects();
            Undo.RevertAllDownToGroup(group);
            serialized?.Update();
            MarkChanged();
            ValidateSelection();
            PruneTimelineClipSelection();
        }
        repaint();
    }

    private void ReleaseTimelineDrag()
    {
        if (timelineDragControl != 0 && GUIUtility.hotControl == timelineDragControl) GUIUtility.hotControl = 0;
        timelineDragControl = 0;
        draggedClip = null;
        draggedTrack = null;
        draggedProperty = null;
        draggedKey = -1;
        timelineClipDragStates.Clear();
        timelineDragChanged = false;
        int group = timelineUndoGroup;
        timelineUndoGroup = -1;
        if (group >= 0)
        {
            Undo.FlushUndoRecordObjects();
            Undo.CollapseUndoOperations(group);
        }
    }

    private void ShowTrackMenu()
    {
        if (Node == null) return;
        var menu = new GenericMenu();
        foreach (DialogueTrackType type in Enum.GetValues(typeof(DialogueTrackType)))
        {
            var selected = type;
            menu.AddItem(new GUIContent(TrackNames[(int)type] + "轨道"), false, () => AddTrack(selected));
        }
        menu.ShowAsContext();
    }

    private void AddTrack(DialogueTrackType type)
    {
        if (Node == null) return;
        Mutate("创建演出轨道", () =>
        {
            if (Node.timeline == null) Node.timeline = new DialogueTimelineConfig { explicitDuration = true };
            if (!Timeline.explicitDuration) { Timeline.duration = Duration; Timeline.explicitDuration = true; }
            if (Timeline.tracks == null) Timeline.tracks = new List<DialogueTrackConfig>();
            var track = new DialogueTrackConfig { objectId = NewId(), layeredEffects = true, type = type, name = TrackNames[(int)type] + "轨道" };
            if (type == DialogueTrackType.Text)
            {
                track.useNodeText = true;
                track.position = new Vector2(0, -Timeline.canvasSize.y * 0.3f);
                track.size = new Vector2(Timeline.canvasSize.x * 0.8f, Timeline.canvasSize.y * 0.3f);
                var clip = DialogueTimelinePresets.Create(DialogueEffectPreset.TypewriterPop, track);
                clip.id = NewId();
                clip.name = PresetNames[(int)DialogueEffectPreset.TypewriterPop];
                clip.duration = Mathf.Max(1, ((Node.text?.Length ?? 0) + (Node.speakerName?.Length ?? 0) + 2) /
                    Mathf.Max(0.1f, clip.charactersPerSecond) + clip.characterDuration);
                track.clips.Add(clip);
            }
            Timeline.tracks.Add(track);
            trackIndex = Timeline.tracks.Count - 1;
            clipIndex = track.clips.Count > 0 ? 0 : -1;
            propertyTab = 0;
        });
    }

    private void MoveTrack(int from, int delta)
    {
        int to = from + delta;
        if (Timeline?.tracks == null || from < 0 || from >= Timeline.tracks.Count || to < 0 || to >= Timeline.tracks.Count ||
            Timeline.tracks[from]?.locked == true || Timeline.tracks[to]?.locked == true) return;
        Mutate("调整轨道层级", () =>
        {
            var track = Timeline.tracks[from];
            var selected = Track;
            Timeline.tracks.RemoveAt(from);
            Timeline.tracks.Insert(to, track);
            trackIndex = selected != null ? Timeline.tracks.IndexOf(selected) : -1;
        });
    }

    private void RemoveTrack(int index)
    {
        if (Timeline?.tracks == null || index < 0 || index >= Timeline.tracks.Count || Timeline.tracks[index]?.locked == true) return;
        if (!EditorUtility.DisplayDialog("删除轨道", "删除此轨道及其动画片段？", "删除", "取消")) return;
        var removed = Timeline.tracks[index];
        Mutate("删除演出轨道", () =>
        {
            Timeline.tracks.RemoveAt(index);
            trackIndex = Mathf.Min(index, Timeline.tracks.Count - 1);
            clipIndex = selectedProperty = selectedKey = -1;
        });
        if (removed?.objectId != null) soloObjects.Remove(removed.objectId);
        if (!HasTracks) StopPreview();
    }

    private static bool Allows(DialogueTrackType type, DialogueClipEffect effect)
    {
        if (type == DialogueTrackType.Screen) return effect == DialogueClipEffect.Shake || effect == DialogueClipEffect.Flash;
        if (effect == DialogueClipEffect.TextWave || effect == DialogueClipEffect.Typewriter) return type == DialogueTrackType.Text;
        return effect != DialogueClipEffect.Flash;
    }

    private static bool Allows(DialogueTrackType type, DialogueEffectPreset preset)
    {
        if (type == DialogueTrackType.Screen)
            return preset == DialogueEffectPreset.FlashWhite || preset == DialogueEffectPreset.ScreenShake ||
                preset == DialogueEffectPreset.ShakeHorizontal || preset == DialogueEffectPreset.ShakeVertical;
        if (preset == DialogueEffectPreset.FlashWhite || preset == DialogueEffectPreset.ScreenShake) return false;
        if (preset == DialogueEffectPreset.Typewriter || preset == DialogueEffectPreset.TypewriterPop || preset == DialogueEffectPreset.TextWave)
            return type == DialogueTrackType.Text;
        return true;
    }

    private void ShowPresetMenu()
    {
        if (Track == null || Track.locked) return;
        var menu = new GenericMenu();
        AddPresetItems(menu, "");
        menu.ShowAsContext();
    }

    private void AddPresetItems(GenericMenu menu, string prefix)
    {
        var target = Track;
        var node = Node;
        if (target == null || target.locked) return;
        foreach (DialogueEffectPreset preset in Enum.GetValues(typeof(DialogueEffectPreset)))
        {
            if (!Allows(target.type, preset)) continue;
            var selected = preset;
            menu.AddItem(new GUIContent(prefix + PresetNames[(int)preset]), false, () =>
            {
                if (!CanEdit || Node != node || target.locked || !Timeline.tracks.Contains(target)) return;
                Mutate("添加演出预设", () =>
                {
                    if (target.clips == null) target.clips = new List<DialogueClipConfig>();
                    var clip = DialogueTimelinePresets.Create(selected, target, SnapTime(time));
                    clip.id = NewId();
                    clip.name = PresetNames[(int)selected];
                    if (clip.effect == DialogueClipEffect.Typewriter && target.useNodeText)
                        clip.duration = Mathf.Max(clip.duration, ((Node.text?.Length ?? 0) + (Node.speakerName?.Length ?? 0) + 2) /
                            Mathf.Max(0.1f, clip.charactersPerSecond) + clip.characterDuration);
                    target.clips.Add(clip);
                    trackIndex = Timeline.tracks.IndexOf(target);
                    clipIndex = target.clips.Count - 1;
                    propertyTab = 1;
                });
            });
        }
    }

    private void ShowClipMenu()
    {
        if (Track == null || Track.locked) return;
        var menu = new GenericMenu();
        if (Clip != null)
        {
            menu.AddItem(new GUIContent("复制片段（接在末尾）"), false, DuplicateClip);
            menu.AddItem(new GUIContent("删除片段"), false, DeleteClip);
            menu.AddSeparator("");
        }
        AddPresetItems(menu, "添加预设/");
        menu.ShowAsContext();
    }

    private void DuplicateClip()
    {
        if (Clip == null || Track.locked) return;
        Mutate("复制动画片段", () =>
        {
            var copy = CloneClip(Clip);
            copy.start += copy.duration;
            Track.clips.Add(copy);
            clipIndex = Track.clips.Count - 1;
        });
    }

    private void DeleteClip()
    {
        if (Clip == null || Track.locked) return;
        Mutate("删除动画片段", () => { Track.clips.RemoveAt(clipIndex); clipIndex = -1; });
    }

    private static AnimationCurve CloneCurve(AnimationCurve curve) => curve == null ? null :
        new AnimationCurve(curve.keys) { preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode };

    private static DialogueClipConfig CloneClip(DialogueClipConfig source)
    {
        if (source == null) return null;
        var copy = JsonUtility.FromJson<DialogueClipConfig>(JsonUtility.ToJson(source));
        copy.id = NewId();
        copy.curve = CloneCurve(source.curve);
        copy.characterScale = CloneCurve(source.characterScale);
        copy.characterOpacity = CloneCurve(source.characterOpacity);
        return copy;
    }

    private static DialogueNodeConfig CloneNode(DialogueNodeConfig source)
    {
        var copy = JsonUtility.FromJson<DialogueNodeConfig>(JsonUtility.ToJson(source));
        copy.nodeId = NewId();
        if (source.timeline == null) { copy.timeline = null; return copy; }
        // Keep every timeline flag, marker and audio field; clone Unity references and curves explicitly.
        copy.timeline.tracks = new List<DialogueTrackConfig>();
        if (source.timeline.tracks != null)
            foreach (var track in source.timeline.tracks)
            {
                if (track == null) { copy.timeline.tracks.Add(null); continue; }
                var clone = JsonUtility.FromJson<DialogueTrackConfig>(JsonUtility.ToJson(track));
                clone.objectId = NewId();
                clone.sprite = track.sprite;
                clone.font = track.font;
                clone.clips = new List<DialogueClipConfig>();
                if (track.clips != null) foreach (var clip in track.clips) clone.clips.Add(CloneClip(clip));
                clone.properties = new List<DialoguePropertyTrack>();
                if (track.properties != null)
                    foreach (var property in track.properties)
                        clone.properties.Add(property == null ? null : new DialoguePropertyTrack
                        {
                            id = NewId(), property = property.property, enabled = property.enabled,
                            before = property.before, after = property.after, keys = CloneCurve(property.keys)
                        });
                copy.timeline.tracks.Add(clone);
            }
        if (copy.timeline.waits != null)
            foreach (var wait in copy.timeline.waits) if (wait != null) wait.id = NewId();
        if (source.timeline.audio != null)
            for (int i = 0; i < source.timeline.audio.Count; ++i)
            {
                var original = source.timeline.audio[i];
                if (original == null) continue;
                var audio = copy.timeline.audio[i];
                audio.id = NewId();
                audio.clip = original.clip;
                audio.volumeCurve = CloneCurve(original.volumeCurve);
            }
        return copy;
    }
}
