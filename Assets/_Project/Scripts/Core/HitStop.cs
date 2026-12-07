// File: Assets/_Project/Scripts/Core/HitStop.cs
// 顿帧（hit stop）：命中瞬间把 timeScale 压到 0.04，维持 0.03~0.06s 再恢复。
//
// 为什么它是"打击感"的第一杠杆：
//   同样的伤害、同样的火花，有没有这 3 帧停顿，手感差一个档次。
//   因为人判断"打中了"靠的是**世界为这一下让路**——所有东西都停顿，只有特效在动。
//   成本几乎为零：改一个全局浮点数，不需要任何美术资源。
//
// 用 RuntimeInitializeOnLoadMethod 自建宿主，是为了不依赖场景装配：
//   命中方在 WeaponBase 里，直接 HitStop.Freeze(0.035f) 就行，
//   不会因为"忘了在场景里挂一个管理器"而静默失效。
using UnityEngine;

namespace BrotatoLike.Core
{
    public class HitStop : MonoBehaviour
    {
        static HitStop _i;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (_i != null) return;
            var go = new GameObject("~HitStop") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            _i = go.AddComponent<HitStop>();
        }

        float _left;

        /// <summary>
        /// 冻结 duration 秒（不受 timeScale 影响计时）。多次调用取最长的那次，不叠加。
        /// timeScale 只在"正在正常运行"时才会被压下去——暂停/阵亡时不要抢方向盘。
        /// </summary>
        public static void Freeze(float duration, float timeScale = 0.04f)
        {
            if (_i == null || duration <= 0f) return;
            if (Time.timeScale <= 0.001f) return;

            _i._left = Mathf.Max(_i._left, duration);
            Time.timeScale = Mathf.Min(Time.timeScale, timeScale);
        }

        void Update()
        {
            if (_left <= 0f) return;

            // 被暂停接管（timeScale = 0）时别抢方向盘：
            // 否则"命中瞬间按 Esc"会在 35ms 后把 timeScale 从 0 拉回 1，暂停直接失效。
            if (Time.timeScale <= 0.001f) { _left = 0f; return; }

            // 必须用 unscaledDeltaTime：此时 deltaTime 已经被自己压成 0.04 倍了
            _left -= Time.unscaledDeltaTime;
            if (_left > 0f) return;

            _left = 0f;
            Time.timeScale = 1f;
        }

        void OnDisable()
        {
            // 兜底：脚本被禁/退出 Play 时别把 timeScale 留在 0.04（编辑器里会表现为"游戏卡死"）
            if (Time.timeScale < 1f) Time.timeScale = 1f;
            _left = 0f;
        }
    }
}
