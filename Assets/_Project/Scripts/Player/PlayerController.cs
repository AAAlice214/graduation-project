// File: Assets/_Project/Scripts/Player/PlayerController.cs
// 玩家：移动（旧 Input，M2 再迁 Input System）、属性容器、持有武器/道具、鼠标静止计时。
// 对齐设计总纲 §11。原型期用 Rigidbody2D + MovePosition，不做加速度/惯性。
using System.Collections.Generic;
using UnityEngine;
using BrotatoLike.Combat;
using BrotatoLike.Core;
using BrotatoLike.Data;

namespace BrotatoLike.Player
{
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(HealthComponent))]
    public class PlayerController : MonoBehaviour
    {
        public CharacterData character;
        public WeaponBase weapon; // 起始武器，挂载在子物体上

        public StatBlock Stats { get; private set; }
        public HealthComponent Health { get; private set; }
        public bool IsDead { get; private set; }

        // 已持有的道具（按拾取顺序，允许同一件重复出现 = 叠层）。
        // 用 List 而不是 Dictionary：道具数最多 20 出头，遍历更贵的是"查层数"，
        // 但 20 个元素的线性扫描比维护两套结构省事，也方便 HUD 按顺序画图标。
        readonly List<ItemData> _items = new();
        public IReadOnlyList<ItemData> Items => _items;
        public int ItemCount => _items.Count;

        /// <summary>某件道具当前叠了几层（三选一去重、满层判定用）。</summary>
        public int GetStack(ItemData item)
        {
            if (item == null) return 0;
            int n = 0;
            for (int i = 0; i < _items.Count; i++)
                if (_items[i] == item) n++;
            return n;
        }

        /// <summary>
        /// 拾取道具：把它的 Modifier 追加进 StatBlock（全量重算，不做 atk += 5），
        /// 再同步一次生命上限。返回 false = 已满层，没生效。
        /// </summary>
        public bool AddItem(ItemData item)
        {
            if (item == null) return false;

            int have = GetStack(item);
            if (have >= Mathf.Max(1, item.maxStack)) return false;

            // 第一层必应用；之后按 modifiersPerStack 决定叠层是否再加一次
            if (have == 0 || item.modifiersPerStack)
                Stats.AddModifiers(item.modifiers);

            _items.Add(item);
            SyncMaxHp();

            // 打一行"全属性快照"：拿到道具后不用猜，Console 里能直接看到哪个数变了。
            // 对比上一行就知道这件道具到底生没生效（例如 击退 ×1.40 → 下一次挥砍推 3.5m）。
            Debug.Log($"[Item] 拾取 {item.itemName}（{have + 1}/{item.maxStack}） → {StatLine()}");
            return true;
        }

        /// <summary>给日志/调试用的一行属性快照。</summary>
        public string StatLine()
        {
            if (Stats == null) return "(no stats)";

            string line = $"生命 {Health.MaxHp} | 移速 {Stats.GetFinal(StatType.MoveSpeed):0.00}" +
                          $" | 伤害 ×{Stats.GetFinal(StatType.Damage):0.00}" +
                          $" | 攻速 ×{Stats.GetFinal(StatType.AttackSpeed):0.00}" +
                          $" | 射程 ×{Stats.GetFinal(StatType.Range):0.00}" +
                          $" | 暴击 {Stats.GetFinal(StatType.CritChance) * 100f:0}%" +
                          $" | 击退 ×{Stats.GetFinal(StatType.Knockback):0.00}";

            // 【11-28】补到 24 件后新增的 11 个属性。
            // 只打印"非默认值"的：否则每条拾取日志都会拖一长串 0，反而看不出哪个变了。
            string extra = "";
            float pickup = Stats.GetFinal(StatType.PickupRadius);
            if (pickup > 1.001f) extra += $" 拾取×{pickup:0.00}";
            int gold = Stats.GetFinalInt(StatType.GoldPerWave);
            if (gold > 0) extra += $" 金/波+{gold}";
            int wHeal = Stats.GetFinalInt(StatType.WaveEndHeal);
            if (wHeal > 0) extra += $" 波末+{wHeal}HP";
            int thorns = Stats.GetFinalInt(StatType.Thorns);
            if (thorns > 0) extra += $" 反伤{thorns}";
            float vsFull = Stats.GetFinal(StatType.DamageVsFull);
            if (vsFull > 1.001f) extra += $" 满血×{vsFull:0.00}";
            float vsLow = Stats.GetFinal(StatType.DamageVsLow);
            if (vsLow > 1.001f) extra += $" 残血×{vsLow:0.00}";
            float combo = Stats.GetFinal(StatType.ComboDamage);
            if (combo > 0.0001f) extra += $" 连击+{combo * 100f:0}%/层";
            float cone = Stats.GetFinal(StatType.ConeAngle);
            if (cone > 0.01f) extra += $" 扇形+{cone:0}°";
            int pierce = Stats.GetFinalInt(StatType.HitCount);
            if (pierce > 0) extra += $" 穿透+{pierce}";
            float expl = Stats.GetFinal(StatType.ExplosionRadius);
            if (expl > 1.001f) extra += $" 爆炸×{expl:0.00}";

            return extra.Length > 0 ? line + " |" + extra : line;
        }

        /// <summary>道具改了 MaxHp 之后把上限同步给 HealthComponent（多的血立刻补上）。</summary>
        void SyncMaxHp()
        {
            if (Health == null) return;
            int want = Stats.GetFinalInt(StatType.MaxHp);
            if (want != Health.MaxHp) Health.SetMaxHp(want);
        }

        Rigidbody2D _rb;
        SpriteRenderer _sr;
        Color _baseColor = Color.white;
        float _hurtFlash;

        [Header("场地限制（世界米，半宽/半高）")]
        public bool clampToArena = true;
        // 【11-27 第七次】活动区从 40×28.8 收到 24×14 —— 这是 Brotato 的结构：
        // 相机视野 20×11.2，也就是说"能活动的范围 ≈ 一屏多一点"，你跑不出包围圈，只能绕。
        // 之前 40×28.8 = 两屏宽，玩家一路往前跑永远只有一条尾巴追着，
        // 所谓"四面围住"根本不可能发生 —— 因为怪全在你身后。
        // 地面还是 60×40（不用改），相机夹取 30×20 保证镜头跟得上。
        public Vector2 arenaHalfSize = new Vector2(12f, 7f);

        [Header("拾取（设计总纲 §4.1 角色表 1.5~1.8）")]
        [Tooltip("经验宝石的吸附半径，米。磁石道具（+25%）以后乘在这里")]
        public float pickupRadius = 1.8f;

        [Header("受击无敌帧")]
        [Tooltip("受伤后的无敌时间（秒）。⚠️ 这是让玩家能站住打的关键：没有它，被 3 只怪贴身就是 3 倍伤害，玩家只能一直跑")]
        public float invulnAfterHit = 0.6f;
        float _invulnTimer;
        /// <summary>受击无敌中（HUD/调试可读）。</summary>
        public bool IsInvulnerable => _invulnTimer > 0f;

        // 鼠标静止计时（方案 C 索敌用）
        Vector3 _lastMouse;
        Vector3 _prevMouse;
        float _mouseIdleTime;

        void Awake()
        {
            _rb = GetComponent<Rigidbody2D>();
            Health = GetComponent<HealthComponent>();
            _sr = GetComponentInChildren<SpriteRenderer>();
            if (_sr != null) _baseColor = _sr.color;
            Stats = new StatBlock();
            if (character != null) InitFromCharacter();
        }

        void InitFromCharacter()
        {
            Stats.SetBase(StatType.MaxHp, character.maxHp);
            Stats.SetBase(StatType.MoveSpeed, character.moveSpeed);
            Stats.SetBase(StatType.Damage, character.damageMult);
            Stats.SetBase(StatType.AttackSpeed, character.attackSpeedMult);
            Stats.SetBase(StatType.Range, character.rangeMult);
            Stats.SetBase(StatType.CritChance, character.critChance);
            Stats.SetBase(StatType.CritMultiplier, character.critMultiplier);
            Stats.SetBase(StatType.Armor, character.armor);
            Stats.SetBase(StatType.Dodge, character.dodge);
            Stats.SetBase(StatType.Knockback, character.knockbackMult);
            Stats.SetBase(StatType.Luck, character.luck);

            // 【11-28】倍率类属性必须有 Base = 1，否则 StatBlock 会算出 (0+0)×1.25 = 0，
            // 表现为"磁石/引信延长这些道具拿了完全没效果"。
            // 加性属性（ConeAngle / HitCount / 金币 / 回血 / 反伤 / 连击）不受影响，不设即 0。
            Stats.SetBase(StatType.PickupRadius, 1f);
            Stats.SetBase(StatType.ExplosionRadius, 1f);
            Stats.SetBase(StatType.ProjectileSpeed, 1f);
            Stats.SetBase(StatType.DamageVsFull, 1f);
            Stats.SetBase(StatType.DamageVsLow, 1f);

            Stats.AddModifiers(character.passiveModifiers);
            Health.Init(Stats.GetFinalInt(StatType.MaxHp), Stats);
            Health.OnDied += OnDie;

            if (weapon != null)
            {
                weapon.data = character.startingWeapon;
                weapon.ownerStats = Stats;
            }
        }

        void Update()
        {
            TickHurtFlash();
            if (_invulnTimer > 0f) _invulnTimer -= Time.deltaTime;

            if (IsDead) return;

            // 鼠标静止计时
            _lastMouse = Input.mousePosition;
            if ((_lastMouse - _prevMouse).sqrMagnitude > 4f) _mouseIdleTime = 0f;
            else _mouseIdleTime += Time.deltaTime;
            _prevMouse = _lastMouse;

            if (weapon != null)
            {
                weapon.LastMouseScreen = _lastMouse;
                weapon.MouseIdleTime = _mouseIdleTime;
            }
        }

        void FixedUpdate()
        {
            if (IsDead) return;

            float moveSpeed = Stats != null ? Stats.GetFinal(StatType.MoveSpeed) : 3.5f;
            Vector2 input = new Vector2(
                Input.GetAxisRaw("Horizontal"),
                Input.GetAxisRaw("Vertical"));
            if (input.sqrMagnitude > 1f) input.Normalize();
            Vector2 next = _rb.position + input * (moveSpeed * Time.fixedDeltaTime);

            if (clampToArena)
            {
                next.x = Mathf.Clamp(next.x, -arenaHalfSize.x, arenaHalfSize.x);
                next.y = Mathf.Clamp(next.y, -arenaHalfSize.y, arenaHalfSize.y);
            }

            _rb.MovePosition(next);
        }

        /// <summary>实际拾取半径 = 基础值 × 磁石等道具的倍率。XpGem 用它，别直接读 pickupRadius。</summary>
        public float EffectivePickupRadius => pickupRadius * Stats.GetFinal(StatType.PickupRadius);

        /// <summary>
        /// 接触伤害。source 是咬人的那只怪 —— 荆棘甲要反弹给它。
        /// 传 null 也安全（只是不反弹）。
        /// </summary>
        public void TakeContactDamage(float raw, BrotatoLike.Enemy.Enemy source = null)
        {
            if (IsDead) return;

            // 无敌帧：挡住"同一瞬间被 5 只怪各咬一口"。
            // 敌人各自有 0.6s 冷却，但那是**每只**的冷却 —— 围上来 5 只就是 5 倍伤害，
            // 玩家只能一直跑，永远站不住。加 0.5s 全局无敌后，伤害变成稳定的"每 0.5s 一下"，
            // 玩家才敢在怪堆里挥砍，这是割草手感成立的前提。
            if (_invulnTimer > 0f) return;

            // 接触伤害也走 HealthComponent，crit=false
            Health.TakeDamage(Mathf.RoundToInt(raw), false);
            _invulnTimer = Mathf.Max(0.05f, invulnAfterHit);

            // TakeDamage 是同步的：这一下打死人时 OnDie 已经跑过了，别再叠一层受击反馈
            if (!Health.IsAlive) return;

            // 【12-17】受击音：此前四个角色都没有受击音（受伤只有闪红/震屏，完全没有声音）。
            // 放在无敌帧和存活检查之后：被无敌帧挡掉的伤害不该响；致死那一下走 OnDie 的死亡音。
            // priority 16 是第一档（0 最高）：不能被割草时的命中/死亡声盖掉。
            if (character != null && character.hurtSfx != null)
                Sfx.Play(character.hurtSfx, transform.position, 0.85f, 1f, 0.05f, 0.06f, 16, 1);

            // 受击反馈四件套：角色闪红 + 火花 + 屏幕震动 + 红屏闪。
            // 玩家只有"被打"这一种受伤来源，所以反馈必须给足，不然会以为自己没掉血。
            if (_sr != null) { _sr.color = new Color(1f, 0.5f, 0.5f, 1f); _hurtFlash = 0.12f; }
            SpawnHurtFx();
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.14f, 0.16f);
            if (HudOverlay.Instance != null) HudOverlay.Instance.FlashDamage(0.30f);

            // 荆棘甲：把伤害反弹给咬人的那只。
            // 放在无敌帧之后：被 5 只围住时每 0.6s 只反弹 1 次（不是 5 次），
            // 否则"围上来"反而变成对玩家最有利的局面，和设计意图（围住 = 危险）相反。
            int thorns = Stats.GetFinalInt(StatType.Thorns);
            if (thorns > 0 && source != null && source.IsAlive)
                source.TakeDamage(thorns, transform.position, 0f, false);
        }

        void TickHurtFlash()
        {
            if (_hurtFlash <= 0f) return;
            _hurtFlash -= Time.deltaTime;
            if (_sr != null && _hurtFlash <= 0f) _sr.color = _baseColor;
        }

        void SpawnHurtFx()
        {
            var lib = FxLibrary.I;
            if (lib == null || lib.hitSpark == null) return;

            // 从随机方向偏一点生成，避免每次都糊在正中间
            Vector2 off = Random.insideUnitCircle * 0.18f;
            SpriteFx.Play(lib.hitSpark, transform.position + (Vector3)off, 1.0f, 0.18f,
                new Color(1f, 0.85f, 0.85f), order: 33, scaleTo: 1.35f,
                rotationDeg: Random.Range(-30f, 30f));
        }

        void OnDie()
        {
            if (IsDead) return;
            IsDead = true;

            // 【12-17】角色死亡音（CharacterData.deathSfx）。1 层并发，最高优先级档。
            if (character != null && character.deathSfx != null)
                Sfx.Play(character.deathSfx, transform.position, 0.9f, 1f, 0.04f, 0.1f, 8, 1);

            // 死亡表现：角色立刻消失（留个放大的残影），爆散 + 烟雾放大播放，屏幕重震 + 红屏
            if (_sr != null)
            {
                var lib = FxLibrary.I;
                if (lib != null && lib.playerDeathBurst != null)
                    SpriteFx.Play(lib.playerDeathBurst, transform.position, 2.4f, 0.45f, Color.white,
                        order: 34, scaleTo: 1.5f, rotationDeg: Random.Range(0f, 360f));
                if (lib != null && lib.deathSmoke != null)
                    SpriteFx.Play(lib.deathSmoke, transform.position, 2.0f, 0.55f,
                        new Color(1f, 0.9f, 0.9f, 0.9f), order: 33, scaleTo: 2.0f);

                SpriteFx.Play(new[] { _sr.sprite }, transform.position, _sr.bounds.size.x, 0.25f, _baseColor,
                    order: 20, scaleTo: 1.8f);

                // 连武器一起藏掉，否则人没了剑还悬在半空
                foreach (var r in GetComponentsInChildren<SpriteRenderer>(true))
                    r.enabled = false;
            }

            if (weapon != null) weapon.enabled = false;
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.35f, 0.45f);
            if (HudOverlay.Instance != null) HudOverlay.Instance.FlashDamage(0.6f);

            Debug.Log($"[Player] {character.displayName} 阵亡");
            if (GameManager.Instance != null) GameManager.Instance.OnPlayerDied();
        }
    }
}
