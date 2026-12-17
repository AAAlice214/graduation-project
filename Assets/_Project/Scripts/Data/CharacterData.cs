// File: Assets/_Project/Scripts/Data/CharacterData.cs
// 角色数据 SO：属性、被动、起始武器。对齐设计总纲 §11.1。
// 四份 .asset 实例（骑士/游侠/法师/死灵法师）用菜单 BrotatoLike/Character 新建后填值，
// 数值依据见设计总纲 §4 角色表，不要硬编码进逻辑。
using System;
using UnityEngine;
using BrotatoLike.Combat;

namespace BrotatoLike.Data
{
    public enum CharacterId { Knight, Ranger, Mage, Necromancer }

    [CreateAssetMenu(fileName = "Char_", menuName = "BrotatoLike/Character", order = 10)]
    public class CharacterData : ScriptableObject
    {
        [Header("身份")]
        public CharacterId id;
        public string displayName = "未命名角色";
        public Sprite portrait;

        [Header("基础属性（道具修饰从这里出发）")]
        public int maxHp = 100;
        [Tooltip("米/秒")] public float moveSpeed = 3.5f;
        [Tooltip("武器单发伤害的乘数，1 = 用武器原始伤害")] public float damageMult = 1f;
        [Tooltip("攻速乘数，1 = 用武器原始攻速")] public float attackSpeedMult = 1f;
        [Tooltip("射程乘数")] public float rangeMult = 1f;
        [Range(0f, 1f)] public float critChance = 0.05f;
        public float critMultiplier = 1.5f;
        [Tooltip("减伤点数，每点抵消 1 点受到伤害")] public int armor = 0;
        [Range(0f, 1f)] public float dodge = 0f;
        public float knockbackMult = 1f;
        public float luck = 0f;

        [Header("职业倾向（B 方案：不限制武器，只给倾向）")]
        [TextArea] public string passiveDesc = "尚未设计被动";
        [Tooltip("角色被动效果，作为 Modifier 列表实现，由 StatBlock 应用")]
        public Modifier[] passiveModifiers = Array.Empty<Modifier>();

        [Header("开局")]
        public WeaponData startingWeapon;
        [Tooltip("死灵法师填召唤物；其余角色留空")]
        public SummonData startingSummon;

        [Header("音效（12-17 补：受击 / 死亡此前完全没有）")]
        [Tooltip("受击音（PlayerController.TakeContactDamage 每次真正掉血播一次）")]
        public AudioClip hurtSfx;
        [Tooltip("死亡音（PlayerController.OnDie）")]
        public AudioClip deathSfx;
    }
}
