// File: Assets/_Project/Scripts/Core/Sfx.cs
// 统一音效出口：对象池 + 音高抖动 + 同音最小间隔 + 并发上限 + 延迟叠层。
//
// 为什么不用 AudioSource.PlayClipAtPoint（原实现只有它）：
//   1) 每次调用都会 new 一个临时 GameObject 再 Destroy —— 割草时每秒十几次，GC 抖动很难看；
//   2) 拿不到 pitch —— 同一把刀连续砍 30 次完全同调，听起来像复读机；
//   3) 没法节流 —— 8 只怪同一帧死亡会 8 层叠成一次爆音，这就是"打群怪刺耳"的来源之一。
//
// 懒加载：第一次 Play 才建池，根节点 DontDestroyOnLoad（换场景/重开时不会被销毁重建）。
// 所有计时都用 unscaledTime：暂停（timeScale = 0）和顿帧（0.04）不会打乱节流窗口。
using System.Collections.Generic;
using UnityEngine;

namespace BrotatoLike.Core
{
    public static class Sfx
    {
        const int PoolSize = 24;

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
        }

        static readonly List<Pending> _pending = new List<Pending>();
        static readonly Dictionary<AudioClip, float> _lastPlayed = new Dictionary<AudioClip, float>();
        static AudioSource[] _pool;
        static SfxRunner _runner;

        /// <summary>
        /// 播放一个 2D 音效。
        /// </summary>
        /// <param name="volume">0~1，最终音量（各武器已按实测 RMS 调过，不要统一填 1）。</param>
        /// <param name="pitch">基准音高（1 = 原调）。&lt; 1 更沉，用来压刺耳高频。</param>
        /// <param name="pitchJitter">随机音高抖动比例（±5% = 0.05）。高频事件给 0.04~0.06，长音 0.02~0.03。</param>
        /// <param name="minInterval">同一 clip 两次播放的最小间隔（秒）。防同帧叠音。</param>
        /// <param name="priority">0 最高 / 256 最低。受击 16、出手 96、命中 64、敌人死亡 96。</param>
        /// <param name="maxConcurrent">同一 clip 同时最多的播放数（0 = 不限）。防群怪死亡叠成爆音。</param>
        public static void Play(AudioClip clip, Vector3 pos, float volume = 1f, float pitch = 1f,
            float pitchJitter = 0.05f, float minInterval = 0f, int priority = 128,
            int maxConcurrent = 0)
        {
            if (clip == null || volume <= 0.001f) return;
            if (!EnsureInit()) return;
            PlayNow(clip, pos, volume, pitch, pitchJitter, minInterval, priority, maxConcurrent);
        }

        /// <summary>延迟播放（叠层用：弓弦响完之后箭风才起，或爆炸尾音 50ms 后铺开）。</summary>
        public static void PlayDelayed(AudioClip clip, Vector3 pos, float delay, float volume = 1f,
            float pitch = 1f, float pitchJitter = 0.05f, float minInterval = 0f, int priority = 128,
            int maxConcurrent = 0)
        {
            if (clip == null || volume <= 0.001f) return;
            if (delay <= 0.0001f)
            {
                Play(clip, pos, volume, pitch, pitchJitter, minInterval, priority, maxConcurrent);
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
                PlayNow(p.clip, p.pos, p.volume, p.pitch, p.pitchJitter, p.minInterval, p.priority, p.maxConcurrent);
            }
        }

        static void PlayNow(AudioClip clip, Vector3 pos, float volume, float pitch, float pitchJitter,
            float minInterval, int priority, int maxConcurrent)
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

            AudioSource src = PickSource();
            if (src == null) return;

            src.transform.position = pos;
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume);
            src.pitch = Mathf.Clamp(pitch * (1f + Random.Range(-pitchJitter, pitchJitter)), 0.3f, 3f);
            src.priority = Mathf.Clamp(priority, 0, 256);
            src.Play();

            _lastPlayed[clip] = now;
        }

        static AudioSource PickSource()
        {
            // 先找空闲的声道
            for (int i = 0; i < _pool.Length; i++)
                if (_pool[i] != null && !_pool[i].isPlaying) return _pool[i];

            // 全忙（极端群怪）：抢走播放进度最靠后的那条 —— 它最接近自然结束，被截断损失最小
            AudioSource oldest = null;
            float maxTime = -1f;
            for (int i = 0; i < _pool.Length; i++)
            {
                var s = _pool[i];
                if (s == null) continue;
                if (s.time > maxTime) { maxTime = s.time; oldest = s; }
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

            _pool = new AudioSource[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0f;   // 全 2D：俯视角割草没必要做声像，还能避免"左边的怪右边响"
                src.dopplerLevel = 0f;
                src.volume = 1f;
                _pool[i] = src;
            }
            return true;
        }
    }
}
