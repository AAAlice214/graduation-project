// File: Assets/_Project/Scripts/Combat/Modifier.cs
// 数据驱动属性修饰器：所有道具效果、角色被动都打包成 Modifier 列表，
// 由 StatBlock 全量重算，绝不走 atk += 5 这种累加（见设计总纲 §11.2 R3）。
using System;
using UnityEngine;

namespace BrotatoLike.Combat
{
    /// <summary>可被修饰的属性种类。新增属性时在这里加一项，并到 StatBlock.GetFinal() 加分支。</summary>
    public enum StatType
    {
        MaxHp,
        MoveSpeed,
        Damage,          // 武器单发伤害倍率
        AttackSpeed,     // 攻击频率倍率
        Range,           // 射程倍率
        CritChance,      // 暴击率（0~1）
        CritMultiplier,  // 暴击伤害倍率（1.5 = 150%）
        Knockback,       // 击退强度倍率
        Armor,           // 减伤点数
        Dodge,           // 闪避率（0~1）
        Luck,            // 掉落/暴击加权
        SoulGain,        // 灵魂获取倍率（死灵法师用）
        CooldownReduction, // 冷却缩减（0~1）

        // ---- 【11-28 补到 24 件时新增】----
        // 枚举值必须加在末尾：中间插一项会让已存的 .asset 反序列化错位。
        // 注意：**倍率类**（注释标 倍率）必须在 PlayerController.InitFromCharacter 里 SetBase(1)，
        // 否则 StatBlock 会算出 (0+0)×1.25 = 0 —— 道具看起来"完全没生效"。
        PickupRadius,     // 拾取半径倍率（磁石）
        ExplosionRadius,  // 爆炸半径倍率（引信延长）
        ProjectileSpeed,  // 弹速倍率（轻羽箭）
        ConeAngle,        // 扇形角度加成，度（阔剑）
        HitCount,         // 命中上限加成，个（穿甲箭头）
        GoldPerWave,      // 每波固定金币加成（钱袋）
        WaveEndHeal,      // 波末回复加成，点（血瓶）
        Thorns,           // 受击反弹伤害，点（荆棘甲）
        DamageVsFull,     // 对满血敌人的伤害倍率（猎手徽章）
        DamageVsLow,      // 对残血（≤30%）敌人的伤害倍率（处刑者）
        ComboDamage       // 连击每层加伤比例（连击手套）
    }

    /// <summary>修饰运算方式。</summary>
    public enum ModifierOp
    {
        Add,       // base + value（适合 MaxHp、Armor、CritChance 等绝对量）
        Multiply   // base * value（适合 Damage、AttackSpeed 等倍率）
    }

    /// <summary>
    /// 单条属性修饰。值类型，复制廉价，可塞进道具/被动的列表里。
    /// TODO(M2): 验证 Add 与 Multiply 的应用顺序——设计稿约定先加后乘，
    /// 实现见 StatBlock.GetFinal()，改顺序前先想清楚对 DPS 曲线的影响。
    /// </summary>
    [Serializable]
    public struct Modifier
    {
        public StatType type;
        public ModifierOp op;
        [Tooltip("Add 时是绝对量；Multiply 时是倍率（1.2 = +20%）")]
        public float value;

        public Modifier(StatType type, ModifierOp op, float value)
        {
            this.type = type;
            this.op = op;
            this.value = value;
        }
    }
}
