using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace TBGame
{
    public enum DialogueTrackType { Image, Text, Screen }
    public enum DialogueClipEffect { Transform, Fade, Shake, TextWave, Typewriter, Flash }
    public enum DialogueEffectPreset { FadeIn, FadeOut, SlideLeft, SlideUp, ShakeHorizontal, ShakeVertical, TextWave, Typewriter, TypewriterPop, FlashWhite, ScreenShake }
    public enum DialogueProperty { PositionX, PositionY, Rotation, ScaleX, ScaleY, Opacity, ColorR, ColorG, ColorB }
    public enum DialogueExtrapolation { BaseValue, Hold }
    public enum DialogueAudioKind { Voice, Sound, Ambience }

    [Serializable]
    public class DialoguePropertyTrack
    {
        public string id;
        [Tooltip("独立动画属性")] public DialogueProperty property;
        public bool enabled = true;
        [Tooltip("横轴为秒，纵轴为属性实际值")] public AnimationCurve keys = new AnimationCurve();
        [Tooltip("首个关键帧之前的行为")] public DialogueExtrapolation before = DialogueExtrapolation.BaseValue;
        [Tooltip("末个关键帧之后的行为")] public DialogueExtrapolation after = DialogueExtrapolation.Hold;
    }

    [Serializable]
    public class DialogueWaitMarker
    {
        public string id;
        public string name = "等待继续";
        [Min(0)] public float time;
        [Min(0), Tooltip("自动播放模式的阅读停留时间")] public float autoDelay = 1f;
        [Tooltip("等待当前配音结束后才允许自动继续")] public bool waitForVoice = true;
    }

    [Serializable]
    public class DialogueAudioClipConfig
    {
        public string id;
        public string name = "音频";
        public DialogueAudioKind kind;
        public AudioClip clip;
        [Min(0)] public float start;
        [Min(0.01f)] public float duration = 1f;
        [Min(0), Tooltip("源音频裁剪起点（秒）")] public float offset;
        [Range(0, 1)] public float volume = 1f;
        public bool loop;
        [Tooltip("归一化时间的音量包络")] public AnimationCurve volumeCurve = AnimationCurve.Linear(0, 1, 1, 1);
    }

    [Serializable]
    public class DialogueTimelineConfig
    {
        [Tooltip("参考画布尺寸，所有位置以画布正中心为原点，向右/上为正")]
        public Vector2 canvasSize = new Vector2(1920, 1080);
        [Min(0.1f), Tooltip("节点时间轴总时长（秒）")]
        public float duration = 3f;
        [Tooltip("时间轴结束后等待点击；有分支时始终等待选择")]
        public bool waitForInput = true;
        [Tooltip("固定结束边界；超出边界的片段由编辑器报告，不随静音改变时长")]
        public bool explicitDuration;
        [Tooltip("继承实际上一节点的持久对象；关闭时以本节点作为完整舞台快照")]
        public bool inheritStage;
        public List<DialogueTrackConfig> tracks = new List<DialogueTrackConfig>();
        public List<DialogueWaitMarker> waits = new List<DialogueWaitMarker>();
        public List<DialogueAudioClipConfig> audio = new List<DialogueAudioClipConfig>();
    }

    [Serializable]
    public class DialogueTrackConfig
    {
        public string name = "图片轨道";
        [Tooltip("舞台对象稳定标识；跨节点引用相同标识可继承状态")]
        public string objectId;
        public DialogueTrackType type;
        public bool muted;
        [Tooltip("禁止编辑和拖动；不影响正式播放")]
        public bool locked;
        [Tooltip("基础属性求值后叠加震动和逐字波浪；旧资产保留原覆盖语义")]
        public bool layeredEffects;
        [Tooltip("震动与波浪使用氛围时钟，等待点击时仍继续")]
        public bool ambientMotion;
        [Tooltip("供后续继承节点保留的对象，关闭时本节点退出后移除")]
        public bool persistAcrossNodes;
        [Tooltip("从同标识对象继承基础变换与透明度，不把震动偏移写回基础状态")]
        public bool inheritPose;
        public Sprite sprite;
        [TextArea(2, 5)] public string text = "演出文字";
        [Tooltip("使用所在节点的姓名与正文，否则使用轨道自己的文字")]
        public bool useNodeText = true;
        public TMP_FontAsset font;
        [Min(1)] public float fontSize = 48f;
        public TextAlignmentOptions alignment = TextAlignmentOptions.Center;
        public Vector2 size = new Vector2(600, 400);
        [Tooltip("相对画布正中心的位置，单位为参考画布像素")]
        public Vector2 position;
        public float rotation;
        public Vector2 scale = Vector2.one;
        public Color color = Color.white;
        public List<DialogueClipConfig> clips = new List<DialogueClipConfig>();
        public List<DialoguePropertyTrack> properties = new List<DialoguePropertyTrack>();
    }

    [Serializable]
    public class DialogueClipConfig
    {
        public string name = "动画片段";
        public string id;
        public DialogueClipEffect effect;
        public bool enabled = true;
        [Tooltip("新版叠加模式下，在片段开始前保持起始值")]
        public bool holdStart;
        [Tooltip("新版显字模式将全部字符均匀分配到片段时长，否则按字速自然完成")]
        public bool fitTextDuration;
        [Min(0)] public float start;
        [Min(0.01f)] public float duration = 1f;
        [Tooltip("变换、透明度和打字机片段结束后保持终值；震动/波浪/闪光只在片段内生效")]
        public bool holdEnd = true;
        [Tooltip("横轴为归一化时间，纵轴为插值进度；允许超出0~1形成弹性效果")]
        public AnimationCurve curve = AnimationCurve.EaseInOut(0, 0, 1, 1);
        public Vector2 fromPosition;
        public Vector2 toPosition;
        public float fromRotation;
        public float toRotation;
        public Vector2 fromScale = Vector2.one;
        public Vector2 toScale = Vector2.one;
        [Range(0, 1)] public float fromOpacity;
        [Range(0, 1)] public float toOpacity = 1f;
        [Tooltip("震动或文字波浪的幅度（参考像素）")]
        public Vector2 amplitude = new Vector2(20, 0);
        [Min(0)] public float frequency = 6f;
        [Tooltip("相邻文字之间的波浪相位差（弧度）")]
        public float characterPhase = 0.6f;
        [Min(0.1f)] public float charactersPerSecond = 28f;
        [Min(0.01f)] public float characterDuration = 0.2f;
        public Vector2 characterOffset = new Vector2(0, -20);
        public AnimationCurve characterScale = AnimationCurve.Linear(0, 1, 1, 1);
        public AnimationCurve characterOpacity = AnimationCurve.EaseInOut(0, 0, 1, 1);
    }
}
