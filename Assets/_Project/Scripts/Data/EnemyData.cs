// File: Assets/_Project/Scripts/Data/EnemyData.cs
// 敌人数据 SO：8 种 + 2 Boss。对齐设计总纲 §6。
// 行为类型决定 Enemy.cs 走哪个分支（追击/冲锋/远程/自爆/分裂/召唤）。
using UnityEngine;

namespace BrotatoLike.Data
{
    public enum EnemyBehavior
    {
        Chase,        // 默认：朝玩家向量移动（史莱姆、兽人、重甲、分裂）
        Ranged,       // 远程：到射程后停下射暗影箭（弓箭手/兽人萨满）
        Exploder,     // 自爆：贴脸后引爆（自爆史莱姆）
        Splitter,     // 分裂：死亡时分裂成小怪（分裂史莱姆）
        Summoner,     // 召唤：定期召唤小怪（敌方死灵）
        Boss          // Boss：多阶段技能（食人魔首领/死灵王）
    }

    [CreateAssetMenu(fileName = "Enm_", menuName = "BrotatoLike/Enemy", order = 12)]
    public class EnemyData : ScriptableObject
    {
        [Header("身份")]
        public string displayName = "未命名敌人";
        public EnemyBehavior behavior = EnemyBehavior.Chase;
        public Sprite sprite;
        [Tooltip("可选：序列帧（0x72 的 f0~f3）。填了就会循环播，留空则用 sprite 静止")]
        public Sprite[] animFrames;
        [Tooltip("序列帧播放速度")] [Min(0.1f)] public float animFps = 8f;
        public bool isBoss = false;
        [Tooltip("整体染色。Boss 用（死灵王=偏紫），普通敌人留白。受击闪白会以它为基础恢复")]
        public Color tint = Color.white;

        [Header("数值（系数：实际值 = 系数 × 波次基准）")]
        [Tooltip("HP 系数，相对波次基准 HP=7×1.18^(w-1)。史莱姆=0.8，重甲=2.5")]
        public float hpFactor = 1f;
        [Tooltip("移速，米/秒。蝙蝠=5.0，史莱姆=2.8，自爆=4.2")]
        public float moveSpeed = 3f;
        [Tooltip("接触伤害")] public float contactDamage = 8f;
        [Tooltip("击退抗性 0~1，1=完全免疫。Boss=0.9")]
        [Range(0f, 1f)] public float knockbackResistance = 0f;

        [Header("掉落")]
        [Tooltip("击杀掉落的经验宝石值（§8：普通 1 / 精英 5）")]
        public int xpDrop = 1;

        [Tooltip("击杀掉落金币")] public int goldDrop = 2;
        [Tooltip("击杀掉落灵魂（死灵法师用）")] public int soulDrop = 1;

        [Header("远程（Ranged 行为专用，其余敌人留默认）")]
        [Tooltip("子弹预制体（带 EnemyProjectile）。为空则这只远程怪只会走过来站着，不放弹")]
        public GameObject projectilePrefab;
        [Tooltip("走到这个距离就停下开火，米。≈ 玩家视野半宽外的安全距离；6.5 对应弹速 8 时约 0.8s 飞行时间（玩家来得及侧移躲）")]
        public float preferredRange = 6.5f;
        [Tooltip("玩家比这更近就后撤，米。2.8 = 玩家贴脸砍它时它会退，逼你追两步而不是站桩白打")]
        public float retreatRange = 2.8f;
        [Tooltip("后撤速度倍率（相对 moveSpeed）。0.8 = 边退边保持面朝玩家，看起来像\"退着走\"")]
        [Range(0.1f, 1.5f)] public float retreatSpeedFactor = 0.8f;
        [Tooltip("两次开火的间隔，秒。3.0 时长：10 只远程 ≈ 3.3 发/秒，屏幕上有 2~3 颗弹")]
        public float attackCooldown = 3.0f;
        [Tooltip("开火前摇，秒。这段时间身体会亮起来（紫色），是玩家\"该换位了\"的信号")]
        public float attackWindup = 0.45f;
        [Tooltip("子弹伤害（不受波次缩放）。10 点 ≈ 满血 130 的 7.7%，被打中会疼但不会一击致命")]
        public float projectileDamage = 10f;
        [Tooltip("子弹速度，米/秒。8 = 玩家 4.8 的 1.67 倍，永远追得上逃跑的人，但横向侧移能躲")]
        public float projectileSpeed = 8f;

        [Header("分裂/召唤/自爆（按行为用）")]
        [Tooltip("死亡时分裂出的敌人（Splitter 用）")]
        public EnemyData splitInto;
        [Tooltip("分裂数量")] [Min(0)] public int splitCount = 0;
        [Tooltip("召唤的小怪（Summoner 用）")]
        public EnemyData summons;
        [Tooltip("召唤冷却秒数")] public float summonCooldown = 8f;
        [Tooltip("场上同种召唤物上限，超过就暂停召唤（防止死灵把屏幕塞满）")]
        [Min(1)] public int summonCap = 10;

        [Header("自爆（Exploder 用）")]
        [Tooltip("贴到这个距离就开始点燃引信，米")]
        public float explodeRange = 1.5f;
        [Tooltip("引信时长，秒。这是玩家最后的逃离窗口，也是「在它引燃前打死它」的收益来源")]
        public float fuseTime = 0.45f;
        [Tooltip("爆炸半径，米")]
        public float explodeRadius = 2.2f;
        [Tooltip("爆炸伤害（走玩家接触伤害入口，吃 0.6s 无敌帧）")]
        public float explodeDamage = 14f;

        [Header("表现微调")]
        [Tooltip("整体缩放，1 = 原始大小。小史莱姆 0.7 / 食人魔 2.2。Setup 时应用")]
        [Min(0.1f)] public float spriteScale = 1f;
        [Tooltip("不参与互相推开也不包抄（幽灵用：穿怪直取玩家）")]
        public bool ignoreSeparation = false;

        [Header("音效")]
        [Tooltip("受击音（非致死伤害时播，每种怪配不同的素材+音高）。致死那一下不播它，改播 deathSfx")]
        public AudioClip hurtSfx;
        [Tooltip("受击音音高（1=原调）。用来让同素材的怪也拉开音色：史莱姆 0.95 / 重甲 0.62 / 蝙蝠 1.3")]
        public float hurtPitch = 1f;
        [Tooltip("死亡音（致死那一下播；与受击音互斥）")]
        public AudioClip deathSfx;

        [Header("Boss 专用")]
        [Tooltip("Boss 的 prefab 覆盖（带 BossController 的那一份）。为空则用 WaveManager.bossPrefab")]
        public GameObject bossPrefabOverride;
    }
}
