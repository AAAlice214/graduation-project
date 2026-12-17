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

        // ==================== 音效（12-17 重做） ====================
        // 每把武器有：出手主层 + 可选的出手第二层（叠播），命中音，以及投射物专用的落点爆炸音。
        // 为什么要"第二层"而不是换一个更响的文件：单一素材很难同时表达两件事——
        // 弓 = 弦响 + 箭风，法师 = 破空 + 火焰。两层错开 20~30ms 叠播，听感才是"复合动作"。
        //
        // 音高/音量全部留在数据里而不是写死在 WeaponBase：
        //   大剑 0.92 压低 7183Hz 的挥砍亮感（"刺耳"的主因），弓 1.0 保留清脆，死灵 1.1 让暗魔法更短促。
        [Header("音效：出手")]
        [Tooltip("出手音主层（挥砍/放箭/施法）")] public AudioClip fireSfx;
        [Tooltip("出手音第二层（可选，与主层叠播：弓弦+箭风、魔法+火焰）")] public AudioClip fireSfx2;
        [Tooltip("第二层音量（相对主层）")] [Range(0f, 1f)] public float fireSfx2Volume = 0.6f;
        [Tooltip("第二层延迟，秒。弓约 0.02（弦先响），法师约 0.02")] public float fireSfx2Delay = 0.02f;
        [Range(0f, 1f)] public float fireSfxVolume = 0.65f;
        [Tooltip("出手音音高。< 1 更沉/更厚，> 1 更短促。大剑 0.92、死灵 0.78")]
        public float firePitch = 1f;
        [Tooltip("出手音低通截止（Hz，0=关）。压 4~6kHz 的毛刺（\"刺耳\"），例：法师/死灵火焰 2600~3800")]
        public float fireLowPass = 0f;

        [Header("音效：命中")]
        [Tooltip("命中音（近战 / 直线穿透 / 单体投射物）")] public AudioClip hitSfx;
        [Range(0f, 1f)] public float hitSfxVolume = 0.45f;
        [Tooltip("命中音音高。大剑 0.95（更厚，压低刺耳高频）")]
        public float hitPitch = 1f;
        [Tooltip("命中音低通截止（Hz，0=关）")]
        public float hitLowPass = 0f;

        [Header("音效：爆炸（仅投射物落点用）")]
        [Tooltip("投射物落点爆炸主声。为空则沿用 hitSfx（单体弹，例如死灵）")]
        public AudioClip explodeSfx;
        [Tooltip("爆炸尾音 / 扩散层（可选，延迟播放，制造「范围很大」的余响）")]
        public AudioClip explodeSfx2;
        [Range(0f, 1f)] public float explodeSfxVolume = 0.75f;
        [Range(0f, 1f)] public float explodeSfx2Volume = 0.55f;
        [Tooltip("尾音延迟，秒。50ms 让主声先砸下去，尾音再铺开")]
        public float explodeSfx2Delay = 0.05f;
        public float explodePitch = 1f;
        [Tooltip("落点爆炸低通截止（Hz，0=关）。例：法师爆炸 4200 去掉毛刺只留\"轰\"")]
        public float explodeLowPass = 0f;

        [Header("特效")]
        public GameObject hitFxPrefab;
        [Tooltip("挥砍特效序列帧（08_FX 的横向条带，由 DemoSceneBuilder 切片后填入）")]
        public Sprite[] slashFx;
        [Tooltip("挥砍特效缩放，1 = 32px 帧按 PPU16 直接显示（2米）")]
        public float slashFxScale = 1f;
    }
}
