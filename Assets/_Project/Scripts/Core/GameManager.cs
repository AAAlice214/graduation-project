// File: Assets/_Project/Scripts/Core/GameManager.cs
// 全局流程：开场 → 战斗 → 三选一 → ... → 通关/失败。
// 原型期只串 WaveManager + PlayerController；不做事件总线、不做状态机框架（设计总纲 §11.3）。
using UnityEngine;
using BrotatoLike.Player;

namespace BrotatoLike.Core
{
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        public PlayerController player;
        public WaveManager waveManager;

        [Header("经验曲线（设计总纲 §8）：升级所需 = xpBase × (1 + 0.35 × (lv-1))")]
        public int xpBase = 5;
        [Range(0f, 1f)] public float xpGrowth = 0.35f;

        [Tooltip("三选一面板。留空则开局时从 WaveManager 兜底取")]
        public BrotatoLike.UI.ItemChoiceUI itemChoice;

        public int Level { get; private set; } = 1;
        /// <summary>当前等级内的经验进度（HUD 经验条用）。</summary>
        public int XpIntoLevel { get; private set; }
        public int XpTotal { get; private set; }
        /// <summary>升到下一级还需要多少经验。</summary>
        public int XpToNext => Mathf.Max(1, Mathf.RoundToInt(xpBase * (1f + xpGrowth * (Level - 1))));
        /// <summary>正在弹三选一（此时 timeScale = 0，GameFlow 不该接管 Esc）。</summary>
        public bool IsChoosing { get; private set; }

        int _pendingPicks;      // 一次多级连升时排队，一张一张选完
        bool _picking;

        /// <summary>
        /// 当前波次（1-based）。由 WaveManager 每波开始时写入。
        /// 存在的唯一原因：WaveManager 没有静态单例，而召唤物需要"随波次成长"。
        /// 放在这里而不是给 WaveManager 加 Instance —— 后者要多一份静态状态 + OnDestroy 守卫，
        /// 而 GameManager 本来就是全局单例，零成本。
        /// </summary>
        public int CurrentWave { get; private set; }

        public void SetCurrentWave(int wave) => CurrentWave = Mathf.Max(1, wave);

        public int Gold { get; private set; }
        public int Souls { get; private set; } // 死灵法师用
        [Tooltip("灵魂上限（设计总纲 §4.3 = 9）。到顶后击杀不再积累，逼玩家尽快用掉")]
        public int soulCap = 9;

        /// <summary>本局是否已结束（玩家阵亡）。HUD 用它显示阵亡幕。</summary>
        public bool IsRunOver { get; private set; }

        // 结算数据（GameFlow 的结算屏读它）。原型期直接计数，不做事件总线（§11.3）
        public int TotalKills { get; private set; }
        public int TotalDamage { get; private set; }
        /// <summary>本局已跑时间（秒，不受暂停影响）。</summary>
        public float RunSeconds { get; private set; }
        public void AddKill() => TotalKills++;
        public void AddDamage(int amount) { if (amount > 0) TotalDamage += amount; }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void Start()
        {
            if (player == null) player = FindFirstObjectByType<PlayerController>();
            if (waveManager == null) waveManager = FindFirstObjectByType<WaveManager>();

            // 【11-28】有 GameFlow 时，开局时机由它决定（主菜单 → 选角色 → 开打）。
            // 没有时（旧场景 / 想单独测某个系统）退回"一进场景就打"，保持兼容。
            if (FindFirstObjectByType<GameFlow>() == null) StartRun();
        }

        void Update()
        {
            if (!IsRunOver) RunSeconds += Time.deltaTime;
        }

        public void StartRun()
        {
            Gold = 0;
            Souls = 0;
            Level = 1;
            CurrentWave = 1;
            XpIntoLevel = 0;
            XpTotal = 0;
            _pendingPicks = 0;
            IsChoosing = false;
            TotalKills = 0;
            TotalDamage = 0;
            RunSeconds = 0f;
            IsRunOver = false;
            if (waveManager != null) waveManager.StartFirstWave();
        }

        /// <summary>
        /// 加经验。跨级时一次结算多级（一次击杀最多 +3），并排队弹出三选一。
        /// 为什么在这里而不是做成独立 LevelSystem：M1 只有"金币/灵魂/经验"三个计数，
        /// 拆一个类出来只会多一层跳转（§11.3 拒绝过度设计）。
        /// </summary>
        public void AddXp(int amount)
        {
            if (IsRunOver || amount <= 0) return;

            XpTotal += amount;
            XpIntoLevel += amount;

            int gained = 0;
            while (XpIntoLevel >= XpToNext)
            {
                XpIntoLevel -= XpToNext;   // 注意：XpToNext 依赖 Level，先扣再升
                Level++;
                gained++;
            }
            if (gained > 0) _pendingPicks += gained;
            TryStartPicks();
        }

        void TryStartPicks()
        {
            if (_picking || _pendingPicks <= 0) return;

            // 商店开着时不弹卡：两个模态面板叠在一起，玩家会先被三选一挡住看不见货架。
            // 商店关闭时会回调 OnShopClosed() 再来一次。
            if (BrotatoLike.UI.ShopUI.AnyOpen) return;

            if (itemChoice == null && waveManager != null) itemChoice = waveManager.itemChoice;
            if (itemChoice == null)
            {
                _pendingPicks = 0;
                Debug.LogWarning("[GameManager] 没有 ItemChoiceUI，升级奖励被丢弃（场景需重跑菜单 2）");
                return;
            }
            StartCoroutine(PickLoop());
        }

        System.Collections.IEnumerator PickLoop()
        {
            _picking = true;
            IsChoosing = true;
            Time.timeScale = 0f;      // Brotato 同款：升级立刻暂停，选完再打

            while (_pendingPicks > 0 && !IsRunOver)
            {
                _pendingPicks--;
                itemChoice.caption = $"等 级 {Level} · 三 选 一";
                yield return itemChoice.Offer(Level);
            }

            IsChoosing = false;
            _picking = false;
            // 只有"没有别的暂停来源"时才恢复：GameFlow 的暂停菜单 / 商店都优先
            if ((GameFlow.I == null || GameFlow.I.State == GameState.Playing)
                && !BrotatoLike.UI.ShopUI.AnyOpen)
                Time.timeScale = 1f;
        }

        /// <summary>商店关闭后补一次升级检查（商店期间攒下的经验不会被丢掉）。</summary>
        public void OnShopClosed() => TryStartPicks();

        public void AddGold(int amount) => Gold += amount;

        /// <summary>
        /// 花钱。返回 false 表示不够，调用方负责提示 —— 不要在这里自动"扣到 0"，
        /// 那会让"买不起"变成"买到了但数值不对"，是最难查的一类 bug。
        /// </summary>
        public bool TrySpendGold(int amount)
        {
            if (amount <= 0) return true;
            if (Gold < amount) return false;
            Gold -= amount;
            return true;
        }
        public void AddSouls(int amount)
        {
            if (amount <= 0) return;
            // 上限兜底：soulCap 是新增字段，老场景反序列化后可能是 0，用 Max 保证至少 1
            int cap = Mathf.Max(1, soulCap);
            Souls = Mathf.Min(cap, Souls + amount);
        }

        /// <summary>
        /// 花灵魂召唤。和 TrySpendGold 同一条纪律：不够就返回 false，不自动扣到 0。
        /// 灵魂由击杀掉落（EnemyData.soulDrop），只有死灵法师的 SummonSystem 会消费它。
        /// </summary>
        public bool TrySpendSouls(int amount)
        {
            if (amount <= 0) return true;
            if (Souls < amount) return false;
            Souls -= amount;
            return true;
        }

        public void OnPlayerDied()
        {
            if (IsRunOver) return;
            IsRunOver = true;

            // 停刷 + 清场：否则怪会继续围着尸体打，死亡特效完全看不清
            if (waveManager != null) waveManager.StopWaves();
            Debug.Log($"[GameManager] 玩家死亡，Run 结束（金币 {Gold}）");
            // TODO(M2): 失败结算界面 + 重开（M1 只能退出 Play 模式）
        }
    }
}
