// File: Assets/_Project/Scripts/Combat/StatBlock.cs
// 属性容器：Base → 应用 Modifier → 最终值。全量重算，绝不用 atk += 5（设计总纲 §11.2 R3）。
// 拿掉道具时把它的 modifiers 从 active 列表移除，下一次 GetFinal 自动回到拿掉前的值。
using System.Collections.Generic;
using UnityEngine;

namespace BrotatoLike.Combat
{
    public class StatBlock
    {
        // Base 值，初始化时从 CharacterData 拷贝过来
        public readonly Dictionary<StatType, float> Base = new();
        // 当前生效的修饰器（道具 + 被动）
        private readonly List<Modifier> _active = new();

        public StatBlock() { }

        /// <summary>从 CharacterData 的基础属性填充 Base。具体字段映射在 PlayerController 里调。</summary>
        public void SetBase(StatType type, float value) => Base[type] = value;

        public void AddModifiers(IEnumerable<Modifier> mods)
        {
            foreach (var m in mods) _active.Add(m);
        }

        public void RemoveModifiers(IEnumerable<Modifier> mods)
        {
            foreach (var m in mods) _active.Remove(m);
        }

        public void Clear() => _active.Clear();

        /// <summary>
        /// 取最终值。顺序：先累加所有 Add，再连乘所有 Multiply。
        /// 改顺序前先想清楚对 DPS 曲线的影响——设计稿约定先加后乘。
        /// </summary>
        public float GetFinal(StatType type)
        {
            if (!Base.TryGetValue(type, out float v)) v = 0f;
            float addSum = 0f;
            float multProduct = 1f;
            for (int i = 0; i < _active.Count; i++)
            {
                if (_active[i].type != type) continue;
                if (_active[i].op == ModifierOp.Add) addSum += _active[i].value;
                else multProduct *= _active[i].value;
            }
            return (v + addSum) * multProduct;
        }

        public int GetFinalInt(StatType type) => Mathf.RoundToInt(GetFinal(type));
    }
}
