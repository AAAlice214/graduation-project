// File: Assets/_Project/Scripts/Core/WaveManager.cs
// 波次管理：读 WaveData 列表，在 duration 秒内把 spawns 摊到时间轴上刷怪。
// 设计总纲 §3：波次时长 20/25/30/40/50s 分段；20 波。波结束 → 三选一（TODO）→ 下一波。
//
// 【11-26 修复】原来"先 for 循环把所有怪刷完，再开始倒计时"，
// 导致实际波长时间 = 刷怪时间 + duration（W20 会拖到 80s），节奏和设计表完全不一致。
// 现在改成单时间轴调度：每帧检查"到点没有"，刷怪和倒计时同时进行。
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using BrotatoLike.Combat;
using BrotatoLike.Data;
using BrotatoLike.UI;
// 注意：不写 using BrotatoLike.Enemy; —— 类名 Enemy 与命名空间 BrotatoLike.Enemy 同名，
// using 后裸写 Enemy 会和命名空间歧义。改用完全限定名 BrotatoLike.Enemy.Enemy。

namespace BrotatoLike.Core
{
    public class WaveManager : MonoBehaviour
    {
        [Tooltip("1~20 波，按 index 排序")] public List<WaveData> waves = new();
        public Transform player;
        public BrotatoLike.Enemy.Enemy enemyPrefab; // TODO(M3)：换对象池

        // 【12-06 移除】原来这里有 waveEndHealPercent（每波白送 25% 最大生命）。
        // 它是 M1 早期的保底：当时没有商店、没有血瓶道具，130 HP 撑 20 波必死。
        // 现在商店有付费补给、血瓶道具能每波回血，"白送"就变成了难度地板 ——
        // 玩家只要活过一波就自动回满一截，掉血不再有后果。
        // 保留的通路：StatType.WaveEndHeal（血瓶道具，玩家花抽卡位换来的）。

        [Header("经济（设计总纲 §8）")]
        [Tooltip("每波结束固定收入。保底用的，防止\"打得差 → 更没钱 → 打得更差\"的死亡螺旋")]
        public int waveClearGold = 5;

        [Header("升级三选一")]
        [Tooltip("留空则用 ItemChoiceUI.Instance；两者都没有就跳过三选一")]
        public ItemChoiceUI itemChoice;

        [Header("波末商店（设计总纲 §8）")]
        [Tooltip("留空则用 ShopUI.Instance；两者都没有就跳过商店")]
        public ShopUI shop;

        [Header("Boss（第 20 波）")]
        [Tooltip("Boss 专用预制体（带 BossController）。为空则 Boss 也用通用敌人 prefab（不会放技能）")]
        public BrotatoLike.Enemy.Enemy bossPrefab;

        public int CurrentWaveIndex { get; private set; } = -1;
        public float WaveTimer { get; private set; }
        public bool IsWaveActive { get; private set; }
        public int WaveCount => waves.Count;
        /// <summary>上一波结束时被清场掉的残敌数量（HUD 用它解释"怪为什么突然没了"）。</summary>
        public int LastWaveLeftoverCount { get; private set; }
        /// <summary>本波已生成 / 已击杀，清场率 = 击杀 / 生成。</summary>
        public int SpawnedThisWave { get; private set; }
        public int KilledThisWave { get; private set; }
        public float ClearRate => SpawnedThisWave > 0 ? Mathf.Clamp01((float)KilledThisWave / SpawnedThisWave) : 0f;
        public float LastWaveClearRate { get; private set; }
        public bool LastWaveCleared { get; private set; }
        /// <summary>上一波波末实际回复的血量（HUD 显示用）。</summary>
        public int LastWaveHealAmount { get; private set; }
        /// <summary>上一波波末发的固定金币（HUD 显示用）。</summary>
        public int LastWaveGold { get; private set; }

        // 玩家引用懒解析：场景里 wm.player 是 Transform，血量和回血在 PlayerController 上
        BrotatoLike.Player.PlayerController _pc;
        BrotatoLike.Player.PlayerController PC
        {
            get
            {
                if (_pc == null && player != null) _pc = player.GetComponent<BrotatoLike.Player.PlayerController>();
                return _pc;
            }
        }


        public event System.Action<int> OnWaveStarted;   // waveIndex(1-based)
        public event System.Action<int> OnWaveEnded;

        // 一条待生成记录：什么时刻、刷谁、从哪刷
        struct SpawnTick
        {
            public float time;
            public EnemyData enemy;
            public SpawnPattern pattern;
        }

        readonly List<SpawnTick> _plan = new();
        bool _stopped;              // 玩家死亡后置 true：不再刷怪、不再进下一波

        // 波次基准 HP = hpBase × hpGrowth^(w-1)
        //
        // 【11-27 标定】原值 7 × 1.18^(w-1) 是按"有武器升级 + 多武器槽"的完整版设计的。
        // M1 只有 1 把武器、没有等级系统，20 波里 DPS 增长**只能来自道具**：
        //   W1 史莱姆 6 HP（一剑死）→ W10 25 HP（4 剑）→ W20 130 HP（18 剑，60 秒也砍不完）
        // 而 20 次三选一最多把 DPS 堆到约 4 倍，永远追不上 23 倍的血量。
        //
        // 两次下调（1.18 → 1.12 → 1.08）的原因不同，别混：
        //   1.12：先让"W10 之后砍不动"消失（数学上匹配 DPS 天花板）
        //   1.08：敌人变多、变快之后，**杂兵必须脆**——一波 150 只还两刀一个，就不叫割草了。
        //         割草感 = 数量多 × 单只脆 × 击杀反馈足；三个缺一个都不成立。
        // 【11-27 第八次：1.08 → 1.05】实测 Console：W10 清场率 48%、击杀数卡在 28~33/波。
        // 原因是"刀数"：W20 基准血量 30 × 史莱姆 0.8 = 24 点 / 7.4 伤害 = **4 刀**，
        // 而 4 刀一只时每秒只能杀 0.86 只，清场率必然崩。1.05 把 W20 压到 15 点 = 2 刀，
        // 全程"杂兵 1~2 刀"，玩家变强（叠伤害）之后自然降到 1 刀 —— 变强的手感由此而来。
        // M2 做武器升级/第二武器槽后，把 hpGrowth 调回 1.15~1.18（Inspector 直接改，不用改代码）。
        [Header("敌人强度曲线（设计总纲 §5 / §6）")]
        [Tooltip("第 1 波基础血量")]
        public float hpBase = 7f;
        [Tooltip("每波血量成长率。M1 标定 1.06（1.05 清场率过 90% 太平，1.08 后期掉到 48% 太重）；有武器升级后回到 1.15~1.18")]
        public float hpGrowth = 1.06f;

        [Tooltip("全局敌人移速倍率。调手感专用：0.9 = 全部慢 10%，改这个不用重跑生成器")]
        [Range(0.5f, 1.5f)] public float enemySpeedScale = 1f;

        [Header("刷怪距离（决定\"多快被围\"，比移速更关键）")]
        [Tooltip("Edge 随机环的半径，米。相机半高 5.6 / 半宽 9.95，11.5 保证一定在屏外，不会当着玩家面凭空冒出来")]
        public float edgeSpawnRadius = 11.5f;
        [Tooltip("Ring 环形刷新半径，米（蝙蝠用）。比 Edge 近一点，形成\"内圈骚扰 + 外圈压上\"的层次")]
        public float ringSpawnRadius = 8.5f;
        [Tooltip("开局宽限，秒。这段时间一只不刷，让玩家先看清波次和自己的位置")]
        [Min(0f)] public float waveStartGrace = 0.8f;

        int WaveBaseHp(int wave) => Mathf.RoundToInt(hpBase * Mathf.Pow(hpGrowth, wave - 1));

        public void StartFirstWave()
        {
            _stopped = false;
            AllWavesCleared = false;
            if (waves.Count == 0)
            {
                Debug.LogError("[WaveManager] waves 为空：请在 Tools/BrotatoLike/2 重新生成场景（会生成 Wave_01..20 并挂上）");
                return;
            }
            StartCoroutine(RunWave(0));
        }

        /// <summary>
        /// 玩家死亡：停止刷怪 + 清场，让死亡特效和阵亡幕不被一堆怪盖住。
        /// 用 StopAllCoroutines 而不是加一堆标志位 —— 波次逻辑就一个协程链，停它就够。
        /// </summary>
        public void StopWaves()
        {
            if (_stopped) return;
            _stopped = true;
            StopAllCoroutines();
            IsWaveActive = false;
            DespawnRemaining();

            // 召唤物一起清：否则玩家阵亡后骷髅还在阵亡幕背后打空气（SummonController 自己
            // 也会检测 IsRunOver，这里是双保险 —— 清场逻辑只该有一个明确出口）
            var summons = BrotatoLike.Summon.SummonController.AllActive;
            for (int i = summons.Count - 1; i >= 0; i--)
                if (summons[i] != null) summons[i].Despawn();
        }

        /// <summary>把每条 entry 的 count 只怪均匀铺到本波前 60% 的时间里，避免开场一坨、后半段空场。</summary>
        void BuildPlan(WaveData w)
        {
            _plan.Clear();
            // 刷怪只占本波前 60% 的时间，剩下 40% 留给"清尾"。
            // 原来 75% 时，W1 最后一只在 15s 才刷出来、20s 就清场，只留 5s 收尾，
            // 想全清的玩家根本来不及走到场边；改成 60% 后 W1 有 6.3s 收尾。
            //
            // 11-27：再从中扣掉 waveStartGrace（默认 0.8s）。开局这一小段一只不刷，
            // 玩家有时间看清"这波有多少、自己站在哪"，而不是一按 Play 就被围。
            float window = Mathf.Max(0.5f, w.duration * 0.6f - waveStartGrace);

            for (int e = 0; e < w.spawns.Count; e++)
            {
                var entry = w.spawns[e];
                if (entry == null || entry.enemy == null || entry.count <= 0) continue;

                // 间隔 = 窗口 / (只数-1)，把整波怪均匀铺满刷怪窗口。
                //
                // 【11-27 修】原来用 max(spawnInterval, window/(count-1))，spawnInterval 0.4 作为下限。
                // 但 W10 起就装不下了：82 只 × 0.4 = 32.8s > 30s 的波次时长 → 超出的那部分会在
                // 波末的兜底 while 里**一次性刷出来再立刻被 DespawnRemaining 清掉**（既白掉帧，又让
                // "清场率"永远算不满）。改成以窗口为准，spawnInterval 只作为"数据里记录的参考节奏"。
                float step = entry.count > 1 ? Mathf.Max(0.05f, window / (entry.count - 1)) : 0f;
                // 第二条 entry 错开半个身位，让蝙蝠和史莱姆混着来，而不是"先全史莱姆"
                float startOffset = (e == 0) ? waveStartGrace : waveStartGrace + step * 0.5f;

                for (int i = 0; i < entry.count; i++)
                {
                    _plan.Add(new SpawnTick
                    {
                        time = startOffset + i * step,
                        enemy = entry.enemy,
                        pattern = entry.pattern
                    });
                }
            }

            _plan.Sort((a, b) => a.time.CompareTo(b.time));
        }

        IEnumerator RunWave(int index)
        {
            if (_stopped) yield break;
            if (index >= waves.Count) { OnAllWavesCleared(); yield break; }

            WaveData w = waves[index];
            CurrentWaveIndex = w.waveIndex;
            // 召唤物按波次成长读这里（GameManager 是唯一全局单例，见它的字段注释）
            if (GameManager.Instance != null) GameManager.Instance.SetCurrentWave(w.waveIndex);
            IsWaveActive = true;
            WaveTimer = w.duration;
            BuildPlan(w);
            OnWaveStarted?.Invoke(w.waveIndex);
            Debug.Log($"[WaveManager] 第 {w.waveIndex} 波开始：{_plan.Count} 只，{w.duration}s");

            int baseHp = WaveBaseHp(w.waveIndex);
            int cursor = 0;
            float t = 0f;
            SpawnedThisWave = 0;
            KilledThisWave = 0;

            while (t < w.duration)
            {
                while (cursor < _plan.Count && _plan[cursor].time <= t)
                {
                    var tick = _plan[cursor++];
                    SpawnOne(tick.enemy, baseHp, tick.pattern);
                }

                // 全清且已过 30% 时间 → 提前结束（留一点喘息，设计总纲 §3 走位占比）
                bool allSpawned = cursor >= _plan.Count;
                if (allSpawned && Enemy.Enemy.AllActive.Count == 0 && t > w.duration * 0.3f) break;

                t += Time.deltaTime;
                WaveTimer = Mathf.Max(0f, w.duration - t);
                yield return null;
            }

            // 兜底：duration 到了但还有没刷的（正常不会发生，除非 duration 被设得极小）
            while (cursor < _plan.Count)
            {
                var tick = _plan[cursor++];
                SpawnOne(tick.enemy, baseHp, tick.pattern);
            }

            IsWaveActive = false;
            OnWaveEnded?.Invoke(w.waveIndex);

            // 结算本波：击杀数只统计"打死的"，被时间清掉的残敌不算
            LastWaveClearRate = ClearRate;
            LastWaveCleared = SpawnedThisWave > 0 && KilledThisWave >= SpawnedThisWave;

            // 波次结束清场：Brotato 同款，别让上一波的怪带进下一波乱节奏
            LastWaveLeftoverCount = Enemy.Enemy.AllActive.Count;
            DespawnRemaining();

            // 波末回复：只剩"血瓶道具"这一条通路（每波固定回 N 点）。
            // 【12-06】删掉了原来"白送 25% 最大生命"的保底 —— 那是 M1 没有商店时的临时设计。
            // 现在回血的唯一来源是玩家的构筑选择（血瓶道具 / 商店付费补给），
            // 掉血才第一次真正有后果：血少 → 下一波更危险 → 更愿意花钱补给，经济循环才成立。
            LastWaveHealAmount = 0;
            if (PC != null && PC.Health != null && PC.Stats != null)
            {
                int flat = PC.Stats.GetFinalInt(StatType.WaveEndHeal);
                if (flat > 0) LastWaveHealAmount = PC.Health.Heal(flat);
            }

            // 波末固定收入（§8）：金币要有稳定的来源，光靠击杀掉落会让"躲着打"最划算
            // 钱袋道具：每波固定收入 +N
            int goldBonus = PC != null && PC.Stats != null ? PC.Stats.GetFinalInt(StatType.GoldPerWave) : 0;
            LastWaveGold = Mathf.Max(0, waveClearGold + goldBonus);
            if (LastWaveGold > 0 && GameManager.Instance != null)
                GameManager.Instance.AddGold(LastWaveGold);

            // 没有回血手段时不打印"回复 0 HP"——Console 里看到 0 会让人以为回血坏了
            string healLog = LastWaveHealAmount > 0 ? $"，波末回复 {LastWaveHealAmount} HP" : "";
            Debug.Log($"[WaveManager] 第 {w.waveIndex} 波结束：生成 {SpawnedThisWave} / 击杀 {KilledThisWave}"
                      + $"（清场率 {LastWaveClearRate:P0}），时间到清掉残敌 {LastWaveLeftoverCount} 只"
                      + $"{healLog}，+{LastWaveGold} 金");

            // 给横幅 0.9s 读完清场率，再弹三选一（弹窗会盖住横幅，顺序反了就看不到数据）
            yield return new WaitForSeconds(0.9f);

            // 波末商店（§8）：金币唯一的出口。
            // 三选一现在挂在**升级**上（击杀 → 经验 → 升级 → 选卡），波末这个位置留给商店，
            // 于是"清完本波 → 买装备 → 下一波"这条循环才闭合（§2.1）。
            // 最后一波不弹：没有下一波，买了也用不上，直接进结算。
            bool hasNext = index + 1 < waves.Count;
            bool alive = GameManager.Instance == null || !GameManager.Instance.IsRunOver;
            if (hasNext && alive && !_stopped)
            {
                var shopUi = shop != null ? shop : ShopUI.Instance;
                if (shopUi != null) yield return shopUi.Open(w.waveIndex);
                else Debug.LogWarning("[WaveManager] 没有 ShopUI，跳过波末商店（场景需重跑菜单 2）");
            }

            StartCoroutine(RunWave(index + 1));
        }

        void SpawnOne(EnemyData ed, int baseHp, SpawnPattern pattern)
        {
            if (player == null || enemyPrefab == null) return;

            Vector2 pos = pattern switch
            {
                SpawnPattern.Ring => (Vector2)player.position + Random.insideUnitCircle.normalized * ringSpawnRadius,
                SpawnPattern.Cluster => (Vector2)player.position + Random.insideUnitCircle * 1f + new Vector2(5f, 0f),
                _ => (Vector2)player.position + Random.insideUnitCircle.normalized * edgeSpawnRadius, // Edge
            };

            // 夹到地面范围内（地面 60×40，留 1 m 余量）。
            // 玩家能走到 ±20 / ±14.4，11.5 m 的环会有一截落到地面外 ——
            // 那里没有地砖，怪会像从黑背景里凭空冒出来。夹一下，让它们沿场地边缘出现。
            pos = new Vector2(Mathf.Clamp(pos.x, -29f, 29f), Mathf.Clamp(pos.y, -19f, 19f));
            // Boss 用哪个 prefab 由**数据**决定：Enm_* 上挂了 bossPrefabOverride 就用它
            //（食人魔首领/死灵王各一份），否则回落到 bossPrefab（只有一份 Boss 时的老路径）。
            // 不在 WaveManager 里写"哪个波用哪个 Boss"的 switch —— 加第三个 Boss 时这里零改动。
            var prefab = enemyPrefab;
            if (ed != null && ed.bossPrefabOverride != null)
            {
                var custom = ed.bossPrefabOverride.GetComponent<BrotatoLike.Enemy.Enemy>();
                if (custom != null) prefab = custom;
                else Debug.LogWarning($"[WaveManager] {ed.displayName} 的 bossPrefabOverride 上没有 Enemy 组件，回落到默认 Boss");
            }
            else if (ed != null && ed.behavior == EnemyBehavior.Boss && bossPrefab != null)
            {
                prefab = bossPrefab;
            }

            var e = Instantiate(prefab, pos, Quaternion.identity);
            e.Setup(ed, baseHp, player, enemySpeedScale);

            // Boss 的移动/技能由 BossController 接管；必须在 Setup 之后 Init（它要读 tint）
            var boss = e.GetComponent<BrotatoLike.Enemy.BossController>();
            if (boss != null) boss.Init(player, baseHp, enemySpeedScale);

            SpawnedThisWave++;
            if (e.health != null) e.health.OnDied += CountKill;
        }

        void CountKill() => KilledThisWave++;

        void DespawnRemaining()
        {
            // 先 ToArray 快照：Destroy 会触发 OnDisable → 从 AllActive 里移除，边遍历边删会跳过元素
            var all = Enemy.Enemy.AllActive;
            if (all.Count == 0)
            {
                DespawnProjectiles();
                return;
            }
            var snapshot = new BrotatoLike.Enemy.Enemy[all.Count];
            for (int i = 0; i < all.Count; i++) snapshot[i] = all[i];
            for (int i = 0; i < snapshot.Length; i++)
                if (snapshot[i] != null) Destroy(snapshot[i].gameObject);

            DespawnProjectiles();
        }

        /// <summary>
        /// 敌方投射物也要清：不清的话上一波最后 0.5s 射出的弹，会飞进下一波开头
        /// （甚至飞进商店界面背后的场地）—— 玩家回来就莫名其妙挨一发。
        /// 倒序遍历：Destroy → OnDisable → 从静态表里移除。
        /// </summary>
        void DespawnProjectiles()
        {
            var proj = BrotatoLike.Enemy.EnemyProjectile.AllActive;
            for (int i = proj.Count - 1; i >= 0; i--)
                if (proj[i] != null) Destroy(proj[i].gameObject);
        }

        /// <summary>20 波全打完（通关）。GameFlow 用它弹"通关"结算；原来只打日志，玩家会卡在空场地里。</summary>
        public bool AllWavesCleared { get; private set; }

        void OnAllWavesCleared()
        {
            AllWavesCleared = true;
            Debug.Log($"[WaveManager] 全部 {waves.Count} 波通过，胜利");
        }
    }
}
