// File: Assets/_Project/Scripts/Enemy/Enemy.cs
// 敌人：注册到静态 AllActive 供 HitQuery 查询（R1：不用 Collider2D 检测命中）。
// 行为分支按 EnemyData.behavior 走：Chase（直冲玩家）/ Ranged（保持距离放弹）/ Boss（交给 BossController）。
// Exploder / Splitter / Summoner 仍是 TODO，走 default 分支（退化成 Chase，不会僵住）。
//
// 【11-26 修复】接触伤害原来是 OnTriggerEnter2D，但玩家和敌人都是 Kinematic 刚体，
// Kinematic↔Kinematic 的 trigger 默认不产生回调，所以玩家根本不会掉血。
// 改成距离判定 + 0.6s 冷却：和 R1"不用碰撞体做命中"一致，也少一层物理坑。
using System.Collections.Generic;
using UnityEngine;
using BrotatoLike.Combat;
using BrotatoLike.Core;
using BrotatoLike.Data;

namespace BrotatoLike.Enemy
{
    public class Enemy : MonoBehaviour
    {
        // 全局活跃敌人列表，HitQuery/TargetSelector 直接遍历它做距离检测
        static readonly List<Enemy> _all = new();
        public static IReadOnlyList<Enemy> AllActive => _all;

        public EnemyData data;
        public HealthComponent health;

        // 供 HitQuery 用：缓存最近一次距离平方，避免重复算
        [System.NonSerialized] public float DistSqCache;
        public Vector2 Position => transform.position;
        public bool IsAlive => health != null && health.IsAlive;

        [Header("接触伤害")]
        [Tooltip("贴到这个距离内开始掉血，米（玩家半径 0.32 + 敌人 0.28 ≈ 0.6）")]
        public float contactRadius = 0.62f;
        [Tooltip("同一只敌人两次扣血的间隔，秒")]
        public float contactCooldown = 0.6f;

        Rigidbody2D _rb;
        SpriteRenderer _sr;
        Transform _player;
        Player.PlayerController _playerCtrl;
        int _waveBaseHp;
        float _moveSpeed;             // = data.moveSpeed × WaveManager.enemySpeedScale，在 Setup 里算好
        float _contactTimer;
        float _flashTimer;
        float _animTimer;
        int _animIndex;
        float _punch;                 // 受击挤压：1 → 0 衰减，纯视觉
        Vector3 _baseScale = Vector3.one;   // 受击挤压的基准缩放（Boss 是 2 倍）
        Color _baseColor = Color.white;

        // 击退状态（见 ApplyKnockback / MoveTowards）
        Vector2 _kbVel;
        float _kbTimer;
        float _kbDur;
        int _kbChain;           // 1.2s 内被连续击退的次数（递减用）
        float _kbChainTimer;

        // 远程状态（仅 EnemyBehavior.Ranged 用，其余敌人永远是 0）
        float _fireTimer;       // 距下次可开火
        float _windupLeft;      // 前摇剩余（>0 = 正在蓄力，此时不移动/不再计时）
        float _castGlow;        // 前摇染色剩余（视觉，和 _windupLeft 同步但独立计时，方便被打断）

        // 自爆状态（仅 Exploder 用）
        float _fuseLeft;        // 引信剩余，>0 = 已点燃
        float _fuseBlink;       // 引信闪烁计时
        bool _fuseOn;           // 引信闪烁当前是红还是原色
        bool _exploded;         // 死于自爆（Die 里据此跳过金币/经验，见注释）
        bool _dead;             // 死亡链只走一次（ExplodeSelf 直接调 Die，Update 的兜底也可能再进来）

        // 召唤状态（仅 Summoner 用）
        float _summonTimer;
        float _speedScale;      // Setup 时存下来：分裂/召唤出的子怪要用同一倍率

        [Header("包抄（决定\"围住\"还是\"排队追\"）")]
        [Tooltip("侧向包抄的最大横向偏移，米。-1/+1 随机分配，5m 外满额、贴身后归零。0 = 全部直冲玩家（会叠成一条尾巴）")]
        public float flankSpread = 1.1f;
        float _flankSide;

        [Header("互相推开（决定是\"一圈怪\"还是\"一坨怪\"）")]
        [Tooltip("分离半径，米（中心到中心）。0 = 关闭。史莱姆体宽约 0.8m，0.55 让它们贴着但不重叠")]
        public float separationRadius = 0.55f;
        [Tooltip("分离推力，米/秒，直接叠加在追击速度上。1~3 之间；太大整群会抖")]
        public float separationPush = 2.0f;

        [Header("掉落")]
        [Tooltip("经验宝石预制体（由生成器赋值）。为空则不掉经验，等级永远停在 1")]
        public XpGem xpGemPrefab;

        [Header("受击/死亡特效（调大小用，留默认即可）")]
        [Tooltip("受击火花直径，米。史莱姆 0.8m 高，0.9 刚好略大于身体")]
        public float hitFxSize = 0.9f;
        [Tooltip("死亡爆散直径，米（烟雾是它的 0.8 倍）")]
        public float deathFxSize = 1.3f;

        [Header("击退手感")]
        [Tooltip("击退滑行的最短时长，秒。太短会像瞬移")]
        public float knockbackMinTime = 0.10f;
        [Tooltip("击退滑行的最长时长，秒。距离不变，时长越长推得越慢越有重量")]
        public float knockbackMaxTime = 0.28f;
        [Tooltip("初速上限，米/秒。⚠️ 被这个上限截断时，实际位移会比设计值短——正常情况不要低于 30")]
        public float knockbackMaxSpeed = 30f;

        void Awake()
        {
            _rb = GetComponent<Rigidbody2D>();
            _sr = GetComponentInChildren<SpriteRenderer>();
            if (health == null) health = GetComponent<HealthComponent>();
            if (health == null) health = gameObject.AddComponent<HealthComponent>();
            if (_sr != null) _baseColor = _sr.color;
            _baseScale = transform.localScale;

            // 兜底：手拖进场景的敌人不会走 Setup，用数据里的原值，免得移速为 0 定在原地
            if (data != null) _moveSpeed = data.moveSpeed;
        }

        void OnEnable() => _all.Add(this);
        void OnDisable() => _all.Remove(this);

        /// <summary>由 WaveManager 调用，按波次基准填实际数值。</summary>
        public void Setup(EnemyData data, int waveBaseHp, Transform player, float speedScale = 1f)
        {
            this.data = data;
            _waveBaseHp = waveBaseHp;
            _player = player;
            _playerCtrl = player != null ? player.GetComponent<Player.PlayerController>() : null;

            // 移速 = 数据值 × 全局倍率。留一个全局倍率是为了调手感时不用重跑生成器
            // （数值在 SO 里，改一次要重新生成全部敌人资产）
            _moveSpeed = data.moveSpeed * Mathf.Max(0.1f, speedScale);
            _speedScale = speedScale;   // 分裂/召唤的子怪要用同一倍率（否则小怪比大怪快一截）

            // 每只怪出生时领一个"包抄位"：-1 = 从左侧绕，+1 = 从右侧绕。
            // 没有它的话，所有怪都朝玩家同一个点直冲，出来的画面必然是一条直线/一坨，
            // 而不是"围"。见 FixedUpdate 里的侧向偏移。
            _flankSide = Random.Range(-1f, 1f);

            // 远程怪的开火相位随机错开：不错开的话，同时出生的 5 只萨满会**同帧齐射**，
            // 画面是"一堵弹墙"，玩家只会觉得不公平；错开后弹幕变成零星的骚扰。
            _fireTimer = data.attackCooldown * Random.Range(0.35f, 1f);

            if (data.behavior == EnemyBehavior.Ranged && data.projectilePrefab == null)
                Debug.LogWarning($"[Enemy] {data.displayName} 是远程单位但 projectilePrefab 为空（重跑菜单 2）：它只会走过来站着");

            // 首次召唤等 60% 冷却：别一落地就召，先让玩家看清"场上多了个会召唤的东西"
            _summonTimer = data.summonCooldown * 0.6f;

            // 克隆复位：分裂/召唤生成的子怪是 Instantiate(this)，会把父对象当时的状态一起拷过来
            //（比如父怪刚好在引信中死亡分裂 → 子怪一出生就带着点燃的引信）。这里全部清零。
            _fuseLeft = 0f;
            _exploded = false;
            _windupLeft = 0f;
            _castGlow = 0f;

            // 表现微调：体型（小史莱姆 0.7 / 食人魔 2.3）和"穿怪"（幽灵）
            //
            // 【12-06 回归修复】12-04 把 Boss 体积从 prefab 写死 2 倍改成数据驱动后，这里踩了两个坑：
            //   ① 原来是 `_baseScale * spriteScale`，但 _baseScale 是 Awake 时的 prefab 缩放（=1），
            //      于是 TickPunch 用 _baseScale 恢复时会把 2.3 倍的 Boss 缩回 1.12 倍 —— 挨一下变小。
            //   ② 分裂/召唤是 Instantiate(this) 克隆，克隆体的 localScale 已经是父怪的体型，
            //      再乘一次 spriteScale 会"越乘越大"（父 2.3 × 子 0.7 = 1.61 而不是 0.7）。
            // 修法：**直接取数据值**（绝对赋值而非相对乘法），并同步更新 _baseScale 这个受击挤压基准。
            transform.localScale = Vector3.one * data.spriteScale;
            _baseScale = transform.localScale;

            // 接触判定半径随体型缩放：Boss 视觉 2.3 倍但判定仍 0.62m 的话，
            // 玩家会"明明贴着它却没掉血"。上限 1.5 防止把判定放大到离谱。
            contactRadius = Mathf.Min(1.5f, 0.62f * Mathf.Max(0.6f, data.spriteScale));

            if (data.ignoreSeparation)
            {
                // 幽灵：不互相推开、不包抄 —— 直取玩家，从怪堆里穿出来
                separationRadius = 0f;
                flankSpread = 0f;
            }

            int hp = Mathf.RoundToInt(waveBaseHp * data.hpFactor);
            health.Init(hp);

            // 所有敌人共用同一个 prefab，外观必须在这里按数据换，否则蝙蝠全是史莱姆的样子
            if (_sr != null && data.sprite != null)
            {
                _sr.sprite = data.sprite;
                // 用数据里的染色而不是写死白色：Boss 靠它区分（死灵王偏紫），
                // 受击闪白结束后也是恢复到 tint，不会把 Boss 染成普通怪的白色。
                _baseColor = data.tint;
                _sr.color = _baseColor;
            }
        }

        void Update()
        {
            if (!IsAlive || _player == null || data == null) return;

            // ⚠️ 移动不在这里做，见 FixedUpdate —— 这是 11-27 的性能级 bug，见下面的说明
            TickContactDamage();
            TickRangedAttack();
            TickFuse();
            TickSummon();
            TickFlash();
            TickAnim();
            TickPunch();
            TickKnockbackChain();
        }

        /// <summary>
        /// 移动放在 FixedUpdate，用 fixedDeltaTime。
        ///
        /// 【11-27 根因修复】原来移动写在 Update 里、用 Time.deltaTime 驱动 rb.MovePosition：
        /// MovePosition 只在下一次**物理步**（默认 50Hz ≈ 0.02s）生效，一帧内调多次只有最后一次算数。
        /// 144Hz 时一个物理步前会调 8~9 次，每次只从同一位置挪 1 帧的距离 →
        /// **实际位移 = 数据速度 × (帧时间 / 0.02s)**：60fps 剩 83%，144fps 只剩 34%。
        /// 玩家用的是 FixedUpdate + fixedDeltaTime（速度满值），所以"怪永远追不上人、击退也推不动"
        /// 全是这一个 bug 造成的，和数值无关。
        ///
        /// 规则：**凡是 MovePosition 驱动的位移，一律放 FixedUpdate 并用 fixedDeltaTime**。
        /// </summary>
        void FixedUpdate()
        {
            if (!IsAlive || _player == null || data == null) return;

            Vector2 target = ChaseTarget();

            switch (data.behavior)
            {
                case EnemyBehavior.Chase:
                case EnemyBehavior.Exploder:    // 自爆虫：引信之前就是普通追击（比史莱姆快）
                case EnemyBehavior.Splitter:    // 分裂史莱姆：死后才特殊，生前就是直冲
                    MoveTowards(target);
                    break;

                case EnemyBehavior.Ranged:
                    // 远程不追"包抄点"：它要的是一条能站定放弹的射线，不是贴到玩家身上
                    MoveRanged();
                    break;

                case EnemyBehavior.Summoner:
                    // 敌方死灵：和远程同一套走位（保持距离、贴身后退），但它不放弹、只召唤
                    MoveRanged();
                    break;

                case EnemyBehavior.Boss:
                    // Boss 的位移**完全交给 BossController**（蓄力/冲锋/硬直都不是"直线追"）。
                    // 这里必须显式 return：如果这里也调 MovePosition，一个物理步只有最后一次生效，
                    // 会和 BossController 抢方向盘 —— 就是 11-27 那个"击退永远推不动"的同一类 bug。
                    return;

                // TODO(M3): 无 —— 十种行为里只剩这几种没单独分支的都走 default（Chase 兜底）
                default:
                    MoveTowards(target);
                    break;
            }
        }

        /// <summary>
        /// 追击目标点 = 玩家位置 + 侧向包抄偏移。
        ///
        /// 为什么要偏：所有怪都瞄玩家同一个点时，它们会沿同一条射线叠成一队，
        /// 玩家往前跑就只看到"一条尾巴在后面"，永远看不到"四面八方"。
        /// 给每只怪一个固定的左/右偏移后，人群会摊成一个扇形 → 才会真的围上来。
        ///
        /// 偏移随距离线性收窄（5m 外满额，贴身后归零）：
        /// 否则怪会停在玩家身边 flankSpread 米外，永远打不到人。
        /// </summary>
        Vector2 ChaseTarget()
        {
            Vector2 p = _player.position;
            Vector2 toPlayer = p - _rb.position;
            float dist = toPlayer.magnitude;
            if (dist < 0.001f) return p;

            Vector2 dir = toPlayer / dist;
            Vector2 side = new Vector2(-dir.y, dir.x) * (_flankSide * flankSpread);
            return p + side * Mathf.Clamp01(dist / 5f);
        }

        /// <summary>
        /// 分离力：把贴得太近的同伴互相推开（boids 的 separation 项）。
        ///
        /// 为什么必须有：所有怪都朝玩家**同一个点**走，没有排斥就会精确重叠，
        /// 10 只会渲染成一个轮廓 —— 玩家看到的是"一坨"，不是"一群"。
        /// 这一项让它们保持半个身位，视觉上才是"围了一圈挤挤挨挨的怪"。
        ///
        /// 复杂度 O(n²)：n≤110 时约 1.2 万次距离比较/物理步，M1 可以接受；
        /// M2 敌人上千时换网格分桶（spatial hash），接口不用变。
        /// </summary>
        Vector2 Separation()
        {
            float r = separationRadius;
            if (r <= 0.01f || separationPush <= 0.01f) return Vector2.zero;

            var all = _all;
            int n = all.Count;
            if (n < 2) return Vector2.zero;

            float r2 = r * r;
            Vector2 self = _rb.position;
            Vector2 push = Vector2.zero;

            for (int i = 0; i < n; i++)
            {
                var o = all[i];
                if (o == null || ReferenceEquals(o, this) || !o.IsAlive) continue;

                Vector2 d = self - (Vector2)o.transform.position;
                float sq = d.sqrMagnitude;
                if (sq >= r2 || sq < 0.000001f) continue;

                float dist = Mathf.Sqrt(sq);
                push += d / dist * (1f - dist / r);   // 越近推得越狠
            }

            if (push.sqrMagnitude < 0.000001f) return Vector2.zero;
            // 被一整圈围住时，10 个推力会叠成 10 倍，把人弹飞 —— 归一化封顶
            if (push.sqrMagnitude > 1f) push.Normalize();
            return push * separationPush;
        }

        /// <summary>1.2s 内没再被打退，就连击计数归零（下次击退回到满距离）。</summary>
        void TickKnockbackChain()
        {
            if (_kbChainTimer <= 0f) return;
            _kbChainTimer -= Time.deltaTime;
            if (_kbChainTimer <= 0f) _kbChain = 0;
        }

        void TickAnim()
        {
            if (_sr == null || data == null) return;
            var frames = data.animFrames;
            if (frames == null || frames.Length < 2) return;

            _animTimer += Time.deltaTime;
            float step = 1f / Mathf.Max(0.1f, data.animFps);
            if (_animTimer >= step)
            {
                _animTimer -= step;
                _animIndex = (_animIndex + 1) % frames.Length;
                if (frames[_animIndex] != null) _sr.sprite = frames[_animIndex];
            }
        }

        void TickContactDamage()
        {
            if (_contactTimer > 0f) _contactTimer -= Time.deltaTime;
            if (_contactTimer > 0f || _playerCtrl == null) return;

            Vector2 d = (Vector2)_player.position - (Vector2)transform.position;
            if (d.sqrMagnitude > contactRadius * contactRadius) return;

            _playerCtrl.TakeContactDamage(data.contactDamage, this);   // 传自己：荆棘甲要反弹
            _contactTimer = contactCooldown;
        }

        // ==================== 远程（EnemyBehavior.Ranged） ====================

        /// <summary>
        /// 开火节奏：前摇 → 发射 → 冷却。
        ///
        /// 关键设计：**前摇期间不锁定方向**，方向在发射那一帧才取。
        /// 所以玩家在前摇的 0.45s 里侧移一步，弹道就打空了 —— 这就是"远程敌人逼你走位"的全部机制。
        /// 如果改成前摇开始就锁方向，它就从"可躲的攻击"退化成"定时的自动扣血"。
        /// </summary>
        void TickRangedAttack()
        {
            if (data.behavior != EnemyBehavior.Ranged || _player == null) return;

            float dt = Time.deltaTime;

            if (_windupLeft > 0f)
            {
                _windupLeft -= dt;
                if (_windupLeft <= 0f) FireProjectile();
                return;
            }

            if (_fireTimer > 0f) { _fireTimer -= dt; return; }

            // 太远先走近再说：站在 11m 外对空气放弹，玩家只会觉得"这怪在抽搐"
            float dist = Vector2.Distance(_rb.position, _player.position);
            if (dist > data.preferredRange * 1.2f) return;

            _windupLeft = Mathf.Max(0.05f, data.attackWindup);
            _castGlow = _windupLeft;
        }

        void FireProjectile()
        {
            _windupLeft = 0f;
            _castGlow = 0f;
            // 冷却 ±20% 随机：同波次的萨满不会在第 3 秒整齐地一起射第二轮
            _fireTimer = data.attackCooldown * Random.Range(0.85f, 1.2f);

            var prefab = data.projectilePrefab;
            if (prefab == null || _player == null) return;

            Vector2 dir = (Vector2)_player.position - _rb.position;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;

            // 从身体边缘出生：不然弹体第一帧压在自己身上，看起来像"凭空冒出来一颗"
            var go = Instantiate(prefab, _rb.position + dir * 0.45f, Quaternion.identity);

            var ep = go.GetComponent<EnemyProjectile>();
            if (ep == null)
            {
                Debug.LogWarning($"[Enemy] {data.displayName} 的子弹预制体上没有 EnemyProjectile 组件");
                Destroy(go);
                return;
            }

            // 射程 ×1.35：玩家跑出 preferredRange 之后弹体还能再追一小段，
            // 否则"刚出射程就消散"会让远程怪看起来像在打空炮。
            ep.Init(dir, data.projectileSpeed, Mathf.RoundToInt(data.projectileDamage),
                    data.preferredRange * 1.35f, _player);
        }

        /// <summary>
        /// 远程走位：远了走近、近了后退、中间站定。
        /// 站定时仍吃分离力（否则 5 只萨满会精确重叠成一坨），但只给一半 ——
        /// 全额分离会把"站桩输出"顶得一直晃，看起来像抽搐。
        /// </summary>
        void MoveRanged()
        {
            Vector2 pos = _rb.position;
            Vector2 move;

            if (TryKnockbackStep(out move))
            {
                // 击退期间不执行走位（和追击同一个规则）
            }
            else
            {
                Vector2 to = (Vector2)_player.position - pos;
                float dist = to.magnitude;
                Vector2 dir = dist > 0.0001f ? to / dist : Vector2.right;

                if (dist > data.preferredRange)
                    move = dir * _moveSpeed;
                else if (dist < data.retreatRange)
                    move = -dir * (_moveSpeed * data.retreatSpeedFactor);   // 退着走，仍然面朝玩家
                else
                    move = Vector2.zero;

                move += Separation() * (move.sqrMagnitude > 0.0001f ? 1f : 0.5f);
            }

            if (move.sqrMagnitude > 0.000001f)
                _rb.MovePosition(pos + move * Time.fixedDeltaTime);
        }

        // ==================== 自爆（EnemyBehavior.Exploder） ====================

        /// <summary>
        /// 引信：贴到 explodeRange 内点燃 → 0.45s 快速闪烁 → 爆炸。
        ///
        /// 设计上它是个"选择题"：引信 0.45s = 玩家的逃离窗口（4.8 m/s 能拉开 2.2 m，
        /// 恰好等于爆炸半径）；而在引信期间**打死它**则走正常掉落 ——
        /// 所以"手快打掉"比"跑开"多赚一只怪的金币/经验，这是对反应的奖励。
        /// </summary>
        void TickFuse()
        {
            if (data.behavior != EnemyBehavior.Exploder || _player == null) return;

            float dt = Time.deltaTime;

            if (_fuseLeft > 0f)
            {
                _fuseLeft -= dt;

                // 引信视觉：交替闪红，频率随剩余时间加快（0.18s → 0.05s），
                // 这是玩家判断"还来不来得及跑/打"的唯一依据
                if (_sr != null && _flashTimer <= 0f)
                {
                    _fuseBlink += dt;
                    float rate = Mathf.Lerp(0.18f, 0.05f, 1f - _fuseLeft / Mathf.Max(0.01f, data.fuseTime));
                    if (_fuseBlink >= rate)
                    {
                        _fuseBlink = 0f;
                        _fuseOn = !_fuseOn;
                        _sr.color = _fuseOn ? new Color(1f, 0.35f, 0.35f) : _baseColor;
                    }
                }

                if (_fuseLeft <= 0f) ExplodeSelf();
                return;
            }

            float dist = Vector2.Distance(_rb.position, _player.position);
            if (dist <= data.explodeRange) _fuseLeft = Mathf.Max(0.05f, data.fuseTime);
        }

        void ExplodeSelf()
        {
            // 伤害走玩家的接触伤害入口：自带 0.6s 无敌帧，不会出现"三只同时炸直接秒人"
            if (_playerCtrl != null)
            {
                float d = Vector2.Distance(_rb.position, _player.position);
                if (d <= data.explodeRadius)
                    _playerCtrl.TakeContactDamage(data.explodeDamage);
            }

            // 爆炸表现：橙红爆散放大到爆炸半径，震一下屏
            var lib = FxLibrary.I;
            if (lib != null && lib.deathBurst != null)
                SpriteFx.Play(lib.deathBurst, transform.position, data.explodeRadius * 2f, 0.30f,
                    new Color(1f, 0.62f, 0.40f, 0.95f), 32, scaleTo: 1.5f, rotationDeg: Random.Range(0f, 360f));
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.12f, 0.15f);

            // 先置标志再走死亡链：health.Kill 触发 OnDied → WaveManager.CountKill
            //（清场率把"自爆掉"也算处理掉，否则躲得完美的波次反而显示 96%）；
            // 但 Die() 里的金币/经验/总击杀数被 _exploded 挡住 —— 否则"引它自爆"比"打死它"更划算，
            // 玩家最优解会退化成贴脸引雷，和"惩罚贴身"的设计意图相反。
            _exploded = true;
            health.Kill();
            Die();
        }

        // ==================== 召唤（EnemyBehavior.Summoner） ====================

        /// <summary>
        /// 敌方死灵：定期召唤小怪。走位复用 MoveRanged（保持 6.5 m、贴身后退），
        /// 所以玩家想杀它同样得穿过它召唤出来的小怪 —— 这正是它存在的意义。
        /// 上限用 summonCap 封顶：两只死灵互相召时不会指数爆炸。
        /// </summary>
        void TickSummon()
        {
            if (data.behavior != EnemyBehavior.Summoner || data.summons == null) return;

            _summonTimer -= Time.deltaTime;
            if (_summonTimer > 0f) return;
            _summonTimer = data.summonCooldown;

            // 场上同类召唤物计数（含 Boss 召唤的）
            int alive = 0;
            for (int i = 0; i < _all.Count; i++)
                if (_all[i] != null && _all[i].IsAlive && _all[i].data == data.summons) alive++;
            if (alive >= data.summonCap) return;

            var m = Instantiate(this, (Vector2)transform.position + Random.insideUnitCircle * 1.2f,
                                Quaternion.identity);
            m.Setup(data.summons, _waveBaseHp, _player, _speedScale);

            var lib = FxLibrary.I;
            if (lib != null && lib.deathSmoke != null)
                SpriteFx.Play(lib.deathSmoke, transform.position, 1.6f, 0.30f,
                    new Color(0.55f, 0.95f, 0.65f, 0.8f), 28, scaleTo: 1.4f,
                    rotationDeg: Random.Range(0f, 360f));
        }

        // ==================== 分裂（EnemyBehavior.Splitter） ====================

        /// <summary>
        /// 死亡分裂。克隆**自己这个实例**再 Setup 成 splitInto —— 不需要 prefab 引用，
        /// 而且克隆体自带 xpGemPrefab / 层 / 碰撞体，Setup 只换数据和贴图。
        ///
        /// ⚠️ 统计口径：分裂出的子怪不在 WaveManager 的 _plan 里，SpawnedThisWave 没算它，
        /// 它的死也不会加 KilledThisWave（CountKill 只挂在 SpawnOne 生成的实例上）。
        /// 于是清场率被轻微低估（分母不变、分子少了子怪）—— 保守方向的偏差，可以接受，
        /// 比"把子怪计入分母"（会让 W17+ 清场率暴跌）代价小得多。
        /// </summary>
        void DoSplit()
        {
            if (data.splitInto == null || data.splitCount <= 0 || _player == null) return;

            for (int i = 0; i < data.splitCount; i++)
            {
                Vector2 off = Random.insideUnitCircle * 0.5f;
                var child = Instantiate(this, (Vector2)transform.position + off, Quaternion.identity);
                child.Setup(data.splitInto, _waveBaseHp, _player, _speedScale);
            }
        }
        // 受击白闪：原型期最便宜的手感来源，比做受击动画省事
        void TickFlash()
        {
            if (_sr == null) return;

            if (_flashTimer > 0f)
            {
                _flashTimer -= Time.deltaTime;
                _sr.color = _flashTimer > 0f ? Color.white : _baseColor;
                return;
            }

            // 施法前摇：整只怪染紫。受击闪白优先级更高（上面那条分支先 return）——
            // "我打中了"比"它要放技能了"更需要被立刻看见。
            if (_castGlow > 0f)
            {
                _castGlow -= Time.deltaTime;
                _sr.color = _castGlow > 0f
                    ? Color.Lerp(_baseColor, new Color(0.75f, 0.45f, 1f), 0.65f)
                    : _baseColor;
            }
        }

        void TickPunch()
        {
            if (_punch <= 0f) return;
            _punch = Mathf.Max(0f, _punch - Time.deltaTime * 2.2f);
            // 先胀后缩：命中瞬间鼓一下，0.05s 内回到 1.0
            // ⚠️ 必须乘基础缩放：Boss 的 prefab 是 2 倍大，写死 1 会让它挨一下就缩回普通怪大小。
            float s = 1f + _punch * 1.2f;
            transform.localScale = new Vector3(_baseScale.x * s, _baseScale.y * s, _baseScale.z);
        }

        /// <summary>火花落在"从刀口指向敌人"的那一侧，玩家能看出这一下是从哪来的。</summary>
        void SpawnHitFx(Vector2 origin, bool crit)
        {
            var lib = FxLibrary.I;
            if (lib == null || lib.hitSpark == null) return;

            Vector2 self = transform.position;
            Vector2 dir = self - origin;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.up;
            Vector3 pos = (Vector3)(self + dir * 0.18f);

            float size = hitFxSize * (crit ? 1.45f : 1f);
            SpriteFx.Play(lib.hitSpark, pos, size, crit ? 0.2f : 0.16f,
                crit ? new Color(1f, 0.9f, 0.6f) : Color.white,
                order: 31, scaleTo: 1.3f, rotationDeg: Random.Range(-25f, 25f));
        }

        /// <summary>死亡：烟 + 爆散 + 尸体留影（用自己当前那帧放大淡出，比直接消失有"被打碎"的感觉）。</summary>
        void SpawnDeathFx()
        {
            var lib = FxLibrary.I;
            if (lib == null) return;

            Vector3 pos = transform.position;

            if (lib.deathSmoke != null)
                SpriteFx.Play(lib.deathSmoke, pos, deathFxSize * 0.8f, 0.42f,
                    new Color(0.95f, 0.94f, 0.98f, 0.85f), order: 29, scaleTo: 1.9f,
                    rotationDeg: Random.Range(0f, 360f));

            if (lib.deathBurst != null)
                SpriteFx.Play(lib.deathBurst, pos, deathFxSize, 0.30f, Color.white,
                    order: 32, scaleTo: 1.45f, rotationDeg: Random.Range(0f, 360f));

            if (_sr != null && _sr.sprite != null)
                SpriteFx.Play(new[] { _sr.sprite }, pos, _sr.bounds.size.x, 0.13f, _baseColor,
                    order: 6, scaleTo: 1.4f);
        }

        void MoveTowards(Vector2 target)
        {
            Vector2 pos = _rb.position;
            Vector2 move;

            if (TryKnockbackStep(out move))
            {
                // 击退期间不接受追击输入。
                // 【11-27 修复】原来击退用一次性 MovePosition(+effective)，而本方法每帧也会调
                // MovePosition(追击一步)。Rigidbody2D 一个物理步只认最后一次调用，玩家（WeaponBase）
                // 的 Update 又比 Enemy 早跑 → 击退位移被追击覆盖，实测完全推不动。
                // 现在：击退 = 一段时间的速度，位移由每帧累加完成，追击让路。
            }
            else
            {
                Vector2 dir = (target - pos);
                move = dir.sqrMagnitude > 0.01f ? dir.normalized * _moveSpeed : Vector2.zero;
                // 追击方向上叠加"互相推开"。没有这一步，所有怪会收敛到同一个点，
                // 画面就是"一坨怪"——10 只压成 1 只的轮廓，玩家看着像 bug。
                // 有它之后才是一圈挤挤挨挨的怪：仍然贴着玩家，但彼此保持半个身位。
                move += Separation();
            }

            if (move.sqrMagnitude > 0.000001f)
                _rb.MovePosition(pos + move * Time.fixedDeltaTime);
        }

        /// <summary>
        /// 击退滑行：返回 true 表示这一步的位移被击退接管（追击/走位都必须让路）。
        ///
        /// 线性衰减（k: 1 → 0）：初速是平均速度的 2 倍，所以前 0.1s 就飞出去一大半，
        /// 剩下的是"刹住"。匀速滑行看起来像冰面，减速才有"被撞飞"的重量。
        /// 注意积分：∫ v0·k dt = v0·dur/2，所以 v0 = 2·距离/dur，总位移仍等于设计值。
        /// </summary>
        bool TryKnockbackStep(out Vector2 move)
        {
            if (_kbTimer <= 0f) { move = Vector2.zero; return false; }

            _kbTimer -= Time.fixedDeltaTime;
            float k = Mathf.Clamp01(_kbTimer / Mathf.Max(0.0001f, _kbDur));
            move = _kbVel * k;
            return true;
        }

        /// <summary>被 WeaponBase 命中调用。knockback 米数，按击退抗性衰减。</summary>
        public void TakeDamage(int dmg, Vector2 origin, float knockback, bool crit)
        {
            health.TakeDamage(dmg, crit);
            if (GameManager.Instance != null) GameManager.Instance.AddDamage(dmg);

            // 伤害数字：构筑有没有变强，玩家是靠这个数字判断的（敌人无护甲，dmg 即最终值）
            if (HudOverlay.Instance != null) HudOverlay.Instance.PopDamage(transform.position, dmg, crit);

            if (IsAlive)
            {
                // 受击反馈三件套：白闪（看清打中了） + 挤压（有体积感） + 火花（有方向感）
                if (_sr != null) { _sr.color = new Color(1f, 0.72f, 0.72f, 1f); _flashTimer = 0.08f; }
                _punch = 0.10f;
                SpawnHitFx(origin, crit);

                // 【12-17 第三版】受击音：只在**没打死**时播；致死那一下走 Die() 的死亡音，
                // 两个音互斥（不会"受击音+死亡音"一齐响）。
                // 每种怪的 hurtSfx 不同 + hurtPitch 拉开音色；音量 0.28（Boss 0.34）压得比玩家
                // 出手/命中更低 —— 否则打怪时自己的刀声会被怪叫声盖掉（用户上一轮的原话）。
                // 并发 4 层 + 最小间隔 40ms：一群怪同帧挨打不糊成爆音。
                if (data != null && data.hurtSfx != null)
                    Sfx.Play(data.hurtSfx, transform.position,
                        data.isBoss ? 0.34f : 0.28f, data.hurtPitch,
                        0.06f, 0.04f, 80, 4);

                if (crit && CameraFollow.Instance != null)
                    CameraFollow.Instance.Shake(0.06f, 0.10f);   // 暴击轻震，普通命中不震（太吵）
            }

            ApplyKnockback(origin, knockback);
            if (!IsAlive) Die();
        }

        /// <summary>
        /// 击退：把"米"换算成"初速 + 减速"，总位移锚定在设计值上。
        /// 时长随距离线性增长（0.7m→0.10s，3.75m→0.28s 封顶），初速是平均速度的 2 倍，
        /// 所以轻击是"顿一下"、重击是"被轰出去"，且与帧率无关。
        ///
        /// **连击递减**：同一只怪在 1.2s 内被连续击退，第 2 次 ×0.6、第 3 次 ×0.36…
        /// 没有这个衰减，大剑 2.5m × 1.15 次/s = 2.9m/s 的推力已经接近史莱姆 3.6m/s 的追击速度，
        /// 带上冲击锤（3.75m → 4.3m/s）就会变成"怪永远碰不到骑士"的无敌状态。
        /// 有衰减则单次爽感拉满，连续硬直却被自然封顶——这是"爽"和"能打"之间的解法。
        /// </summary>
        void ApplyKnockback(Vector2 origin, float knockback)
        {
            if (knockback <= 0.01f || !IsAlive || data == null) return;

            float effective = knockback * (1f - data.knockbackResistance);
            if (effective <= 0.01f) return;   // 抗性 100%：免疫

            Vector2 dir = (Vector2)transform.position - origin;
            // 零距离命中（怪正好压在玩家身上）时方向会退化，默认往上方推，别让 MovePosition 收到 NaN
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.up;

            // 连击递减
            if (_kbChainTimer > 0f) _kbChain++;
            else _kbChain = 0;
            _kbChainTimer = 1.2f;
            effective *= Mathf.Pow(0.6f, _kbChain);

            _kbDur = Mathf.Clamp(effective / 12f, knockbackMinTime, knockbackMaxTime);
            float v0 = Mathf.Min(2f * effective / _kbDur, knockbackMaxSpeed);

            _kbVel = dir * v0;
            _kbTimer = _kbDur;

            // 重击才有反馈：尘 + 轻震。轻击也加就变成噪音了（§10.1 第一条约束）
            // 【11-27】阈值 1.8/2.8 → 1.0/1.7：大剑基础击退已从 2.5 降到 1.2，
            // 旧阈值意味着"永远不触发"，重击反馈等于被删掉了。新阈值对应
            // 1.0 m = 一次普通命中的上限，1.7 m = 叠过冲击锤的重击。
            if (effective >= 1.0f)
            {
                var lib = FxLibrary.I;
                if (lib != null && lib.deathSmoke != null)
                    SpriteFx.Play(lib.deathSmoke, transform.position, 0.75f, 0.28f,
                        new Color(0.85f, 0.82f, 0.75f, 0.55f), order: 8, scaleTo: 1.5f,
                        rotationDeg: Random.Range(0f, 360f));

                if (effective >= 1.7f && CameraFollow.Instance != null)
                    CameraFollow.Instance.Shake(0.07f, 0.10f);
            }
        }

        /// <summary>掉经验宝石。放在死亡位置，由 XpGem 自己负责吸附与结算。</summary>
        void DropXp()
        {
            if (xpGemPrefab == null || data == null) return;
            var gem = Instantiate(xpGemPrefab, transform.position, Quaternion.identity);
            gem.value = Mathf.Max(1, data.xpDrop);
        }

        void Die()
        {
            if (_dead) return;
            _dead = true;

            // 【12-17】死亡音：此前敌人死亡完全静音（只有命中音），打死怪没有"噗"的反馈。
            // 派发规则：
            //   · 普通怪 0.62 / Boss 0.95，Boss 音高 0.85（更沉更大），普通怪 1.0
            //   · pitch 抖动 ±8%：同一帧打死 5 只不会像同一个喇叭连放 5 次
            //   · 最小间隔 30ms + 同时最多 5 层：群怪同帧死亡不叠成爆音（留 5 层保证"听得见"）
            //   · 音源位置 = 怪物位置；2D 池不衰减，所以远处也能听到（保证"从来不缺"）
            // 音量 0.62→0.34（Boss 0.95→0.80）：上一版玩家反馈"挥砍击杀时攻击音被死亡音盖住"——
            // 死亡音是 2D 不衰减，0.62 × Bubble2(RMS 2474) ≈ 1534，比大剑出手（0.30×3248≈974）
            // 还响一档，同帧触发必然盖住。现在死亡音压到 0.34（≈841），攻击音在上、死亡音垫底。
            if (data != null && data.deathSfx != null)
                Sfx.Play(data.deathSfx, transform.position,
                    data.isBoss ? 0.80f : 0.34f,
                    data.isBoss ? 0.85f : 1f,
                    0.08f, 0.03f, 96, 4);

            // 自爆死亡（_exploded）不给经济奖励：金币/经验/总击杀数都跳过。
            // 理由见 ExplodeSelf 的注释 —— 引雷必须比打死它亏，否则惩罚贴身变成奖励贴身。
            // 分裂照做：自爆怪不是 Splitter，这个判断对它天然无影响；Splitter 被打死时正常分裂。
            if (!_exploded && GameManager.Instance != null && data != null)
            {
                GameManager.Instance.AddGold(data.goldDrop);
                GameManager.Instance.AddKill();   // 结算屏"总击杀"

                // 灵魂：死灵法师的召唤燃料。其他角色也会累加（无副作用，HUD 不显示），
                // 这样"击杀 → 灵魂 → 骷髅"这条链不需要判断"玩家是不是死灵"。
                if (data.soulDrop > 0) GameManager.Instance.AddSouls(data.soulDrop);

                // 飘字让"钱从哪来"可见，否则右上角数字一直跳，玩家不知道是击杀给的
                if (HudOverlay.Instance != null) HudOverlay.Instance.PopGold(transform.position, data.goldDrop);
            }

            SpawnDeathFx();
            if (!_exploded) DropXp();
            DoSplit();
            Destroy(gameObject);
        }
    }
}
