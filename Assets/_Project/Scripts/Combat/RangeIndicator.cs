// File: Assets/_Project/Scripts/Combat/RangeIndicator.cs
// 攻击范围指示器：把武器的**真实命中形状**画在地上，跟瞄准方向一起转。
//
// 为什么不用 LineRenderer / Mesh：
//   1) URP 2D 下自建材质很容易拿到不兼容的 shader（粉块），而 SpriteRenderer 自动用
//      工程的默认 2D 材质，零配置；
//   2) 扇形需要一个"张角"形状，用纹理一次生成、靠 localScale 缩放，比每帧拼 Mesh 便宜。
//   代价是换武器/换张角时要重建一次纹理（切 128×128 的图，一次性 ~16k 次写入，可忽略）。
//
// 三条硬要求（不然这个功能会变成负资产）：
//   1. 半径必须来自 weapon.CurrentRange（和 HitQuery 用同一个值），不能自己再算一遍；
//   2. 半透明 + sortingOrder 2（地面之上、敌人之下），绝不能盖住角色和怪；
//   3. 玩家死亡时立刻隐藏（靠 weapon.enabled 判断，PlayerController 阵亡会关掉武器）。
using UnityEngine;
using BrotatoLike.Data;   // HitShape 定义在 WeaponData.cs（BrotatoLike.Data）

namespace BrotatoLike.Combat
{
    [RequireComponent(typeof(SpriteRenderer))]
    public class RangeIndicator : MonoBehaviour
    {
        [Tooltip("持有武器。留空则从父物体找")]
        public WeaponBase weapon;
        [Tooltip("指示器整体透明度。太亮会抢角色，0.5~0.7 之间")]
        [Range(0f, 1f)] public float alpha = 0.55f;
        [Tooltip("默认 2：地面(-100) 之上、敌人(5) 与角色(10) 之下")]
        public int sortingOrder = 2;
        public Color tint = new Color(0.85f, 0.93f, 1f);

        const int R = 128;   // 纹理基准高度 = 1 个世界单位（PPU = R）

        SpriteRenderer _sr;
        Sprite _sprite;
        Texture2D _tex;

        HitShape _builtShape = (HitShape)(-1);
        float _builtCone = -999f;

        void Awake()
        {
            _sr = GetComponent<SpriteRenderer>();
            _sr.sortingOrder = sortingOrder;
            _sr.color = Color.white;      // 透明度已经烘进纹理，这里保持白色
            if (weapon == null) weapon = GetComponentInParent<WeaponBase>();
        }

        void OnDestroy() => ClearSprite();

        void LateUpdate()
        {
            // 武器被关掉 = 玩家阵亡（PlayerController.OnDie 里 weapon.enabled = false）
            // ownerStats 为空 = 还没初始化（WeaponBase 自己也靠它算射程），此时不画
            if (weapon == null || weapon.data == null || weapon.ownerStats == null || !weapon.enabled)
            {
                if (_sr != null && _sr.enabled) _sr.enabled = false;
                return;
            }
            if (_sr != null && !_sr.enabled) _sr.enabled = true;

            var shape = weapon.Shape;
            float cone = shape == HitShape.Cone ? weapon.CurrentConeAngle : 0f;

            if (_sprite == null || shape != _builtShape || Mathf.Abs(cone - _builtCone) > 0.5f)
                BuildSprite(shape, cone);

            PlaceSprite(shape);
        }

        /// <summary>把指示器摆到身体中心，按瞄准方向旋转，按射程缩放。</summary>
        void PlaceSprite(HitShape shape)
        {
            Vector2 body = weapon.transform.parent != null
                ? (Vector2)weapon.transform.parent.position
                : (Vector2)weapon.transform.position;
            transform.position = new Vector3(body.x, body.y, 0f);

            Vector2 dir = weapon.AimDirection;
            float deg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;   // 纹理朝"上"，-90 转到 +X

            switch (shape)
            {
                case HitShape.Cone:
                    transform.rotation = Quaternion.Euler(0f, 0f, deg);
                    transform.localScale = new Vector3(weapon.CurrentRange, weapon.CurrentRange, 1f);
                    break;

                case HitShape.LinePiercing:
                    transform.rotation = Quaternion.Euler(0f, 0f, deg);
                    transform.localScale = new Vector3(1f, weapon.CurrentRange, 1f);
                    break;

                case HitShape.Projectile:
                {
                    // 投掷射程画成圆（火球能飞多远），**不**把爆炸半径加进去：
                    // 加上去是 15.6 m 的大圈，会糊满整个屏幕；爆炸半径只在命中瞬间由特效表达。
                    float d = weapon.CurrentRange * 2f;
                    transform.rotation = Quaternion.identity;
                    transform.localScale = new Vector3(d, d, 1f);
                    break;
                }

                default:   // Circle：以身体为圆心的圆（含爆炸半径）
                {
                    float d = (weapon.CurrentRange + weapon.CurrentExplosionRadius) * 2f;
                    transform.rotation = Quaternion.identity;
                    transform.localScale = new Vector3(d, d, 1f);
                    break;
                }
            }
        }

        // ==================== 纹理生成 ====================

        void BuildSprite(HitShape shape, float coneDeg)
        {
            ClearSprite();

            int w = R, h = R;
            if (shape == HitShape.Cone)
            {
                float half = Mathf.Clamp(coneDeg * 0.5f, 5f, 88f);
                // 扇形最宽处 = 2·r·sin(半角)，纹理必须装得下，否则会被裁成矩形
                w = Mathf.CeilToInt(2f * R * Mathf.Sin(half * Mathf.Deg2Rad)) + 2;
            }
            else if (shape == HitShape.LinePiercing)
            {
                w = Mathf.RoundToInt(R * 0.5f);   // 直线：0.5 米宽的窄带
            }

            _tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };

            var px = new Color32[w * h];
            var clear = new Color32(0, 0, 0, 0);
            Color c = tint;

            float halfDeg = (shape == HitShape.Cone) ? Mathf.Clamp(coneDeg * 0.5f, 5f, 88f) : 0f;
            float cx = w * 0.5f;
            bool fromBottom = shape != HitShape.Circle && shape != HitShape.Projectile;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float fu = x + 0.5f, fv = y + 0.5f;
                    float dx = fu - cx;

                    // 扇形/直线：顶点在贴图底边中点，r 用像素长 / R
                    // 圆：圆心在贴图正中，r 用像素长 / (R/2)，这样 r=1 正好落在圆边上
                    float r = fromBottom
                        ? Mathf.Sqrt(dx * dx + fv * fv) / R
                        : Mathf.Sqrt(dx * dx + (fv - h * 0.5f) * (fv - h * 0.5f)) / (R * 0.5f);

                    if (r > 1f) { px[y * w + x] = clear; continue; }

                    float a;

                    if (shape == HitShape.Cone)
                    {
                        float ang = Mathf.Atan2(Mathf.Abs(dx), fv) * Mathf.Rad2Deg;   // 0 = 正上方
                        if (ang > halfDeg) { px[y * w + x] = clear; continue; }

                        float feather = Mathf.Clamp01((halfDeg - ang) / 0.9f);        // 边缘 1px 羽化
                        a = BodyAlpha(r) * feather;
                    }
                    else if (shape == HitShape.LinePiercing)
                    {
                        float nx = Mathf.Abs(dx) / (w * 0.5f);                        // 0 中线 → 1 边
                        if (nx > 1f) { px[y * w + x] = clear; continue; }
                        a = BodyAlpha(r) * Mathf.Clamp01((1f - nx) * 8f);
                    }
                    else
                    {
                        // 圆：中间挖空，别把角色整个人盖住；挖空边缘做 8% 半径的羽化
                        if (r < 0.55f) { px[y * w + x] = clear; continue; }
                        a = BodyAlpha(r) * Mathf.Clamp01((r - 0.55f) / 0.08f);
                    }

                    a *= alpha;
                    if (a <= 0.003f) { px[y * w + x] = clear; continue; }
                    px[y * w + x] = new Color32(
                        (byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), (byte)(a * 255f));
                }
            }

            _tex.SetPixels32(px);
            _tex.Apply(false, false);

            // 圆锥/直线的支点在底边中点（= 玩家脚下），圆的支点在正中
            Vector2 pivot = (shape == HitShape.Cone || shape == HitShape.LinePiercing)
                ? new Vector2(0.5f, 0f)
                : new Vector2(0.5f, 0.5f);

            _sprite = Sprite.Create(_tex, new Rect(0, 0, w, h), pivot, R);
            _sprite.hideFlags = HideFlags.HideAndDontSave;
            _sr.sprite = _sprite;

            _builtShape = shape;
            _builtCone = coneDeg;
        }

        /// <summary>沿半径的透明度剖面：近处淡入（不糊脚）、中段递减、最外缘一圈亮弧。</summary>
        static float BodyAlpha(float r)
        {
            float a = r < 0.18f
                ? Mathf.Lerp(0.10f, 0.30f, r / 0.18f)
                : Mathf.Lerp(0.30f, 0.045f, (r - 0.18f) / 0.82f);

            if (r > 0.93f)   // 外缘亮弧：告诉玩家"打到哪儿为止"，这一圈是真正起作用的视觉信息
                a = 0.70f * Mathf.Clamp01((1f - r) / 0.07f);
            return a;
        }

        void ClearSprite()
        {
            if (_sr != null) _sr.sprite = null;
            if (_sprite != null) Destroy(_sprite);
            if (_tex != null) Destroy(_tex);
            _sprite = null;
            _tex = null;
            _builtShape = (HitShape)(-1);
            _builtCone = -999f;
        }
    }
}
