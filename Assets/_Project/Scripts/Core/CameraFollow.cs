// File: Assets/_Project/Scripts/Core/CameraFollow.cs
// 相机跟随：指数平滑（与帧率无关），可夹在场地边界内，避免看到地面外的黑边。
// 为什么不用 Cinemachine：M1 只要 10 行；等做屏幕震动/多目标取景时再换，不提前上依赖。
using UnityEngine;

namespace BrotatoLike.Core
{
    [RequireComponent(typeof(Camera))]
    public class CameraFollow : MonoBehaviour
    {
        public Transform target;
        [Tooltip("越大跟得越紧，8 约等于 0.12s 延迟")]
        [Min(0.1f)] public float smooth = 8f;
        public Vector2 offset = Vector2.zero;

        [Header("场地夹取（世界米，半宽/半高）")]
        public bool clampToArena = true;
        public Vector2 arenaHalfSize = new Vector2(20f, 12f);

        [Header("受击震动")]
        [Tooltip("关掉就完全没有屏幕震动（给晕动症/录屏用）")]
        public bool shakeEnabled = true;

        Camera _cam;
        Vector3 _current;          // 不含量震的相机位置：震动是每帧叠加的临时偏移，不能存回来
        float _shakeT, _shakeDur, _shakeAmp;

        public static CameraFollow Instance { get; private set; }

        void Awake()
        {
            Instance = this;
            _cam = GetComponent<Camera>();
            _current = transform.position;
        }

        /// <summary>屏幕震动。幅度单位是米（相机视野高 11.2m，0.12 约等于 1% 屏高）。</summary>
        public void Shake(float amplitude, float duration)
        {
            if (!shakeEnabled) return;
            // 连续受击时取更强的那次，不做叠加 —— 否则怪一多屏幕会一直抖到看不清
            if (_shakeT > 0f && amplitude < _shakeAmp) return;
            _shakeAmp = amplitude;
            _shakeDur = Mathf.Max(0.01f, duration);
            _shakeT = _shakeDur;
        }

        void LateUpdate()
        {
            if (target == null) return;

            Vector3 want = new Vector3(
                target.position.x + offset.x,
                target.position.y + offset.y,
                transform.position.z);

            if (clampToArena && _cam != null && _cam.orthographic)
            {
                float halfH = _cam.orthographicSize;
                float halfW = halfH * _cam.aspect;
                float maxX = Mathf.Max(0f, arenaHalfSize.x - halfW);
                float maxY = Mathf.Max(0f, arenaHalfSize.y - halfH);
                want.x = Mathf.Clamp(want.x, -maxX, maxX);
                want.y = Mathf.Clamp(want.y, -maxY, maxY);
            }

            // 1 - e^(-k·dt)：帧率无关的指数插值，比 Lerp(a,b,0.1f) 稳
            float t = 1f - Mathf.Exp(-smooth * Time.deltaTime);
            _current = Vector3.Lerp(_current, want, t);

            Vector3 shake = Vector3.zero;
            if (_shakeT > 0f)
            {
                _shakeT -= Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(_shakeT / _shakeDur);
                float a = _shakeAmp * k * k;   // 平方衰减：开头猛，尾巴干净
                shake = new Vector3(Random.Range(-a, a), Random.Range(-a, a), 0f);
            }

            transform.position = _current + shake;
        }
    }
}
