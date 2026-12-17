// File: Assets/_Project/Scripts/Core/SfxRunner.cs
// 挂在 [SfxPool] 上，只负责每帧驱动 Sfx 的延迟播放队列。
// 单独一个文件 + 类名与文件名一致：Unity 只允许"文件名 == MonoBehaviour 类名"的组件被 AddComponent，
// 把 SfxRunner 塞在 Sfx.cs 里会在第一次 Play 时 AddComponent 失败（找不到脚本类）。
using UnityEngine;

namespace BrotatoLike.Core
{
    public class SfxRunner : MonoBehaviour
    {
        void Update() => Sfx.Tick();
    }
}
