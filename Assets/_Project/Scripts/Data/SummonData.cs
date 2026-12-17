// File: Assets/_Project/Scripts/Data/SummonData.cs
// 召唤物数据 SO：死灵法师的骷髅。对齐设计总纲 §4 死灵法师。
// ⚠️ 铁律：召唤物属性独立，绝不继承本体攻速/暴击/道具加成，
// 否则后期指数爆炸——这是召唤系最经典的翻车点（设计总纲 §11 R 备注）。
using UnityEngine;

namespace BrotatoLike.Data
{
    [CreateAssetMenu(fileName = "Sum_", menuName = "BrotatoLike/Summon", order = 15)]
    public class SummonData : ScriptableObject
    {
        public string displayName = "骷髅";
        public Sprite sprite;

        [Header("独立属性（不从本体继承）")]
        public int hp = 20;
        [Tooltip("单发伤害")] public float damage = 3f;
        public float attackSpeed = 0.5f;
        public float moveSpeed = 3f;
        [Tooltip("攻击射程")] public float attackRange = 1.2f;

        [Header("生命周期")]
        [Tooltip("存活秒数。设计值 12s")]
        public float lifetime = 12f;
        [Tooltip("同屏上限。设计值 3")] [Min(0)]
        public int maxCount = 3;

        [Header("随波次成长（解决「后期骷髅是摆设」）")]
        // 【12-06】问题：骷髅总输出是常数（3 伤 × 6 口 = 18），敌人 HP 却按 1.06^w 指数涨。
        // 到 W19 史莱姆 16 HP，骷髅一辈子刚好咬死一只；重甲 50 HP 完全咬不动。
        // 解法不是"把伤害调大"（那 W1 就变成秒杀），而是让骷髅走**同一条指数**——
        // 刀数全程恒定，这正是 §5.3「刀数锁定 1~2 刀」原则在召唤物上的应用。
        [Tooltip("伤害复利成长/波。1.06 = 与 WaveManager.hpGrowth 相同 → 咬死一只怪所需口数全程不变")]
        [Min(0.5f)] public float damageGrowthPerWave = 1.06f;
        [Tooltip("攻速复利成长/波。1.03 ≈ 每 10 波 +34%，让后期骷髅「动起来」而不是站桩慢慢啃")]
        [Min(0.5f)] public float attackSpeedGrowthPerWave = 1.03f;
        [Tooltip("伤害成长封顶倍率（保险丝）。M1 只有 20 波，最高只用到 2.85 倍，正常游戏碰不到上限")]
        [Min(1f)] public float maxDamageMultiplier = 8f;

        [Header("死亡")]
        [Tooltip("死亡时在 1.5m 内爆炸伤害（死灵法师骷髅设计值 4）")]
        public float deathExplosionDamage = 4f;
        public float deathExplosionRadius = 1.5f;

        [Header("音效（12-17 补：召唤/消散此前都没有声音）")]
        [Tooltip("召唤出现音（主层：幽魂上升感，Skill/Spirit）")]
        public AudioClip summonSfx;
        [Tooltip("召唤第二层（骨响/骨节拼合感，延迟 20ms 叠播，可选）")]
        public AudioClip summonBoneSfx;
        [Tooltip("消散音（寿命到期自爆时播，静默回收/换波时静音）")]
        public AudioClip dismissSfx;

        // ---------- 波次折算（唯一实现：SummonController 用，HUD 预览也用） ----------
        // 放在 SO 上而不是各自算一遍：两处公式一旦漂移，就会出现"HUD 说 9 伤、实际打 5 伤"这种
        // 找半天找不到的 bug。

        /// <summary>第 wave 波的伤害倍率（含封顶）。</summary>
        public float DamageMultiplierAt(int wave)
        {
            int w = Mathf.Max(1, wave);
            // 防御：旧 .asset 缺新字段时可能被反序列化成 0。0 会让骷髅伤害归零（完全不咬），
            // 比"不成长"糟糕得多 —— 退化为 1 倍，同时 DemoValidator 会报 error 提醒重跑菜单 2。
            float growth = damageGrowthPerWave > 0f ? damageGrowthPerWave : 1f;
            float cap = maxDamageMultiplier > 0f ? maxDamageMultiplier : 1f;
            return Mathf.Min(cap, Mathf.Pow(Mathf.Max(0.5f, growth), w - 1));
        }

        /// <summary>第 wave 波的单口伤害（取整后，就是实际打出去的数字）。</summary>
        public int DamageAt(int wave) => Mathf.Max(1, Mathf.RoundToInt(damage * DamageMultiplierAt(wave)));

        /// <summary>第 wave 波的攻击间隔（秒）。</summary>
        public float AttackIntervalAt(int wave)
        {
            int w = Mathf.Max(1, wave);
            float growth = attackSpeedGrowthPerWave > 0f ? attackSpeedGrowthPerWave : 1f;
            float mul = Mathf.Pow(Mathf.Max(0.5f, growth), w - 1);
            return 1f / Mathf.Max(0.1f, attackSpeed * mul);
        }

        /// <summary>第 wave 波的自爆伤害。</summary>
        public int ExplosionDamageAt(int wave)
            => Mathf.Max(0, Mathf.RoundToInt(deathExplosionDamage * DamageMultiplierAt(wave)));
    }
}
