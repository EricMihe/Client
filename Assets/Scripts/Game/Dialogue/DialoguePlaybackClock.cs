using System;
using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 无副作用的编排/氛围双时钟。一次 Tick 最多抵达一个等待点，剩余帧时间不补跑。
    /// Seek 只定位；等待点在后续 Tick 才生效，不调用事件、音频或渲染器。
    /// </summary>
    public sealed class DialoguePlaybackClock
    {
        private struct WaitEntry
        {
            public DialogueWaitMarker marker;
            public float time;
            public int order;
        }

        private readonly List<WaitEntry> waits = new List<WaitEntry>();
        private float duration;
        private float waited;
        private int nextWait;

        public float Time { get; private set; }
        public float AmbientTime { get; private set; }
        public bool Waiting { get; private set; }
        public bool Complete { get; private set; }
        public DialogueWaitMarker CurrentWait => Waiting ? waits[nextWait].marker : null;
        public bool Paused { get; set; }

        public void Reset(DialogueTimelineConfig timeline)
        {
            waits.Clear();
            // 与编辑器/渲染器共用时长定义，显式边界不会被外部等待点扩张。
            duration = timeline == null ? 0f : NonNegative(DialogueTimelineEvaluator.GetDuration(timeline));
            if (timeline != null && timeline.waits != null)
            {
                for (int i = 0; i < timeline.waits.Count; ++i)
                {
                    DialogueWaitMarker marker = timeline.waits[i];
                    if (marker == null || !IsFinite(marker.time) || marker.time > duration)
                        continue;
                    waits.Add(new WaitEntry { marker = marker, time = NonNegative(marker.time), order = i });
                }
            }
            // 同时间点按配置顺序逐个等待，不使用ID或时间作去重键。
            waits.Sort((a, b) => a.time != b.time ? a.time.CompareTo(b.time) : a.order.CompareTo(b.order));
            nextWait = 0;
            waited = 0f;
            Time = AmbientTime = 0f;
            Waiting = false;
            Complete = duration <= 0f && waits.Count == 0;
            Paused = false;
        }

        public void Seek(float time)
        {
            Time = Mathf.Clamp(NonNegative(time), 0f, duration);
            AmbientTime = Time;
            Waiting = false;
            waited = 0f;
            nextWait = 0;
            // 落点上的marker仍可在下一次Tick进入；落点之前的marker不追补。
            while (nextWait < waits.Count && waits[nextWait].time < Time)
                ++nextWait;
            Complete = Time >= duration && nextWait >= waits.Count;
        }

        public void Tick(float delta, bool autoAdvance = false, bool voicePlaying = false)
        {
            if (Paused) return;
            delta = NonNegative(delta);
            AmbientTime += delta;
            if (Waiting)
            {
                waited += delta;
                DialogueWaitMarker marker = CurrentWait;
                if (autoAdvance && waited >= NonNegative(marker.autoDelay) && (!marker.waitForVoice || !voicePlaying))
                    Continue();
                return;
            }
            if (Complete) return;
            float target = Mathf.Min(duration, Time + delta);
            if (nextWait < waits.Count && waits[nextWait].time <= target)
            {
                Time = waits[nextWait].time;
                Waiting = true;
                waited = 0f;
                return;
            }
            Time = target;
            Complete = Time >= duration;
        }

        /// <summary>仅释放已进入的一个等待点；重复调用不会预存下一次推进。</summary>
        public void Continue()
        {
            if (!Waiting || Paused) return;
            Waiting = false;
            waited = 0f;
            ++nextWait;
            Complete = Time >= duration && nextWait >= waits.Count;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static float NonNegative(float value) => IsFinite(value) ? Mathf.Max(0f, value) : 0f;
    }
}
