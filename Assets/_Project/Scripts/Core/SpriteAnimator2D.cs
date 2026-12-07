// File: Assets/_Project/Scripts/Core/SpriteAnimator2D.cs
// 极简帧动画：不用 Animator / AnimatorController / AnimationClip，只在 Sprite[] 之间换图。
// 0x72 的素材是单张序列帧 png（idle f0~f3 / run f0~f3），为它写 .anim 是纯浪费。
// 自动按"这一帧位移了多少"判断走/停，所以 PlayerController 不需要通知它。
// M1 只做玩家；敌人多形态（史莱姆/蝙蝠）等 M2 把帧数组挪进 EnemyData 再说。
using UnityEngine;

namespace BrotatoLike.Core
{
    [DisallowMultipleComponent]
    public class SpriteAnimator2D : MonoBehaviour
    {
        [Tooltip("留空则取本物体上的 SpriteRenderer")]
        public SpriteRenderer target;

        [Header("站立帧（可为空 = 不播动画）")]
        public Sprite[] idleFrames;
        [Header("行走帧（可为空 = 走时也用站立帧）")]
        public Sprite[] runFrames;

        [Header("播放参数")]
        [Min(0.1f)] public float idleFps = 6f;
        [Min(0.1f)] public float runFps = 10f;
        [Tooltip("速度低于此值算静止，米/秒")]
        [Min(0f)] public float moveSpeedThreshold = 0.15f;
        [Tooltip("位移 x 绝对值超过此值就翻转朝向")]
        [Min(0f)] public float flipThreshold = 0.001f;

        Vector3 _lastPos;
        int _frame;
        float _timer;
        bool _moving;
        bool _usingRun;
        float _stillTimer;

        void Awake()
        {
            if (target == null) target = GetComponent<SpriteRenderer>();
            _lastPos = transform.position;
        }

        void LateUpdate()
        {
            if (target == null) return;

            Vector3 pos = transform.position;
            Vector3 delta = pos - _lastPos;
            _lastPos = pos;

            // 物理 50Hz / 渲染 60fps：有些渲染帧位移正好是 0，直接判"静止"会让 idle↔run 逐帧来回闪
            // （屏幕上就是人一边走一边抖/重影）。用 0.08s 的静默期把这些空帧兜住。
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            float speed = delta.magnitude / dt;
            if (speed > moveSpeedThreshold) _stillTimer = 0f;
            else _stillTimer += Time.deltaTime;
            _moving = _stillTimer < 0.08f;

            // 朝左走就镜像。0x72 是正面像，镜像只是"看着在往左跑"，M2 换四向素材再改。
            if (Mathf.Abs(delta.x) > flipThreshold) target.flipX = delta.x < 0f;

            bool wantRun = _moving && runFrames != null && runFrames.Length > 0;
            if (wantRun != _usingRun)
            {
                // 换动画集时重置相位，避免从 idle 第 3 帧直接跳到 run 第 3 帧
                _usingRun = wantRun;
                _frame = 0;
                _timer = 0f;
            }

            Sprite[] frames = wantRun ? runFrames : idleFrames;
            if (frames == null || frames.Length == 0) return;

            float fps = _moving ? runFps : idleFps;
            _timer += Time.deltaTime;
            float step = 1f / Mathf.Max(fps, 0.1f);
            if (_timer >= step)
            {
                _timer -= step;
                _frame++;
            }

            int idx = _frame % frames.Length;
            if (frames[idx] != null) target.sprite = frames[idx];
        }
    }
}
