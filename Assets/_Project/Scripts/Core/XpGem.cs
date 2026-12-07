// File: Assets/_Project/Scripts/Core/XpGem.cs
// 经验宝石：击杀必掉，靠近玩家时自动吸附，进入拾取距离即结算经验。
// 对齐设计总纲 §8「经验宝石：击杀必掉，普通 1 点 / 精英 5 点」+ §4.1「拾取半径」。
//
// 为什么不做"走过去捡"而做"自动吸附"：
//   割草类里宝石动辄几百个，让玩家精确踩点会把走位从"躲伤害"变成"扫地"，
//   和 P-1（走位即操作）直接冲突。吸附 = 玩家只需要决定"往哪打"，不用决定"往哪捡"。
using UnityEngine;
using BrotatoLike.Player;

namespace BrotatoLike.Core
{
    public class XpGem : MonoBehaviour
    {
        [Tooltip("经验值。普通怪 1，兽人 3（élite 暂用血量近似）")]
        public int value = 1;
        [Tooltip("吸附后的最高速度，米/秒。太快会糊在玩家身上看不清，12 左右刚好")]
        public float magnetSpeedMax = 12f;
        [Tooltip("低于这个距离直接结算")]
        public float collectDistance = 0.35f;

        PlayerController _pc;

        void Start()
        {
            _pc = FindFirstObjectByType<PlayerController>();
        }

        void Update()
        {
            if (_pc == null)
            {
                // 玩家在选角色后才实例化，所以不能在 Awake 里一次性找完
                _pc = FindFirstObjectByType<PlayerController>();
                if (_pc == null) return;
            }

            Vector2 pos = transform.position;
            Vector2 toPlayer = (Vector2)_pc.transform.position - pos;
            float dist = toPlayer.magnitude;

            if (dist <= collectDistance)
            {
                if (GameManager.Instance != null) GameManager.Instance.AddXp(value);
                Destroy(gameObject);
                return;
            }

            float radius = Mathf.Max(0.2f, _pc.EffectivePickupRadius);   // 磁石会把这里放大
            if (dist < radius)
            {
                // 越近吸得越快：远离时慢慢飘，贴脸时"嗖"地进兜里
                float k = 1f - dist / radius;
                float speed = Mathf.Lerp(4f, magnetSpeedMax, k * k);
                transform.position = pos + toPlayer / dist * (speed * Time.deltaTime);
            }
        }
    }
}
