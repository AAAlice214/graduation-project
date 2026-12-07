// File: Assets/_Project/Scripts/Data/ItemDraw.cs
// 道具抽取的唯一实现：分层过滤、稀有度权重、稀有度名称/配色。
//
// 为什么抽出来：三选一（升级）和商店（波末）都要抽卡。两张表各写一份的话，
// 迟早会出现"同一件道具在三选一是稀有、在商店算普通"这类对不上的问题，
// 而这种 bug 在演示时几乎无法解释。表只有一份，谁用谁调用。
using System.Collections.Generic;
using UnityEngine;
using BrotatoLike.Player;

namespace BrotatoLike.Data
{
    public static class ItemDraw
    {
        /// <summary>
        /// 稀有度权重（设计总纲 §7.4：普通 60 / 稀有 30 / 传说 10）。
        /// Uncommon / Epic 是给 M2 细分 24 件道具用的，先按中间值插着。
        /// </summary>
        public static float WeightOf(Rarity r)
        {
            switch (r)
            {
                case Rarity.Common: return 60f;
                case Rarity.Uncommon: return 45f;
                case Rarity.Rare: return 30f;
                case Rarity.Epic: return 20f;
                default: return 10f;   // Legendary
            }
        }

        /// <summary>按稀有度权重随机取一个下标。</summary>
        public static int PickWeighted(List<ItemData> list)
        {
            float total = 0f;
            for (int i = 0; i < list.Count; i++) total += WeightOf(list[i].rarity);

            float r = Random.value * total;
            for (int i = 0; i < list.Count; i++)
            {
                r -= WeightOf(list[i].rarity);
                if (r <= 0f) return i;
            }
            return list.Count - 1;   // 浮点误差兜底
        }

        /// <summary>分层过滤：不持有近战武器就抽不到"近战射程 +20%"（§7.1）。</summary>
        public static bool LayerMatches(ItemLayer layer, WeaponType type)
        {
            switch (layer)
            {
                case ItemLayer.General: return true;
                case ItemLayer.Melee: return type == WeaponType.Sword;
                case ItemLayer.Ranged: return type == WeaponType.Bow;
                case ItemLayer.Area: return type == WeaponType.Staff || type == WeaponType.NecroStaff;
                default: return true;
            }
        }

        /// <summary>
        /// 把"当前能进池的道具"填进 into（复用传入的 List，避免每帧 new）。
        /// 过滤两件事：分层是否匹配当前武器、是否已叠满。
        /// </summary>
        public static void Candidates(List<ItemData> pool, PlayerController player, List<ItemData> into)
        {
            into.Clear();
            if (pool == null) return;

            var w = player != null && player.weapon != null ? player.weapon.data : null;
            WeaponType type = w != null ? w.type : WeaponType.Sword;

            for (int i = 0; i < pool.Count; i++)
            {
                var it = pool[i];
                if (it == null) continue;
                if (!LayerMatches(it.layer, type)) continue;
                if (player != null && player.GetStack(it) >= Mathf.Max(1, it.maxStack)) continue;
                into.Add(it);
            }
        }

        public static Color RarityColor(Rarity r)
        {
            switch (r)
            {
                case Rarity.Common: return new Color(0.78f, 0.80f, 0.84f);
                case Rarity.Uncommon: return new Color(0.45f, 0.88f, 0.52f);
                case Rarity.Rare: return new Color(0.38f, 0.68f, 1f);
                case Rarity.Epic: return new Color(0.72f, 0.45f, 0.95f);
                default: return new Color(1f, 0.72f, 0.22f);   // Legendary
            }
        }

        public static string RarityName(Rarity r)
        {
            switch (r)
            {
                case Rarity.Common: return "普通";
                case Rarity.Uncommon: return "优秀";
                case Rarity.Rare: return "稀有";
                case Rarity.Epic: return "史诗";
                default: return "传说";
            }
        }

        public static string LayerName(ItemLayer l)
        {
            switch (l)
            {
                case ItemLayer.Melee: return "近战";
                case ItemLayer.Ranged: return "远程";
                case ItemLayer.Area: return "范围";
                default: return "通用";
            }
        }
    }
}
