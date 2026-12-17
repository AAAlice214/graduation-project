// File: Assets/_Project/Scripts/Summon/SummonSystem.cs
// 死灵法师的召唤循环：击杀掉灵魂 → 满 N 个自动召唤一只骷髅 → 上限 3 只。
//
// 为什么挂在玩家身上而不是做成全局系统：
//   它读的是"本角色的 startingSummon"（CharacterData 现成字段），
//   只有死灵那份 Player prefab 挂这个组件 → 其他角色天然没有召唤，不需要 if (isNecro)。
//
// 为什么自动召唤而不是按键：
//   Brotato 的召唤系不需要额外操作。玩家的决策点应该是"往哪走、打谁"，
//   而不是"记得按 Q 召唤"——多一个按键只是多一个会忘记的东西。
using UnityEngine;
using BrotatoLike.Core;
using BrotatoLike.Data;
using BrotatoLike.Player;

namespace BrotatoLike.Summon
{
    public class SummonSystem : MonoBehaviour
    {
        [Tooltip("召唤物数据（死灵 = Sum_Skeleton）。为空则整个系统不工作")]
        public SummonData data;
        [Tooltip("召唤物预制体（带 SummonController）。为空则用代码兜底生成，但会没有贴图")]
        public GameObject summonPrefab;
        [Tooltip("召唤一只消耗的灵魂数。设计表写 1，实现改成 3：消耗 1 时灵魂永远满 9，资源感消失")]
        [Min(1)] public int soulCost = 3;
        [Tooltip("两次召唤之间的最短间隔，秒。设计值 2.0 是「召唤动作」冷却，这里放宽到 0.6（灵魂本身已是节流）")]
        public float spawnInterval = 0.6f;
        [Tooltip("召唤物出生点相对玩家的距离，米（环形随机）")]
        public float spawnRadius = 1.3f;

        [Header("被动：每只存活召唤物给本体多少攻速（设计总纲 §4.1 = +8%）")]
        [Range(0f, 0.5f)] public float hastePerSummon = 0.08f;

        /// <summary>本体攻速乘区（WeaponBase 每帧读）。没有召唤物时恒为 1，对其他角色零影响。</summary>
        public static float GlobalHaste =>
            1f + _hastePer * SummonController.AliveCount;

        // 静态镜像：WeaponBase 读不到实例（不知道玩家是哪个角色），所以把配置同步成静态
        static float _hastePer = 0.08f;

        PlayerController _pc;
        float _spawnTimer;
        float _lastSummonLogTime;

        void Awake()
        {
            _pc = GetComponent<PlayerController>();
            _hastePer = hastePerSummon;
        }

        void OnDestroy()
        {
            // 场景重载 / 换角色时把静态值还原，避免"上一局死灵 +8%，这一局骑士也 +8%"
            _hastePer = 0.08f;
        }

        void Update()
        {
            if (data == null || GameManager.Instance == null) return;
            if (_pc != null && _pc.IsDead) return;

            _spawnTimer -= Time.deltaTime;
            if (_spawnTimer > 0f) return;

            if (SummonController.AliveCount >= Mathf.Max(1, data.maxCount)) return;
            if (!GameManager.Instance.TrySpendSouls(soulCost)) return;

            Spawn();
            _spawnTimer = Mathf.Max(0.05f, spawnInterval);
        }

        void Spawn()
        {
            Vector2 offset = Random.insideUnitCircle.normalized * spawnRadius;
            Vector3 pos = transform.position + (Vector3)offset;

            SummonController sc;
            if (summonPrefab != null)
            {
                var go = Instantiate(summonPrefab, pos, Quaternion.identity);
                sc = go.GetComponent<SummonController>();
                if (sc == null)
                {
                    Debug.LogWarning("[Summon] summonPrefab 上没有 SummonController（重跑菜单 2）");
                    Destroy(go);
                    return;
                }
            }
            else
            {
                // 兜底：没有预制体也能跑（只是没有贴图），保证"忘了生成"不等于系统失效
                var go = new GameObject("Summon_Skeleton");
                go.AddComponent<SpriteRenderer>();
                var rb = go.AddComponent<Rigidbody2D>();
                rb.bodyType = RigidbodyType2D.Kinematic;
                rb.gravityScale = 0f;
                go.transform.position = pos;
                sc = go.AddComponent<SummonController>();
            }

            sc.Init(data, transform);

            // 【12-17】召唤音：此前召唤完全静音，玩家不知道骷髅什么时候出来了。
            // 两层叠播：Spirit（幽魂上升，主层）+ 延迟 20ms 的 Bounce3（骨节拼合，骨响层）。
            // 每次召唤都播（不节流）：兑换 3 个灵魂才响一次，频率本来就不高，这是最重要的正反馈。
            if (data.summonSfx != null)
                Sfx.Play(data.summonSfx, pos, 0.55f, 1f, 0.05f, 0.1f, 64, 2);
            if (data.summonBoneSfx != null)
                Sfx.PlayDelayed(data.summonBoneSfx, pos, 0.02f, 0.5f, 1f, 0.08f, 0.08f, 80, 2);

            // 出生特效：一缕绿烟，让"我多了一个帮手"这件事可见
            var lib = BrotatoLike.Combat.FxLibrary.I;
            if (lib != null && lib.deathSmoke != null)
                BrotatoLike.Combat.SpriteFx.Play(lib.deathSmoke, pos, 1.4f, 0.28f,
                    new Color(0.60f, 1f, 0.72f, 0.85f), 28, scaleTo: 1.3f,
                    rotationDeg: Random.Range(0f, 360f));

            // 节流日志：W10 之后每波召十几次，全打会刷屏。
            // 带上成长后的伤害 —— 后期调平衡时，Console 一行就能看出曲线对不对
            if (Time.time - _lastSummonLogTime > 2f)
            {
                _lastSummonLogTime = Time.time;
                Debug.Log($"[Summon] 召唤 {data.displayName}（伤害 {sc.Damage}，存活 {SummonController.AliveCount}/{data.maxCount}，"
                          + $"灵魂 -{soulCost} → {GameManager.Instance.Souls}）");
            }
        }
    }
}
