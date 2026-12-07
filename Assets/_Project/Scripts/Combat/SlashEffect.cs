// File: Assets/_Project/Scripts/Combat/SlashEffect.cs
// 一次性挥砍特效：播一遍 4 帧就自毁。素材是 08_FX/Misc/SlashCurved（128×32 条带 = 4 帧 32×32）。
// 为什么不用 ParticleSystem：M1 只要"刀光扫过去"这一下，Particle 调参是无底洞。
// TODO(M4)：换成对象池，现在每次命中都 Instantiate/Destroy（每刀 2 个 GC Alloc）。
using UnityEngine;

namespace BrotatoLike.Combat
{
    public class SlashEffect : MonoBehaviour
    {
        Sprite[] _frames;
        SpriteRenderer _sr;
        float _duration;
        float _timer;
        float _baseScale;
        float _endScale;

        /// <summary>在 pos 处朝 dir 方向放一次刀光。</summary>
        public static void Spawn(Vector2 pos, Vector2 dir, Sprite[] frames, float scale, float distance)
        {
            if (frames == null || frames.Length == 0) return;

            Vector2 d = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            var go = new GameObject("SlashFx");
            go.transform.position = new Vector3(pos.x + d.x * distance, pos.y + d.y * distance, 0f);
            // 素材的凸面朝 +X，所以旋转直接用瞄准角（不用再补 90°）
            go.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = frames[0];
            sr.sortingOrder = 20; // 盖在角色(10)和武器(12)之上

            var fx = go.AddComponent<SlashEffect>();
            fx.Begin(frames, sr, scale);
        }

        void Begin(Sprite[] frames, SpriteRenderer sr, float scale)
        {
            _frames = frames;
            _sr = sr;
            _baseScale = scale;
            _endScale = scale * 1.25f;
            _duration = 0.16f;
            _timer = 0f;
            transform.localScale = Vector3.one * _baseScale;
        }

        void Update()
        {
            _timer += Time.deltaTime;
            float t = Mathf.Clamp01(_timer / _duration);

            int idx = Mathf.Min(_frames.Length - 1, Mathf.FloorToInt(t * _frames.Length));
            if (_sr != null && _frames[idx] != null) _sr.sprite = _frames[idx];

            // 边放大边淡出，比单纯换帧更像"扫过去"
            transform.localScale = Vector3.one * Mathf.Lerp(_baseScale, _endScale, t);
            if (_sr != null)
            {
                Color c = _sr.color;
                c.a = 1f - t * t;
                _sr.color = c;
            }

            if (t >= 1f) Destroy(gameObject);
        }
    }
}
