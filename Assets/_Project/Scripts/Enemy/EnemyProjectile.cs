// File: Assets/_Project/Scripts/Enemy/EnemyProjectile.cs
// 敌方投射物：兽人萨满的暗影弹 / 死灵王的诅咒弹。
//
// 为什么不复用 Combat/Projectile：
//   Projectile 的命中走 HitQuery（遍历 Enemy.AllActive），伤害回 WeaponBase 结算（暴击/击退/顿帧）。
//   敌方弹只有一个目标（玩家）、不吃玩家属性，**也不该被荆棘甲"隔空反咬"射手**。
//   两边的目标集合与伤害通路完全不同，硬塞进一个类会退化成一堆 if (isEnemy)。
//
// 为什么不用 Rigidbody2D / Collider2D：
//   纯 transform 位移 + 距离判定，和玩家侧子弹一致（R1：不用碰撞体做命中）。
//   一屏最多十几个弹，走物理是纯浪费；而且 Kinematic 刚体的 trigger 回调本身就不触发（见 Enemy.cs 注释）。
using System.Collections.Generic;
using UnityEngine;
using BrotatoLike.Combat;
using BrotatoLike.Player;

namespace BrotatoLike.Enemy
{
    public class EnemyProjectile : MonoBehaviour
    {
        // 波末清场要一起清掉 ：否则上一波的弹会飞进下一波的商店/下一波开头
        static readonly List<EnemyProjectile> _all = new();
        public static IReadOnlyList<EnemyProjectile> AllActive => _all;

        [Header("手感（在预制体上统一调，不用改代码）")]
        [Tooltip("命中判定半径，米。玩家半径 0.32 + 弹体 0.13 ≈ 0.45；再小会出现\"擦身而过却掉血\"的错觉")]
        public float hitRadius = 0.45f;
        [Tooltip("每秒自转角度。飞镖类填 540（转起来有威胁感），箭矢类填 0（必须朝飞行方向）")]
        public float spinSpeed = 0f;

        float _speed = 7f;
        float _maxDist = 9f;
        int _damage = 10;
        Vector2 _dir = Vector2.right;
        float _traveled;
        float _life;
        Transform _player;
        PlayerController _playerCtrl;
        SpriteRenderer _sr;

        void OnEnable() => _all.Add(this);
        void OnDisable() => _all.Remove(this);

        /// <summary>
        /// 由敌人（Enemy.TickRangedAttack / BossController.CastVolley）发射时调用。
        /// dir 会归一化；maxDist 建议 = 射程 × 1.3（飞满了还没打中就该消失，不能横穿整个场地）。
        /// </summary>
        public void Init(Vector2 dir, float speed, int damage, float maxDist, Transform player)
        {
            _dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            _speed = Mathf.Max(0.5f, speed);
            _damage = Mathf.Max(1, damage);
            _maxDist = Mathf.Max(0.5f, maxDist);
            _traveled = 0f;
            _life = _maxDist / _speed + 1.5f;   // 兜底寿命：速度/方向异常时也别永远留在场上

            _player = player;
            _playerCtrl = player != null ? player.GetComponent<PlayerController>() : null;

            _sr = GetComponentInChildren<SpriteRenderer>();
            // 排序 12：地面(-100) < 范围圈(2) < 敌人(5) < 玩家(10) < 武器(12) → 弹体压在人物上面，
            // 玩家才看得清"这颗是冲我来的"。
            if (_sr != null) _sr.sortingOrder = 12;

            // 朝向飞行方向。不转的话，箭矢看起来像一张"平移的贴纸"。
            transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(_dir.y, _dir.x) * Mathf.Rad2Deg);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            // 暂停 / 商店 / 三选一 时 timeScale = 0 → deltaTime = 0 → 弹体冻住（正确行为）
            if (dt <= 0f) return;

            transform.position += (Vector3)(_dir * (_speed * dt));
            _traveled += _speed * dt;
            _life -= dt;

            if (spinSpeed != 0f) transform.Rotate(0f, 0f, spinSpeed * dt);

            if (TryHitPlayer()) return;

            if (_traveled >= _maxDist || _life <= 0f)
            {
                // 打空也要有一点"消散"的反馈：否则玩家会以为弹体是贴图bug自己消失了
                PlayImpactFx(new Color(0.70f, 0.62f, 1f), 0.55f);
                Destroy(gameObject);
            }
        }

        bool TryHitPlayer()
        {
            if (_player == null || _playerCtrl == null || _playerCtrl.IsDead) return false;

            Vector2 d = (Vector2)_player.position - (Vector2)transform.position;
            if (d.sqrMagnitude > hitRadius * hitRadius) return false;

            // 走玩家现有的受伤入口：自带 0.6s 无敌帧 + 闪红 + 震屏 + 红屏。
            // source 传 null：这是"飞行物命中"，不是"被怪咬"，荆棘甲不应该隔着 6 米反伤射手。
            _playerCtrl.TakeContactDamage(_damage);

            PlayImpactFx(Color.white, 0.85f);
            Destroy(gameObject);
            return true;
        }

        void PlayImpactFx(Color tint, float size)
        {
            var lib = FxLibrary.I;
            if (lib == null || lib.hitSpark == null) return;

            SpriteFx.Play(lib.hitSpark, transform.position, size, 0.15f, tint,
                order: 30, scaleTo: 1.25f, rotationDeg: Random.Range(0f, 360f));
        }
    }
}
