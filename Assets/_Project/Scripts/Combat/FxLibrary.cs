// File: Assets/_Project/Scripts/Combat/FxLibrary.cs
// 特效帧库：一处配置，玩家和敌人共用，避免每个 Prefab 各挂一堆 Sprite 引用。
//
// 为什么放 Resources 而不是靠 Inspector 引用：
//   Enemy 是运行时 Instantiate 的、玩家死亡特效在 PlayerController 里，
//   两边都靠 Inspector 引一个"库"会让场景多一层手工装配；
//   Resources.Load 是原型期最便宜的全局单例，打包后也能用（不像 AssetDatabase）。
//   M3 上 Addressables 时换掉这一个文件就行。
using UnityEngine;

namespace BrotatoLike.Combat
{
    [CreateAssetMenu(menuName = "BrotatoLike/FxLibrary", fileName = "FxLibrary")]
    public class FxLibrary : ScriptableObject
    {
        [Header("受击（玩家/敌人共用）")]
        [Tooltip("5 帧火花，播放约 0.16s")]
        public Sprite[] hitSpark;

        [Header("敌人死亡")]
        [Tooltip("9 帧爆散，约 0.30s")]
        public Sprite[] deathBurst;
        [Tooltip("6 帧烟雾，约 0.42s")]
        public Sprite[] deathSmoke;

        [Header("玩家死亡")]
        [Tooltip("沿用爆散帧，播放时放大 2 倍")]
        public Sprite[] playerDeathBurst;

        static FxLibrary _cached;
        static bool _warned;

        /// <summary>全局取用。找不到资源时只警告一次，返回 null（调用方必须判空）。</summary>
        public static FxLibrary I
        {
            get
            {
                if (_cached == null) _cached = Resources.Load<FxLibrary>("FxLibrary");
                if (_cached == null && !_warned)
                {
                    _warned = true;
                    Debug.LogWarning("[Fx] 找不到 Assets/_Project/Resources/FxLibrary.asset —— " +
                                     "运行 Tools → BrotatoLike → 2 生成一次；缺资源时只是没有特效，不影响玩法。");
                }
                return _cached;
            }
        }
    }
}
