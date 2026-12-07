// File: Assets/_Project/Scripts/Data/WeaponData.cs
// 武器数据 SO：四把武器共用 WeaponBase，只换参数（设计总纲 §11.2）。
// 关键：扇形命中上限=3（含 2.5m 击退）、弓穿透上限=2、法师 AoE 上限=8、
// 这些数字在这里填，不在 WeaponBase 里写死。
using System;
using UnityEngine;

namespace BrotatoLike.Data
{
    public enum WeaponType { Sword, Bow, Staff, NecroStaff }

    /// <summary>命中形状。WeaponBase 根据 HitShape 调用 HitQuery 不同方法。</summary>
    public enum HitShape
    {
        Cone,           // 大剑：扇形近战
        LinePiercing,   // 长弓：直线穿透
        Circle,         // 法杖：AoE 爆炸
        Projectile      // 死灵法杖：飞行体命中后可二次爆炸
    }

    [CreateAssetMenu(fileName = "Wpn_", menuName = "BrotatoLike/Weapon", order = 11)]
    public class WeaponData : ScriptableObject
    {
        [Header("身份")]
        public WeaponType type;
        public string weaponName = "未命名武器";
        public Sprite icon;
        public GameObject projectilePrefab; // 仅 Projectile 形状用，其余为空

        [Header("命中")]
        public HitShape hitShape = HitShape.Cone;
        [Tooltip("米")] public float range = 2.4f;
        [Tooltip("扇形角度（仅 Cone 用），大剑=110°")] public float coneAngle = 110f;
        [Tooltip("爆炸半径（仅 Circle 用），法师=1.8")] public float explosionRadius = 1.8f;
        [Tooltip("一次攻击最多命中目标数。大剑=3、弓=2、法师=8、死灵=1")]
        [Min(1)] public int hitCount = 3;

        [Header("节奏")]
        [Tooltip("每秒攻击次数。大剑=1.15、弓=1.5、法师=0.7、死灵=1.0")]
        public float attackSpeed = 1.15f;
        [Tooltip("前摇秒数。大剑=0.12（前摇内可转向，到点锁定朝向）")]
        [Range(0f, 0.5f)] public float windup = 0.12f;

        [Header("伤害与控制")]
        [Tooltip("单发基础伤害")] public float damage = 7.4f;
        [Tooltip("副目标伤害百分比（大剑扇形边缘 55%）")] [Range(0f, 1f)]
        public float secondaryHitFactor = 0.55f;
        [Tooltip("击退米数。大剑=2.5，弓=0，法师=0.3")] public float knockback = 2.5f;
        [Tooltip("弹道速度（仅 Projectile 用），米/秒")] public float projectileSpeed = 9f;

        [Header("特效")]
        public AudioClip fireSfx;
        public AudioClip hitSfx;
        public GameObject hitFxPrefab;
        [Tooltip("挥砍特效序列帧（08_FX 的横向条带，由 DemoSceneBuilder 切片后填入）")]
        public Sprite[] slashFx;
        [Tooltip("挥砍特效缩放，1 = 32px 帧按 PPU16 直接显示（2米）")]
        public float slashFxScale = 1f;
    }
}
