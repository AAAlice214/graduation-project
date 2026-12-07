// File: Assets/_Project/Scripts/Data/WaveData.cs
// 波次数据 SO：20 波。对齐设计总纲 §3（20/25/30/40/50s 分段）。
// WaveManager 顺序读 WaveData 列表，每波结束 → 三选一 → 下一波。
using System;
using System.Collections.Generic;
using UnityEngine;

namespace BrotatoLike.Data
{
    [Serializable]
    public class SpawnEntry
    {
        public EnemyData enemy;
        [Min(0)] public int count = 5;
        [Tooltip("与本波首只的时间间隔，秒")] [Min(0f)]
        public float spawnInterval = 0.8f;
        [Tooltip("出生位置模式")]
        public SpawnPattern pattern = SpawnPattern.Edge;
    }

    public enum SpawnPattern
    {
        Edge,       // 场地边缘随机（默认）
        Ring,       // 玩家周围环形
        Cluster     // 一处扎堆（供分裂/召唤用）
    }

    [CreateAssetMenu(fileName = "Wave_", menuName = "BrotatoLike/Wave", order = 14)]
    public class WaveData : ScriptableObject
    {
        [Header("节奏")]
        [Min(1)] public int waveIndex = 1;
        [Tooltip("本波时长秒数。设计：1-5 波 20s，6-10 25s，11-15 30s，16-19 40s，20 50s")]
        public float duration = 20f;

        [Header("生成")]
        public List<SpawnEntry> spawns = new List<SpawnEntry>();

        [Header("Boss 波")]
        public bool isBossWave = false;
        [Tooltip("Boss 波才会填，普通波为空")]
        public EnemyData boss;
    }
}
