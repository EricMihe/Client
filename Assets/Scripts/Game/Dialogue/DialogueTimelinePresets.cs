using System;
using UnityEngine;

namespace TBGame
{
    public static class DialogueTimelinePresets
    {
        public static DialogueClipConfig Create(DialogueEffectPreset preset, DialogueTrackConfig track, float start = 0f)
        {
            Vector2 position = track == null ? Vector2.zero : track.position;
            Vector2 scale = track == null ? Vector2.one : track.scale;
            float rotation = track == null ? 0f : track.rotation;
            DialogueClipConfig clip = new DialogueClipConfig
            {
                name = preset.ToString(),
                id = Guid.NewGuid().ToString("N"),
                holdStart = true,
                fitTextDuration = true,
                start = Mathf.Max(0f, start),
                duration = 0.6f,
                fromPosition = position,
                toPosition = position,
                fromScale = scale,
                toScale = scale,
                fromRotation = rotation,
                toRotation = rotation,
                curve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f),
                characterScale = AnimationCurve.Linear(0f, 1f, 1f, 1f),
                characterOpacity = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f)
            };

            switch (preset)
            {
                case DialogueEffectPreset.FadeIn:
                    clip.effect = DialogueClipEffect.Fade;
                    clip.fromOpacity = 0f;
                    clip.toOpacity = 1f;
                    break;
                case DialogueEffectPreset.FadeOut:
                    clip.effect = DialogueClipEffect.Fade;
                    clip.fromOpacity = 1f;
                    clip.toOpacity = 0f;
                    break;
                case DialogueEffectPreset.SlideLeft:
                    clip.effect = DialogueClipEffect.Transform;
                    clip.fromPosition = position + new Vector2(-500f, 0f);
                    break;
                case DialogueEffectPreset.SlideUp:
                    clip.effect = DialogueClipEffect.Transform;
                    clip.fromPosition = position + new Vector2(0f, 300f);
                    break;
                case DialogueEffectPreset.ShakeHorizontal:
                case DialogueEffectPreset.ShakeVertical:
                case DialogueEffectPreset.ScreenShake:
                    clip.effect = DialogueClipEffect.Shake;
                    clip.holdEnd = false;
                    clip.frequency = 12f;
                    clip.amplitude = preset == DialogueEffectPreset.ShakeHorizontal ? new Vector2(24f, 0f) :
                                     preset == DialogueEffectPreset.ShakeVertical ? new Vector2(0f, 24f) : new Vector2(30f, 20f);
                    clip.curve = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);
                    break;
                case DialogueEffectPreset.TextWave:
                    clip.effect = DialogueClipEffect.TextWave;
                    clip.holdEnd = false;
                    clip.duration = 3f;
                    clip.amplitude = new Vector2(0f, 14f);
                    clip.frequency = 2f;
                    clip.characterPhase = 0.6f;
                    clip.curve = AnimationCurve.Linear(0f, 1f, 1f, 1f);
                    break;
                case DialogueEffectPreset.Typewriter:
                case DialogueEffectPreset.TypewriterPop:
                    clip.effect = DialogueClipEffect.Typewriter;
                    clip.duration = 3f;
                    clip.charactersPerSecond = 28f;
                    clip.characterDuration = preset == DialogueEffectPreset.TypewriterPop ? 0.3f : 0.15f;
                    clip.characterOffset = new Vector2(0f, -20f);
                    clip.curve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
                    if (preset == DialogueEffectPreset.TypewriterPop)
                    {
                        clip.characterScale = new AnimationCurve(
                            new Keyframe(0f, 0.6f), new Keyframe(0.55f, 1.3f), new Keyframe(1f, 1f));
                    }
                    break;
                case DialogueEffectPreset.FlashWhite:
                    clip.effect = DialogueClipEffect.Flash;
                    clip.holdEnd = false;
                    clip.duration = 0.35f;
                    clip.fromOpacity = 1f;
                    clip.toOpacity = 0f;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(preset), preset, "Unknown dialogue effect preset.");
            }
            return clip;
        }
    }
}
