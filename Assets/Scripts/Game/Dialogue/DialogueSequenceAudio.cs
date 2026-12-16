using System;
using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 单个播放会话拥有的音频，不使用MusicMgr或全局AudioListener开关。
    /// Advance仅用于正向正式播放（含等待时的同时间采样），编辑器Seek不应调用此类。
    /// 已触发音频按独立DSP时间继续，编排等待不会截断配音或冻结氛围。
    /// </summary>
    public sealed class DialogueSequenceAudio : IDisposable
    {
        private sealed class Cue
        {
            public DialogueAudioClipConfig config;
            public AudioSource source;
            public bool triggered;
            public bool active;
            public bool resume;
            public int offsetSample;
            public float length;
            public double elapsed;
        }

        private readonly List<Cue> cues = new List<Cue>();
        private GameObject root;
        private bool paused;
        private double lastDspTime;

        public bool IsVoicePlaying
        {
            get
            {
                foreach (Cue cue in cues)
                    if (cue.active && cue.config.kind == DialogueAudioKind.Voice && cue.source != null
                        && cue.elapsed < cue.length && (paused || cue.source.isPlaying))
                        return true;
                return false;
            }
        }

        public void Build(DialogueTimelineConfig timeline)
        {
            Stop();
            paused = false;
            lastDspTime = AudioSettings.dspTime;
            if (timeline == null || timeline.audio == null) return;
            foreach (DialogueAudioClipConfig config in timeline.audio)
            {
                if (config == null || config.clip == null || !Finite(config.start)) continue;
                cues.Add(new Cue { config = config });
            }
            if (cues.Count > 0)
                root = new GameObject("DialogueSequenceAudio");
        }

        public void Advance(float previousTime, float time)
        {
            UpdateSources();
            if (paused || !Finite(previousTime) || !Finite(time) || time < previousTime) return;
            foreach (Cue cue in cues)
            {
                float start = Mathf.Max(0f, cue.config.start);
                if (cue.triggered || start > time) continue;
                // 包含零时刻/相等边界，但每个列表条目在Build周期内只触发一次。
                // 已越过的触发点不补播；向后Seek也不会重置triggered。
                cue.triggered = true;
                if (start >= previousTime) StartCue(cue);
            }
        }

        public void SetPaused(bool value)
        {
            if (paused == value) return;
            UpdateSources();
            paused = value;
            foreach (Cue cue in cues)
            {
                if (!cue.active || cue.source == null) continue;
                if (value)
                {
                    cue.resume = cue.source.isPlaying;
                    if (cue.resume) cue.source.Pause();
                }
                else
                {
                    if (cue.resume) cue.source.UnPause();
                    cue.resume = false;
                }
            }
            lastDspTime = AudioSettings.dspTime;
        }

        /// <summary>只停止、销毁本会话的源；不动旧节点BGM或MusicMgr的音效。</summary>
        public void Stop()
        {
            foreach (Cue cue in cues)
                if (cue.source != null) cue.source.Stop();
            cues.Clear();
            if (root != null)
            {
                root.SetActive(false);
                UnityEngine.Object.Destroy(root);
                root = null;
            }
        }

        public void Dispose() => Stop();

        private void StartCue(Cue cue)
        {
            AudioClip clip = cue.config.clip;
            if (root == null || clip == null || clip.length <= 0f || clip.samples <= 0 || clip.frequency <= 0) return;
            double requestedOffset = Finite(cue.config.offset) ? cue.config.offset : 0d;
            int offsetSample = (int)Math.Min(clip.samples - 1d, Math.Max(0d, requestedOffset * clip.frequency));
            cue.offsetSample = offsetSample;
            float available = (float)(clip.samples - offsetSample) / clip.frequency;
            float requested = Finite(cue.config.duration) && cue.config.duration > 0f ? cue.config.duration : available;
            cue.length = cue.config.loop ? requested : Mathf.Min(requested, available);
            var child = new GameObject(string.IsNullOrEmpty(cue.config.name) ? "Cue" : cue.config.name);
            child.transform.SetParent(root.transform, false);
            cue.source = child.AddComponent<AudioSource>();
            cue.source.playOnAwake = false;
            cue.source.spatialBlend = 0f;
            cue.source.clip = clip;
            cue.source.loop = cue.config.loop;
            cue.source.timeSamples = offsetSample;
            cue.elapsed = 0d;
            cue.active = true;
            ApplyVolume(cue);
            cue.source.Play();
        }

        private void UpdateSources()
        {
            double now = AudioSettings.dspTime;
            double delta = Math.Max(0d, now - lastDspTime);
            lastDspTime = now;
            if (paused) return;
            foreach (Cue cue in cues)
            {
                if (!cue.active || cue.source == null) continue;
                cue.elapsed += delta;
                if (cue.elapsed >= cue.length)
                {
                    cue.source.Stop();
                    cue.active = false;
                    continue;
                }
                // 循环后恢复裁剪起点，始终使用合法采样下标（不能把time设置为clip.length）。
                if (cue.config.loop && cue.offsetSample > 0 && cue.source.timeSamples < cue.offsetSample)
                {
                    int available = cue.source.clip.samples - cue.offsetSample;
                    cue.source.timeSamples = cue.offsetSample + Mathf.Max(0, cue.source.timeSamples) % available;
                }
                ApplyVolume(cue);
            }
        }

        private static void ApplyVolume(Cue cue)
        {
            float progress = cue.length > 0f ? Mathf.Clamp01((float)(cue.elapsed / cue.length)) : 1f;
            AnimationCurve curve = cue.config.volumeCurve;
            float envelope = curve != null && curve.length > 0 ? curve.Evaluate(progress) : 1f;
            float volume = cue.config.volume * envelope;
            cue.source.volume = Finite(volume) ? Mathf.Clamp01(volume) : 0f;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
