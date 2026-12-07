// File: Assets/_Project/Scripts/Combat/SpriteFx.cs
// 一次性帧特效：播完自动销毁。受击火花、死亡爆散、尸体留影都用它。
//
// 为什么单独一个组件而不是塞进 Enemy/Player：
//   同一个东西要在三个地方播（敌人受击、敌人死亡、玩家受击/死亡），
//   而且特效的生命周期和宿主不同步 —— 敌人 Destroy 之后死亡烟雾还得继续播 0.4s。
//   所以特效永远是独立 GameObject，挂在世界里，不挂在宿主下面。
//
// 注意：每次播放都会 new 一个 GameObject + 一次数组引用，M1 够用；
// 高频特效（子弹命中）等 M3 对象池一起收。
using UnityEngine;

namespace BrotatoLike.Combat
{
    public class SpriteFx : MonoBehaviour
    {
        SpriteRenderer _sr;
        Sprite[] _frames;
        float _dur, _t;
        float _scaleFrom, _scaleTo;
        Color _tint;

        /// <summary>淡出起点（0~1）：0.45 表示前 45% 时间不透明，之后线性淡出。</summary>
        const float FadeStart = 0.45f;

        /// <param name="size">起始**直径（米）**。按 sprite 自身宽度换算成 localScale，
        /// 所以调用方填的是"这个特效在屏幕上多大"，不用关心 PPU/原图像素</param>
        /// <param name="duration">总时长（秒）</param>
        /// <param name="tint">染色，配合白色素材做区分（血雾偏红、烟雾偏灰）</param>
        /// <param name="order">sortingOrder：敌人 5、玩家 10、武器 12 → 特效统一 30 以上，永远压在上面</param>
        /// <param name="scaleTo">结束时的缩放倍率，大于 1 才有"炸开"的感觉</param>
        public static SpriteFx Play(Sprite[] frames, Vector3 pos, float size, float duration,
                                    Color tint, int order, float scaleTo = 1.4f, float rotationDeg = 0f)
        {
            if (frames == null || frames.Length == 0) return null;

            var go = new GameObject("Fx_Sprite");
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, 0f, rotationDeg);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = frames[0];
            sr.color = tint;
            sr.sortingOrder = order;

            // 贴图 PPU=16 时，40×40 的爆散天然就有 2.5 米宽，
            // 所以必须按 sprite 实际宽度折算，否则"0.55 倍"会是 1.8 米的大光斑。
            float natural = sr.sprite != null ? sr.sprite.bounds.size.x : 0f;
            float baseScale = natural > 0.001f ? size / natural : size;

            var fx = go.AddComponent<SpriteFx>();
            fx._sr = sr;
            fx._frames = frames;
            fx._dur = Mathf.Max(0.02f, duration);
            fx._scaleFrom = baseScale;
            fx._scaleTo = baseScale * Mathf.Max(0.01f, scaleTo);
            fx._tint = tint;
            fx.ApplyScale(0f);
            fx.ApplyFrame(0);

            return fx;
        }

        void Update()
        {
            // 用 unscaledDeltaTime：M2 做受击顿帧/慢动作时，特效不该跟着冻住
            _t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(_t / _dur);

            ApplyFrame(k);
            ApplyScale(k);

            Color c = _tint;
            c.a *= k <= FadeStart ? 1f : 1f - (k - FadeStart) / (1f - FadeStart);
            if (_sr != null) _sr.color = c;

            if (k >= 1f) Destroy(gameObject);
        }

        void ApplyFrame(float k)
        {
            if (_sr == null || _frames == null) return;
            int idx = Mathf.Clamp(Mathf.FloorToInt(k * _frames.Length), 0, _frames.Length - 1);
            if (_frames[idx] != null) _sr.sprite = _frames[idx];
        }

        void ApplyScale(float k)
        {
            // 缓出：一开始扩得快，后面慢下来，比线性更像爆炸
            float e = 1f - (1f - k) * (1f - k);
            float s = Mathf.Lerp(_scaleFrom, _scaleTo, e);
            transform.localScale = new Vector3(s, s, 1f);
        }
    }
}
