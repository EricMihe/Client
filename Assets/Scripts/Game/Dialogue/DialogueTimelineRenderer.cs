using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TBGame
{
    public sealed class DialogueTimelineRenderer : IDisposable
    {
        private readonly RectTransform parent;
        private readonly TMP_FontAsset fallbackFont;
        private readonly List<TrackView> views = new List<TrackView>();
        private DialogueNodeConfig node;
        private DialogueTimelineConfig timeline;
        private RectTransform content;
        private bool disposed;
        private float sampledTime, revealedThrough = -1;
        private ISet<string> soloObjects;
        private readonly Dictionary<int, RectTransform> authoredRects = new Dictionary<int, RectTransform>();

        public RectTransform Root { get; private set; }

        public RectTransform GetTrackRect(int index) => authoredRects.TryGetValue(index, out var rect) ? rect : null;
        public void SetSolo(ISet<string> ids) => soloObjects = ids;
        public void CompleteText(float time) => revealedThrough = Mathf.Max(revealedThrough, time);

        public bool IsTextRevealing(float time)
        {
            foreach (var view in views)
                if (!view.Config.muted && view.IsTextRevealing(time, revealedThrough)) return true;
            return false;
        }

        public DialogueTimelineRenderer(RectTransform parent, TMP_FontAsset fallbackFont)
        {
            if (parent == null)
                throw new ArgumentNullException(nameof(parent));
            this.parent = parent;
            this.fallbackFont = fallbackFont;
            Root = CreateRect("Dialogue Timeline", parent);
            Root.gameObject.SetActive(false);
            Root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Canvas canvas = Root.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = false;
            if (parent.GetComponentInParent<Canvas>() == null)
                canvas.renderMode = RenderMode.WorldSpace;
            canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1 |
                                               AdditionalCanvasShaderChannels.Normal |
                                               AdditionalCanvasShaderChannels.Tangent;
            CanvasGroup group = Root.gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
        }

        public void Build(DialogueNodeConfig node)
        {
            ThrowIfDisposed();
            var inherited = new List<DialogueTrackConfig>();
            if (node?.timeline != null && node.timeline.inheritStage)
                foreach (var view in views)
                {
                    if (!view.Config.persistAcrossNodes || string.IsNullOrEmpty(view.Config.objectId)) continue;
                    var snapshot = CopyTrack(view.Config);
                    var pose = DialogueTimelineEvaluator.EvaluateTrack(view.Config, sampledTime, false);
                    SetBasePose(snapshot, pose);
                    snapshot.text = TrackText(view.Config, this.node);
                    snapshot.useNodeText = false;
                    snapshot.clips.Clear();
                    snapshot.properties.Clear();
                    inherited.Add(snapshot);
                }
            Clear();
            this.node = node;
            timeline = node?.timeline;
            if (timeline == null || Root == null) return;

            try
            {
                content = CreateRect("Content", Root);
                FitCanvas();
                foreach (var track in inherited)
                {
                    bool replaced = timeline.tracks != null && timeline.tracks.Exists(t => t != null && t.objectId == track.objectId);
                    if (!replaced) AddView(track);
                }
                for (int i = 0; timeline.tracks != null && i < timeline.tracks.Count; ++i)
                {
                    var source = timeline.tracks[i];
                    if (source == null) continue;
                    var track = CopyTrack(source);
                    if (track.inheritPose && !string.IsNullOrEmpty(track.objectId))
                    {
                        var previous = inherited.Find(t => t.objectId == track.objectId);
                        if (previous != null)
                            SetBasePose(track, DialogueTimelineEvaluator.EvaluateTrack(previous, 0, false));
                    }
                    authoredRects[i] = AddView(track).Rect;
                }
                Root.gameObject.SetActive(true);
                Sample(0f);
            }
            catch
            {
                Clear();
                throw;
            }
        }

        private TrackView AddView(DialogueTrackConfig track)
        {
            var view = new TrackView(track, CreateRect(track.name ?? "Track", content));
            views.Add(view);
            view.Initialize();
            return view;
        }

        private static DialogueTrackConfig CopyTrack(DialogueTrackConfig source)
        {
            var copy = JsonUtility.FromJson<DialogueTrackConfig>(JsonUtility.ToJson(source));
            copy.sprite = source.sprite;
            copy.font = source.font;
            return copy;
        }

        private static void SetBasePose(DialogueTrackConfig track, DialogueTrackPose pose)
        {
            track.position = pose.position;
            track.rotation = pose.rotation;
            track.scale = pose.scale;
            track.color = new Color(pose.color.r, pose.color.g, pose.color.b, pose.opacity);
        }

        private static string TrackText(DialogueTrackConfig track, DialogueNodeConfig node)
        {
            if (!track.useNodeText) return track.text ?? string.Empty;
            string value = node?.text ?? string.Empty;
            return !string.IsNullOrEmpty(node?.speakerName) && !string.IsNullOrEmpty(value) ? node.speakerName + "：" + value : value;
        }

        public void Sample(float time) => Sample(time, time);

        public void Sample(float time, float ambientTime)
        {
            ThrowIfDisposed();
            if (Root == null || content == null || timeline == null || parent == null)
                return;

            if (time < sampledTime) revealedThrough = -1;
            sampledTime = time;
            FitCanvas();
            Vector2 shake = Vector2.zero;
            foreach (TrackView view in views)
            {
                DialogueTrackConfig track = view.Config;
                bool visible = !track.muted && (soloObjects == null || soloObjects.Count == 0 || soloObjects.Contains(track.objectId ?? ""));
                view.Rect.gameObject.SetActive(visible);
                if (!visible) continue;
                bool screen = track.type == DialogueTrackType.Screen;
                DialogueTrackPose pose = DialogueTimelineEvaluator.EvaluateTrack(track, time, !screen, ambientTime);
                view.Rect.sizeDelta = screen ? Root.sizeDelta : track.size;
                view.Rect.anchoredPosition = pose.position;
                view.Rect.localRotation = Quaternion.Euler(0f, 0f, pose.rotation);
                view.Rect.localScale = new Vector3(pose.scale.x, pose.scale.y, 1f);
                view.Alpha.alpha = pose.opacity;
                view.Sample(node, fallbackFont, time, ambientTime, revealedThrough, pose.color);
                if (screen && track.clips != null)
                {
                    Vector2 trackShake = Vector2.zero;
                    foreach (DialogueClipConfig clip in track.clips)
                    {
                        if (clip == null || !clip.enabled || clip.effect != DialogueClipEffect.Shake ||
                            time < clip.start || time >= clip.start + Mathf.Max(0.0001f, clip.duration)) continue;
                        Vector2 offset = DialogueTimelineEvaluator.EvaluateShake(clip, time, track.ambientMotion ? ambientTime : time);
                        if (track.layeredEffects) trackShake += offset;
                        else trackShake = offset;
                    }
                    shake += trackShake;
                }
            }
            content.anchoredPosition = shake;
        }

        public void Clear()
        {
            if (Root != null)
                Root.gameObject.SetActive(false);
            if (content != null)
                content.gameObject.SetActive(false);
            foreach (TrackView view in views)
                view.Release();
            views.Clear();
            authoredRects.Clear();
            sampledTime = 0;
            revealedThrough = -1;
            if (content != null)
                DestroyOwned(content.gameObject);
            content = null;
            node = null;
            timeline = null;
        }

        public void Dispose()
        {
            if (disposed)
                return;
            Clear();
            if (Root != null)
                DestroyOwned(Root.gameObject);
            Root = null;
            disposed = true;
        }

        private void FitCanvas()
        {
            Vector2 size = timeline.canvasSize;
            size.x = Mathf.Max(1f, size.x);
            size.y = Mathf.Max(1f, size.y);
            Root.anchorMin = Root.anchorMax = Root.pivot = new Vector2(0.5f, 0.5f);
            Root.sizeDelta = size;
            Root.anchoredPosition3D = Vector3.zero;
            Root.localRotation = Quaternion.identity;
            Vector2 available = parent.rect.size;
            float scale = Mathf.Max(0f, Mathf.Min(available.x / size.x, available.y / size.y));
            Root.localScale = new Vector3(scale, scale, 1f);
            content.sizeDelta = size;
        }

        private void ThrowIfDisposed()
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(DialogueTimelineRenderer));
        }

        private static RectTransform CreateRect(string name, RectTransform parent)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform));
            obj.hideFlags = HideFlags.DontSave;
            obj.layer = parent.gameObject.layer;
            RectTransform rect = (RectTransform)obj.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition3D = Vector3.zero;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
            return rect;
        }

        private static void DestroyOwned(Object obj)
        {
            if (Application.isPlaying)
                Object.Destroy(obj);
            else
                Object.DestroyImmediate(obj);
        }

        private sealed class TrackView
        {
            public readonly DialogueTrackConfig Config;
            public readonly RectTransform Rect;
            public CanvasGroup Alpha;
            private Image image;
            private TextMeshProUGUI text;
            private MeshBaseline[] baseline;
            private int characterCount, glyphCount;
            private int[] glyphIndices;
            private float sampleTime, ambientTime, revealedThrough;

            public bool IsTextRevealing(float time, float revealed) => text != null &&
                DialogueTimelineEvaluator.IsTextRevealing(Config, time, Config.layeredEffects ? glyphCount : characterCount, revealed);

            public TrackView(DialogueTrackConfig config, RectTransform rect)
            {
                Config = config;
                Rect = rect;
            }

            public void Initialize()
            {
                Alpha = Rect.gameObject.AddComponent<CanvasGroup>();
                Alpha.interactable = false;
                Alpha.blocksRaycasts = false;
                if (Config.type == DialogueTrackType.Text)
                {
                    text = Rect.gameObject.AddComponent<TextMeshProUGUI>();
                    text.raycastTarget = false;
                    text.enableAutoSizing = false;
                    text.richText = true;
                    text.enableWordWrapping = true;
                    text.overflowMode = TextOverflowModes.Overflow;
                    text.maxVisibleCharacters = int.MaxValue;
                    text.OnPreRenderText += OnTextRebuilt;
                }
                else
                {
                    image = Rect.gameObject.AddComponent<Image>();
                    image.raycastTarget = false;
                    image.type = Image.Type.Simple;
                    image.preserveAspect = Config.type == DialogueTrackType.Image;
                }
            }

            public void Sample(DialogueNodeConfig node, TMP_FontAsset fallback, float time, float ambient, float revealed, Color tint)
            {
                sampleTime = time;
                ambientTime = ambient;
                revealedThrough = revealed;
                tint.a = 1f;
                if (image != null)
                {
                    image.sprite = Config.type == DialogueTrackType.Image ? Config.sprite : null;
                    image.enabled = Config.type == DialogueTrackType.Screen || Config.sprite != null;
                    image.color = tint;
                    return;
                }
                if (text == null)
                    return;

                TMP_FontAsset font = Config.font != null ? Config.font : fallback != null ? fallback : TMP_Settings.defaultFontAsset;
                if (text.font != font)
                    text.font = font;
                text.fontSize = Mathf.Max(1f, Config.fontSize);
                text.alignment = Config.alignment;
                text.color = tint;
                string value = TrackText(Config, node);
                if (text.text != value)
                    text.text = value;

                if (text.havePropertiesChanged || !Matches(text.textInfo))
                    text.ForceMeshUpdate(true);
                if (!Matches(text.textInfo))
                    return;
                ApplyGlyphs(text.textInfo);
                text.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices | TMP_VertexDataUpdateFlags.Colors32);
            }

            private void OnTextRebuilt(TMP_TextInfo info)
            {
                if (baseline == null || baseline.Length != info.materialCount)
                    baseline = new MeshBaseline[info.materialCount];
                characterCount = info.characterCount;
                if (glyphIndices == null || glyphIndices.Length != characterCount) glyphIndices = new int[characterCount];
                glyphCount = 0;
                for (int i = 0; i < characterCount; ++i)
                {
                    var character = info.characterInfo[i];
                    if (!character.isVisible) continue;
                    bool combining = false;
                    if (character.elementType == TMP_TextElementType.Character && character.index < text.text.Length)
                    {
                        var category = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(text.text, character.index);
                        combining = category == System.Globalization.UnicodeCategory.NonSpacingMark ||
                            category == System.Globalization.UnicodeCategory.SpacingCombiningMark ||
                            category == System.Globalization.UnicodeCategory.EnclosingMark;
                    }
                    if (!combining || glyphCount == 0) ++glyphCount;
                    glyphIndices[i] = glyphCount - 1;
                }
                for (int i = 0; i < info.materialCount; ++i)
                {
                    if (baseline[i] == null)
                        baseline[i] = new MeshBaseline();
                    baseline[i].Capture(info.meshInfo[i]);
                }
                // TMP can rebuild after Sample; reapply this same sample before it uploads the new mesh.
                ApplyGlyphs(info);
            }

            private bool Matches(TMP_TextInfo info)
            {
                if (info == null || baseline == null || info.characterCount != characterCount || baseline.Length != info.materialCount)
                    return false;
                for (int i = 0; i < baseline.Length; ++i)
                {
                    if (baseline[i] == null || !baseline[i].Matches(info.meshInfo[i]))
                        return false;
                }
                return true;
            }

            private void ApplyGlyphs(TMP_TextInfo info)
            {
                for (int i = 0; i < baseline.Length; ++i)
                    baseline[i].Restore(info.meshInfo[i]);
                for (int i = 0; i < info.characterCount; ++i)
                {
                    TMP_CharacterInfo character = info.characterInfo[i];
                    if (!character.isVisible)
                        continue;
                    int material = character.materialReferenceIndex;
                    int vertex = character.vertexIndex;
                    if (material < 0 || material >= baseline.Length || vertex < 0 || vertex + 3 >= baseline[material].Vertices.Length)
                        continue;
                    DialogueGlyphPose pose = DialogueTimelineEvaluator.EvaluateGlyph(Config, sampleTime,
                        Config.layeredEffects ? glyphIndices[i] : i, Config.layeredEffects ? glyphCount : characterCount,
                        ambientTime, revealedThrough);
                    MeshBaseline original = baseline[material];
                    Vector3 center = (original.Vertices[vertex] + original.Vertices[vertex + 2]) * 0.5f;
                    Vector3 offset = new Vector3(pose.offset.x, pose.offset.y, 0f);
                    TMP_MeshInfo mesh = info.meshInfo[material];
                    for (int j = 0; j < 4; ++j)
                    {
                        int index = vertex + j;
                        mesh.vertices[index] = center + (original.Vertices[index] - center) * pose.scale + offset;
                        Color32 color = original.Colors[index];
                        color.a = (byte)Mathf.RoundToInt(color.a * Mathf.Clamp01(pose.opacity));
                        mesh.colors32[index] = color;
                    }
                }
            }

            public void Release()
            {
                if (text != null)
                    text.OnPreRenderText -= OnTextRebuilt;
                baseline = null;
            }
        }

        private sealed class MeshBaseline
        {
            public Vector3[] Vertices;
            public Color32[] Colors;
            private Vector3[] sourceVertices;
            private Color32[] sourceColors;
            private int vertexCount;

            public void Capture(TMP_MeshInfo mesh)
            {
                if (Vertices == null || Vertices.Length != mesh.vertices.Length)
                    Vertices = new Vector3[mesh.vertices.Length];
                if (Colors == null || Colors.Length != mesh.colors32.Length)
                    Colors = new Color32[mesh.colors32.Length];
                sourceVertices = mesh.vertices;
                sourceColors = mesh.colors32;
                vertexCount = mesh.vertexCount;
                Array.Copy(sourceVertices, Vertices, Vertices.Length);
                Array.Copy(sourceColors, Colors, Colors.Length);
            }

            public bool Matches(TMP_MeshInfo mesh)
            {
                return ReferenceEquals(sourceVertices, mesh.vertices) && ReferenceEquals(sourceColors, mesh.colors32) && vertexCount == mesh.vertexCount;
            }

            public void Restore(TMP_MeshInfo mesh)
            {
                Array.Copy(Vertices, mesh.vertices, Vertices.Length);
                Array.Copy(Colors, mesh.colors32, Colors.Length);
            }
        }
    }
}
