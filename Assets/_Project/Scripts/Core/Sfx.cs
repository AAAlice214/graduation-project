// File: Assets/_Project/Scripts/Core/Sfx.cs
// 统一音效出口：对象池 + 音高抖动 + 同音最小间隔 + 并发上限 + 延迟叠层 + 可选低通。
//
// 为什么不用 AudioSource.PlayClipAtPoint：
//   ① 每次调用都 new 临时 GameObject 再 Destroy —— 割草时每秒十几次，GC 抖动；
//   ② 拿不到 pitch —— 同一刀连砍 30 次完全同调；
//   ③ 没法节流 —— 8 只怪同帧死亡叠成一次爆音。
//
// 【12-17 第三版】每个声道 = 独立子物体（AudioSource + AudioLowPassFilter）。
//   刺耳往往不是音量问题，而是 4~6kHz 的"毛刺"；低通把高频滚掉能留下"火/爆炸"的体感，
//   所以 Play 多了可选 lowPassHz（0 = 不启用）。滤波组件作用于所在 GameObject 的全部
//   AudioSource，因此必须一声道一子物体（不能把 24 个 AudioSource 堆在同一物体上）。
using System.Collections.Generic;
using UnityEngine;

namespace BrotatoLike.Core
{
    public static class Sfx
    {
        const int PoolSize = 24;
        const float MaxCutoff = 22000f;

        struct Pending
        {
            public AudioClip clip;
            public Vector3 pos;
            public float due;
            public float volume;
            public float pitch;
            public float pitchJitter;
            public float minInterval;
            public int priority;
            public int maxConcurrent;
            public float lowPassHz;
        }

        static readonly List<Pending> _pending = new List<Pending>();
        static readonly Dictionary<AudioClip, float> _lastPlayed = new Dictionary<AudioClip, float>();
        static AudioSource[] _pool;
        static AudioLowPassFilter[] _filters;
        static SfxRunner _runner;

        /// <summary>
        /// 播放一个 2D 音效。
        /// </summary>
        /// <param name="volume">0~1，最终音量（各武器已按实测 RMS 调过，不要统一填 1）。</param>
        /// <param name="pitch">基准音高（1 = 原调）。&lt; 1 更沉，用来压刺耳高频。</param>
        /// <param name="pitchJitter">随机音高抖动比例（±5% = 0.05）。高频事件给 0.04~0.06，长音 0.02~0.03。</param>
        /// <param name="minInterval">同一 clip 两次播放的最小间隔（秒）。防同帧叠音。</param>
        /// <param name="priority">0 最高 / 256 最低。</param>
        /// <param name="maxConcurrent">同一 clip 同时最多的播放数（0 = 不限）。</param>
        /// <param name="lowPassHz">低通截止频率（0 = 不启用）。用于消除刺耳高频（例：法师火焰 3800）。</param>
        public static void Play(AudioClip clip, Vector3 pos, float volume = 1f, float pitch = 1f,
            float pitchJitter = 0.05f, float minInterval = 0f, int priority = 128,
            int maxConcurrent = 0, float lowPassHz = 0f)
        {
            if (clip == null || volume <= 0.001f) return;
            if (!EnsureInit()) return;
            PlayNow(clip, pos, volume, pitch, pitchJitter, minInterval, priority, maxConcurrent, lowPassHz);
        }

        /// <summary>延迟播放（叠层用：弓弦响完之后箭风才起，或爆炸尾音几十毫秒后铺开）。</summary>
        public static void PlayDelayed(AudioClip clip, Vector3 pos, float delay, float volume = 1f,
            float pitch = 1f, float pitchJitter = 0.05f, float minInterval = 0f, int priority = 128,
            int maxConcurrent = 0, float lowPassHz = 0f)
        {
            if (clip == null || volume <= 0.001f) return;
            if (delay <= 0.0001f)
            {
                Play(clip, pos, volume, pitch, pitchJitter, minInterval, priority, maxConcurrent, lowPassHz);
                return;
            }
            if (!EnsureInit()) return;

            _pending.Add(new Pending
            {
                clip = clip,
                pos = pos,
                due = Time.unscaledTime + delay,
                volume = volume,
                pitch = pitch,
                pitchJitter = pitchJitter,
                minInterval = minInterval,
                priority = priority,
                maxConcurrent = maxConcurrent,
                lowPassHz = lowPassHz,
            });
        }

        /// <summary>由隐藏的 SfxRunner 每帧驱动。</summary>
        internal static void Tick()
        {
            if (_pending.Count == 0) return;
            float now = Time.unscaledTime;
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                var p = _pending[i];
                if (now < p.due) continue;
                _pending.RemoveAt(i);
                PlayNow(p.clip, p.pos, p.volume, p.pitch, p.pitchJitter, p.minInterval, p.priority,
                    p.maxConcurrent, p.lowPassHz);
            }
        }

        static void PlayNow(AudioClip clip, Vector3 pos, float volume, float pitch, float pitchJitter,
            float minInterval, int priority, int maxConcurrent, float lowPassHz)
        {
            float now = Time.unscaledTime;

            if (minInterval > 0f && _lastPlayed.TryGetValue(clip, out float last) && now - last < minInterval)
                return;

            if (maxConcurrent > 0)
            {
                int playing = 0;
                for (int i = 0; i < _pool.Length; i++)
                {
                    var s = _pool[i];
                    if (s != null && s.isPlaying && s.clip == clip) playing++;
                }
                if (playing >= maxConcurrent) return;
            }

            int idx = PickIndex();
            if (idx < 0) return;
            AudioSource src = _pool[idx];

            src.transform.position = pos;
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume);
            src.pitch = Mathf.Clamp(pitch * (1f + Random.Range(-pitchJitter, pitchJitter)), 0.3f, 3f);
            src.priority = Mathf.Clamp(priority, 0, 256);

            var lpf = _filters[idx];
            if (lpf != null)
            {
                bool on = lowPassHz > 20f && lowPassHz < MaxCutoff - 500f;
                lpf.enabled = on;
                if (on) lpf.cutoffFrequency = Mathf.Clamp(lowPassHz, 20f, MaxCutoff);
            }

            src.Play();

            _lastPlayed[clip] = now;
        }

        /// <summary>返回声道下标。先找空闲；全忙时抢播放进度最靠后（最接近结束）的那条。</summary>
        static int PickIndex()
        {
            for (int i = 0; i < _pool.Length; i++)
                if (_pool[i] != null && !_pool[i].isPlaying) return i;

            int oldest = -1;
            float maxTime = -1f;
            for (int i = 0; i < _pool.Length; i++)
            {
                var s = _pool[i];
                if (s == null) continue;
                if (s.time > maxTime) { maxTime = s.time; oldest = i; }
            }
            return oldest;
        }

        static bool EnsureInit()
        {
            if (_pool != null && _runner != null) return true;

            var go = new GameObject("[SfxPool]");
            Object.DontDestroyOnLoad(go);
            _runner = go.AddComponent<SfxRunner>();
            _pending.Clear();
            _lastPlayed.Clear();

            _pool = new AudioSource[PoolSize];
            _filters = new AudioLowPassFilter[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var vgo = new GameObject("voice" + i);
                vgo.transform.SetParent(go.transform, false);

                var src = vgo.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0f;   // 全 2D：俯视角割草没必要做声像
                src.dopplerLevel = 0f;
                src.volume = 1f;

                var lpf = vgo.AddComponent<AudioLowPassFilter>();
                lpf.cutoffFrequency = MaxCutoff;
                lpf.lowpassResonanceQ = 1f;
                lpf.enabled = false;     // 默认不启用，避免无谓滤波开销

                _pool[i] = src;
                _filters[i] = lpf;
            }
            return true;
        }
    }
}
