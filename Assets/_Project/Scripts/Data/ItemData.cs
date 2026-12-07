// File: Assets/_Project/Scripts/Data/ItemData.cs
// 道具数据 SO：M1 先落地 9 件"纯属性"道具，M3 补到 24 件（设计总纲 §7.2）。
// 关键：效果一律走 Modifier 列表，由 StatBlock 全量重算；
// 拾取时把 ItemData 的 modifiers 追加到玩家 StatBlock，丢弃时移除——绝不累加属性。
using System;
using UnityEngine;
using BrotatoLike.Combat;

namespace BrotatoLike.Data
{
    public enum Rarity { Common, Uncommon, Rare, Epic, Legendary }

    /// <summary>
    /// 道具分层（设计总纲 §7.1）。抽取时按玩家当前武器过滤，
    /// 否则法师会抽到"近战范围 +20%"这种完全无效的卡。
    /// </summary>
    public enum ItemLayer
    {
        General,   // 通用：全角色共享
        Melee,     // 近战专属：仅大剑进池
        Ranged,    // 远程专属：仅长弓进池
        Area       // 范围/召唤专属：法师、死灵法杖进池（M2 用）
    }

    [CreateAssetMenu(fileName = "Itm_", menuName = "BrotatoLike/Item", order = 13)]
    public class ItemData : ScriptableObject
    {
        [Header("身份")]
        public int id;
        public string itemName = "未命名道具";
        public Rarity rarity = Rarity.Common;
        public ItemLayer layer = ItemLayer.General;
        public Sprite icon;
        [TextArea] public string description;

        [Header("效果")]
        [Tooltip("效果列表。StatBlock 应用时先 Add 后 Multiply（见 Modifier.cs）")]
        public Modifier[] modifiers = Array.Empty<Modifier>();

        [Header("叠加")]
        [Tooltip("同一道具最大叠加层数")] [Min(1)]
        public int maxStack = 1;
        [Tooltip("每层是否把 modifiers 再应用一次（多层道具用）")]
        public bool modifiersPerStack = false;
    }
}
