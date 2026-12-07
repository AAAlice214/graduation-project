// File: Assets/_Project/Scripts/Enemy/BossController.cs
// 死灵王（第 20 波 · 设计总纲 §6.2）。
//
// 分工：Enemy 负责 HP / 受击 / 死亡 / 掉落；本组件只负责"怎么动、什么时候放技能"。
// 为什么不写进 Enemy：普通敌人是"直线追"，Boss 是"蓄力 → 冲锋 → 硬直"的状态机。
// 塞进同一个类会让屏幕上 100 只杂兵各背一套永远走不到的分支（§11.3 拒绝过度设计）。
//
// 三个阶段（按 HP 阈值切换）：
//   P1 100~60%：追击 + 冲锋 + 定期召唤
//   P2  60~30%：动作间隔 ×0.8，召唤数量 +2
//   P3  30~0% ：移速 +30%，动作间隔 ×0.65，冲锋结束后追加一圈冲击波
//
// 设计意图（§6.2）：Boss 是"综合考试"—— 走位（躲冲锋）、集火（血厚）、清群（召唤）。
// 所以它的每个技能都必须有**明确前摇**，玩家死了要知道是自己没躲，而不是"莫名其妙掉血"。
using UnityEngine;
using BrotatoLike.Combat;
using BrotatoLike.Core;
using BrotatoLike.Data;
using BrotatoLike.Player;

namespace BrotatoLike.Enemy
{
    public class BossController : MonoBehaviour
    {
        /// <summary>当前场上的 Boss（同一时间只有一只）。HUD 用它画顶部血条。</summary>
        public static BossController Active { get; private set; }

        public enum Phase { One, Two, Three }

        [Header("引用（由 DemoSceneBuilder 填）")]
        public Enemy self;
        [Tooltip("召唤用的小怪预制体（与普通敌人同一个 prefab）")]
        public Enemy minionPrefab;
        [Tooltip("召唤出的小怪数据")]
        public EnemyData minionData;

        [Header("移动")]
        public float chaseSpeed = 3.0f;
        public float chargeSpeed = 11f;
        public float chargeDuration = 0.7f;
        [Tooltip("冲锋前摇。这是玩家唯一的躲避窗口，改小会直接变成\"躲不掉\"")]
        public float windupTime = 0.65f;
        public float recoverTime = 0.9f;
        [Tooltip("活动范围（与玩家活动区 12×7 一致，留 0.5 m 余量）。冲锋撞到边界会触发撞墙硬直")]
        public Vector2 arenaHalfSize = new Vector2(12.5f, 7.5f);

        [Header("伤害")]
        public float chargeDamage = 24f;
        public float shockwaveDamage = 18f;
        public float shockwaveRadius = 4.5f;

        [Header("节奏")]
        public float actionInterval = 3.6f;
        public float summonInterval = 9f;
        public int summonCount = 3;

        [Header("横扫（近身技能，食人魔首领启用；死灵王关闭）")]
        [Tooltip("总开关。false = 这个 Boss 没有近身技，贴脸只会冲锋")]
        public bool sweepEnabled = false;
        [Tooltip("横扫判定半径，米。3.8 = 玩家看到橙色前摇后往侧面跑 2~3 步就能出圈")]
        public float sweepRange = 3.8f;
        [Tooltip("扇形张角，度。120° 时两侧各有 60° 的盲区 —— 往它身后绕是安全解")]
        public float sweepAngleDeg = 120f;
        [Tooltip("横扫伤害。16 ≈ 满血 130 的 12%：疼但不是致命，惩罚的是「贴脸站桩」")]
        public float sweepDamage = 16f;

        [Header("诅咒弹（玩家离得远时用）")]
        [Tooltip("弹体预制体（带 EnemyProjectile）。留空则 Boss 只会冲锋")]
        public GameObject orbPrefab;
        [Tooltip("一次扇形几发")]
        public int orbCount = 3;
        [Tooltip("扇形总张角，度。24° 时 3 发弹在 6m 处相距约 2.5m —— 中间留缝，敢从缝里穿过去就躲掉了")]
        public float orbSpreadDeg = 24f;
        [Tooltip("弹速，米/秒。7 < 玩家 4.8×1.5，侧移一步就能甩掉；比萨满的 8 慢，因为 Boss 的弹更疼")]
        public float orbSpeed = 7f;
        [Tooltip("单发伤害。12 ≈ 满血 130 的 9%")]
        public float orbDamage = 12f;
        [Tooltip("弹幕冷却，秒。它只负责\"逼你移动\"，不能变成主伤害来源")]
        public float orbCooldown = 7f;
        [Tooltip("多远以外改用弹幕而不是冲锋（冲锋的直线位移打不中远处的人）")]
        public float volleyMinDist = 4.5f;

        [Header("阶段阈值")]
        [Range(0f, 1f)] public float phase2At = 0.6f;
        [Range(0f, 1f)] public float phase3At = 0.3f;

        Rigidbody2D _rb;
        Transform _player;
        PlayerController _playerCtrl;
        SpriteRenderer _sr;
        Color _baseColor = Color.white;

        float _actionTimer;
        float _summonTimer;
        float _orbTimer;        // 弹幕冷却
        float _windupLeft;
        float _chargeLeft;
        float _recoverLeft;
        Vector2 _chargeDir = Vector2.right;
        bool _charging;
        bool _wallHit;        // 冲锋撞墙 → 更长的硬直（设计总纲 §6.2"撞墙硬直"）
        bool _windupVolley;   // 这次前摇结束是放弹幕（true）还是冲锋（false）
        bool _windupSweep;    // 这次前摇结束是横扫（三选一里的近身项）
        Vector2 _sweepDir;    // 横扫锁定方向（前摇开始时朝玩家，之后不变）

        Phase _phase = Phase.One;
        int _waveBaseHp;
        float _speedScale = 1f;

        public Phase CurrentPhase => _phase;
        public bool IsCharging => _charging;

        public float HpRatio
        {
            get
            {
                if (self == null || self.health == null || self.health.MaxHp <= 0) return 1f;
                return Mathf.Clamp01((float)self.health.Current / self.health.MaxHp);
            }
        }

        public string DisplayName =>
            self != null && self.data != null ? self.data.displayName : "BOSS";

        void Awake()
        {
            _rb = GetComponent<Rigidbody2D>();
            if (self == null) self = GetComponent<Enemy>();
            _sr = GetComponentInChildren<SpriteRenderer>();
        }

        /// <summary>由 WaveManager 在 Setup 之后调用（此时 tint 已经设好）。</summary>
        public void Init(Transform player, int waveBaseHp, float speedScale)
        {
            _player = player;
            _playerCtrl = player != null ? player.GetComponent<PlayerController>() : null;
            _waveBaseHp = waveBaseHp;
            _speedScale = Mathf.Max(0.1f, speedScale);
            _baseColor = _sr != null ? _sr.color : Color.white;

            _phase = Phase.One;
            _charging = false;
            _wallHit = false;
            _windupLeft = 0f;
            _recoverLeft = 0f;
            _actionTimer = actionInterval * 0.6f;   // 开场留 2 秒让玩家看清"这是 Boss"
            _summonTimer = summonInterval;
            _orbTimer = 3f;                         // 开场 3 秒后弹幕才可用：先让玩家认一下冲锋
            _windupVolley = false;
            _windupSweep = false;

            Active = this;
            Debug.Log($"[Boss] {DisplayName} 登场：HP {self?.health?.MaxHp}，动作间隔 {actionInterval:0.0}s");
        }

        void OnDestroy() { if (Active == this) Active = null; }
        void OnDisable() { if (Active == this) Active = null; }

        void FixedUpdate()
        {
            if (_player == null || self == null || !self.IsAlive) return;

            UpdatePhase();

            float dt = Time.fixedDeltaTime;
            if (_orbTimer > 0f) _orbTimer -= dt;

            // ---- 蓄力：站住不动。红 = 冲锋 / 紫 = 弹幕 / 橙 = 横扫 ----
            if (_windupLeft > 0f)
            {
                _windupLeft -= dt;
                if (_windupLeft <= 0f)
                {
                    if (_windupSweep) DoSweep();
                    else if (_windupVolley) CastVolley();
                    else BeginCharge();
                }
                return;
            }

            // ---- 冲锋：直线位移，撞到就结算 ----
            if (_charging)
            {
                _chargeLeft -= dt;

                Vector2 next = _rb.position + _chargeDir * (chargeSpeed * dt);
                if (Mathf.Abs(next.x) > arenaHalfSize.x || Mathf.Abs(next.y) > arenaHalfSize.y)
                {
                    // 撞墙：停下并进入更长的硬直。这是玩家"把 Boss 骗到墙边"的收益，
                    // 也是设计总纲 §6.2 明确写的机制，不能省。
                    _wallHit = true;
                    _chargeLeft = 0f;
                }
                next.x = Mathf.Clamp(next.x, -arenaHalfSize.x, arenaHalfSize.x);
                next.y = Mathf.Clamp(next.y, -arenaHalfSize.y, arenaHalfSize.y);
                _rb.MovePosition(next);

                TryChargeHit();
                if (_chargeLeft <= 0f) EndCharge();
                return;
            }

            // ---- 硬直：站着不动，玩家可以白打 ----
            if (_recoverLeft > 0f)
            {
                _recoverLeft -= dt;
                return;
            }

            // ---- 普通追击 ----
            Vector2 to = (Vector2)_player.position - _rb.position;
            if (to.sqrMagnitude > 0.01f)
            {
                Vector2 next = _rb.position + to.normalized * (chaseSpeed * SpeedMult * dt);
                next.x = Mathf.Clamp(next.x, -arenaHalfSize.x, arenaHalfSize.x);
                next.y = Mathf.Clamp(next.y, -arenaHalfSize.y, arenaHalfSize.y);
                _rb.MovePosition(next);
            }

            _actionTimer -= dt;
            if (_actionTimer <= 0f) BeginWindup();

            _summonTimer -= dt;
            if (_summonTimer <= 0f) DoSummon();
        }

        // ==================== 阶段 ====================

        void UpdatePhase()
        {
            float r = HpRatio;
            Phase want = r <= phase3At ? Phase.Three : (r <= phase2At ? Phase.Two : Phase.One);
            if (want == _phase) return;

            _phase = want;
            Debug.Log($"[Boss] {DisplayName} 进入阶段 {(int)_phase + 1}（HP {r:P0}）");
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.22f, 0.30f);
            if (HudOverlay.Instance != null) HudOverlay.Instance.FlashDamage(0.18f);
        }

        float SpeedMult => _phase == Phase.Three ? 1.3f : 1f;

        float IntervalMult => _phase == Phase.One ? 1f : (_phase == Phase.Two ? 0.8f : 0.65f);

        // ==================== 冲锋 ====================

        void BeginWindup()
        {
            // 技能三选一：贴脸 → 横扫（若启用）；离得远 + 弹幕冷却好 → 弹幕；否则冲锋。
            // 冲锋是**直线**位移：玩家站在 7m 外时冲过去只会撞空，然后送 0.9s 硬直 ——
            // Boss 变成"自己送人头"。远近距离各有一个能打到人的技能，这套循环才闭合。
            float dist = Vector2.Distance(_rb.position, _player.position);
            _windupSweep = sweepEnabled && dist <= sweepRange;
            _windupVolley = !_windupSweep && orbPrefab != null && _orbTimer <= 0f && dist > volleyMinDist;

            // 前摇长度：横扫/弹幕略短（它们不位移，不需要冲锋那么长的预判窗口）
            _windupLeft = (_windupSweep || _windupVolley) ? windupTime * 0.85f : windupTime;

            // 方向在**蓄力开始**锁定 → 玩家有整个前摇可以躲开。
            // 如果改成出手瞬间才锁定，就变成"必中"，那不是在教走位，是在扣血。
            Vector2 d = (Vector2)_player.position - _rb.position;
            _chargeDir = d.sqrMagnitude > 0.0001f ? d.normalized : Vector2.right;
            _sweepDir = _chargeDir;   // 横扫的扇形中轴也在这里锁定：往侧后方跑是通用解

            // ⚠️ 三种技能必须是**不同颜色**：红 = 冲过来了（往侧面走）、紫 = 弹幕（别站直线上）、
            // 橙 = 横扫（出 3.8m 圈或绕到身后）。同色的话玩家只能靠"它动没动"判断，前摇就白给了。
            if (_sr != null)
            {
                _sr.color = _windupSweep
                    ? Color.Lerp(_baseColor, new Color(1f, 0.55f, 0.15f), 0.65f)
                    : _windupVolley
                        ? Color.Lerp(_baseColor, new Color(0.72f, 0.40f, 1f), 0.60f)
                        : Color.Lerp(_baseColor, new Color(1f, 0.30f, 0.30f), 0.55f);
            }
        }

        void BeginCharge()
        {
            _charging = true;
            _chargeLeft = chargeDuration;
            if (_sr != null) _sr.color = new Color(1f, 0.42f, 0.42f, 1f);
        }

        void EndCharge()
        {
            _charging = false;
            // 撞墙的硬直 ×1.8：给玩家一段可以自由输出的窗口
            _recoverLeft = _wallHit ? recoverTime * 1.8f : recoverTime;
            _wallHit = false;
            _actionTimer = actionInterval * IntervalMult;
            if (_sr != null) _sr.color = _baseColor;

            // 三阶段：冲锋落点追加一圈冲击波（走过去就没事，站着不动会被打）
            if (_phase == Phase.Three) Shockwave();
        }

        // ==================== 诅咒弹 ====================

        /// <summary>
        /// 扇形诅咒弹：朝玩家方向撒 3 发（P3 变 5 发）。
        /// 弹速 7 只比玩家 4.8 快 1.46 倍，横向侧移一步就能甩掉 —— 它考的是"别站桩"，不是反应速度。
        /// </summary>
        void CastVolley()
        {
            _windupLeft = 0f;
            _windupVolley = false;
            _orbTimer = orbCooldown;
            _actionTimer = actionInterval * IntervalMult;
            if (_sr != null) _sr.color = _baseColor;

            if (orbPrefab == null || _player == null) return;

            int n = orbCount + (_phase == Phase.Three ? 2 : 0);
            Vector2 baseDir = (Vector2)_player.position - _rb.position;
            baseDir = baseDir.sqrMagnitude > 0.0001f ? baseDir.normalized : Vector2.right;

            float step = n > 1 ? orbSpreadDeg / (n - 1) : 0f;
            float start = -orbSpreadDeg * 0.5f;

            for (int i = 0; i < n; i++)
            {
                float rad = (start + step * i) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(
                    baseDir.x * Mathf.Cos(rad) - baseDir.y * Mathf.Sin(rad),
                    baseDir.x * Mathf.Sin(rad) + baseDir.y * Mathf.Cos(rad));

                // Boss 体积是 2 倍（1m 半径），出生点推到 1.0m 才不会从肚子里冒出来
                var go = Instantiate(orbPrefab, (Vector2)transform.position + dir * 1.0f, Quaternion.identity);
                var ep = go.GetComponent<EnemyProjectile>();
                if (ep != null) ep.Init(dir, orbSpeed, Mathf.RoundToInt(orbDamage), 15f, _player);
                else { Destroy(go); Debug.LogWarning("[Boss] orbPrefab 上没有 EnemyProjectile 组件"); }
            }

            PlayRing(SpriteFxLibrary(), new Color(0.72f, 0.45f, 1f, 0.9f), 2.6f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.09f, 0.14f);
        }

        // ==================== 横扫 ====================

        /// <summary>
        /// 近身扇形 120°：方向在前摇开始锁定（_sweepDir），玩家往侧后方跑出 3.8 m 或绕到身后就躲掉。
        /// 特效用整环近似扇形（M1 没有弧形贴图）—— 判定以代码为准，环只是"这一下很大"的信号。
        /// </summary>
        void DoSweep()
        {
            _windupLeft = 0f;
            _windupSweep = false;
            _actionTimer = actionInterval * IntervalMult;
            if (_sr != null) _sr.color = _baseColor;

            // 表现先行（打没打到都要有挥出去的气势，否则空挥像卡了）
            PlayRing(SpriteFxLibrary(), new Color(1f, 0.62f, 0.25f, 0.9f), sweepRange * 2f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.10f, 0.16f);

            if (_playerCtrl == null) return;

            Vector2 to = (Vector2)_player.position - _rb.position;
            float dist = to.magnitude;
            if (dist > sweepRange) return;   // 前摇里跑出圈了

            if (dist > 0.0001f)
            {
                float halfCos = Mathf.Cos(sweepAngleDeg * 0.5f * Mathf.Deg2Rad);
                if (Vector2.Dot(to / dist, _sweepDir) < halfCos) return;   // 绕到扇形盲区了
            }

            _playerCtrl.TakeContactDamage(sweepDamage, self);
        }

        void TryChargeHit()
        {
            if (_playerCtrl == null) return;
            if (((Vector2)_player.position - _rb.position).sqrMagnitude > 1.2f * 1.2f) return;

            // 走玩家现有的接触伤害：自带 0.6s 无敌帧，所以一次冲锋最多打 1 下，
            // 荆棘甲也能正常反弹 —— 不需要为 Boss 单独写一条伤害路径。
            _playerCtrl.TakeContactDamage(chargeDamage, self);
        }

        void Shockwave()
        {
            if (_playerCtrl == null) return;

            float d = ((Vector2)_player.position - (Vector2)transform.position).magnitude;
            if (d <= shockwaveRadius) _playerCtrl.TakeContactDamage(shockwaveDamage, self);

            PlayRing(SpriteFxLibrary(), new Color(0.72f, 0.58f, 1f, 0.9f), shockwaveRadius * 2f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.16f, 0.18f);
        }

        static Sprite[] SpriteFxLibrary()
        {
            var lib = FxLibrary.I;   // 【11-28 修】原来是 FxLibrary.Instance，而这个类只有 I → CS0117 编译不过
            return lib != null ? lib.deathSmoke : null;
        }

        void PlayRing(Sprite[] frames, Color tint, float size)
        {
            if (frames == null || frames.Length == 0) return;
            SpriteFx.Play(frames, transform.position, size, 0.34f, tint, 13, scaleTo: 1.35f);
        }

        // ==================== 召唤 ====================

        void DoSummon()
        {
            _summonTimer = summonInterval * IntervalMult;
            if (minionPrefab == null || minionData == null || _player == null) return;

            int n = summonCount + (_phase == Phase.One ? 0 : 2);
            for (int i = 0; i < n; i++)
            {
                float ang = i * Mathf.PI * 2f / n + Random.Range(-0.35f, 0.35f);
                Vector2 off = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 3.4f;

                var m = Instantiate(minionPrefab, (Vector2)transform.position + off, Quaternion.identity);
                m.Setup(minionData, _waveBaseHp, _player, _speedScale);
            }

            PlayRing(SpriteFxLibrary(), new Color(0.55f, 0.95f, 0.65f, 0.85f), 3.1f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.10f, 0.22f);
            Debug.Log($"[Boss] 召唤 {n} 只 {minionData.displayName}");
        }
    }
}
