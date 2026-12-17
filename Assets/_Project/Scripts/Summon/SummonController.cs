// File: Assets/_Project/Scripts/Summon/SummonController.cs
// 召唤物（骷髅）：跟随玩家 → 索敌 → 近身咬 → 寿命到期自爆。
//
// 【铁律】召唤物属性完全独立，绝不继承本体攻速/暴击/道具加成（SummonData 头注释 + 设计总纲 §11）。
// 继承的话，后期"攻速×道具"会同时放大三只骷髅，DPS 指数增长——这是召唤系最经典的翻车点。
// 本体对召唤物的唯一影响是"存活数量 → 攻速加成"，那是**本体**的收益，不是召唤物的。
//
// 为什么骷髅无敌（不写 hp 逻辑）：
//   敌人目前只有"咬玩家"一条伤害路径（Enemy.TickContactDamage 只认 PlayerController）。
//   要让敌人打骷髅，就得给每只敌人加一圈对召唤物的判定——M1 阶段这是纯成本。
//   所以骷髅的约束是**时间**（12s 寿命）而不是**血量**，SummonData.hp 暂时不生效。
//   M2 若要让敌人攻击召唤物，在 Enemy.TickContactDamage 里加一次 SummonController 距离检测即可。
using System.Collections.Generic;
using UnityEngine;
using BrotatoLike.Combat;
using BrotatoLike.Core;
using BrotatoLike.Data;

namespace BrotatoLike.Summon
{
    public class SummonController : MonoBehaviour
    {
        static readonly List<SummonController> _all = new();
        public static IReadOnlyList<SummonController> AllActive => _all;
        /// <summary>当前存活数量（死灵被动"每只 +8% 攻速"和召唤上限都读它）。</summary>
        public static int AliveCount => _all.Count;

        // 自爆命中的复用缓冲：骷髅每 12s 死一次，但 W19 有 3 只轮流死，
        // 每次 new List 会产生可避免的垃圾（原型期省一点是一点）
        static readonly List<BrotatoLike.Enemy.Enemy> _explodeHits = new();

        public SummonData data;
        public Transform owner;          // 玩家

        [Header("手感（预制体上统一调）")]
        [Tooltip("索敌半径，米。设计值 6 —— 比玩家武器射程略小，让骷髅打「贴脸的那只」而不是抢远处的")]
        public float seekRadius = 6f;
        [Tooltip("离玩家超过这个距离就回追，米。太大会走丢，太小会一直贴着挡视线")]
        public float followDistance = 3.2f;
        [Tooltip("寿命最后几秒开始闪烁提示，秒")]
        public float blinkBeforeDeath = 2.5f;

        float _life;
        float _atkTimer;
        float _flashTimer;
        float _retargetTimer;
        Rigidbody2D _rb;
        SpriteRenderer _sr;
        Color _baseColor = Color.white;
        BrotatoLike.Enemy.Enemy _target;
        bool _dying;

        // 【12-06】随波次成长后的实际数值，Init 时算一次（每帧算 Mathf.Pow 是白烧 CPU）。
        // 没有成长时它们就等于 SummonData 里的原值，逻辑分支为零。
        int _damage = 1;
        int _explodeDamage;
        float _atkInterval = 1f;

        public float LifeLeft => _life;
        /// <summary>成长后的单口伤害（HUD / 日志用）。</summary>
        public int Damage => _damage;
        /// <summary>成长后的攻击间隔（HUD 显示"N.Ns/口"）。</summary>
        public float AttackInterval => _atkInterval;

        void Awake()
        {
            _rb = GetComponent<Rigidbody2D>();
            _sr = GetComponentInChildren<SpriteRenderer>();
            if (_sr != null) _baseColor = _sr.color;
        }

        void OnEnable() => _all.Add(this);
        void OnDisable() => _all.Remove(this);

        /// <summary>由 SummonSystem 召唤时调用。</summary>
        public void Init(SummonData d, Transform player)
        {
            data = d;
            owner = player;
            _life = Mathf.Max(1f, d.lifetime);
            _atkTimer = 0.4f;      // 出生 0.4s 后才开始咬，避免"落地即秒"
            _dying = false;
            _target = null;
            _retargetTimer = 0f;

            ApplyWaveScaling(d);

            if (_sr != null && d.sprite != null)
            {
                _sr.sprite = d.sprite;
                _sr.sortingOrder = 9;   // 地面(-100) < 敌人(5) < 召唤物(9) < 玩家(10)
                _sr.color = _baseColor;
            }
        }

        /// <summary>
        /// 按当前波次折算伤害/攻速/自爆伤害。
        /// 为什么用复利而不是加法：敌人 HP 是 hpBase × hpGrowth^(w-1)，复利才能"同源"，
        /// 咬死一只怪的口数才全程恒定。加法成长（每波 +1）在前期过强、后期过弱，
        /// 正是这次"后期骷髅是摆设"的同一个错误换了个方向。
        /// 公式本体在 SummonData（HUD 预览共用），这里只负责取值。
        /// </summary>
        void ApplyWaveScaling(SummonData d)
        {
            int wave = 1;
            var gm = BrotatoLike.Core.GameManager.Instance;
            if (gm != null && gm.CurrentWave > 1) wave = gm.CurrentWave;

            _damage = d.DamageAt(wave);
            _atkInterval = d.AttackIntervalAt(wave);
            _explodeDamage = d.ExplosionDamageAt(wave);
        }

        void Update()
        {
            if (_dying) return;

            // 玩家死了就跟着消失：否则骷髅会继续在阵亡幕后面打空气
            if (owner == null || (BrotatoLike.Core.GameManager.Instance != null
                                  && BrotatoLike.Core.GameManager.Instance.IsRunOver))
            {
                Explode(silent: true);
                return;
            }

            _life -= Time.deltaTime;
            if (_life <= 0f) { Explode(silent: false); return; }

            TickBlink();
            TickTarget();
            TickAttack();
        }

        /// <summary>
        /// 索敌：每 0.35s 重新选一次最近敌人。
        /// 不每帧选是因为 HitQuery.Nearest 要遍历全部敌人——3 只骷髅 × 108 敌人 × 每帧 = 324 次/帧，
        /// 而"目标 0.35s 内会不会跑掉"对手感几乎没有影响。
        /// </summary>
        void TickTarget()
        {
            if (_target != null && (!_target.IsAlive || !InRange(_target, seekRadius * 1.35f)))
                _target = null;

            // 当前目标已经在咬的范围里 → 锁住不换。
            // 否则每 0.35s 重选一次"最近敌人"，会在两只怪之间来回跑，一只都咬不满。
            if (_target != null && _target.IsAlive && InRange(_target, data.attackRange)) return;

            _retargetTimer -= Time.deltaTime;
            if (_target != null && _retargetTimer > 0f) return;

            _retargetTimer = 0.35f;
            _target = HitQuery.Nearest(transform.position, seekRadius);
        }

        void TickAttack()
        {
            if (_atkTimer > 0f) _atkTimer -= Time.deltaTime;
            if (_target == null || _atkTimer > 0f) return;

            if (!InRange(_target, data.attackRange)) return;

            _atkTimer = _atkInterval;   // 已含波次攻速成长（ApplyWaveScaling 算好）

            // 召唤物打敌人走的是同一条 TakeDamage：受击反馈/掉落/清场统计全部自动成立。
            // 击退给 0.25m（很轻）——骷髅不是控制手段，只是"多一个输出点"。
            _target.TakeDamage(_damage, transform.position, 0.25f, false);

            // 咬一口的小火花：没有它，骷髅的攻击在画面上完全不可见
            var lib = FxLibrary.I;
            if (lib != null && lib.hitSpark != null)
                SpriteFx.Play(lib.hitSpark, _target.transform.position, 0.55f, 0.13f,
                    new Color(0.75f, 1f, 0.8f), 30, scaleTo: 1.15f, rotationDeg: Random.Range(0f, 360f));
        }

        bool InRange(BrotatoLike.Enemy.Enemy e, float range)
        {
            if (e == null) return false;
            return ((Vector2)e.transform.position - (Vector2)transform.position).sqrMagnitude <= range * range;
        }

        /// <summary>
        /// 移动：有目标 → 贴到攻击距离；没目标 → 回到玩家身边 3.2m 内。
        /// 和敌人一样用 FixedUpdate + fixedDeltaTime（MovePosition 一个物理步只认最后一次）。
        /// </summary>
        void FixedUpdate()
        {
            if (_dying || data == null || _rb == null) return;

            Vector2 pos = _rb.position;
            Vector2 goal;

            if (_target != null && _target.IsAlive)
            {
                Vector2 to = (Vector2)_target.transform.position - pos;
                float d = to.magnitude;
                // 已经在攻击距离内就站住（别顶着敌人推来推去）
                if (d <= data.attackRange * 0.9f) return;
                goal = (Vector2)_target.transform.position;
            }
            else
            {
                if (owner == null) return;
                Vector2 to = (Vector2)owner.position - pos;
                if (to.magnitude <= followDistance) return;
                goal = (Vector2)owner.position;
            }

            Vector2 dir = goal - pos;
            if (dir.sqrMagnitude < 0.0001f) return;
            _rb.MovePosition(pos + dir.normalized * (data.moveSpeed * Time.fixedDeltaTime));
        }

        /// <summary>寿命最后 2.5s 半透明闪烁：玩家能看出"这只快没了，等下一只"。</summary>
        void TickBlink()
        {
            if (_sr == null) return;

            if (_life > blinkBeforeDeath)
            {
                if (_flashTimer > 0f) { _flashTimer = 0f; _sr.color = _baseColor; }
                return;
            }

            _flashTimer += Time.deltaTime;
            if (_flashTimer >= 0.18f)
            {
                _flashTimer = 0f;
                var c = _baseColor;
                c.a = c.a > 0.6f ? 0.35f : 1f;
                _sr.color = c;
            }
        }

        /// <summary>
        /// 死亡爆炸：对半径内所有敌人造成 damage。
        /// silent = 玩家阵亡/波末清理时静默消失（不炸、不放特效）。
        /// </summary>
        void Explode(bool silent)
        {
            if (_dying) return;
            _dying = true;

            if (!silent && data != null && _explodeDamage > 0)
            {
                float r = Mathf.Max(0.3f, data.deathExplosionRadius);
                HitQuery.Circle(transform.position, r, 32, _explodeHits);

                int dmg = _explodeDamage;
                for (int i = 0; i < _explodeHits.Count; i++)
                    if (_explodeHits[i] != null && _explodeHits[i].IsAlive)
                        _explodeHits[i].TakeDamage(dmg, transform.position, 0.4f, false);

                var lib = FxLibrary.I;
                if (lib != null && lib.deathBurst != null)
                    SpriteFx.Play(lib.deathBurst, transform.position, r * 2f, 0.24f,
                        new Color(0.62f, 1f, 0.72f, 0.9f), 30, scaleTo: 1.4f,
                        rotationDeg: Random.Range(0f, 360f));
            }

            // 【12-17】消散音：寿命到期自爆（silent=false）时播；
            // 换波/重开静默回收（silent=true）不播 —— 否则波末清场会突然"咔"一片。
            if (!silent && data != null && data.dismissSfx != null)
                Sfx.Play(data.dismissSfx, transform.position, 0.5f, 1f, 0.06f, 0.1f, 80, 3);

            Destroy(gameObject);
        }

        /// <summary>波末/玩家阵亡时由外部统一清场（WaveManager 调用）。</summary>
        public void Despawn() => Explode(silent: true);
    }
}
