// File: Assets/_Project/Scripts/Combat/WeaponBase.cs
// 参数化武器：一个类，四份配置（设计总纲 §11.2）。
// 流程：每帧算朝向 → 冷却就绪且射程内有敌人 → 前摇 → 命中查询 → 伤害/击退。
//
// 【11-26 手部挂点重构】
// 层级：Player → WeaponHand(本组件) → WeaponSprite(SpriteRenderer)
// 旋转发生在手上 → 剑永远绕着手转，既不盖住身体，比例也能单独缩。
//
// 【11-26 朝向修复】
// 原来朝向左/右任意一侧时，剑会"卡"在上一次锁定的方向：
// _lockedTarget 拿到敌人后不清空，_lockedDir 只在开火那一瞬算一次，之后不再更新。
// 现在：_aimDir 每帧重算（鼠标方向），视觉与命中都用它，剑始终跟着鼠标。
// ⚠️ 朝向必须用"身体"位置算，不能用手的位置——手的位置本身由朝向推导出去，
// 拿手当原点会形成"手追鼠标"的自反馈，鼠标靠近角色时会左右抽搐。
using System.Collections.Generic;
using UnityEngine;
using BrotatoLike.Core;
using BrotatoLike.Data;

namespace BrotatoLike.Combat
{
    public class WeaponBase : MonoBehaviour
    {
        const float SwingHalfAngle = 55f;   // 与大剑 110° 扇形对齐
        const float SwingDuration = 0.12f;  // 挥出段时长（不含前摇）

        [Tooltip("武器配置")] public WeaponData data;
        [Tooltip("持有者属性，PlayerController 在 Awake 后注入")]
        public StatBlock ownerStats;
        [Tooltip("开火相机，用于鼠标方向索敌。未设则用 Camera.main")]
        public Camera aimCamera;
        [Tooltip("武器贴图节点（本物体的子物体）。位置/缩放由 Build 时设好，运行时不改")]
        public Transform visual;

        [Header("手部挂点")]
        [Tooltip("手相对身体向瞄准方向前伸的距离，米。骑士半身宽 0.5m，0.22 让刀身只有根部压在身体上")]
        public float handForward = 0.22f;
        [Tooltip("手相对身体侧向偏移，米（正数=右手侧）")]
        public float handSide = 0.20f;

        [Header("层级")]
        public int orderFront = 12;  // 朝下/侧向时盖住角色
        public int orderBehind = 9;  // 朝上时被角色挡住

        float _cooldownTimer;
        float _windupTimer;
        bool _inWindup;
        float _swingTimer;
        Vector2 _aimDir = Vector2.right;
        SpriteRenderer _sprite;
        readonly List<Enemy.Enemy> _hits = new();
        readonly List<bool> _critFlags = new();   // 与 _hits 一一对应的暴击标记（见 ApplyDamageList）

        // 连击手套：连续命中**同一目标**时递增，换目标归零（上限 10 层）
        const int ComboMaxStacks = 10;
        Enemy.Enemy _comboTarget;
        int _comboStacks;

        // 鼠标静止计时（由 PlayerController 每帧更新进来）
        public float MouseIdleTime { get; set; }
        public Vector3 LastMouseScreen { get; set; }

        // ---- 只读暴露给 RangeIndicator / 调试用（数值必须和命中判定同源，别另算一份）----
        public Vector2 AimDirection => _aimDir;
        public HitShape Shape => data != null ? data.hitShape : HitShape.Cone;
        public float CurrentRange => data != null ? FinalRange() : 0f;

        // 【11-28】这三个值现在会被道具改写（阔剑 / 引信延长 / 穿甲箭头）。
        // 关键：RangeIndicator 读的就是它们，所以"圈画多大 = 实际打多远"仍然只有一个来源。
        public float CurrentConeAngle
        {
            get
            {
                if (data == null) return 110f;
                float bonus = ownerStats != null ? ownerStats.GetFinal(StatType.ConeAngle) : 0f;
                return Mathf.Clamp(data.coneAngle + bonus, 10f, 350f);
            }
        }

        public float CurrentExplosionRadius
        {
            get
            {
                if (data == null) return 0f;
                float mult = ownerStats != null ? ownerStats.GetFinal(StatType.ExplosionRadius) : 1f;
                return data.explosionRadius * mult;
            }
        }

        /// <summary>命中上限 = 武器基础值 + 穿甲箭头。1 点穿透 = 多打一个目标。</summary>
        int FinalHitCount
        {
            get
            {
                int bonus = ownerStats != null ? ownerStats.GetFinalInt(StatType.HitCount) : 0;
                return Mathf.Max(1, data.hitCount + bonus);
            }
        }

        /// <summary>弹速 = 武器基础值 × 轻羽箭。</summary>
        float FinalProjSpeed
        {
            get
            {
                float mult = ownerStats != null ? ownerStats.GetFinal(StatType.ProjectileSpeed) : 1f;
                return Mathf.Max(0.5f, data.projectileSpeed * mult);
            }
        }

        /// <summary>身体（持有者）的世界位置。手是它的子物体，朝向/命中都以身体为圆心。</summary>
        Vector2 BodyPos => transform.parent != null
            ? (Vector2)transform.parent.position
            : (Vector2)transform.position;

        void Awake()
        {
            if (visual == null && transform.childCount > 0) visual = transform.GetChild(0);
            if (visual != null) _sprite = visual.GetComponent<SpriteRenderer>();
            if (_sprite == null) _sprite = GetComponentInChildren<SpriteRenderer>();
        }

        void Update()
        {
            if (data == null || ownerStats == null) return;
            if (aimCamera == null) aimCamera = Camera.main;
            if (aimCamera == null) return;

            UpdateAimDir();   // 先定朝向（同一帧的视觉和命中都用它）
            TickCombat();     // 再推进攻击状态机
            UpdateVisual();   // 最后摆位置/角度
        }

        /// <summary>
        /// 朝向 = 鼠标方向；鼠标静止 ≥1.5s 则回纯自动（方案 C），指向射程内最近的敌人。
        /// 说明：命中扇形 110°，已经把"鼠标 35° 内优先"整个窗口盖住了，
        /// 所以这里不再单独做 35° 吸角 —— 让剑严格跟鼠标，"指哪砍哪"手感更直。
        /// </summary>
        void UpdateAimDir()
        {
            _aimDir = TargetSelector.GetMouseWorldDir(BodyPos, aimCamera, LastMouseScreen);

            if (MouseIdleTime >= TargetSelector.MouseIdleSec)
            {
                var t = HitQuery.Nearest(BodyPos, FinalRange());
                if (t != null)
                {
                    Vector2 d = t.Position - BodyPos;
                    if (d.sqrMagnitude > 0.0001f) _aimDir = d.normalized;
                }
            }
        }

        void TickCombat()
        {
            // 【12-06】死灵法师被动"每只存活骷髅 +8% 本体攻速"接在这里：
            // 它必须乘在**攻速**上而不是改 StatBlock（StatBlock 是全量重算的静态值，
            // 表达不了"随场上数量变化"的量）。没有召唤物时 GlobalHaste 恒为 1，对其他角色零影响。
            float atkSpeed = ownerStats.GetFinal(StatType.AttackSpeed) * data.attackSpeed
                             * BrotatoLike.Summon.SummonSystem.GlobalHaste;
            float interval = atkSpeed > 0.01f ? 1f / atkSpeed : 1f;

            if (_inWindup)
            {
                _windupTimer -= Time.deltaTime;
                if (_windupTimer <= 0f)
                {
                    ResolveHit();
                    _inWindup = false;
                    _cooldownTimer = interval;
                }
                return;
            }

            _cooldownTimer -= Time.deltaTime;
            if (_cooldownTimer > 0f) return;

            // 射程里没敌人就不挥空（Brotato 同款）：
            // 剑不对着空气砍，也顺带断掉"边走边刷刀光"那条残影。
            if (HitQuery.Nearest(BodyPos, FinalRange()) == null) return;

            _windupTimer = data.windup;
            _inWindup = _windupTimer > 0.001f;
            if (!_inWindup)
            {
                ResolveHit();
                _cooldownTimer = interval;
            }
        }

        /// <summary>手跟着瞄准方向转：手整体绕身体转，贴图绕手转。</summary>
        void UpdateVisual()
        {
            Vector2 dir = _aimDir;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            transform.localPosition = dir * handForward + perp * handSide;

            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f; // 素材默认刀尖朝上

            // 段一：前摇举刀
            if (data.windup > 0.001f && _windupTimer > 0f)
            {
                float k = 1f - Mathf.Clamp01(_windupTimer / data.windup);
                angle += Mathf.Lerp(0f, -SwingHalfAngle, k);
            }

            // 段二：命中后挥出
            if (_swingTimer > 0f)
            {
                _swingTimer -= Time.deltaTime;
                float k = 1f - Mathf.Clamp01(_swingTimer / SwingDuration);
                angle += Mathf.Lerp(-SwingHalfAngle, SwingHalfAngle, k);
            }

            transform.localRotation = Quaternion.Euler(0f, 0f, angle);

            // 朝上时贴图放角色后面，否则会有"刀从胸口长出来"的错觉
            if (_sprite != null) _sprite.sortingOrder = dir.y > 0.25f ? orderBehind : orderFront;
        }

        float FinalRange() => ownerStats.GetFinal(StatType.Range) * data.range;

        void ResolveHit()
        {
            Vector2 origin = BodyPos;
            Vector2 dir = _aimDir;

            switch (data.hitShape)
            {
                case HitShape.Cone:
                    HitQuery.Cone(origin, dir, FinalRange(), CurrentConeAngle, FinalHitCount, _hits);
                    ApplyDamageList(origin, secondaryAfterFirst: true);
                    break;
                case HitShape.LinePiercing:
                    HitQuery.LinePiercing(origin, dir, FinalRange(), FinalHitCount, _hits);
                    ApplyDamageList(origin, secondaryAfterFirst: false);
                    break;
                case HitShape.Circle:
                    HitQuery.Circle(origin, FinalRange() + CurrentExplosionRadius, FinalHitCount, _hits);
                    ApplyDamageList(origin, secondaryAfterFirst: false);
                    break;
                case HitShape.Projectile:
                    // 【11-28】真投射物：火球朝瞄准方向飞出去，撞到怪 / 飞满射程再爆炸。
                    // 从前这里是 Circle 即时命中，导致"法师站在原地放一圈爆炸"——
                    // 玩家要的是"把火球扔到怪堆里"，这两件事的手感和策略完全不同。
                    FireProjectile(origin, dir);
                    break;
            }

            _swingTimer = SwingDuration;
            // 投射物不画"挥砍刀光"：法师的 slashFx 是一圈环形冲击，
            // 若在出手瞬间画在脚下，看起来就像"爆炸发生在自己身上"，正好和真实落点矛盾。
            if (data.hitShape != HitShape.Projectile) SpawnSlashFx(origin, dir);
            PlayFireSfx();
        }

        /// <summary>发射投射物。没有配预制体时退化成即时命中，保证"忘了生成"也不至于完全没伤害。</summary>
        void FireProjectile(Vector2 origin, Vector2 dir)
        {
            var prefab = data.projectilePrefab;
            if (prefab == null)
            {
                Debug.LogWarning($"[Weapon] {data.weaponName} 缺 projectilePrefab（重跑 Tools/BrotatoLike/2 生成），本次退化成即时命中");
                HitQuery.Circle(origin, FinalRange(), FinalHitCount, _hits);
                ApplyDamageList(origin, secondaryAfterFirst: false);
                return;
            }

            var go = Instantiate(prefab, origin, Quaternion.identity);
            var proj = go.GetComponent<Projectile>();
            if (proj == null) { Destroy(go); return; }
            proj.Init(this, dir, FinalProjSpeed, FinalRange(), 0.35f);
        }

        /// <summary>
        /// 投射物落点爆炸：以**落点**为圆心做一次圆形范围伤害。
        /// 由 Projectile 调用（同一个 WeaponBase 实例，所以暴击/击退/顿帧只有一份实现）。
        /// </summary>
        public void ExplodeAt(Vector2 center)
        {
            float r = Mathf.Max(0.2f, CurrentExplosionRadius);
            HitQuery.Circle(center, r, FinalHitCount, _hits);

            // 【12-17】投射物落点音：
            //   有 explodeSfx 的（法师）= 爆炸主声 + 延迟尾音（听感"范围大"）；
            //   没有的（死灵单体弹）= 走 hitSfx（骨裂/暗影命中，干、短、无扩散尾音）。
            // 爆炸声无条件播（打空也在空中炸，玩家能听到"火球到点了"）；
            // 命中声只在真打到东西时播，否则死灵弹飞满射程落地会凭空"咬"一声。
            // 注意 _hits 必须在 ApplyDamageList 之前读：那个方法末尾会 _hits.Clear()。
            if (data.explodeSfx != null)
            {
                Sfx.Play(data.explodeSfx, center, data.explodeSfxVolume, data.explodePitch,
                    0.04f, 0.05f, 48, 2, data.explodeLowPass);
                if (data.explodeSfx2 != null)
                    Sfx.PlayDelayed(data.explodeSfx2, center, data.explodeSfx2Delay,
                        data.explodeSfx2Volume, 1f, 0.03f, 0.04f, 80, 2, data.explodeLowPass);
            }
            else if (_hits.Count > 0 && data.hitSfx != null)
            {
                Sfx.Play(data.hitSfx, center, data.hitSfxVolume, data.hitPitch,
                    0.06f, 0.04f, 64, 3, data.hitLowPass);
            }

            ApplyDamageList(center, secondaryAfterFirst: true, playHitSfx: false);   // 命中音已由上面按"爆炸/单体"分路播完

            if (data.slashFx != null && data.slashFx.Length > 0)
                SpriteFx.Play(data.slashFx, center, r * 2f, 0.22f,
                              new Color(1f, 0.88f, 0.6f, 0.9f), 12,
                              scaleTo: 1.5f, rotationDeg: Random.Range(0f, 360f));
        }

        void SpawnSlashFx(Vector2 origin, Vector2 dir)
        {
            if (data.slashFx == null || data.slashFx.Length == 0) return;

            // 刀光往瞄准方向推一段：
            // 贴着身体生成的话，2.7m 的白色弧会整个盖住角色，人一走它还留在原地 → 看着像残影。
            float dist = data.hitShape == HitShape.Circle
                ? 0f                                   // 法师是环形冲击，本来就以自身为圆心
                : Mathf.Max(0.4f, FinalRange() * 0.25f);
            SlashEffect.Spawn(origin, dir, data.slashFx, data.slashFxScale, dist);
        }

        void ApplyDamageList(Vector2 origin, bool secondaryAfterFirst, bool playHitSfx = true)
        {
            float dmgMult = ownerStats.GetFinal(StatType.Damage);
            float critChance = ownerStats.GetFinal(StatType.CritChance);
            float critMult = ownerStats.GetFinal(StatType.CritMultiplier);
            float knockMult = ownerStats.GetFinal(StatType.Knockback);

            // 【11-28】三个条件乘区。它们都是"看目标状态"而不是"看自己属性"，
            // 所以只能在命中结算里算，不能进 StatBlock —— 那是全量重算的静态值。
            float vsFull = ownerStats.GetFinal(StatType.DamageVsFull);
            float vsLow = ownerStats.GetFinal(StatType.DamageVsLow);
            UpdateCombo();
            float comboMult = 1f + ownerStats.GetFinal(StatType.ComboDamage) * _comboStacks;

            // 顿帧：一次挥砍只吃一次（不是每个目标各吃一次），否则群怪时游戏像在掉帧。
            // 暴击顿得更久一点——这是"这一下特别重"最便宜的表达。
            // 暴击先统一掷一次存起来：如果先掷一遍判 anyCrit、再掷一遍算伤害，两次结果对不上，
            // 会出现"顿帧了但没暴击"的诡异情况。
            _critFlags.Clear();
            bool anyCrit = false;
            for (int i = 0; i < _hits.Count; i++)
            {
                bool c = Random.value < critChance;
                _critFlags.Add(c);
                if (c) anyCrit = true;
            }
            if (_hits.Count > 0)
                BrotatoLike.Core.HitStop.Freeze(anyCrit ? 0.06f : 0.035f, 0.04f);

            // 【12-07】命中音：一次挥砍只播一次。
            // 不能放在下面的循环里 —— 扫中 4 只怪会同时播 4 层，音量叠成爆音，
            // 而且 PlayClipAtPoint 每次都要建临时 GameObject，4 次就是 4 倍 GC。
            // 位置用 origin（攻击起点）而不是第一只怪：群怪时怪的位置会来回跳，声音跟着飘。
            //
            // 【12-17】改走 Sfx 池：
            //   ① 换掉 Hit/Slash（实测质心 6709Hz、高频 63%、过零率 20289 —— 金属划痕，
            //      "打多个敌人刺耳"的主因），各武器的 hitSfx 现在是低中频的肉体/骨/撞击音；
            //   ② pitch 抖动 ±6%：连续挥砍不再像复读机；
            //   ③ 同 clip 最小间隔 40ms + 同时最多 3 层：多武器/特效同帧触发时不会叠成爆音。
            //   ④ 音量/音高从 WeaponData 读（大剑 hitPitch 0.95 再压一点亮感）。
            // playHitSfx=false 只由 ExplodeAt 传入（它已经按爆炸/单体分路播过音了）。
            if (playHitSfx && _hits.Count > 0 && data.hitSfx != null)
                Sfx.Play(data.hitSfx, origin, data.hitSfxVolume, data.hitPitch,
                    0.06f, 0.04f, 64, 3, data.hitLowPass);

            for (int i = 0; i < _hits.Count; i++)
            {
                var target = _hits[i];
                float factor = (secondaryAfterFirst && i > 0) ? data.secondaryHitFactor : 1f;
                float baseDmg = data.damage * dmgMult * factor * comboMult;

                // 猎手徽章（对满血）/ 处刑者（对残血）。判定用**受击前**的血量，
                // 所以放在 TakeDamage 之前；同一只怪不会被重复判定。
                if (target != null && target.health != null && target.health.MaxHp > 0)
                {
                    float ratio = (float)target.health.Current / target.health.MaxHp;
                    if (ratio >= 0.999f) baseDmg *= vsFull;
                    else if (ratio <= 0.30f) baseDmg *= vsLow;
                }

                bool crit = _critFlags[i];
                float dmg = crit ? baseDmg * critMult : baseDmg;
                target.TakeDamage(Mathf.RoundToInt(dmg), origin, data.knockback * knockMult, crit);
            }
            _hits.Clear();
        }

        /// <summary>
        /// 连击层数：本次挥砍的**第一个目标**（HitQuery 按距离排序，所以是最近那只）
        /// 与上次相同则 +1 层，否则归零。上限 10 层。
        /// 用"第一目标"而不是"每个目标各算一套"，是因为一次挥砍可能扫到 4 只怪，
        /// 每只各自维护连击会让 4 只怪同时叠层 —— 那不是"专注打一个"的收益模型。
        /// </summary>
        void UpdateCombo()
        {
            if (_hits.Count == 0) { _comboTarget = null; _comboStacks = 0; return; }

            var primary = _hits[0];
            if (primary != null && primary == _comboTarget)
                _comboStacks = Mathf.Min(ComboMaxStacks, _comboStacks + 1);
            else
            {
                _comboTarget = primary;
                _comboStacks = 0;
            }
        }

        void PlayFireSfx()
        {
            // 【12-17】出手音：主层 + 可选第二层（错开 20~30ms 叠播，形成复合音）。
            // 走 Sfx 池而不是 PlayClipAtPoint：带 pitch 抖动、同 clip 最小间隔、池化不建临时对象。
            // 数据里配置的"两层"举例：
            //   大剑 = Sword2 单层（pitch 0.92 压亮）
            //   长弓 = Launch（弦响，主）+ Whoosh2（箭风，延迟 0.02）
            //   法杖 = Magic1（施法破空，主）+ Explosion/Fire（火焰推进，延迟 0.02）
            //   死灵 = Magic4（暗魔法，pitch 1.1，短促、干）单层
            if (data.fireSfx != null)
                Sfx.Play(data.fireSfx, transform.position, data.fireSfxVolume, data.firePitch,
                    0.05f, 0.02f, 96, 0, data.fireLowPass);

            if (data.fireSfx2 != null)
                Sfx.PlayDelayed(data.fireSfx2, transform.position,
                    data.fireSfx2Delay, data.fireSfx2Volume, data.firePitch,
                    0.05f, 0.02f, 112, 0, data.fireLowPass);
        }

        // 可视化射程，方便原型期调参
        void OnDrawGizmosSelected()
        {
            if (data == null) return;
            Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.35f);
            Gizmos.DrawWireSphere(BodyPos, data.range);
        }
    }
}
