// File: Assets/_Project/Scripts/Combat/TargetSelector.cs
// 方案 C 索敌：鼠标 35° 内优先，否则取全局最近；鼠标静止 > 1.5s 回纯自动。
// 对齐角色与武器设计 v2 的操作方案 C。约 20 行核心逻辑。
// ⚠️ ScreenToWorldPoint 的 z 值坑：必须传相机的 worldCamera.nearClipPlane 或正交距离，
// 传 0 会得到相机背后的点。下面 GetMouseWorldDir 用 Camera.ScreenToWorldPoint(pos)
// 其中 pos.z = -camera.transform.position.z（正交相机距 z=0 平面的距离）。
using UnityEngine;

namespace BrotatoLike.Combat
{
    public static class TargetSelector
    {
        const float FocusHalfAngleDeg = 35f;
        /// <summary>鼠标静默多久后交回纯自动索敌。WeaponBase 的朝向也要读这个阈值。</summary>
        public const float MouseIdleSec = 1.5f;

        /// <summary>当前锁定的敌人，可能为 null（射程内无敌人）。
        /// 11-26 起 M1 的玩家武器不再用它做朝向（朝向严格跟鼠标，见 WeaponBase.UpdateAimDir），
        /// 保留给 M2 的自动单位：炮台、召唤物、敌方施法者。</summary>
        public static Enemy.Enemy Select(Vector2 origin, float range, Camera cam, Vector3 lastMouseScreen, float mouseIdleTime)
        {
            Vector2 dir = GetMouseWorldDir(origin, cam, lastMouseScreen);
            bool auto = mouseIdleTime >= MouseIdleSec;

            var all = Enemy.Enemy.AllActive;
            if (all.Count == 0) return null;

            if (!auto)
            {
                // 优先集火：与鼠标方向夹角 ≤ 35° 且在射程内的最近敌人
                float cosFocus = Mathf.Cos(FocusHalfAngleDeg * Mathf.Deg2Rad);
                float rangeSq = range * range;
                Enemy.Enemy best = null;
                float bestSq = float.MaxValue;
                for (int i = 0; i < all.Count; i++)
                {
                    var e = all[i];
                    if (e == null || !e.IsAlive) continue;
                    Vector2 d = e.Position - origin;
                    float distSq = d.sqrMagnitude;
                    if (distSq > rangeSq) continue;
                    if (distSq > 0.0001f)
                    {
                        float dot = Vector2.Dot(d.normalized, dir);
                        if (dot < cosFocus) continue;
                    }
                    if (distSq < bestSq) { bestSq = distSq; best = e; }
                }
                if (best != null) return best;
            }

            // 兜底：全局最近
            return HitQuery.Nearest(origin, range);
        }

        /// <summary>鼠标屏幕坐标 → 世界方向（相对 origin）。z 传相机距 z=0 平面的距离。</summary>
        public static Vector2 GetMouseWorldDir(Vector2 origin, Camera cam, Vector3 mouseScreen)
        {
            Vector3 p = mouseScreen;
            p.z = -cam.transform.position.z; // 正交相机：相机 z 取负即到 z=0 平面的距离
            Vector3 world = cam.ScreenToWorldPoint(p);
            Vector2 d = (Vector2)world - origin;
            return d.sqrMagnitude > 0.0001f ? d.normalized : Vector2.right;
        }
    }
}
