using System;
using System.Collections.Generic;
using TBGame;
using TMPro;
using UnityEditor;
using UnityEngine;

// Only the hidden PreviewRenderUtility scene owns these objects. No scene, panel or manager is instantiated.
internal sealed class DialoguePreviewStage : IDisposable
{
    private PreviewRenderUtility preview;
    private DialogueTimelineRenderer renderer;
    private RectTransform canvasRect;
    private RectTransform[] trackRects;
    private Vector2 canvasSize;
    private readonly Dictionary<TMP_FontAsset, TMP_FontAsset> previewFonts = new Dictionary<TMP_FontAsset, TMP_FontAsset>();
    public Rect CanvasRect { get; private set; }

    public DialoguePreviewStage(DialogueNodeConfig node)
    {
        try
        {
            preview = new PreviewRenderUtility();
            var go = EditorUtility.CreateGameObjectWithHideFlags("VN 编辑器预览", HideFlags.HideAndDontSave,
                typeof(RectTransform));
            preview.AddSingleGO(go);
            canvasRect = (RectTransform)go.transform;
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = preview.camera;
            canvasRect.position = Vector3.zero;
            canvasRect.rotation = Quaternion.identity;
            canvasRect.localScale = Vector3.one;
            canvasSize = node.timeline.canvasSize;
            canvasSize.x = Mathf.Max(1, canvasSize.x);
            canvasSize.y = Mathf.Max(1, canvasSize.y);
            canvasRect.sizeDelta = canvasSize;
            Camera camera = preview.camera;
            camera.scene = go.scene;
            camera.cameraType = CameraType.Game;
            camera.orthographic = true;
            camera.transform.SetPositionAndRotation(new Vector3(0, 0, -5000), Quaternion.identity);
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 10000;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.07f, 0.075f, 0.09f, 1);
            camera.cullingMask = ~0;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            renderer = new DialogueTimelineRenderer(canvasRect, CopyFont(FindFallbackFont()));
            SetNode(node);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void SetNode(DialogueNodeConfig node)
    {
        var previewNode = new DialogueNodeConfig { speakerName = node.speakerName, text = node.text,
            timeline = JsonUtility.FromJson<DialogueTimelineConfig>(JsonUtility.ToJson(node.timeline)) };
        canvasSize = new Vector2(Mathf.Max(1, node.timeline.canvasSize.x), Mathf.Max(1, node.timeline.canvasSize.y));
        canvasRect.sizeDelta = canvasSize;
        for (int i = 0; i < node.timeline.tracks.Count; ++i)
        {
            var source = node.timeline.tracks[i];
            if (source == null) continue;
            previewNode.timeline.tracks[i].sprite = source.sprite;
            previewNode.timeline.tracks[i].font = CopyFont(source.font);
        }
        renderer.Build(previewNode);
        trackRects = new RectTransform[node.timeline.tracks.Count];
        for (int i = 0; i < trackRects.Length; ++i) trackRects[i] = renderer.GetTrackRect(i);
    }

    public void Sample(float time, float ambientTime) => renderer.Sample(time, ambientTime);

    private TMP_FontAsset CopyFont(TMP_FontAsset source)
    {
        if (source == null) return null;
        if (previewFonts.TryGetValue(source, out var existing)) return existing;
        var copy = UnityEngine.Object.Instantiate(source);
        copy.hideFlags = HideFlags.HideAndDontSave;
        previewFonts.Add(source, copy);
        // 源字体材质字段可能为 null（getter 会直接抛 UnassignedReferenceException），先经 SerializedObject 探测
        var materialRef = new SerializedObject(source).FindProperty("material")?.objectReferenceValue as Material;
        if (materialRef == null)
        {
            Debug.LogWarning($"[DialoguePreviewStage] 字体 [{source.name}] 未指定材质，预览直接复用原字体。");
            previewFonts[source] = source;
            return source;
        }
        copy.material = UnityEngine.Object.Instantiate(materialRef);
        copy.material.hideFlags = HideFlags.HideAndDontSave;
        if (source.atlasPopulationMode != AtlasPopulationMode.Static)
        {
            var textures = new Texture2D[source.atlasTextures.Length];
            for (int i = 0; i < textures.Length; ++i)
            {
                if (source.atlasTextures[i] == null) continue;
                textures[i] = UnityEngine.Object.Instantiate(source.atlasTextures[i]);
                textures[i].hideFlags = HideFlags.HideAndDontSave;
            }
            copy.atlasTextures = textures;
            if (textures.Length > 0) copy.material.mainTexture = textures[0];
        }
        copy.fallbackFontAssetTable = new List<TMP_FontAsset>();
        if (source.fallbackFontAssetTable != null)
            foreach (var font in source.fallbackFontAssetTable)
                if (font != null) copy.fallbackFontAssetTable.Add(CopyFont(font));
        if (TMP_Settings.fallbackFontAssets != null)
            foreach (var font in TMP_Settings.fallbackFontAssets)
                if (font != null && font != source) copy.fallbackFontAssetTable.Add(CopyFont(font));
        if (TMP_Settings.defaultFontAsset != null && TMP_Settings.defaultFontAsset != source)
            copy.fallbackFontAssetTable.Add(CopyFont(TMP_Settings.defaultFontAsset));
        for (int i = 0; i < copy.fontWeightTable.Length; ++i)
        {
            copy.fontWeightTable[i].regularTypeface = CopyFont(source.fontWeightTable[i].regularTypeface);
            copy.fontWeightTable[i].italicTypeface = CopyFont(source.fontWeightTable[i].italicTypeface);
        }
        return copy;
    }

    private static TMP_FontAsset FindFallbackFont()
    {
        var prefab = Resources.Load<GameObject>("UI/DialoguePanel");
        if (prefab != null)
        {
            // Read the prefab's serialized references; never instantiate its gameplay behaviours.
            var panel = prefab.GetComponent<DialoguePanel>();
            if (panel != null)
            {
                if (panel.dialogueText != null && panel.dialogueText.font != null) return panel.dialogueText.font;
                if (panel.fullMapText != null && panel.fullMapText.font != null) return panel.fullMapText.font;
            }
        }
        return TMP_Settings.defaultFontAsset;
    }

    public void CompleteText(float time) => renderer.CompleteText(time);
    public void SetSolo(ISet<string> ids) => renderer.SetSolo(ids);
    public void Draw(Rect rect, float time) => Draw(rect, time, time);

    public void Draw(Rect rect, float time, float ambientTime)
    {
        float fit = Mathf.Min(rect.width / canvasSize.x, rect.height / canvasSize.y);
        CanvasRect = new Rect(rect.center.x - canvasSize.x * fit * 0.5f,
            rect.center.y - canvasSize.y * fit * 0.5f, canvasSize.x * fit, canvasSize.y * fit);
        if (Event.current.type != EventType.Repaint || CanvasRect.width < 1 || CanvasRect.height < 1) return;
        EditorGUI.DrawRect(rect, new Color(0.045f, 0.05f, 0.06f));
        preview.BeginPreview(CanvasRect, GUIStyle.none);
        try
        {
            preview.camera.orthographicSize = canvasSize.y * 0.5f;
            preview.camera.aspect = canvasSize.x / canvasSize.y;
            renderer.Sample(time, ambientTime);
            Canvas.ForceUpdateCanvases();
            preview.Render(true);
        }
        finally
        {
            Texture texture = preview.EndPreview();
            if (texture != null) GUI.DrawTexture(CanvasRect, texture, ScaleMode.StretchToFill, false);
        }
        Color cross = new Color(0.75f, 0.8f, 0.85f, 0.45f);
        EditorGUI.DrawRect(new Rect(CanvasRect.center.x - 10, CanvasRect.center.y, 20, 1), cross);
        EditorGUI.DrawRect(new Rect(CanvasRect.center.x, CanvasRect.center.y - 10, 1, 20), cross);
    }

    // Query the sampled hierarchy instead of estimating animated positions from base properties.
    public bool TryGetTrackRect(int index, Rect viewport, out Rect result)
    {
        result = default;
        if (trackRects == null || index < 0 || index >= trackRects.Length) return false;
        var child = trackRects[index];
        if (child == null || !child.gameObject.activeInHierarchy) return false;
        var corners = new Vector3[4];
        child.GetWorldCorners(corners);
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 max = new Vector2(float.MinValue, float.MinValue);
        foreach (Vector3 corner in corners)
        {
            Vector3 point = preview.camera.WorldToViewportPoint(corner);
            var gui = new Vector2(CanvasRect.x + point.x * CanvasRect.width,
                CanvasRect.y + (1 - point.y) * CanvasRect.height);
            min = Vector2.Min(min, gui);
            max = Vector2.Max(max, gui);
        }
        result = Rect.MinMaxRect(Mathf.Max(min.x, viewport.xMin), Mathf.Max(min.y, viewport.yMin),
            Mathf.Min(max.x, viewport.xMax), Mathf.Min(max.y, viewport.yMax));
        return result.width > 0 && result.height > 0;
    }

    public Vector2 GuiDeltaToCanvas(Vector2 delta) =>
        new Vector2(delta.x * canvasSize.x / Mathf.Max(1, CanvasRect.width),
            -delta.y * canvasSize.y / Mathf.Max(1, CanvasRect.height));

    public void Dispose()
    {
        try { renderer?.Dispose(); }
        finally
        {
            renderer = null;
            preview?.Cleanup();
            preview = null;
            canvasRect = null;
            trackRects = null;
            foreach (var pair in previewFonts)
            {
                var font = pair.Value;
                if (font == null) continue;
                if (font.atlasPopulationMode != AtlasPopulationMode.Static)
                    foreach (var texture in font.atlasTextures)
                        if (texture != null && !AssetDatabase.Contains(texture) &&
                            (pair.Key == null || Array.IndexOf(pair.Key.atlasTextures, texture) < 0))
                            UnityEngine.Object.DestroyImmediate(texture);
                if (font.material != null && (pair.Key == null || font.material != pair.Key.material))
                    UnityEngine.Object.DestroyImmediate(font.material);
                UnityEngine.Object.DestroyImmediate(font);
            }
            previewFonts.Clear();
        }
    }
}
