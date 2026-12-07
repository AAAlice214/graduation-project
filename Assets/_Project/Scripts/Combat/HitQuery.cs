// File: Assets/_Project/Scripts/Combat/HitQuery.cs
// 命中查询：四把武器共用一套。对齐设计总纲 §11.2。
// ⚠️ R1：子弹/近战命中都走距离检测（SqrMagnitude，不开根号），不用 Collider2D，
// 否则 200 子弹 × 40 敌人 = 8000 对检测会爆 CPU。这是 M4 优化实验的对照组（T4.2）。
using System.Collections.Generic;
using UnityEngine;

namespace BrotatoLike.Combat
{
    /// <summary>命中查询工具。所有方法对 Enemy.AllActive 做距离/角度过滤，按距离升序返回。</summary>
    public static class HitQuery
    {
        /// <summary>扇形近战（大剑）：origin 处朝 forward 方向、range 半径、coneAngle 张角内的最近 hitCount 个敌人。</summary>
        public static List<Enemy.Enemy> Cone(Vector2 origin, Vector2 forward, float range, float coneAngle, int hitCount, List<Enemy.Enemy> outList)
        {
            outList.Clear();
            float rangeSq = range * range;
            float halfCos = Mathf.Cos(coneAngle * 0.5f * Mathf.Deg2Rad);
            Vector2 fwdN = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector2.right;

            // 收集候选
            var all = Enemy.Enemy.AllActive;
            for (int i = 0; i < all.Count; i++)
            {
                var e = all[i];
                if (e == null || !e.IsAlive) continue;
                Vector2 d = e.Position - origin;
                float distSq = d.sqrMagnitude;
                if (distSq > rangeSq) continue;
                if (distSq > 0.0001f)
                {
                    float dot = Vector2.Dot(d.normalized, fwdN);
                    if (dot < halfCos) continue; // 超出扇形张角
                }
                InsertByDistance(outList, e, distSq);
                if (outList.Count > hitCount) outList.RemoveAt(outList.Count - 1);
            }
            return outList;
        }

        /// <summary>直线穿透（长弓）：沿 forward 方向、range 距离内的最近 hitCount 个敌人（不要求在轴线上，宽 ~0.6m）。</summary>
        public static List<Enemy.Enemy> LinePiercing(Vector2 origin, Vector2 forward, float range, int hitCount, List<Enemy.Enemy> outList)
        {
            outList.Clear();
            float rangeSq = range * range;
            Vector2 fwdN = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector2.right;
            const float halfWidth = 0.3f; // 半宽 0.3m，总宽 0.6m
            var all = Enemy.Enemy.AllActive;
            for (int i = 0; i < all.Count; i++)
            {
                var e = all[i];
                if (e == null || !e.IsAlive) continue;
                Vector2 d = e.Position - origin;
                float proj = Vector2.Dot(d, fwdN); // 沿前向投影
                if (proj < 0f || proj * proj > rangeSq) continue;
                // 垂直距离
                Vector2 perp = d - fwdN * proj;
                if (perp.sqrMagnitude > halfWidth * halfWidth) continue;
                InsertByDistance(outList, e, d.sqrMagnitude);
                if (outList.Count > hitCount) outList.RemoveAt(outList.Count - 1);
            }
            return outList;
        }

        /// <summary>圆形 AoE（法师）：origin 半径 radius 内最近 hitCount 个敌人。</summary>
        public static List<Enemy.Enemy> Circle(Vector2 origin, float radius, int hitCount, List<Enemy.Enemy> outList)
        {
            outList.Clear();
            float radiusSq = radius * radius;
            var all = Enemy.Enemy.AllActive;
            for (int i = 0; i < all.Count; i++)
            {
                var e = all[i];
                if (e == null || !e.IsAlive) continue;
                Vector2 d = e.Position - origin;
                if (d.sqrMagnitude > radiusSq) continue;
                InsertByDistance(outList, e, d.sqrMagnitude);
                if (outList.Count > hitCount) outList.RemoveAt(outList.Count - 1);
            }
            return outList;
        }

        /// <summary>最近 N 个：origin 在 range 内最近的 n 个敌人，TargetSelector 的兜底分支用。</summary>
        public static Enemy.Enemy Nearest(Vector2 origin, float range)
        {
            float rangeSq = range * range;
            var all = Enemy.Enemy.AllActive;
            Enemy.Enemy best = null;
            float bestSq = float.MaxValue;
            for (int i = 0; i < all.Count; i++)
            {
                var e = all[i];
                if (e == null || !e.IsAlive) continue;
                float sq = (e.Position - origin).sqrMagnitude;
                if (sq > rangeSq) continue;
                if (sq < bestSq) { bestSq = sq; best = e; }
            }
            return best;
        }

        // ----- 内部 -----
        static void InsertByDistance(List<Enemy.Enemy> list, Enemy.Enemy e, float distSq)
        {
            // ⚠️ 必须先写缓存再比较：原来的顺序是先比较后赋值，比的都是上一次查询的旧距离，
            // 导致"最近 N 个"实际是乱序截断（首次查询时全为 0，直接退化成倒序）。
            e.DistSqCache = distSq;

            int i = list.Count - 1;
            for (; i >= 0; i--)
            {
                if (list[i].DistSqCache <= distSq) break;
            }
            list.Insert(i + 1, e);
        }
    }
}
