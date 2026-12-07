// File: Assets/_Project/Scripts/Combat/Projectile.cs
// 投射物：法师火球 / 死灵腐朽弹。
//
// 为什么单独一个类而不是塞回 WeaponBase：
//   WeaponBase 的职责是"节奏 + 命中查询"，投射物是"会自己飞的一段物体"，
//   两者的生命周期完全不同（武器常驻、投射物一次性的）。拆开后 Projectile 只管飞和撞，
//   伤害仍然回到 WeaponBase.ExplodeAt 里算 —— 暴击/击退/顿帧只有一份实现，不会两处跑偏。
//
// 命中检测用 HitQuery 的距离判定（R1：不用 Collider2D），
// 因为敌人是 Kinematic 刚体、且我们全程没有真正的物理碰撞。
using System.Collections.Generic;
using UnityEngine;

namespace BrotatoLike.Combat
{
    public class Projectile : MonoBehaviour
    {
        WeaponBase _owner;
        Vector2 _dir;
        float _speed = 8f;
        float _maxDist = 6f;
        float _hitRadius = 0.35f;
        float _traveled;
        float _life;                       // 兜底寿命：万一 speed=0 或方向异常，别永远留在场上
        readonly List<BrotatoLike.Enemy.Enemy> _hit = new();

        /// <summary>由 WeaponBase 发射时调用。dir 会被归一化，maxDist 就是武器的射程。</summary>
        public void Init(WeaponBase owner, Vector2 dir, float speed, float maxDist, float hitRadius)
        {
            _owner = owner;
            _dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            _speed = Mathf.Max(0.1f, speed);
            _maxDist = Mathf.Max(0.2f, maxDist);
            _hitRadius = Mathf.Max(0.05f, hitRadius);
            _life = _maxDist / _speed + 0.5f;

            var sr = GetComponentInChildren<SpriteRenderer>();
            if (sr != null) sr.sortingOrder = 11;   // 玩家 10、敌人 5 → 火球要压在两者上面
        }

        void Update()
        {
            // 用 deltaTime 而不是 fixedDeltaTime：这是纯视觉位移，没有刚体参与。
            // 暂停时 timeScale = 0，deltaTime = 0，火球也会跟着冻住（正确行为）。
            float step = _speed * Time.deltaTime;
            transform.position += (Vector3)(_dir * step);
            _traveled += step;
            _life -= Time.deltaTime;

            Vector2 p = transform.position;
            HitQuery.Circle(p, _hitRadius, 1, _hit);
            if (_hit.Count > 0) { Explode(p); return; }

            // 飞满射程就在空中爆（法师是"范围攻击"，打空了也要有爆炸，否则玩家以为没放出去）
            if (_traveled >= _maxDist || _life <= 0f) Explode(p);
        }

        void Explode(Vector2 at)
        {
            if (_owner != null) _owner.ExplodeAt(at);
            Destroy(gameObject);
        }
    }
}
