using UnityEngine;

namespace TBGame
{
    public struct DialogueTrackPose
    {
        public Vector2 position;
        public Vector2 scale;
        public float rotation;
        public float opacity;
        public Color color;
    }

    public struct DialogueGlyphPose
    {
        public Vector2 offset;
        public float scale;
        public float opacity;
    }

    public static class DialogueTimelineEvaluator
    {
        private const float Tau = Mathf.PI * 2f;

        public static float GetDuration(DialogueTimelineConfig timeline)
        {
            float duration = timeline == null ? 0.1f : Mathf.Max(0.1f, timeline.duration);
            if (timeline == null || timeline.explicitDuration) return duration;
            if (timeline.tracks != null)
                foreach (var track in timeline.tracks)
                {
                    if (track == null || track.muted) continue;
                    if (track.clips != null)
                        foreach (var clip in track.clips)
                            if (clip != null && clip.enabled) duration = Mathf.Max(duration, clip.start + clip.duration);
                    if (track.properties != null)
                        foreach (var property in track.properties)
                            if (property != null && property.enabled && property.keys != null && property.keys.length > 0)
                                duration = Mathf.Max(duration, property.keys[property.keys.length - 1].time);
                }
            if (timeline.waits != null)
                foreach (var wait in timeline.waits)
                    if (wait != null) duration = Mathf.Max(duration, wait.time);
            if (timeline.audio != null)
                foreach (var audio in timeline.audio)
                    if (audio != null && audio.clip != null) duration = Mathf.Max(duration, audio.start + audio.duration);
            return duration;
        }

        public static DialogueTrackPose Evaluate(DialogueTrackConfig track, float time) => EvaluateTrack(track, time, true, time);

        internal static DialogueTrackPose EvaluateTrack(DialogueTrackConfig track, float time, bool includeShake, float ambientTime = -1)
        {
            var pose = new DialogueTrackPose
            {
                position = track == null ? Vector2.zero : track.position,
                scale = track == null ? Vector2.one : track.scale,
                rotation = track == null ? 0 : track.rotation,
                opacity = track == null || track.muted || track.type == DialogueTrackType.Screen ? 0 : track.color.a,
                color = track == null ? Color.white : track.color
            };
            if (track == null || track.muted) return pose;
            float phaseTime = track.ambientMotion && ambientTime >= 0 ? ambientTime : time;
            var pending = FindPending(track, DialogueClipEffect.Transform, time);
            if (pending != null) ApplyTransform(ref pose, pending, 0);
            pending = FindPending(track, DialogueClipEffect.Fade, time);
            if (pending != null) pose.opacity = track.color.a * pending.fromOpacity;
            Vector2 shake = Vector2.zero;
            if (track.clips != null)
                foreach (var clip in track.clips)
                {
                    if (clip == null || !clip.enabled || time < clip.start) continue;
                    switch (clip.effect)
                    {
                        case DialogueClipEffect.Transform:
                            if (Contributes(clip, time)) ApplyTransform(ref pose, clip, Progress(clip, time));
                            break;
                        case DialogueClipEffect.Fade:
                            if (Contributes(clip, time)) pose.opacity = track.color.a * Mathf.LerpUnclamped(clip.fromOpacity, clip.toOpacity, Progress(clip, time));
                            break;
                        case DialogueClipEffect.Shake:
                            if (includeShake && IsActive(clip, time))
                            {
                                if (track.layeredEffects) shake += EvaluateShake(clip, time, phaseTime);
                                else pose.position = track.position + EvaluateShake(clip, time, phaseTime);
                            }
                            break;
                        case DialogueClipEffect.Flash:
                            if (IsActive(clip, time)) pose.opacity = track.color.a * Mathf.LerpUnclamped(clip.fromOpacity, clip.toOpacity, Curve(clip.curve, NormalizedTime(clip, time)));
                            break;
                    }
                }
            if (track.properties != null)
                foreach (var property in track.properties)
                {
                    if (property == null || !property.enabled) continue;
                    float value = EvaluateProperty(property, time, PropertyValue(pose, property.property));
                    switch (property.property)
                    {
                        case DialogueProperty.PositionX: pose.position.x = value; break;
                        case DialogueProperty.PositionY: pose.position.y = value; break;
                        case DialogueProperty.Rotation: pose.rotation = value; break;
                        case DialogueProperty.ScaleX: pose.scale.x = value; break;
                        case DialogueProperty.ScaleY: pose.scale.y = value; break;
                        case DialogueProperty.Opacity: pose.opacity = value; break;
                        case DialogueProperty.ColorR: pose.color.r = value; break;
                        case DialogueProperty.ColorG: pose.color.g = value; break;
                        case DialogueProperty.ColorB: pose.color.b = value; break;
                    }
                }
            pose.position += shake;
            pose.opacity = Mathf.Clamp01(pose.opacity);
            return pose;
        }

        public static float PropertyValue(DialogueTrackPose pose, DialogueProperty property)
        {
            switch (property)
            {
                case DialogueProperty.PositionX: return pose.position.x;
                case DialogueProperty.PositionY: return pose.position.y;
                case DialogueProperty.Rotation: return pose.rotation;
                case DialogueProperty.ScaleX: return pose.scale.x;
                case DialogueProperty.ScaleY: return pose.scale.y;
                case DialogueProperty.Opacity: return pose.opacity;
                case DialogueProperty.ColorR: return pose.color.r;
                case DialogueProperty.ColorG: return pose.color.g;
                case DialogueProperty.ColorB: return pose.color.b;
                default: return 0;
            }
        }

        public static float EvaluateProperty(DialoguePropertyTrack property, float time, float baseValue)
        {
            var keys = property.keys;
            if (!property.enabled || keys == null || keys.length == 0) return baseValue;
            if (time < keys[0].time)
                return property.before == DialogueExtrapolation.Hold ? keys[0].value : baseValue;
            if (time > keys[keys.length - 1].time)
                return property.after == DialogueExtrapolation.Hold ? keys[keys.length - 1].value : baseValue;
            return keys.Evaluate(time);
        }

        public static DialogueGlyphPose EvaluateGlyph(DialogueTrackConfig track, float time, int characterIndex) =>
            EvaluateGlyph(track, time, characterIndex, characterIndex + 1, time);

        public static DialogueGlyphPose EvaluateGlyph(DialogueTrackConfig track, float time, int characterIndex,
            int characterCount, float ambientTime, float revealedThrough = -1)
        {
            var pose = IdentityGlyph();
            if (track == null || track.muted || track.clips == null) return pose;
            var pending = FindPending(track, DialogueClipEffect.Typewriter, time);
            if (pending != null) pose = HiddenGlyph(pending);
            Vector2 waveOffset = Vector2.zero;
            foreach (var clip in track.clips)
            {
                if (clip == null || !clip.enabled || time < clip.start) continue;
                if (clip.effect == DialogueClipEffect.Typewriter && Contributes(clip, time))
                    pose = clip.start <= revealedThrough ? IdentityGlyph() : Typewriter(clip, time, Mathf.Max(0, characterIndex), characterCount, track.layeredEffects);
                else if (clip.effect == DialogueClipEffect.TextWave && IsActive(clip, time))
                {
                    float phaseTime = track.ambientMotion ? ambientTime : time;
                    if (track.layeredEffects) phaseTime -= clip.start;
                    float wave = Mathf.Sin(phaseTime * Tau * Mathf.Max(0, clip.frequency) - characterIndex * clip.characterPhase);
                    Vector2 offset = clip.amplitude * (wave * Curve(clip.curve, NormalizedTime(clip, time)));
                    if (track.layeredEffects) waveOffset += offset;
                    else pose.offset = offset;
                }
            }
            pose.offset += waveOffset;
            return pose;
        }

        public static bool IsTextRevealing(DialogueTrackConfig track, float time, int characterCount, float revealedThrough = -1)
        {
            if (track == null || track.muted || track.clips == null || characterCount <= 0) return false;
            DialogueClipConfig active = null;
            foreach (var clip in track.clips)
                if (clip != null && clip.enabled && clip.effect == DialogueClipEffect.Typewriter && Contributes(clip, time)) active = clip;
            if (active == null || active.start <= revealedThrough) return false;
            var glyph = Typewriter(active, time, characterCount - 1, characterCount, track.layeredEffects);
            return glyph.opacity < 0.9999f || Mathf.Abs(glyph.scale - 1) > 0.0001f || glyph.offset.sqrMagnitude > 0.0001f;
        }

        internal static Vector2 EvaluateShake(DialogueClipConfig clip, float time, float phaseTime = -1)
        {
            if (clip == null || !clip.enabled || clip.effect != DialogueClipEffect.Shake || !IsActive(clip, time)) return Vector2.zero;
            float wave = Mathf.Sin(((phaseTime < 0 ? time : phaseTime) - clip.start) * Tau * Mathf.Max(0, clip.frequency));
            return clip.amplitude * (wave * Curve(clip.curve, NormalizedTime(clip, time)));
        }

        private static DialogueClipConfig FindPending(DialogueTrackConfig track, DialogueClipEffect effect, float time)
        {
            DialogueClipConfig result = null;
            if (track.clips == null) return null;
            foreach (var clip in track.clips)
                if (clip != null && clip.enabled && clip.effect == effect && time < clip.start &&
                    (!track.layeredEffects || clip.holdStart) && (result == null || clip.start <= result.start)) result = clip;
            return result;
        }

        private static void ApplyTransform(ref DialogueTrackPose pose, DialogueClipConfig clip, float progress)
        {
            pose.position = Vector2.LerpUnclamped(clip.fromPosition, clip.toPosition, progress);
            pose.scale = Vector2.LerpUnclamped(clip.fromScale, clip.toScale, progress);
            pose.rotation = Mathf.LerpUnclamped(clip.fromRotation, clip.toRotation, progress);
        }

        private static DialogueGlyphPose Typewriter(DialogueClipConfig clip, float time, int index, int characterCount, bool layered)
        {
            float normalized = NormalizedTime(clip, time);
            if (!layered && normalized >= 1) return IdentityGlyph();
            if (normalized <= 0) return HiddenGlyph(clip);
            float appearDuration = Mathf.Max(0.01f, clip.characterDuration);
            float interval = 1 / Mathf.Max(0.1f, clip.charactersPerSecond);
            if (layered && clip.fitTextDuration)
            {
                appearDuration = Mathf.Min(appearDuration, Duration(clip));
                interval = characterCount <= 1 ? 0 : Mathf.Max(0, Duration(clip) - appearDuration) / (characterCount - 1);
            }
            float elapsed = layered ? time - clip.start : Mathf.Clamp01(Curve(clip.curve, normalized)) * Duration(clip);
            float age = elapsed - index * interval;
            if (age <= 0) return HiddenGlyph(clip);
            float progress = age / appearDuration;
            if (progress >= 1) return IdentityGlyph();
            return new DialogueGlyphPose
            {
                offset = Vector2.LerpUnclamped(clip.characterOffset, Vector2.zero, progress),
                scale = Curve(clip.characterScale, progress, 1),
                opacity = Mathf.Clamp01(Curve(clip.characterOpacity, progress))
            };
        }

        private static DialogueGlyphPose IdentityGlyph() => new DialogueGlyphPose { scale = 1, opacity = 1 };
        private static DialogueGlyphPose HiddenGlyph(DialogueClipConfig clip) => new DialogueGlyphPose
        {
            offset = clip.characterOffset, scale = Curve(clip.characterScale, 0, 1), opacity = 0
        };
        private static float Duration(DialogueClipConfig clip) => Mathf.Max(0.0001f, clip.duration);
        private static float NormalizedTime(DialogueClipConfig clip, float time) => Mathf.Clamp01((time - clip.start) / Duration(clip));
        private static bool IsActive(DialogueClipConfig clip, float time) => time >= clip.start && time < clip.start + Duration(clip);
        private static bool Contributes(DialogueClipConfig clip, float time) => time >= clip.start && (clip.holdEnd || time <= clip.start + Duration(clip));
        private static float Progress(DialogueClipConfig clip, float time)
        {
            float normalized = NormalizedTime(clip, time);
            return normalized <= 0 ? 0 : normalized >= 1 ? 1 : Curve(clip.curve, normalized);
        }
        private static float Curve(AnimationCurve curve, float time, float? fallback = null) =>
            curve == null || curve.length == 0 ? fallback ?? time : curve.Evaluate(time);
    }
}
