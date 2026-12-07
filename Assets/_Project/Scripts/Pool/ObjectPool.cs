// File: Assets/_Project/Scripts/Pool/ObjectPool.cs
// 自实现对象池：子弹 / 伤害数字 / 宝石 / 敌人都用它。
// 设计总纲 §11.2：峰值 200 子弹时节点数不增长；§12：GC 0 B/frame。
// 不用现成插件——论文第 6 章要讲清"池为什么消掉 GC"（§14 验收标准）。
using System.Collections.Generic;
using UnityEngine;

namespace BrotatoLike.Pool
{
    public class ObjectPool<T> where T : Component
    {
        readonly T _prefab;
        readonly Transform _root;
        readonly Stack<T> _free = new();
        readonly List<T> _alive = new();
        int _peakCount;

        public int AliveCount => _alive.Count;
        public int FreeCount => _free.Count;
        public int PeakCount => _peakCount;

        public ObjectPool(T prefab, Transform root, int prewarm = 0)
        {
            _prefab = prefab;
            _root = root;
            for (int i = 0; i < prewarm; i++)
            {
                var obj = Object.Instantiate(_prefab, _root);
                obj.gameObject.SetActive(false);
                _free.Push(obj);
            }
        }

        public T Get(Vector3 position, Quaternion rotation)
        {
            T obj = _free.Count > 0 ? _free.Pop() : Object.Instantiate(_prefab, _root);
            Transform t = obj.transform;
            t.SetPositionAndRotation(position, rotation);
            obj.gameObject.SetActive(true);
            _alive.Add(obj);
            if (_alive.Count > _peakCount) _peakCount = _alive.Count;
            return obj;
        }

        public void Release(T obj)
        {
            if (obj == null) return;
            obj.gameObject.SetActive(false);
            _alive.Remove(obj);
            _free.Push(obj);
        }

        /// <summary>帧末统一回收所有活跃对象（场景切换 / 重开用）。</summary>
        public void ReleaseAll()
        {
            for (int i = _alive.Count - 1; i >= 0; i--)
            {
                var obj = _alive[i];
                if (obj != null) obj.gameObject.SetActive(false);
                _free.Push(obj);
            }
            _alive.Clear();
        }
    }
}
