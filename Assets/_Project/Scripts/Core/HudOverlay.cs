// File: Assets/_Project/Scripts/Core/HudOverlay.cs
// M1 极简 HUD：波次 / 倒计时 / 剩余敌人 / 血量 / 金币 / 已持有道具 / 波间提示。
//
// 为什么用 IMGUI（OnGUI）而不是 Canvas + TextMeshPro：
// M1 只需要"玩家能看懂现在发生了什么"，Canvas + TMP FontAsset + 中文字集是 M2 的活。
// 这里几十行、零资源依赖（字体直接引用 09_UI/Fonts/NotoSansSC-Regular.ttf），
// M2 做正式 UI 时整个文件删掉即可。
//
// 存在的意义：波次是**按时间**结束的（到点清场，Brotato 同款），
// 没有倒计时的话，"怪突然全没了然后重新刷"看起来就像 bug。
using System.Collections.Generic;
using UnityEngine;
using BrotatoLike.Data;
using BrotatoLike.Player;

namespace BrotatoLike.Core
{
    public class HudOverlay : MonoBehaviour
    {
        public WaveManager wave;
        public PlayerController player;
        [Tooltip("留空则用系统字体（中文可能变方块）")]
        public Font uiFont;
        [Tooltip("金币图标（07_Items/coin_anim_f0.png）")]
        public Sprite coinIcon;

        GUIStyle _title, _sub, _banner, _hint, _gold;
        Texture2D _white;
        float _dmgFlash;              // 受伤红屏，1 → 0 衰减

        // 金币：数字不直接跳，先追后到（每秒 12 金），配合放大脉冲才有"钱在涨"的感觉
        int _lastGold;
        float _goldPulse;
        bool _goldInit;
        float _soulPulse;
        int _lastSouls = -1;
        BrotatoLike.Summon.SummonSystem _summonSys;
        bool _summonProbed;   // 非死灵角色没有这个组件，探测一次就够（别每帧 GetComponent）

        /// <summary>击杀处飘出的 "+2"。世界坐标 → 屏幕坐标在 OnGUI 里换算。</summary>
        struct GoldPop
        {
            public Vector3 world;
            public int amount;
            public float t;       // 1 → 0
        }
        readonly List<GoldPop> _pops = new();

        /// <summary>伤害数字。构筑爽感的一多半来自"数字变大"，没有它玩家不知道道具生效没。</summary>
        struct DmgPop
        {
            public Vector3 world;
            public int value;
            public bool crit;
            public float t;
        }
        readonly List<DmgPop> _dmgPops = new();

        Camera _cam;

        public static HudOverlay Instance { get; private set; }

        /// <summary>由 GameFlow 控制：主菜单/结算屏期间关掉 HUD，避免两层 UI 叠在一起。</summary>
        public bool visible = true;

        /// <summary>
        /// 三选一弹窗打开时置 true：波末横幅和三选一标题在同一块区域，会叠字。
        /// 由 ItemChoiceUI 开关（Core 不反向依赖 UI，所以用标志位而不是引用）。
        /// </summary>
        public bool SuppressBanner { get; set; }

        /// <summary>受伤红屏。strength 0~1，实际透明度会再打折（不能挡住画面）。</summary>
        public void FlashDamage(float strength)
        {
            _dmgFlash = Mathf.Max(_dmgFlash, Mathf.Clamp01(strength));
        }

        /// <summary>击杀掉金币时在怪物位置飘一个 "+N"，让玩家看见钱是哪来的。</summary>
        public void PopGold(Vector3 worldPos, int amount)
        {
            if (amount <= 0) return;
            if (_pops.Count >= 14) _pops.RemoveAt(0);   // 连杀时别无限堆
            _pops.Add(new GoldPop { world = worldPos, amount = amount, t = 1f });
        }

        /// <summary>伤害数字。暴击更大更黄——这是"这一下很疼"的直接证据。</summary>
        public void PopDamage(Vector3 worldPos, int amount, bool crit)
        {
            if (amount <= 0) return;
            if (_dmgPops.Count >= 24) _dmgPops.RemoveAt(0);

            // 横向随机抖一点，连击同一只怪时数字不会叠成一个
            Vector3 p = worldPos + new Vector3(Random.Range(-0.22f, 0.22f), 0.35f, 0f);
            _dmgPops.Add(new DmgPop { world = p, value = amount, crit = crit, t = 1f });
        }

        void Awake()
        {
            Instance = this;
            _white = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _white.SetPixel(0, 0, Color.white);
            _white.Apply();
            _white.hideFlags = HideFlags.HideAndDontSave;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_white != null) Destroy(_white);
        }

        void EnsureStyles(float s)
        {
            if (_title != null) return;

            _title = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperLeft, richText = true };
            _sub = new GUIStyle(_title);
            _banner = new GUIStyle(_title) { alignment = TextAnchor.MiddleCenter };
            _hint = new GUIStyle(_title) { alignment = TextAnchor.MiddleCenter };
            _gold = new GUIStyle(_title) { alignment = TextAnchor.MiddleRight };

            if (uiFont != null)
            {
                _title.font = uiFont;
                _sub.font = uiFont;
                _banner.font = uiFont;
                _hint.font = uiFont;
                _gold.font = uiFont;
            }
        }

        void OnGUI()
        {
            if (!visible) return;
            if (wave == null || _white == null) return;

            float s = Mathf.Max(0.75f, Screen.height / 720f);
            EnsureStyles(s);

            _title.fontSize = Mathf.RoundToInt(24 * s);
            _sub.fontSize = Mathf.RoundToInt(17 * s);
            _banner.fontSize = Mathf.RoundToInt(28 * s);
            _hint.fontSize = Mathf.RoundToInt(15 * s);

            DrawDamageFlash(s);
            DrawWavePanel(s);
            DrawGoldPanel(s);
            DrawSoulPanel(s);
            DrawHealthBar(s);
            DrawXpBar(s);
            DrawBossBar(s);
            DrawItemStrip(s);
            DrawBetweenWaveBanner(s);
            DrawGameOver(s);
            DrawDamagePops(s);
            DrawGoldPops(s);

            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.45f);
            GUI.Label(new Rect(0, Screen.height - 30 * s, Screen.width, 24 * s),
                "WASD 移动   鼠标瞄准（停下 1.5s 自动锁敌）   攻击全自动", _hint);
            GUI.color = old;
        }

        void DrawWavePanel(float s)
        {
            var panel = new Rect(14 * s, 14 * s, 268 * s, 108 * s);
            DrawRect(panel, new Color(0f, 0f, 0f, 0.5f));

            int waveNo = Mathf.Max(1, wave.CurrentWaveIndex);
            int total = wave.WaveCount > 0 ? wave.WaveCount : 20;

            var old = GUI.color;
            GUI.color = Color.white;
            GUI.Label(new Rect(panel.x + 12 * s, panel.y + 6 * s, panel.width, 30 * s),
                $"第 {waveNo} / {total} 波", _title);

            // 倒计时：这就是"怪为什么突然消失"的答案——时间是波次的唯一结束条件
            string timer = wave.IsWaveActive
                ? $"剩余 {wave.WaveTimer:0.0} 秒"
                : "准备中…";
            GUI.color = wave.IsWaveActive ? new Color(1f, 0.85f, 0.4f) : new Color(0.5f, 0.9f, 1f);
            GUI.Label(new Rect(panel.x + 12 * s, panel.y + 38 * s, panel.width, 24 * s), timer, _sub);

            GUI.color = new Color(0.85f, 0.85f, 0.85f);
            GUI.Label(new Rect(panel.x + 12 * s, panel.y + 60 * s, panel.width, 22 * s),
                $"场上敌人 {BrotatoLike.Enemy.Enemy.AllActive.Count}", _sub);

            // 清场率：给"想把一波杀完"的玩家一个可见目标，也是 M2 清场奖励的度量基础
            GUI.color = wave.ClearRate >= 0.999f ? new Color(0.5f, 1f, 0.6f) : new Color(0.8f, 0.8f, 0.8f);
            string rate = wave.SpawnedThisWave > 0
                ? $"清场率 {wave.ClearRate:P0}（{wave.KilledThisWave}/{wave.SpawnedThisWave}）"
                : "清场率 --";
            GUI.Label(new Rect(panel.x + 12 * s, panel.y + 82 * s, panel.width, 22 * s), rate, _sub);
            GUI.color = old;
        }

        /// <summary>
        /// 金币条：右上角。数字用"追"的方式变化（每秒 12），跳变时整体放大 16%，
        /// 不然连杀时数字一直在跳，眼睛抓不到"我刚刚赚了钱"这个事实。
        /// </summary>
        void DrawGoldPanel(float s)
        {
            int gold = GameManager.Instance != null ? GameManager.Instance.Gold : 0;

            if (!_goldInit) { _lastGold = gold; _goldInit = true; }
            if (gold != _lastGold)
            {
                _lastGold = gold;
                _goldPulse = 1f;
            }
            // OnGUI 一帧两次（Layout + Repaint），衰减只在 Repaint 做，否则速度翻倍
            if (Event.current.type == EventType.Repaint)
                _goldPulse = Mathf.Max(0f, _goldPulse - Time.unscaledDeltaTime * 3f);

            float k = 1f + 0.16f * _goldPulse;

            float w = 172 * s, h = 46 * s;
            var r = new Rect(Screen.width - w - 14 * s, 14 * s, w, h);
            DrawRect(r, new Color(0f, 0f, 0f, 0.5f));

            float icon = 30 * s * k;
            DrawSprite(new Rect(r.x + 10 * s, r.y + (h - icon) * 0.5f, icon, icon), coinIcon);

            var old = GUI.color;
            GUI.color = Color.Lerp(new Color(1f, 0.9f, 0.55f), Color.white, _goldPulse);
            int keep = _gold.fontSize;
            _gold.fontSize = Mathf.RoundToInt(26 * s * k);
            GUI.Label(new Rect(r.x + 44 * s, r.y - 2 * s, w - 56 * s, h), gold.ToString(), _gold);
            _gold.fontSize = keep;   // 别把字号泄漏给后面复用 _gold 的地方
            GUI.color = old;
        }

        /// <summary>
        /// 灵魂面板（仅死灵法师）：金币条正下方。
        /// 三个数字缺一不可 ——
        ///   灵魂 2/3：还差几个能召唤（玩家的"下一步"预期）
        ///   骷髅 2/3：现在有几个帮手（被动的实时依据）
        ///   +16%    ：被动到底给了我多少攻速（不显示就等于没做）
        /// </summary>
        void DrawSoulPanel(float s)
        {
            if (player == null || player.character == null) return;
            if (player.character.id != CharacterId.Necromancer) return;
            if (GameManager.Instance == null) return;

            int souls = GameManager.Instance.Souls;
            int alive = BrotatoLike.Summon.SummonController.AliveCount;
            int maxCount = 3;
            if (!_summonProbed) { _summonProbed = true; _summonSys = player.GetComponent<BrotatoLike.Summon.SummonSystem>(); }
            if (_summonSys != null && _summonSys.data != null) maxCount = Mathf.Max(1, _summonSys.data.maxCount);
            int cost = _summonSys != null ? Mathf.Max(1, _summonSys.soulCost) : 3;
            float haste = BrotatoLike.Summon.SummonSystem.GlobalHaste - 1f;

            if (souls != _lastSouls) { _lastSouls = souls; _soulPulse = 1f; }
            if (Event.current.type == EventType.Repaint)
                _soulPulse = Mathf.Max(0f, _soulPulse - Time.unscaledDeltaTime * 3f);

            float w = 172 * s, h = 46 * s;
            var r = new Rect(Screen.width - w - 14 * s, 66 * s, w, h);
            DrawRect(r, new Color(0f, 0f, 0f, 0.45f));

            var old = GUI.color;
            // 灵魂攒够可召唤时变成亮紫，否则暗紫 —— 一眼看出"现在能不能召"
            bool ready = souls >= cost && alive < maxCount;
            GUI.color = ready
                ? Color.Lerp(new Color(0.85f, 0.6f, 1f), Color.white, _soulPulse)
                : new Color(0.66f, 0.56f, 0.85f);

            int keep = _sub.fontSize;
            _sub.fontSize = Mathf.RoundToInt(15 * s);
            _sub.alignment = TextAnchor.MiddleLeft;
            GUI.Label(new Rect(r.x + 10 * s, r.y + 1 * s, w - 12 * s, 22 * s),
                $"灵魂 {souls}/{cost}   骷髅 {alive}/{maxCount}", _sub);

            // 第二行：骷髅当前战力。
            // 为什么要显示：成长是"隐形的"——玩家只看到怪死得快了，但不知道是自己的伤害涨了
            // 还是骷髅涨了。把数字摆出来，后期"骷髅真的变强了"才成立，而不是体感玄学。
            //
            // 优先读**场上实际那只**的数值：上一波召唤的骷髅还活着时，它用的是上一波的倍率，
            // 若这里直接按当前波次预览，就会出现"HUD 说 9 伤、实际打 8 伤"的假数据。
            if (_summonSys != null && _summonSys.data != null)
            {
                int curWave = Mathf.Max(1, GameManager.Instance.CurrentWave);
                int dmg;
                float itv;

                var actives = BrotatoLike.Summon.SummonController.AllActive;
                if (actives.Count > 0 && actives[0] != null)
                {
                    dmg = actives[0].Damage;
                    itv = actives[0].AttackInterval;
                }
                else
                {
                    // 场上没有骷髅 → 显示"下一只会是多少"，作为成长的正反馈预告
                    dmg = _summonSys.data.DamageAt(curWave);
                    itv = _summonSys.data.AttackIntervalAt(curWave);
                }

                GUI.color = new Color(0.72f, 0.86f, 1f);
                _sub.fontSize = Mathf.RoundToInt(13 * s);
                GUI.Label(new Rect(r.x + 10 * s, r.y + 22 * s, w * 0.55f, 20 * s),
                    $"伤害 {dmg}", _sub);

                // 右侧：攻速成长（1.18s/口 比"+34%"更直观）
                GUI.color = new Color(0.62f, 1f, 0.72f);
                _sub.alignment = TextAnchor.MiddleRight;
                GUI.Label(new Rect(r.x, r.y + 22 * s, w - 10 * s, 20 * s),
                    $"{itv:0.0#}s/口  +{haste * 100f:0}%", _sub);
            }

            _sub.fontSize = keep;
            _sub.alignment = TextAnchor.UpperLeft;
            GUI.color = old;
        }

        /// <summary>已持有道具：右下角一排小图标，叠层显示 ×N。M2 换成真正的道具栏。</summary>
        void DrawItemStrip(float s)
        {
            if (player == null) return;
            var items = player.Items;
            if (items == null || items.Count == 0) return;

            const int maxShow = 14;
            int show = Mathf.Min(items.Count, maxShow);
            float size = 30 * s, gap = 4 * s;
            float totalW = show * size + (show - 1) * gap;
            float x0 = Screen.width - totalW - 14 * s;
            float y = Screen.height - 14 * s - size;

            var old = GUI.color;
            for (int i = 0; i < show; i++)
            {
                var it = items[i];
                var cell = new Rect(x0 + i * (size + gap), y, size, size);
                DrawRect(cell, new Color(0f, 0f, 0f, 0.45f));
                if (it != null) DrawSprite(new Rect(cell.x + 3 * s, cell.y + 3 * s, size - 6 * s, size - 6 * s), it.icon);
            }

            // 叠层数：只给最后一件标（同道具会挨着出现，标满会糊成一片）
            if (player.ItemCount > 0)
            {
                var last = items[player.ItemCount - 1];
                int stack = last != null ? player.GetStack(last) : 1;
                if (stack > 1)
                {
                    GUI.color = new Color(1f, 0.92f, 0.6f);
                    int keep = _sub.fontSize;
                    _sub.fontSize = Mathf.RoundToInt(12 * s);
                    GUI.Label(new Rect(x0 + totalW - 18 * s, y + size - 16 * s, 22 * s, 16 * s), $"×{stack}", _sub);
                    _sub.fontSize = keep;
                }
            }

            if (items.Count > maxShow)
            {
                GUI.color = new Color(0.8f, 0.8f, 0.85f);
                GUI.Label(new Rect(x0 - 40 * s, y, 36 * s, size), $"+{items.Count - maxShow}", _sub);
            }
            GUI.color = old;
        }

        /// <summary>
        /// 伤害数字：白字普通、黄字更大是暴击。刚打出来时字号会"鼓一下"再收回，
        /// 这是最便宜的存在感——不加这个，玩家只看到怪闪一下，不知道这一下打了多少。
        /// </summary>
        void DrawDamagePops(float s)
        {
            if (_dmgPops.Count == 0) return;
            if (_cam == null) _cam = Camera.main;
            if (_cam == null) { _dmgPops.Clear(); return; }

            bool repaint = Event.current.type == EventType.Repaint;
            var old = GUI.color;
            int keep = _hint.fontSize;

            for (int i = _dmgPops.Count - 1; i >= 0; i--)
            {
                var p = _dmgPops[i];
                if (repaint) p.t -= Time.unscaledDeltaTime * 1.5f;
                if (p.t <= 0f) { _dmgPops.RemoveAt(i); continue; }
                _dmgPops[i] = p;

                Vector3 sp = _cam.WorldToScreenPoint(p.world);
                if (sp.z < 0f) continue;

                float rise = (1f - p.t) * 46f * s;
                // 前 1/3 秒字号从 1.25 收到 1.0：出现时"胀一下"，视线一下就抓住
                float pop = 1f + 0.25f * Mathf.Clamp01(p.t * 3f - 2f);
                _hint.fontSize = Mathf.RoundToInt((p.crit ? 22f : 16f) * s * pop);

                var r = new Rect(sp.x - 60 * s, Screen.height - sp.y - rise - 12 * s, 120 * s, 28 * s);
                string txt = p.value.ToString();

                GUI.color = new Color(0f, 0f, 0f, 0.65f * p.t);
                GUI.Label(new Rect(r.x + s, r.y + s, r.width, r.height), txt, _hint);
                GUI.color = p.crit ? new Color(1f, 0.78f, 0.22f, p.t) : new Color(1f, 1f, 1f, p.t);
                GUI.Label(r, txt, _hint);
            }

            _hint.fontSize = keep;
            GUI.color = old;
        }

        /// <summary>
        /// 伤害数字/金币飘字：世界坐标投到屏幕，往上飘 40px 并淡出。
        /// 用 SendMessage 之外的最省做法——击杀方直接调 PopGold，不引入事件总线。
        /// </summary>
        void DrawGoldPops(float s)
        {
            if (_pops.Count == 0) return;
            if (_cam == null) _cam = Camera.main;
            if (_cam == null) { _pops.Clear(); return; }

            bool repaint = Event.current.type == EventType.Repaint;

            var old = GUI.color;
            int keep = _hint.fontSize;
            _hint.fontSize = Mathf.RoundToInt(15 * s);   // _hint 是居中样式，飘字必须在怪物正上方

            for (int i = _pops.Count - 1; i >= 0; i--)
            {
                var p = _pops[i];
                if (repaint) p.t -= Time.unscaledDeltaTime * 1.7f;
                if (p.t <= 0f) { _pops.RemoveAt(i); continue; }
                _pops[i] = p;

                Vector3 sp = _cam.WorldToScreenPoint(p.world);
                if (sp.z < 0f) continue;   // 相机背后

                float rise = (1f - p.t) * 44f * s;
                var r = new Rect(sp.x - 40 * s, Screen.height - sp.y - rise - 10 * s, 80 * s, 24 * s);

                GUI.color = new Color(0f, 0f, 0f, 0.55f * p.t);
                GUI.Label(new Rect(r.x + s, r.y + s, r.width, r.height), $"+{p.amount}", _hint);
                GUI.color = new Color(1f, 0.86f, 0.35f, p.t);
                GUI.Label(r, $"+{p.amount}", _hint);
            }

            _hint.fontSize = keep;
            GUI.color = old;
        }

        void DrawSprite(Rect r, Sprite sp)
        {
            if (sp == null) return;
            var tex = sp.texture;
            if (tex == null) return;
            Rect tr = sp.textureRect;
            var uv = new Rect(tr.x / tex.width, tr.y / tex.height,
                              tr.width / tex.width, tr.height / tex.height);
            GUI.DrawTextureWithTexCoords(r, tex, uv, true);
        }

        /// <summary>
        /// Boss 血条（第 20 波）。分段线标出 60% / 30% 两个阶段阈值 ——
        /// 玩家需要提前知道"再过一会儿它会变强"，否则阶段切换会被当成 bug。
        /// </summary>
        void DrawBossBar(float s)
        {
            var boss = BrotatoLike.Enemy.BossController.Active;
            if (boss == null || boss.HpRatio <= 0f) return;

            float w = Mathf.Min(560f * s, Screen.width * 0.62f);
            float h = 16f * s;
            float x = (Screen.width - w) * 0.5f;
            float y = 58f * s;

            var old = GUI.color;
            int keep = _sub.fontSize;
            _sub.fontSize = Mathf.RoundToInt(15 * s);

            GUI.color = new Color(0.92f, 0.82f, 1f);
            GUI.Label(new Rect(x, y - 22 * s, w, 20 * s),
                $"{boss.DisplayName}    {boss.HpRatio:P0}", _sub);

            DrawRect(new Rect(x - 2f * s, y - 2f * s, w + 4f * s, h + 4f * s), new Color(0f, 0f, 0f, 0.72f));
            DrawRect(new Rect(x, y, w * boss.HpRatio, h), new Color(0.74f, 0.27f, 0.56f, 0.95f));

            // 阶段阈值刻度（60% / 30%），与 BossController.phase2At / phase3At 对齐
            DrawRect(new Rect(x + w * 0.60f, y, 2f * s, h), new Color(0f, 0f, 0f, 0.6f));
            DrawRect(new Rect(x + w * 0.30f, y, 2f * s, h), new Color(0f, 0f, 0f, 0.6f));

            _sub.fontSize = keep;
            GUI.color = old;
        }

        /// <summary>顶部经验条：玩家必须能看出"还差几只升一级"，否则杀怪只是无意义的数字。</summary>
        void DrawXpBar(float s)
        {
            var gm = GameManager.Instance;
            if (gm == null) return;

            float w = Mathf.Min(420f * s, Screen.width * 0.42f);
            float h = 14f * s;
            float x = (Screen.width - w) * 0.5f;
            float y = 12f * s;

            float k = Mathf.Clamp01((float)gm.XpIntoLevel / Mathf.Max(1, gm.XpToNext));
            DrawRect(new Rect(x, y, w, h), new Color(0f, 0f, 0f, 0.55f));
            DrawRect(new Rect(x + 2f * s, y + 2f * s, (w - 4f * s) * k, h - 4f * s),
                     new Color(0.45f, 0.75f, 1f, 0.95f));

            var old = GUI.color;
            GUI.color = Color.white;
            int keep = _sub.fontSize;
            _sub.fontSize = Mathf.RoundToInt(13 * s);
            GUI.Label(new Rect(x - 84 * s, y - 2 * s, 76 * s, 20 * s), $"Lv {gm.Level}", _sub);
            GUI.Label(new Rect(x + w + 8 * s, y - 2 * s, 90 * s, 20 * s),
                      $"{gm.XpIntoLevel}/{gm.XpToNext}", _sub);
            _sub.fontSize = keep;
            GUI.color = old;
        }

        void DrawHealthBar(float s)
        {
            if (player == null || player.Health == null) return;

            int cur = player.Health.Current;
            int max = Mathf.Max(1, player.Health.MaxHp);
            float k = Mathf.Clamp01((float)cur / max);

            var bg = new Rect(14 * s, Screen.height - 62 * s, 260 * s, 34 * s);
            DrawRect(bg, new Color(0f, 0f, 0f, 0.5f));
            DrawRect(new Rect(bg.x + 4 * s, bg.y + 18 * s, (bg.width - 8 * s) * k, 12 * s),
                Color.Lerp(new Color(0.9f, 0.25f, 0.2f), new Color(0.35f, 0.85f, 0.4f), k));

            var old = GUI.color;
            GUI.color = Color.white;
            int keep = _sub.fontSize;
            _sub.fontSize = Mathf.RoundToInt(14 * s);
            GUI.Label(new Rect(bg.x + 6 * s, bg.y, bg.width, 20 * s), $"HP {cur} / {max}", _sub);
            _sub.fontSize = keep;   // 别把字号泄漏给后面复用 _sub 的文本
            GUI.color = old;
        }

        void DrawBetweenWaveBanner(float s)
        {
            if (SuppressBanner) return;   // 三选一弹窗自己在画标题，别叠字
            if (wave.IsWaveActive || wave.CurrentWaveIndex <= 0) return;
            if (GameManager.Instance != null && GameManager.Instance.IsRunOver) return;   // 阵亡幕自己会盖住

            var old = GUI.color;
            bool cleared = wave.LastWaveCleared;
            string heal = wave.LastWaveHealAmount > 0 ? $" · 回复 {wave.LastWaveHealAmount} HP" : "";
            string gain = wave.LastWaveGold > 0 ? $" · +{wave.LastWaveGold} 金" : "";
            string line1 = cleared ? "全  清 ！" : $"第 {wave.CurrentWaveIndex} 波 结束";
            string line2 = cleared
                ? "一只不漏 · 提前进入下一波" + heal + gain
                : $"清场率 {wave.LastWaveClearRate:P0} · 清掉残敌 {wave.LastWaveLeftoverCount} 只" + heal + gain;

            var r1 = new Rect(0, Screen.height * 0.16f, Screen.width, 40 * s);
            var r2 = new Rect(0, Screen.height * 0.16f + 40 * s, Screen.width, 30 * s);

            // 描边（黑色投影）总是黑的，别被正文颜色染绿
            GUI.color = new Color(0f, 0f, 0f, 0.8f);
            GUI.Label(new Rect(r1.x + 2 * s, r1.y + 2 * s, r1.width, r1.height), line1, _banner);
            GUI.Label(new Rect(r2.x + 2 * s, r2.y + 2 * s, r2.width, r2.height), line2, _sub);

            GUI.color = cleared ? new Color(0.45f, 1f, 0.6f) : Color.white;
            GUI.Label(r1, line1, _banner);
            GUI.Label(r2, line2, _sub);
            GUI.color = old;
        }

        /// <summary>
        /// 受伤红屏：整屏淡红 + 四边加浓一圈。
        /// 只画四边不画中间，血条和敌人在画面中央时不会被染红看不清。
        /// </summary>
        void DrawDamageFlash(float s)
        {
            if (_dmgFlash <= 0f) return;
            // OnGUI 一帧会进两次（Layout + Repaint），衰减必须只在 Repaint 做，否则速度翻倍
            if (Event.current.type != EventType.Repaint) return;

            _dmgFlash = Mathf.Max(0f, _dmgFlash - Time.unscaledDeltaTime * 2.5f);
            float a = _dmgFlash * 0.22f;
            if (a <= 0.001f) return;

            float w = Screen.width, h = Screen.height;
            var red = new Color(0.85f, 0.08f, 0.08f, a);

            DrawRect(new Rect(0, 0, w, h), new Color(0.85f, 0.08f, 0.08f, a * 0.35f));
            DrawRect(new Rect(0, 0, w, h * 0.14f), red);              // 上
            DrawRect(new Rect(0, h * 0.86f, w, h * 0.14f), red);      // 下
            DrawRect(new Rect(0, 0, w * 0.10f, h), red);              // 左
            DrawRect(new Rect(w * 0.90f, 0, w * 0.10f, h), red);      // 右
        }

        /// <summary>阵亡幕：黑幕 + 大字。M1 没有重开流程，只能退出 Play 模式再进。</summary>
        void DrawGameOver(float s)
        {
            if (GameManager.Instance == null || !GameManager.Instance.IsRunOver) return;

            DrawRect(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.55f));

            var old = GUI.color;
            var title = new GUIStyle(_banner) { fontSize = Mathf.RoundToInt(56 * s) };

            GUI.color = new Color(0f, 0f, 0f, 0.8f);
            GUI.Label(new Rect(2 * s, Screen.height * 0.34f + 2 * s, Screen.width, 70 * s), "阵  亡", title);
            GUI.color = new Color(0.95f, 0.25f, 0.25f);
            GUI.Label(new Rect(0, Screen.height * 0.34f, Screen.width, 70 * s), "阵  亡", title);

            GUI.color = new Color(0.9f, 0.9f, 0.9f);
            GUI.Label(new Rect(0, Screen.height * 0.34f + 76 * s, Screen.width, 30 * s),
                $"第 {Mathf.Max(1, wave.CurrentWaveIndex)} 波倒下   金币 {GameManager.Instance.Gold}", _sub);
            GUI.Label(new Rect(0, Screen.height * 0.34f + 106 * s, Screen.width, 30 * s),
                "退出 Play 模式（Ctrl+P）后重新开始", _sub);
            GUI.color = old;
        }

        void DrawRect(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _white);
            GUI.color = old;
        }
    }
}
