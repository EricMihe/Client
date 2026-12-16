using System;
using System.Collections.Generic;
using TBGame;
using UnityEditor;
using UnityEngine;

// The independent window and embedded inspector host this same isolated, stateful view.
internal sealed partial class DialogueEditorView : IDisposable
{
    private static event Action<DialogueScriptConfigSO, DialogueEditorView> DataChanged;
    private readonly Action repaint;
    private readonly Queue<Action> guiActions = new Queue<Action>();
    private readonly HashSet<string> soloObjects = new HashSet<string>();
    private readonly DialoguePlaybackClock clock = new DialoguePlaybackClock();
    private DialogueScriptConfigSO asset;
    private SerializedObject serialized;
    private DialoguePreviewStage stage;
    private bool previewDirty = true, clockDirty = true, textCompleted;
    private string previewError, saveError;
    private int nodeIndex, trackIndex = -1, clipIndex = -1, propertyTab;
    private Vector2 nodesScroll, propertiesScroll;
    private float time, speed = 1;
    private bool playing, loop, recording, savePending, disposed, editingSubscribed;
    private double previousTick, lastChange, nextSaveAttempt;
    private int editUndoGroup = -1, previewDragControl, previewUndoGroup = -1;
    private Vector2 previewDragStart, previewPositionStart;

    private DialogueNodeConfig Node => asset != null && asset.config?.nodes != null &&
        nodeIndex >= 0 && nodeIndex < asset.config.nodes.Count ? asset.config.nodes[nodeIndex] : null;
    private DialogueTimelineConfig Timeline => Node?.timeline;
    private DialogueTrackConfig Track => Timeline?.tracks != null && trackIndex >= 0 &&
        trackIndex < Timeline.tracks.Count ? Timeline.tracks[trackIndex] : null;
    private DialogueClipConfig Clip => Track?.clips != null && clipIndex >= 0 &&
        clipIndex < Track.clips.Count ? Track.clips[clipIndex] : null;
    private bool HasTracks => Timeline?.tracks != null && Timeline.tracks.Count > 0;
    private bool HasPreview => HasTracks || (Timeline != null && (Timeline.inheritStage || Timeline.explicitDuration));
    private bool StableReferences => asset?.config != null && asset.config.schemaVersion == DialogueFlow.CurrentVersion;
    private float Duration
    {
        get
        {
            if (Timeline == null) return 3;
            float duration = Timeline.explicitDuration ? Timeline.duration : DialogueTimelineEvaluator.GetDuration(Timeline);
            duration = IsFinite(duration) ? Mathf.Max(0.1f, duration) : 0.1f;
            // Match the clock: even an unassigned audio entry occupies authored time in legacy mode.
            if (!Timeline.explicitDuration && Timeline.audio != null)
                foreach (var audio in Timeline.audio)
                    if (audio != null && IsFinite(audio.start) && IsFinite(audio.duration))
                        duration = Mathf.Max(duration, Mathf.Max(0, audio.start) + Mathf.Max(0, audio.duration));
            return duration;
        }
    }
    private bool CanEdit => !disposed && asset != null && !EditorApplication.isPlayingOrWillChangePlaymode;
    public DialogueScriptConfigSO CurrentAsset => asset;

    public DialogueEditorView(Action repaint)
    {
        this.repaint = repaint;
        DataChanged += OnOtherViewChanged;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        AssemblyReloadEvents.beforeAssemblyReload += Dispose;
        AttachEditing();
    }

    private void AttachEditing()
    {
        if (editingSubscribed || EditorApplication.isPlayingOrWillChangePlaymode || disposed) return;
        EditorApplication.update += Tick;
        Undo.undoRedoPerformed += OnUndo;
        editingSubscribed = true;
        previousTick = EditorApplication.timeSinceStartup;
    }

    private void DetachEditing()
    {
        EditorApplication.update -= Tick;
        Undo.undoRedoPerformed -= OnUndo;
        editingSubscribed = false;
    }

    public void SetAsset(DialogueScriptConfigSO value)
    {
        if (asset == value) return;
        StopPreview();
        FlushSave(saveError == null);
        // Do not lose the pending asset when saving failed. The host may request this switch again.
        if (savePending) return;
        DetachEditing();
        serialized?.Dispose();
        asset = value;
        serialized = asset != null ? new SerializedObject(asset) : null;
        nodeIndex = 0;
        trackIndex = clipIndex = -1;
        selectedProperty = selectedKey = -1;
        soloObjects.Clear();
        sandboxPath.Clear();
        sandboxEnded = false;
        previewDirty = clockDirty = true;
        previewError = saveError = null;
        AttachEditing();
    }

    private void EnsureClock()
    {
        if (!clockDirty) return;
        clock.Reset(Timeline);
        if (time > 0) clock.Seek(time);
        clock.Paused = !playing;
        clockDirty = false;
    }

    private void Seek(float value)
    {
        if (!IsFinite(value)) return;
        playing = false;
        if (textCompleted) { previewDirty = true; textCompleted = false; }
        EnsureClock();
        clock.Seek(Mathf.Clamp(value, 0, Duration));
        clock.Paused = true;
        time = clock.Time;
        sandboxEnded = false;
        sandboxError = null;
        repaint();
    }

    private void Tick()
    {
        if (disposed) return;
        double now = EditorApplication.timeSinceStartup;
        float dt = Mathf.Max(0, (float)(now - previousTick));
        previousTick = now;
        if (now - lastChange > 0.65 && previewDragControl == 0 && timelineDragControl == 0) EndEdit();
        if (savePending && now >= nextSaveAttempt && now - lastChange > 0.65 &&
            !EditorApplication.isCompiling && !EditorApplication.isUpdating) FlushSave();
        if (!playing || !CanEdit || Timeline == null) return;
        EnsureClock();
        clock.Paused = false;
        clock.Tick(dt * speed, false, false);
        time = clock.Time;
        if (clock.Complete && !clock.Waiting)
        {
            if (sandbox)
            {
                // At most one automatic transition per editor tick, even for a self-loop.
                if (!Timeline.waitForInput && (Node.choices == null || Node.choices.Count == 0)) SandboxNext();
            }
            else if (loop) { clock.Reset(Timeline); time = 0; previewDirty = true; }
            else playing = false;
        }
        repaint();
    }

    private void OnPlayModeChanged(PlayModeStateChange state)
    {
        StopPreview();
        FlushSave(true);
        DetachEditing();
        if (state == PlayModeStateChange.EnteredEditMode) AttachEditing();
        repaint();
    }

    private void OnUndo()
    {
        editUndoGroup = -1;
        StopPreview(false);
        serialized?.Update();
        if (asset != null) { MarkChanged(); ValidateSelection(); }
        repaint();
    }

    private void OnOtherViewChanged(DialogueScriptConfigSO changed, DialogueEditorView source)
    {
        if (changed != asset || source == this) return;
        EndEdit();
        StopPreview(false);
        serialized?.Update();
        ValidateSelection();
        repaint();
    }

    private void BeginEdit(string label)
    {
        if (editUndoGroup >= 0 || previewUndoGroup >= 0 || timelineUndoGroup >= 0) return;
        Undo.IncrementCurrentGroup();
        editUndoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(label);
    }

    private void EndEdit()
    {
        if (editUndoGroup < 0) return;
        Undo.CollapseUndoOperations(editUndoGroup);
        editUndoGroup = -1;
    }

    private void MarkChanged()
    {
        if (asset == null) return;
        EditorUtility.SetDirty(asset);
        savePending = true;
        lastChange = EditorApplication.timeSinceStartup;
        if (saveError == null) nextSaveAttempt = 0;
        previewDirty = clockDirty = true;
        previewError = null;
        sandboxPath.Clear();
        sandboxEnded = false;
        sandboxError = null;
        DataChanged?.Invoke(asset, this);
        repaint();
    }

    private void Mutate(string label, Action action)
    {
        if (!CanEdit) return;
        BeginEdit(label);
        Undo.RecordObject(asset, label);
        action();
        serialized?.Update();
        MarkChanged();
    }

    private void FlushSave(bool force = false)
    {
        if (!savePending || asset == null || (!force && EditorApplication.timeSinceStartup < nextSaveAttempt)) return;
        try
        {
            AssetDatabase.SaveAssetIfDirty(asset);
            savePending = EditorUtility.IsDirty(asset);
            saveError = savePending ? "资产仍未保存；将保留待保存状态并重试。" : null;
        }
        catch (Exception ex)
        {
            savePending = true;
            saveError = "保存失败（保留待保存状态）：" + ex.Message;
            Debug.LogException(ex);
        }
        nextSaveAttempt = EditorApplication.timeSinceStartup + 3;
    }

    private void StopPreview(bool resetTime = true)
    {
        playing = false;
        clock.Paused = true;
        if (resetTime) time = 0;
        ReleaseDrag();
        EndEdit();
        stage?.Dispose();
        stage = null;
        sandboxHasStageHistory = false;
        previewDirty = clockDirty = true;
        recordTrack = null;
        previewError = null;
    }

    private void ValidateSelection()
    {
        nodeIndex = Mathf.Clamp(nodeIndex, 0, Mathf.Max(0, (asset?.config?.nodes?.Count ?? 0) - 1));
        if (Track == null) trackIndex = clipIndex = -1;
        else if (Clip == null) clipIndex = -1;
        if (SelectedProperty == null) selectedProperty = selectedKey = -1;
        else if (selectedKey >= (SelectedProperty.keys?.length ?? 0)) selectedKey = -1;
        time = Mathf.Clamp(time, 0, Duration);
    }

    private void SelectNode(int index)
    {
        if (index == nodeIndex) return;
        StopPreview();
        DetachEditing();
        nodeIndex = index;
        trackIndex = clipIndex = selectedProperty = selectedKey = -1;
        propertiesScroll = Vector2.zero;
        if (!sandboxNavigating) { sandboxPath.Clear(); sandboxEnded = false; }
        AttachEditing();
        repaint();
    }

    private void ScheduleGUI(Action action) => guiActions.Enqueue(action);

    public void Draw(Rect rect)
    {
        if (asset == null)
        {
            EditorGUI.HelpBox(rect, "请选择已有的剧本配置资产。可在 TB 配置管理中新建剧本。", MessageType.Info);
            return;
        }
        if (!CanEdit)
        {
            EditorGUI.HelpBox(rect, "游戏运行 / 切换期间，剧本编辑及预览已暂停。请退出 Play 模式。", MessageType.Info);
            return;
        }
        if (rect.width < 760)
        {
            EditorGUI.HelpBox(new Rect(rect.x, rect.y, rect.width, 58), "请加宽工作区至 760 像素，或打开独立剧本编辑器。", MessageType.Info);
            if (GUI.Button(new Rect(rect.x + 8, rect.y + 64, Mathf.Max(80, rect.width - 16), 28), "打开独立剧本编辑器"))
                DialogueEditorWindow.Open(asset);
            return;
        }
        ValidateSelection();
        EnsureClock();
        float oldLabelWidth = EditorGUIUtility.labelWidth;
        bool oldWide = EditorGUIUtility.wideMode;
        EditorGUIUtility.wideMode = true;
        try
        {
            DrawTransport(new Rect(rect.x, rect.y, rect.width, 80));
            Rect body = new Rect(rect.x, rect.y + 84, rect.width, Mathf.Max(250, rect.height - 84));
            float leftWidth = rect.width >= 1050 ? 155 : 0;
            float rightWidth = Mathf.Min(345, rect.width * 0.4f);
            if (leftWidth > 0) DrawNodes(new Rect(body.x, body.y, leftWidth, body.height));
            Rect center = new Rect(body.x + leftWidth + 4, body.y, body.width - leftWidth - rightWidth - 12, body.height);
            float previewHeight = Mathf.Clamp(center.height * 0.47f, 130, 420);
            DrawPreview(new Rect(center.x, center.y, center.width, previewHeight));
            DrawTimeline(new Rect(center.x, center.y + previewHeight + 4, center.width, center.height - previewHeight - 4));
            DrawProperties(new Rect(body.xMax - rightWidth, body.y, rightWidth, body.height));
        }
        finally
        {
            EditorGUIUtility.labelWidth = oldLabelWidth;
            EditorGUIUtility.wideMode = oldWide;
        }
        // Structural edits run only after all GUILayout scopes and serialized array loops end.
        while (guiActions.Count > 0) guiActions.Dequeue()();
    }

    private void DrawTransport(Rect rect)
    {
        GUILayout.BeginArea(rect);
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            var nodes = asset.config?.nodes;
            string[] options = nodes == null || nodes.Count == 0 ? new[] { "没有节点" } : new string[nodes.Count];
            if (nodes != null) for (int i = 0; i < nodes.Count; i++) options[i] = NodeLabel(i);
            int next = EditorGUILayout.Popup(nodeIndex, options, EditorStyles.toolbarPopup, GUILayout.MinWidth(80));
            if (next != nodeIndex) ScheduleGUI(() => SelectNode(next));
            if (GUILayout.Button("新增节点", EditorStyles.toolbarButton, GUILayout.Width(64))) ScheduleGUI(AddNode);
            using (new EditorGUI.DisabledScope(Node == null))
            {
                if (GUILayout.Button("复制", EditorStyles.toolbarButton, GUILayout.Width(38))) ScheduleGUI(DuplicateNode);
                if (GUILayout.Button("删除", EditorStyles.toolbarButton, GUILayout.Width(38))) ScheduleGUI(DeleteNode);
                using (new EditorGUI.DisabledScope(nodeIndex <= 0))
                    if (GUILayout.Button("上移", EditorStyles.toolbarButton, GUILayout.Width(38))) ScheduleGUI(() => MoveNode(-1));
                using (new EditorGUI.DisabledScope(nodes == null || nodeIndex >= nodes.Count - 1))
                    if (GUILayout.Button("下移", EditorStyles.toolbarButton, GUILayout.Width(38))) ScheduleGUI(() => MoveNode(1));
            }
            if (GUILayout.Button("独立窗口", EditorStyles.toolbarButton, GUILayout.Width(64))) DialogueEditorWindow.Open(asset);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(Timeline == null))
            {
                if (GUILayout.Button(playing ? "暂停" : "播放", GUILayout.Width(42)))
                {
                    if (!playing && clock.Complete && !clock.Waiting) { clock.Reset(Timeline); time = 0; sandboxEnded = false; previewDirty = true; }
                    playing = !playing;
                    clock.Paused = !playing;
                    previousTick = EditorApplication.timeSinceStartup;
                    if (sandbox && sandboxPath.Count == 0) AddSandboxPath();
                }
                if (GUILayout.Button("停止", GUILayout.Width(42))) { StopPreview(); sandboxPath.Clear(); sandboxEnded = false; }
                if (clock.Waiting && GUILayout.Button("继续", GUILayout.Width(42)))
                {
                    clock.Paused = false;
                    clock.Continue();
                    playing = true;
                    previousTick = EditorApplication.timeSinceStartup;
                }
                if (sandbox && !sandboxEnded && clock.Complete && !clock.Waiting &&
                    (Node?.choices == null || Node.choices.Count == 0) && GUILayout.Button("下一步", GUILayout.Width(52))) ScheduleGUI(SandboxNext);
                if (GUILayout.Button("显全文", GUILayout.Width(52))) { stage?.CompleteText(time); textCompleted = true; repaint(); }
            }
            using (new EditorGUI.DisabledScope(sandbox)) loop = GUILayout.Toggle(loop, "循环", GUILayout.Width(44));
            recording = GUILayout.Toggle(recording, "录制", GUILayout.Width(44));
            GUILayout.Label("速度", GUILayout.Width(28));
            float nextSpeed = EditorGUILayout.FloatField(speed, GUILayout.Width(36));
            if (IsFinite(nextSpeed)) speed = Mathf.Clamp(nextSpeed, 0.05f, 8);
            float nextTime = GUILayout.HorizontalSlider(time, 0, Duration, GUILayout.MinWidth(30));
            nextTime = EditorGUILayout.FloatField(nextTime, GUILayout.Width(53));
            if (!Mathf.Approximately(time, nextTime)) Seek(nextTime);
            GUILayout.Label($"/ {Duration:0.00} 秒", GUILayout.Width(83));
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            bool nextSandbox = GUILayout.Toggle(sandbox, "预演流程", GUILayout.Width(78));
            if (nextSandbox != sandbox) { sandbox = nextSandbox; sandboxPath.Clear(); sandboxEnded = false; if (sandbox) AddSandboxPath(); }
            string status = saveError ?? (clock.Waiting ? "等待：" + (clock.CurrentWait?.name ?? "节点结束") :
                sandbox && clock.Complete ? "节点结束：选择固定分支或下一步" :
                recording ? "录制：拖动仅记录当前帧 X/Y" : "基础模式：拖动只修改基础位置");
            GUILayout.Label(status + " · 音频静音", EditorStyles.miniLabel);
            if (savePending && GUILayout.Button("保存重试", GUILayout.Width(66))) FlushSave(true);
        }
        GUILayout.EndArea();
    }

    private string NodeLabel(int index)
    {
        var node = asset.config.nodes[index];
        string text = node == null ? "空节点" : (node.speakerName ?? "旁白") + "  " + (node.text ?? "").Replace('\n', ' ');
        return $"[{index}] " + (text.Length > 28 ? text.Substring(0, 28) + "…" : text);
    }

    private void DrawNodes(Rect rect)
    {
        GUILayout.BeginArea(rect, EditorStyles.helpBox);
        GUILayout.Label("节点 · 手动导航", EditorStyles.boldLabel);
        nodesScroll = EditorGUILayout.BeginScrollView(nodesScroll);
        if (asset.config?.nodes != null)
            for (int i = 0; i < asset.config.nodes.Count; i++)
                if (GUILayout.Toggle(nodeIndex == i, NodeLabel(i), "Button") && nodeIndex != i)
                { int index = i; ScheduleGUI(() => SelectNode(index)); }
        EditorGUILayout.EndScrollView();
        EditorGUILayout.HelpBox("沙盒只走固定分支；不触发事件、动态分支、音频或存档。", MessageType.None);
        GUILayout.EndArea();
    }

    private void DrawPreview(Rect rect)
    {
        if (!HasPreview)
        {
            EditorGUI.HelpBox(rect, "暂无舞台内容。\n请在右侧创建图片 / 对白轨道；节点流程及等待仍可预演。", MessageType.Info);
            return;
        }
        if (previewDirty && Event.current.type == EventType.Repaint)
        {
            stage?.Dispose();
            stage = null;
            previewDirty = false;
            textCompleted = false;
            try { stage = new DialoguePreviewStage(Node); stage.SetSolo(soloObjects); }
            catch (Exception ex) { previewError = ex.Message; Debug.LogException(ex); playing = false; }
        }
        if (previewError != null) { EditorGUI.HelpBox(rect, "预览构建失败：" + previewError, MessageType.Error); return; }
        if (stage == null) return;
        try { stage.Draw(rect, time, clock.AmbientTime); }
        catch (Exception ex)
        {
            previewError = ex.Message;
            playing = false;
            stage.Dispose();
            stage = null;
            Debug.LogException(ex);
            return;
        }
        DrawPreviewHandles(rect);
        GUI.Label(new Rect(rect.x + 6, rect.y + 4, rect.width - 12, 20), "隔离预览 · 中心原点 · 拖动选中对象", EditorStyles.miniLabel);
        if (Timeline.inheritStage && !sandboxHasStageHistory)
            EditorGUI.HelpBox(new Rect(rect.x + 4, rect.yMax - 43, rect.width - 8, 39),
                "当前是入口快照；从前一节点运行流程预演可验证舞台继承。", MessageType.Warning);
    }

    private void DrawPreviewHandles(Rect rect)
    {
        int id = GUIUtility.GetControlID("VNPreviewPosition".GetHashCode(), FocusType.Passive, rect);
        Event evt = Event.current;
        if (Track != null && Track.type != DialogueTrackType.Screen && stage.TryGetTrackRect(trackIndex, rect, out var selectedRect))
            GUI.Box(selectedRect, GUIContent.none);
        if (evt.type == EventType.MouseDown && evt.button == 0 && stage.CanvasRect.Contains(evt.mousePosition))
        {
            int hit = -1;
            for (int i = Timeline.tracks.Count - 1; i >= 0; --i)
            {
                var track = Timeline.tracks[i];
                if (track == null || track.muted || track.type == DialogueTrackType.Screen) continue;
                if (stage.TryGetTrackRect(i, rect, out var hitRect) && hitRect.Contains(evt.mousePosition)) { hit = i; break; }
            }
            if (hit >= 0)
            {
                trackIndex = hit;
                clipIndex = -1;
                propertyTab = recording ? 3 : 0;
                if (!Track.locked)
                {
                    Seek(time);
                    previewDragStart = evt.mousePosition;
                    previewPositionStart = recording ? new Vector2(CurrentPropertyValue(Track, DialogueProperty.PositionX),
                        CurrentPropertyValue(Track, DialogueProperty.PositionY)) : Track.position;
                    previewDragControl = id;
                    EndEdit();
                    Undo.IncrementCurrentGroup();
                    previewUndoGroup = Undo.GetCurrentGroup();
                    Undo.SetCurrentGroupName(recording ? "录制对象位置" : "修改基础位置");
                    GUIUtility.hotControl = id;
                }
                evt.Use();
                repaint();
            }
        }
        if (evt.type == EventType.MouseDrag && previewDragControl == id && GUIUtility.hotControl == id && Track != null && !Track.locked)
        {
            Vector2 position = previewPositionStart + stage.GuiDeltaToCanvas(evt.mousePosition - previewDragStart);
            Mutate(recording ? "录制对象位置" : "修改基础位置", () =>
            {
                if (recording)
                {
                    SetPropertyKey(Track, DialogueProperty.PositionX, time, position.x);
                    SetPropertyKey(Track, DialogueProperty.PositionY, time, position.y);
                }
                else Track.position = position;
            });
            evt.Use();
        }
        if (evt.rawType == EventType.MouseUp && previewDragControl == id) { ReleaseDrag(); repaint(); }
    }

    private bool CanEditNodes()
    {
        if (!CanEdit) return false;
        if (StableReferences) return true;
        var errors = DialogueFlow.Validate(asset.config);
        if (errors.Count == 0) return true;
        EditorUtility.DisplayDialog("无法修改节点结构", "请先修正剧本引用：\n" + string.Join("\n", errors), "确定");
        return false;
    }

    private void MutateNodes(string label, Action action)
    {
        Mutate(label, () =>
        {
            // 在结构改动前冻结引用，并与本次编辑一起撤销；仅打开资产不会改写数据。
            if (!StableReferences) DialogueFlow.Upgrade(asset.config);
            action();
        });
    }

    private void AddNode()
    {
        if (!CanEditNodes()) return;
        StopPreview();
        MutateNodes("新增剧本节点", () =>
        {
            if (asset.config.nodes == null) asset.config.nodes = new List<DialogueNodeConfig>();
            asset.config.nodes.Add(new DialogueNodeConfig { nodeId = NewId(), timeline = new DialogueTimelineConfig { explicitDuration = true } });
            nodeIndex = asset.config.nodes.Count - 1;
            trackIndex = clipIndex = -1;
            propertyTab = 2;
        });
    }

    private void DuplicateNode()
    {
        if (Node == null || !CanEditNodes()) return;
        if (!EditorUtility.DisplayDialog("复制节点", "复制会生成新的节点、对象、片段与属性 ID。所有分支保持原目标；原节点的自指分支仍指向原节点，不改指副本。", "复制", "取消")) return;
        StopPreview();
        MutateNodes("复制剧本节点（分支保持原目标）", () =>
        {
            int at = nodeIndex + 1;
            asset.config.nodes.Insert(at, CloneNode(Node));
            nodeIndex = at;
            trackIndex = clipIndex = -1;
        });
    }

    private void DeleteNode()
    {
        if (Node == null || !CanEditNodes()) return;
        var incoming = new List<string>();
        string target = DialogueFlow.NodeId(asset.config, nodeIndex);
        for (int n = 0; n < asset.config.nodes.Count; ++n)
        {
            var choices = asset.config.nodes[n]?.choices;
            if (choices == null) continue;
            for (int c = 0; c < choices.Count; ++c)
                if (choices[c] != null && (choices[c].targetNodeId == target || DialogueFlow.ResolveChoice(asset.config, choices[c]) == nodeIndex))
                    incoming.Add($"节点 [{n}] / 选项 {c + 1}");
        }
        CollectExternalIncoming(target, incoming);
        if (incoming.Count > 0)
        {
            EditorUtility.DisplayDialog("不能删除有入站引用的节点", "请先修改以下引用（包括自指和事件资产），不会静默改为结束：\n" + string.Join("\n", incoming), "确定");
            return;
        }
        if (!EditorUtility.DisplayDialog("删除节点", "本剧本和项目内事件均未引用此节点。删除后保留原节点标识记录；项目外部内容及历史存档仍需另行核对。", "删除", "取消")) return;
        StopPreview();
        MutateNodes("删除剧本节点", () =>
        {
            asset.config.nodes.RemoveAt(nodeIndex);
            nodeIndex = Mathf.Max(0, nodeIndex - 1);
            trackIndex = clipIndex = -1;
        });
    }

    private void MoveNode(int delta)
    {
        if (!CanEditNodes()) return;
        int from = nodeIndex, to = from + delta;
        if (to < 0 || to >= asset.config.nodes.Count) return;
        StopPreview();
        MutateNodes("重排剧本节点（保留稳定引用）", () =>
        {
            var node = asset.config.nodes[from];
            asset.config.nodes.RemoveAt(from);
            asset.config.nodes.Insert(to, node);
            nodeIndex = to;
        });
    }

    private void ReleaseDrag()
    {
        if (previewDragControl != 0 && GUIUtility.hotControl == previewDragControl) GUIUtility.hotControl = 0;
        previewDragControl = 0;
        if (previewUndoGroup >= 0) Undo.CollapseUndoOperations(previewUndoGroup);
        previewUndoGroup = -1;
        ReleaseTimelineDrag();
    }

    public void Dispose()
    {
        if (disposed) return;
        StopPreview();
        FlushSave(true);
        disposed = true;
        DetachEditing();
        DataChanged -= OnOtherViewChanged;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        AssemblyReloadEvents.beforeAssemblyReload -= Dispose;
        serialized?.Dispose();
        serialized = null;
        guiActions.Clear();
    }
}
