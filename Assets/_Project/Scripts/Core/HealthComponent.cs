// File: Assets/_Project/Scripts/Core/HealthComponent.cs
// 通用血量组件，玩家和敌人共用。TakeDamage 计算护甲/闪避后扣血，0 触发 OnDied。
using System;
using UnityEngine;
using BrotatoLike.Combat;

namespace BrotatoLike.Core
{
    public class HealthComponent : MonoBehaviour
    {
        public int MaxHp { get; private set; }
        public int Current { get; private set; }
        public bool IsAlive => Current > 0;

        public event Action<int, bool> OnDamaged; // (finalDamage, crit)
        public event Action OnDied;

        StatBlock _stats; // 可空；敌人也可直接用固定值，不挂 StatBlock

        public void Init(int maxHp, StatBlock stats = null)
        {
            MaxHp = maxHp;
            Current = maxHp;
            _stats = stats;
        }

        /// <summary>
        /// 改上限。道具（铁护腕 +8 生命）拿到手即生效，所以上限涨多少、当前血也涨多少——
        /// 否则拿了 +8 生命却要等回血才吃到，玩家会觉得道具没生效。
        /// 上限下降时（以后可能有"诅咒"道具）只做截断，不扣血。
        /// </summary>
        public void SetMaxHp(int newMaxHp, bool grantIncrease = true)
        {
            newMaxHp = Mathf.Max(1, newMaxHp);
            if (newMaxHp == MaxHp) return;

            int delta = newMaxHp - MaxHp;
            MaxHp = newMaxHp;
            if (delta > 0 && grantIncrease) Current += delta;
            Current = Mathf.Clamp(Current, 0, MaxHp);
        }

        /// <summary>
        /// 回血，返回实际回复量（被 MaxHp 截断后的值）。
        /// 只给玩家用；敌人不会调用，所以不做"死亡后不许回血"以外的额外限制。
        /// </summary>
        public int Heal(int amount)
        {
            if (!IsAlive || amount <= 0) return 0;
            int before = Current;
            Current = Mathf.Min(MaxHp, Current + amount);
            return Current - before;
        }

        /// <summary>
        /// 直接清空血量并触发 OnDied。给"非伤害死亡"用（自爆怪的引爆）：
        /// 走 TakeDamage(99999) 会弹一个巨大的误导性伤害数字，所以单独开这个口。
        /// </summary>
        public void Kill()
        {
            if (!IsAlive) return;
            Current = 0;
            OnDied?.Invoke();
        }

        /// <summary>外部伤害。origin 用于击退方向，knockback 米数。</summary>
        public void TakeDamage(int rawDamage, bool crit)
        {
            if (!IsAlive) return;

            int armor = _stats != null ? _stats.GetFinalInt(StatType.Armor) : 0;
            float dodge = _stats != null ? _stats.GetFinal(StatType.Dodge) : 0f;
            if (UnityEngine.Random.value < dodge) return; // 闪避（全限定：避免与 System.Random 歧义）

            int final = Mathf.Max(1, rawDamage - armor);
            Current = Mathf.Max(0, Current - final);
            OnDamaged?.Invoke(final, crit);
            if (Current <= 0) OnDied?.Invoke();
        }
    }
}
